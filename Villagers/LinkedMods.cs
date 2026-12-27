using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #558. Tells the other mods whether they are switched on, and the page how things are with them.
    internal static class LinkedMods
    {
        // How another mod asks. It needs nothing of this one, and without this one there is no note, so everything is on.
        // In code: api.ObjectCache["villagers.off"] is a string[] with the ids of those that rest. In the conditions of patches: villagersOff-<id>.
        internal const string Note="villagers.off", Setting="villagersOff", Link="config/villagerlink.json";
        static string[] off=Array.Empty<string>();
        static Dictionary<string,string> links=new(); // Which mods ask for their switch, and what they say about themselves.
        static readonly Dictionary<string,TradeFile[]> brings=new();
        static readonly Dictionary<string,string> faults=new();

        // #646. Villagers work with the mods of their own maker, and with nobody else's. A new one needs nothing here, only the same author in its modinfo.json.
        const string Maker="Moshine";
        static readonly string[] first={"atlasphysics","ropewerks","horizonshulls"};
        static bool Ours(ModInfo info) => info?.ModID!=null && (first.Contains(info.ModID) || info.Authors?.Contains(Maker,StringComparer.OrdinalIgnoreCase)==true);
        // For the files of a mod. The game has some of its own under names that are no mod.
        internal static bool Ours(ICoreAPI api,string mod) => Ours(api.ModLoader.Mods.Select(m=>m.Info).FirstOrDefault(i=>i?.ModID==mod));

        static (string Id,string[] Needs)[] Mods(ICoreAPI api) => api.ModLoader.Mods.Where(m=>m.Info?.ModID!=null)
            .Select(m=>(m.Info.ModID,(m.Info.Dependencies ?? Array.Empty<ModDependency>()).Select(d=>d.ModID).ToArray())).ToArray();

        // Before any mod does something. The world tells the players' side, and the conditions of patches read it there.
        internal static void Decide(ICoreServerAPI api)
        {
            off=Switches.Off(Mods(api),Settings.Now.Mods);
            var world=api.World.Config;
            foreach (string old in (world.GetString(Setting) ?? "").Split(',',StringSplitOptions.RemoveEmptyEntries)) world.RemoveAttribute(Setting+"-"+old);
            foreach (string id in off) world.SetBool(Setting+"-"+id,true);
            if (off.Length==0) world.RemoveAttribute(Setting); else world.SetString(Setting,string.Join(",",off));
            api.ObjectCache[Note]=off;
        }
        // On the players' side. The windows there must not offer the trades of a mod that rests.
        internal static void Hear(ICoreAPI api) => api.ObjectCache[Note]=off=(api.World.Config?.GetString(Setting) ?? "").Split(',',StringSplitOptions.RemoveEmptyEntries);

        // Also one without a switch of its own, when it is written down as off or needs one that is: then the villagers do without it.
        static bool Rests(string id) => off.Contains(id);

        // Which of these files count. What is in the others is kept for the page.
        internal static TradeFile[] Sort(ICoreAPI api,IEnumerable<TradeFile> files)
        {
            links=new(); brings.Clear(); faults.Clear();
            foreach (var asset in api.Assets.GetMany(Link).Where(a=>Ours(api,a.Location.Domain)))
            {
                string about=null;
                try { about=JToken.Parse(asset.ToText()) is JObject o ? (string)o["about"] : null; }
                catch (Exception e) { Fault(asset.Location.Domain,$"its {Link} cannot be read"); api.Logger.Warning("Villagers: {0} cannot be read: {1}",asset.Location,e.Message); }
                links[asset.Location.Domain]=about is { Length: >160 } ? about[..160] : about;
            }
            var all=files.ToArray();
            foreach (var mod in all.GroupBy(f=>f.Mod)) brings[mod.Key]=mod.ToArray();
            return all.Where(f=>!Rests(f.Mod)).ToArray();
        }
        internal static void Fault(string mod,string what) => faults.TryAdd(mod,what);
        // Whoever asks for this product in a file. What a file asks for can come from any mod, or from the game itself.
        internal static void Asked(string code,string what)
        {
            foreach (var mod in brings.Where(b=>b.Value.Any(f=>f.Makes.Any(m=>Codes.Short(m.Code)==code)))) Fault(mod.Key,what);
        }

        // A mod that has been here once keeps its place on the page, and its switch.
        internal static void Remember(ICoreServerAPI api)
        {
            var here=api.ModLoader.Mods.Select(m=>m.Info?.ModID).ToHashSet();
            var anew=links.Keys.Concat(brings.Keys).Where(id=>here.Contains(id) && !Settings.Now.Mods.ContainsKey(id)).Distinct().ToArray();
            foreach (string id in anew) Settings.Now.Mods[id]=true;
            if (anew.Length>0) Settings.Keep(api);
            foreach (string id in off.Where(links.ContainsKey)) api.Logger.Notification("Villagers: {0} is switched off and rests.",id);
        }

        internal static LinkedMod[] All(ICoreServerAPI api)
        {
            var here=api.ModLoader.Mods.Where(m=>m.Info?.ModID!=null).GroupBy(m=>m.Info.ModID).ToDictionary(g=>g.Key,g=>g.First().Info);
            var next=Switches.Off(Mods(api),Settings.Now.Mods);
            return Settings.Now.Mods.Keys.Concat(links.Keys).Concat(brings.Keys).Distinct().Where(id=>here.GetValueOrDefault(id) is not { } info || Ours(info)).Select(id=>
            {
                var info=here.GetValueOrDefault(id); bool follows=links.ContainsKey(id);
                var files=brings.GetValueOrDefault(id) ?? Array.Empty<TradeFile>();
                string needs=info?.Dependencies?.Select(d=>d.ModID).FirstOrDefault(d=>next.Contains(d));
                bool works=info!=null && !Rests(id);
                string fault=works ? faults.GetValueOrDefault(id) : info!=null && !follows ? "it does not ask for its switch, so it works on without the villagers" : null;
                return new LinkedMod(id,info?.Name ?? id,info?.Version,info!=null,works,Settings.Now.Mods.GetValueOrDefault(id,true),info!=null && !next.Contains(id),follows,
                    links.GetValueOrDefault(id),files.Select(f=>Duties.Own(f.Trade) ? f.Trade : f.Name).Distinct().ToArray(),files.SelectMany(f=>f.Makes).Select(m=>m.Code).Distinct().Take(12).ToArray(),
                    needs==null ? null : here[needs].Name ?? needs,fault);
            }).OrderByDescending(m=>m.Here).ThenBy(m=>m.Name,StringComparer.OrdinalIgnoreCase).ToArray();
        }

        // Why it cannot be, or null when it is done.
        internal static string Switch(ICoreServerAPI api,IPlayer who,string id,bool on)
        {
            if (!who.HasPrivilege(Privilege.controlserver)) return "Only an admin of this server can change that.";
            bool was=id==null || Settings.Now.Mods.GetValueOrDefault(id,true);
            if (id==null || !links.ContainsKey(id) && was) return "This mod has no switch."; // What is off can always be switched on.
            if (was==on) return null;
            if (!Settings.Change(api,s=>s.Mods[id]=on)) return "This cannot be saved. The log of the server says why.";
            api.Logger.Notification("Villagers: {0} has switched {1} {2}. It counts from the next start of the server.",who.PlayerName,id,on ? "on" : "off");
            return null;
        }
    }
}
