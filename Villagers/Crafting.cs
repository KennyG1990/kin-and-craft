using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #425. Reads what other mods bring for the villagers, and says in the log what came of it.
    internal static class TradeShelf
    {
        internal const string Folder="config/villagertrades/";
        static readonly Dictionary<string,ItemStack[]> freshCache=new();

        // What is wrong in somebody else's mod is a line in the log, and never keeps the villagers from living here.
        static void Safely(ICoreAPI api,string what,Action read)
        {
            try { read(); } catch (Exception e) { api.Logger.Error("Villagers: {0} could not be read, and is left out: {1}",what,e.ToString()); }
        }

        // The trades have to be known before the world opens, because people in there have them.
        internal static void Load(ICoreAPI api)
        {
            freshCache.Clear();
            // In a game of one's own both sides are the same program, and the server knows more: it has the recipes.
            if (api is ICoreClientAPI { IsSinglePlayer: true }) return;
            bool server=api.Side==EnumAppSide.Server;
            void Wrong(string text) { if (server) api.Logger.Warning("Villagers: {0}.",text); }
            var files=new List<TradeFile>(); var bad=new List<(string Mod,string What)>();
            Crafters.Take(files,Duties.Own); Handwork.Learn(Array.Empty<Craft>()); Recipes.Forget();
            var all=api.Assets.GetMany(Folder).OrderBy(a=>a.Location.ToString(),StringComparer.Ordinal).ToArray();
            var ours=all.Select(a=>a.Location.Domain).Distinct().Where(mod=>LinkedMods.Ours(api,mod)).ToHashSet();
            foreach (string mod in all.Select(a=>a.Location.Domain).Distinct().Where(mod=>!ours.Contains(mod))) if (server) api.Logger.Notification("Villagers: they do not work with {0}, because it is not by the maker of this mod.",mod);
            foreach (var asset in all.Where(a=>ours.Contains(a.Location.Domain))) Safely(api,asset.Location.ToString(),()=>
            {
                string at=asset.Location.ToString(), text=asset.ToText();
                // The game reads its own files more kindly than the rule for JSON is: names without quotes are fine there, so they are here.
                try { text=JToken.Parse(text).ToString(Formatting.Indented); } catch (JsonException) { }
                if (TradeFile.Read(text,asset.Location.Domain,w=>{ Wrong($"{at} {w}"); bad.Add((asset.Location.Domain,$"{asset.Location.GetName()} {w}")); }) is { } file) files.Add(file);
            });
            Crafters.Take(LinkedMods.Sort(api,files),Duties.Own,(mod,what)=>{ Wrong($"{mod} {what}"); bad.Add((mod,what)); });
            foreach (var (mod,what) in bad) LinkedMods.Fault(mod,what);
            if (api is ICoreServerAPI with) LinkedMods.Remember(with);
            Trade.Add(Crafters.Known);
        }

        // The recipes can only be asked when the game has everything ready. What nobody can make, nobody is asked for.
        internal static void Learn(ICoreAPI api) => Safely(api,"what other mods bring for them",()=>
        {
            freshCache.Clear();
            var trades=Crafters.Trades.ToArray();
            (Craft[],string) Ways(string code)
            {
                try { return (Recipes.Of(api.World,code,out string why),why); }
                catch (Exception e) { api.Logger.Error("Villagers: {0}",e.ToString()); return (Array.Empty<Craft>(),"its recipe cannot be read"); }
            }
            Handwork.Learn(Crafts.Chain(trades.SelectMany(Crafters.Makes).Select(m=>Codes.Short(m.Code)),Ways,(code,why)=>
            {
                api.Logger.Warning("Villagers: nobody can make {0}, because {1}.",code,why);
                LinkedMods.Asked(code,$"nobody can make {code}, because {why}");
            }));
            Crafters.Keep(code=>Handwork.Of(Codes.Short(code))!=null);
            foreach (string trade in trades.Where(t=>!Duties.Specialist(t)))
                api.Logger.Warning("Villagers: a mod gives work to the trade {0}, and nobody makes such things in this trade yet.",trade);
            foreach (string trade in trades)
            {
                string all=string.Join(", ",Crafters.Makes(trade).Select(m=>m.Code));
                if (Crafters.Of(trade) is not { } made) { if (all!="") api.Logger.Notification("Villagers: {0} also makes {1}",Duties.A(trade),all); }
                else if (all=="") api.Logger.Warning("Villagers: {0} from {1} has nothing to make, so nobody comes with this trade.",Duties.A(trade),made.Mod);
                else api.Logger.Notification("Villagers: there can be {0} now, from {1}. They make {2}",Duties.A(trade),made.Mod,all);
            }
        });

        // #607. The stack that a fresh crafting recipe produces for this product code, cached per world.
        internal static ItemStack[] Fresh(IWorldAccessor world,IPlayer owner,Resident who,string code)
        {
            string full=Codes.Full(code);
            if (freshCache.TryGetValue(full,out var cached)) return cached;
            if (world?.GridRecipes==null) return Array.Empty<ItemStack>();
            var samples=new List<ItemStack>();
            void Add(ItemStack stack)
            {
                if (stack==null) return;
                if (!samples.Any(s=>s.Equals(world,stack,Vintagestory.API.Config.GlobalConstants.IgnoredStackAttributes))) samples.Add(stack);
            }
            string shortCode=Codes.Short(code);
            if (who!=null)
            {
                foreach (var craft in Handwork.LearnedFor(shortCode)) Add(who.TrySample(owner,craft.With(null,"oak")));
                if (samples.Count==0 && Handwork.Of(shortCode) is { } builtIn) Add(who.TrySample(owner,builtIn));
            }
            if (samples.Count==0)
            {
                foreach (var recipe in world.GridRecipes.Where(r=>r.Enabled && r.Output?.ResolvedItemStack?.Collectible?.Code?.ToString()==full))
                    Add(recipe.Output.ResolvedItemStack.Clone());
            }
            return freshCache[full]=samples.ToArray();
        }
    }

    internal sealed partial class Membership
    {
        const int Rethinks=20000; // ms after which they look again when something was missing.

        // Somebody makes what the files of the mods ask for. What is missing most comes first, and goes into the chest that they work at.
        bool Craft(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (!Crafters.Makes(duty).Any() || Beyond(who,"craft")) return false;
            bool own=Crafters.Has(duty);
            // The chest that they work at can be gone. It is all that they need, so they look for another one.
            if (own && !Alone && (home?.Places.GetValueOrDefault(Trade.Chest) is not { } bench || ChestAt(bench,owner)==null))
            {
                var (places,problem)=who.Settle(duty,owner,v.Centre,new Chosen(who.GetName(),null));
                if (places==null) throw new InvalidOperationException(problem);
                if (Settle(who,duty,places) is { } news) Say(owner,news);
                home=Read().Home(who.Read("identity"));
            }
            var mine=home?.Places.GetValueOrDefault(own ? Trade.Chest : "store");
            // Players put things anywhere, also into the chest with the tools.
            var chests=new[] {mine}.Concat(Piles).Concat(Stores(v,owner).Select(s=>s.At)).Concat((v.Workplaces ?? Array.Empty<Workshop>()).Select(w=>w.Places.GetValueOrDefault("tools"))).Concat(Alone ? Nobodys(v) : Array.Empty<Site>()).Where(p=>p!=null).Distinct().Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null).ToArray();
            if (chests.Length==0) return false;
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            int Stock(string code) => chests.Sum(c=>who.FreshStock(owner,c.Chest,code));
            var lacks=Crafters.Short(duty,Stock,(code,keep)=>TargetKeep(v,code,keep));
            var to=chests[0].At; // Their own, when they have one.
            if (CreativeConstruction)
            {
                foreach (var (code,count) in lacks)
                    if (!people.Any(r=>r.OpenOrder?.Makes==Codes.Short(code)) && Handwork.Of(Codes.Short(code)) is { } work &&
                        who.Make(duty,owner,to,to,new(work,(count+work.Count-1)/work.Count),to)) return true;
                return false;
            }
            foreach (var (code,count) in lacks)
                if (!people.Any(r=>r.OpenOrder?.Makes==Codes.Short(code)) && Prepare(who,duty,owner,chests,Codes.Short(code),v,count,to)) return true;
            // Then they fetch what grows in the land, for the first of it.
            var all=chests.SelectMany(c=>Resident.Contents(c.Chest.Where(s=>!Recipes.Rest(s.Itemstack)))).Where(s=>s.Code!=null).GroupBy(s=>Codes.Short(s.Code)).ToDictionary(g=>g.Key,g=>g.Sum(s=>s.Count));
            string missing=null; var land=lacks.Length>0 ? Look(v) : null; var coming=OnTheWay(people,to);
            foreach (var (code,count) in lacks)
            {
                // What is finished is not a part of the next one.
                string made=Codes.Short(code); var lies=all.Where(a=>a.Key!=made).ToDictionary(a=>a.Key,a=>a.Value);
                var raw=Handwork.Plan(new[] {KeyValuePair.Create(made,1)},lies,w=>ToolChest(v,w,owner)!=null,lies:c=>land.Count(c)>0).Raw;
                if (raw.ContainsKey(made))
                {
                    var tools=Handwork.Of(made,have:lies).Tools;
                    missing??=$"I need {string.Join(" and ",tools.Select(t=>("aeiou".Contains(t[0]) ? "an " : "a ")+t))}{(tools.Length>1 ? ", all in one chest," : "")} to make {who.NameOf(made).ToLowerInvariant()}";
                    continue;
                }
                foreach (var (part,many) in raw)
                    if (Find.For(part) is { Digs: false, Eaten: false } find && many-coming.GetValueOrDefault(part) is > 0 and var lack &&
                        Patch(land,v,who,owner,part,to,people) is { } patch) return who.Gather(duty,owner,to,patch.At,part,Math.Min(lack*Math.Max(1,count),find.Trip));
                missing??=raw.Count==0 ? null : $"I need {string.Join(" and ",raw.Select(r=>$"{r.Value} {who.NameOf(r.Key).ToLowerInvariant()}"))} to make {who.NameOf(made).ToLowerInvariant()}";
            }
            Beyond(who,"craft",Rethinks);
            if (own && who.Lacking(missing ?? "") && missing!=null) Say(owner,$"{who.GetName()}: {missing}.");
            return false;
        }
    }

    public partial class Resident
    {
        static readonly string[] pasts=
        {
            "Somebody taught me this on the road, and I never learned anything else as well.",
            "My hands knew this work before my head did.",
            "I had a master who said little and saw everything. I still hear them when I hurry.",
            "Where I come from everybody could do this. Here I am the only one."
        };

        // Whoever comes with the trade of another mod. The trade is kept by its word, because its name may change with a new version of that mod.
        internal void Practise(string duty,bool grown=false)
        {
            if (Crafters.Of(duty) is not { } file) return;
            Write("craft",duty);
            Write("trade",file.Title);
            if (grown) return; // Somebody who grew up here has a story and gifts of their own.
            Write("story",pasts[Convert.ToUInt32(Read("identity")[..8],16)%pasts.Length]);
            Write("sheet","");
            DrawSheet();
        }
        // When the world opens again. The mod can be gone. Then they keep the word for their trade, and help the others.
        void Practised()
        {
            if (Read("craft") is not { Length: >0 } craft) return;
            Crafters.Remember(craft);
            if (Api.Side!=EnumAppSide.Server) return;
            if (Crafters.Missed(craft)) World.Logger.Notification("Villagers: no mod brings the trade {0} now. Whoever learned it helps the others.",craft);
            if (Crafters.Of(craft) is { } file && Read("trade")!=file.Title) Write("trade",file.Title);
        }
    }
}
