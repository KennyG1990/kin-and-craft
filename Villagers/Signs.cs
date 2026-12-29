using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    internal sealed partial class Villages
    {
        const string Visited="kinandcraft:villages", Remembers="kinandcraft:seen";
        const int Met=96, Shown=60;

        readonly Dictionary<string,Dictionary<string,Seen>> memory=new();
        Dictionary<string,Seen> Known(IServerPlayer who)
        {
            if (memory.TryGetValue(who.PlayerUID,out var known)) return known;
            known=Seen.Read(who.GetModData<string>(Remembers));
            // Before there were signs, only the villages themselves were kept.
            foreach (string mark in who.GetModData<string[]>(Visited) ?? Array.Empty<string>())
                if (!known.ContainsKey(mark) && With(mark) is { } v) known[mark]=new(mark,v.Title,-1,0); // How many live there nobody knows any more.
            return memory[who.PlayerUID]=known;
        }

        // Each second. Whoever is close to a village sees how it is, and has it on their map from then on. What happens in their own one they know everywhere.
        internal void Meets(IServerPlayer who)
        {
            if (who.Entity?.Pos is not { } at) return;
            var known=Known(who); bool news=false;
            foreach (var v in Founded.Where(v=>v.HasRank(who) || v.Centre.Dimension==at.Dimension && Far(v.Centre,at.X,at.Z)<=Met))
            {
                if (v.Centre.Dimension==at.Dimension && Far(v.Centre,at.X,at.Z)<=Met) v.Around(who); // #549
                var before=known.GetValueOrDefault(v.Mark);
                var now=new Seen(v.Mark,v.Title,v.Folk,api.World.Calendar.TotalHours,before?.Sign,before?.Says);
                now=Signed(who,v.Centre,now);
                if (!now.Tells(before)) continue;
                known[v.Mark]=now; news=true;
            }
            if (news) who.SetModData(Remembers,Seen.Write(known.Values));
        }

        WaypointMapLayer Signs => api.World.Config.GetBool("allowMap",true) ? api.ModLoader.GetModSystem<WorldMapManager>()?.MapLayers?.OfType<WaypointMapLayer>().FirstOrDefault() : null;
        static readonly int Blue=ColorUtil.ColorFromRgba(90,170,220,255);

        Seen Signed(IServerPlayer who,Site at,Seen now)
        {
            if (now.Says==now.Title || Signs is not { } map) return now;
            if (now.Sign!=null)
            {
                // It is gone, or they wrote something else on it. Then it is theirs.
                if (map.Waypoints.FirstOrDefault(w=>w.Guid==now.Sign && w.OwningPlayerUid==who.PlayerUID) is not { } sign || sign.Title!=now.Says) return now with {Says=now.Title};
                sign.Title=now.Title;
                map.OnViewChangedServer(who,0,0,0,0); // That sends their signs again.
                return now with {Says=now.Title};
            }
            // The button of the window has put one there already.
            var there=Near(map,who,at.X,at.Z);
            if (there==null) map.AddWaypoint(there=Sign(who,at.X,at.Y,at.Z,now.Title),who);
            // Where they have written something of their own already, it stays.
            return now with {Sign=there.Guid ??= Guid.NewGuid().ToString(),Says=there.Title==now.Name ? there.Title : now.Title};
        }
        static Waypoint Near(WaypointMapLayer map,IServerPlayer who,int x,int z) => map.Waypoints.FirstOrDefault(w=>w.OwningPlayerUid==who.PlayerUID && Math.Abs(w.Position.X-x)<3 && Math.Abs(w.Position.Z-z)<3);
        static Waypoint Sign(IServerPlayer who,int x,int y,int z,string title) =>
            new() {Position=new Vec3d(x+.5,y,z+.5),Title=title,Icon="home",Color=Blue,Pinned=false,OwningPlayerUid=who.PlayerUID,Guid=Guid.NewGuid().ToString()};

        // Somebody who took their sign down can put it up again with the button. It says so.
        string OnMap(IServerPlayer who,string which)
        {
            var at=(which ?? "").Split(',').Select(n=>int.TryParse(n,out int number) ? number : 0).ToArray();
            if (at.Length!=2 || Places(who).FirstOrDefault(p=>p.X==at[0] && p.Z==at[1]) is not { } place) return "gone";
            if (Signs is not { } map) return "nomap";
            if (Near(map,who,place.X,place.Z)!=null) return "marked";
            var known=Known(who); string title=known.GetValueOrDefault(place.Id)?.Title ?? place.Name ?? "Camp";
            var sign=Sign(who,place.X,place.Y,place.Z,title);
            map.AddWaypoint(sign,who);
            if (known.TryGetValue(place.Id,out var seen)) { known[place.Id]=seen with {Sign=sign.Guid,Says=title}; who.SetModData(Remembers,Seen.Write(known.Values)); }
            return "marked";
        }
    }
}
