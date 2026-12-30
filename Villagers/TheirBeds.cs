using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #892. In a village of a player people move by themselves as well, but never into the bed of a player. A bed that a player has slept in stays theirs. And nobody moves by themselves into a house
    // that somebody else built, unless some of them live there already: it may be where the player wants to live.
    internal sealed partial class Membership
    {
        string SleptKey => Kept("slept");
        Site[] slept;
        Site[] Slept
        {
            get
            {
                if (slept!=null) return slept;
                try { return slept=save.GetData(SleptKey) is { } raw ? JsonSerializer.Deserialize<Site[]>(raw) ?? Array.Empty<Site>() : Array.Empty<Site>(); }
                catch (JsonException e) { api.Logger.Warning("Nobody knows any more in which beds players sleep: {0}",e.Message); return slept=Array.Empty<Site>(); }
            }
            set { save.StoreData(SleptKey,JsonSerializer.SerializeToUtf8Bytes(value)); slept=value; }
        }

        bool PlayersBed(Site p) => !Alone && Slept.Contains(p);

        string EarlierKey => Kept("earlierbeds");
        EarlierBeds earlier; // Null as long as nobody has looked.
        bool Waits => !Alone && earlier?.Wait==true;
        void WatchEarlier(Register v)
        {
            var known=earlier;
            if (known==null && save.GetData(EarlierKey) is { } raw)
                try { known=earlier=JsonSerializer.Deserialize<EarlierBeds>(raw); }
                catch (JsonException e) { api.Logger.Warning("How long nobody moves in a village from an earlier version cannot be read: {0}",e.Message); }
            bool there=api.World.PlayerByUid(v.Owner) is { Entity: { } self } owner && Founder.Here(owner) && Place(self.Pos.AsBlockPos) is var at && SettlementLogic.InBounds(v.Estate,v.Centre.Dimension,at.X,at.Y,at.Z);
            var next=(known ?? (v.History.Length==0 ? EarlierBeds.None : new())).Next(there ? (int)(Hour/Day) : null,Slept.Length>0); // Nobody has lived in a new one yet.
            if (next==earlier) return;
            save.StoreData(EarlierKey,JsonSerializer.SerializeToUtf8Bytes(next)); earlier=next;
        }

        // Each second. In a camp a guest only sleeps there for a night.
        void WatchSleepers(Register v)
        {
            if (Alone) return;
            var map=api.World.BlockAccessor;
            foreach (var player in api.World.AllOnlinePlayers)
                if (player.Entity?.MountedOn is BlockEntityBed bed && Place(bed.Pos) is var at && !Slept.Contains(at) && SettlementLogic.InBounds(v.Estate,v.Centre.Dimension,at.X,at.Y,at.Z) && Members(v).All(g=>g.Terms.Bed!=at))
                    Slept=Slept.Append(at).ToArray();
            bool Gone(Site p) => map.GetChunkAtBlockPos(Block(p))!=null && map.GetBlockEntity(Block(p)) is not BlockEntityBed;
            if (Slept.Any(Gone)) Slept=Slept.Where(p=>!Gone(p)).ToArray();
            WatchEarlier(v);
        }

        // Where they move without being asked: into the houses that they built, into one where some of them live, and back to a bed that one of them had.
        System.Func<Site,bool> MovesTo(Register v)
        {
            if (Alone) return _=>true;
            var houses=HouseOfBed(v); var had=v.History.Select(g=>g.Terms.Bed).ToHashSet();
            KnownBuilding House(Site p) => p==null ? null : Map.At(new(p.X,p.Y,p.Z))?.Building;
            var lived=Members(v).Select(g=>House(g.Terms.Bed)).Where(b=>b!=null).ToHashSet();
            return p=>houses.ContainsKey(p) || had.Contains(p) || House(p) is { } house && lived.Contains(house);
        }
    }
}
