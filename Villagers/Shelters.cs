using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample.Library;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #326. A camp builds a place for a trade that lives from the land. That is a potter with clay, for now. They put up an
    // open shelter with a pit in it, and two chests that they brought along. #366. An animal breeder gets a pen.
    internal sealed partial class Membership
    {
        const string Kiln="kiln", Clay="clay-blue", Barn="store", Pen="pen";
        static string Sheltering(Use craft) => craft.Name==Barn ? "a store" : craft.Name==Pen ? "a pen for animals" : craft.Name==Garden.Name ? "a vegetable garden" : "a shelter for a "+craft.Name;

        // What they want a shelter for, or null.
        Use Craft(Register v,Grant[] members,IPlayer self)
        {
            // #355. The chests are full of what they found and of what was left of a house.
            bool Due(string plan) => Hour>=sheltered.GetValueOrDefault(plan);
            if (Alone && Due(Barn) && Piles is { Length: >0 } piles && (v.Buildings?.Count(b=>b.Plan==Barn && !b.Quit) ?? 0)<Barns && piles.Select(p=>ChestAt(p,self)).Where(c=>c!=null).ToArray() is { Length: >0 } chests && chests.All(c=>c.Count(s=>s.Empty)<Tight)) return new(Barn,("chest",4));
            bool Lacks(string plan,string duty) => Due(plan) && v.Buildings?.Any(b=>b.Plan==plan && !b.Quit)!=true && members.Any(g=>g.Terms.Duty==duty && g.Current(Hour));
            if (Lacks(Pen,"breeder")) return new(Pen,("manger",1),("chest",1));
            // #486. Vegetables grow slowly, so they begin with them before anybody is hungry.
            Use beds=Alone && Due(Garden.Name) && v.Buildings?.Any(b=>b.Plan==Garden.Name && !b.Quit)!=true ? Plot() : null;
            if (!Lacks(Kiln,"potter")) return beds;
            bool clay=Stores(v,self).Any(s=>s.Goods.Any(g=>g.Code=="game:"+Clay && g.Count>0)) || Look(v).High.ContainsKey(Clay); // The builder may have dug it out under a house.
            return clay ? new(Kiln,("pit",1),("chest",2)) : beds;
        }

        // The chests take nails, and nobody there makes nails.
        void Bring(Use craft)
        {
            if (Read() is not { } v || Villages.Of(api) is not { } all || all.CampOf(v.Id) is not { } camp) return;
            var packs=new Dictionary<string,int>(camp.Packs ?? new());
            if (craft.Of("chest")>0) packs["chest-east"]=packs.GetValueOrDefault("chest-east")+craft.Of("chest");
            if (craft.Name==Garden.Name) BringSeeds(v,packs);
            all.Keep(camp with {Packs=packs});
        }

        // #355. Where people put what they find: the chest that they began with, and those in their stores. One with room comes first.
        const int Tight=4, Barns=3;
        static readonly string[] Raw={"log-","plank","drygrass","hay-","stick","firewood"}; // Something can still be made of these.
        internal Site[] Piles
        {
            get
            {
                if (Read() is not { } v || Villages.Of(api)?.CampOf(v.Id) is not { } camp) return Array.Empty<Site>();
                // #473. A camp from before there was a chest for what they find has the one with the logs for that.
                if ((camp.Heap ?? (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Duty=="arborist").Select(w=>w.Places.GetValueOrDefault("store")).FirstOrDefault(p=>p!=null && p!=camp.Trunk)) is not { } heap) return Array.Empty<Site>();
                return (v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Plan==Barn && b.Done && !b.Quit).SelectMany(b=>Standing(b).Pieces.Where(p=>p.Role=="chest").Select(p=>new Site(p.At.X,p.At.Y,p.At.Z,b.At.Dimension))).Prepend(heap).ToArray();
            }
        }
        // #441. Everybody in a camp works out of these, also at once. #631: and out of those in their houses that nobody works from. With all
        // others full they stood in front of the last one with room, as long as somebody carried something there.
        internal bool Shares(Site chest) => Trunk==chest || Piles.Contains(chest) || Alone && Read() is { } v && v.Workplaces?.Any(w=>w.Places.ContainsValue(chest))!=true &&
            api.World.BlockAccessor.GetBlockEntity(new BlockPos(chest.X,chest.Y,chest.Z,chest.Dimension)) is Vintagestory.GameContent.BlockEntityGenericTypedContainer;
        // Also those of a store that is not finished. Nobody makes a workplace of them.
        internal Site[] Shelves => Read() is not { } v ? Array.Empty<Site>() : (v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Plan==Barn && !b.Done && !b.Quit)
            .SelectMany(b=>Standing(b).Pieces.Where(p=>p.Role=="chest").Select(p=>new Site(p.At.X,p.At.Y,p.At.Z,b.At.Dimension))).Concat(Piles.Where(p=>v.Workplaces?.Any(w=>w.Places.ContainsValue(p))!=true)).ToArray();
        // With each store they want as much again of everything that the land has.
        int Plenty => Math.Max(1,1+(Piles.Length-1)/4);
        internal Site Pile => Piles is { Length: >0 } all ? Rights(Read()) is { } self && all.FirstOrDefault(p=>ChestAt(p,self)?.Count(s=>s.Empty)>=Tight) is { } room ? room : all[0] : null;

        // #411. Another chest of a camp that takes this too: first those for what they find, the one with the most room, and then the
        // nearest that nobody works from.
        internal Site RoomFor(ItemSlot goods,IPlayer self,Site from,IReadOnlyCollection<Site> not)
        {
            if (!Alone || Read() is not { } v) return null;
            int Room(Site at) => !not.Contains(at) && ChestAt(at,self) is { } chest && chest.Any(s=>s.Empty || s.CanTakeFrom(goods)) ? 1+chest.Count(s=>s.Empty) : 0;
            return Piles.Where(p=>Room(p)>0).OrderByDescending(Room).FirstOrDefault() ??
                Nobodys(v).Where(p=>!ComesDown(v,p) && Room(p)>0).OrderBy(p=>Math.Abs(p.X-from.X)+Math.Abs(p.Z-from.Z)).FirstOrDefault();
        }

        // #513. Where they put what is in the way at a house: with what they find, and when it is full there into the nearest chest that
        // nobody works from. The logs of the next tree need room, too, and so does the next meal in the chest of a house.
        (Site At,int Room)? Aside(Register v,IPlayer self)
        {
            var trees=Timbers(v,self).Select(t=>t.At).ToHashSet();
            int Room(Site at) => at!=Trunk && ChestAt(at,self) is { } chest ? chest.Count(s=>s.Empty)-(trees.Contains(at) ? Tight : 0) : 0;
            var all=Piles.Select(p=>(At:p,Room:Room(p))).OrderByDescending(p=>p.Room>=Tight).Concat(Nobodys(v).Where(p=>!ComesDown(v,p)).OrderBy(p=>Math.Abs(p.X-v.Centre.X)+Math.Abs(p.Z-v.Centre.Z)).Select(p=>(At:p,Room:Room(p)-2)));
            foreach (var one in all) if (one.Room>0) return one;
            return null;
        }

        // The chests that nobody works from, such as those in the houses.
        IEnumerable<Site> Nobodys(Register v)
        {
            var used=(v.Workplaces ?? Array.Empty<Workshop>()).SelectMany(w=>w.Places.Values).Append(Trunk).Concat(Piles).ToHashSet();
            return SettlementScan.Stations(api,v.Centre).Where(s=>s.Entity is Vintagestory.GameContent.BlockEntityGenericTypedContainer && Grounds(s.At)).Select(s=>Place(s.At)).Distinct().Where(p=>!used.Contains(p) && !KeptOut(p));
        }

        // #419. Whoever still has something in their pack can begin nothing at all, so it goes into a chest. A guard keeps their weapon.
        bool Unburden(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (duty=="guard" || who.Leftovers(duty) is not (> 0 and var many)) return false;
            var chest=Piles.Append(home?.Places.GetValueOrDefault("store")).Concat((v.Workplaces ?? Array.Empty<Workshop>()).Select(w=>w.Places.GetValueOrDefault("store")))
                .FirstOrDefault(p=>p!=null && ChestAt(p,owner)?.Count(s=>s.Empty)>=many);
            return chest!=null && who.Unload(duty,owner,chest);
        }

        // Somebody carries what no building needs out of the chest of the builder. That comes first, because nobody can bring or
        // make anything for a house when that chest is full. True when they began.
        // Idle: how much of what lies there nothing of the house takes, also when something is made of it (#513).
        bool Clear(Register v,Resident who,string duty,IPlayer owner,Resident[] people,Dictionary<string,int> idle=null)
        {
            if (Trunk is not { } trunk || ChestAt(trunk,owner) is not { } chest || chest.Count(s=>s.Empty)>Tight || Brings(v) || people.Any(r=>r.OpenOrder is { Carries: { } } note && note.Places.ContainsValue(trunk) && note.Places["store"]!=trunk)) return false;
            if (who.FreePockets(duty)==0) return false;
            // #473. Only what is still missing counts, and only as many of it as they need. Otherwise four stacks of earth and three beds stay in there until the end.
            var needs=new List<(string Kind,int Count,string Code)>(); var takes=new HashSet<string>();
            var rising=v.Buildings?.FirstOrDefault(b=>!b.Done && !b.Room && !b.Quit);
            if (rising is { } house)
            {
                var plan=Standing(house);
                string Short(string c) => c?.StartsWith("game:",StringComparison.Ordinal)==true ? c["game:".Length..] : c;
                var load=who.Needing(house,plan,chest);
                string Of(string kind) => Short(load.Kinds?.GetValueOrDefault(kind)) ?? (Material.Topped(kind.Split('.')[0]) && load.Kinds?.ContainsKey("roof")==true ? Handwork.For(kind,load.Kinds,plan.Style,"oak") : null);
                needs.AddRange(Resident.Missing(api.World,house,plan).SelectMany(p=>Material.Takes(p.Kind)).GroupBy(t=>t.Item1).Select(g=>(g.Key is "window" or "glass" && Of(g.Key)==null ? "wall" : g.Key,g.Sum(t=>t.Item2),Of(g.Key)))); // Without glass they close it.
                if (needs.Count>0) needs.Add((Footholds.Role,32,null)); // To stand on.
                takes=load.Goods.Keys.Concat(house.Used.Values).Select(Short).ToHashSet();
            }
            var free=Material.Surplus(chest.Where(s=>!s.Empty && Resident.Plain(s)!=null).Select(s=>(Resident.Plain(s),s.StackSize)),needs,takes.Contains).ToList();
            // Raw goods stay as long as this house can take them, and where they gather everything themselves so does all that somebody can make something of. Nothing is made for one that they brought along.
            if (rising is { Land: false }) idle??=chest.Where(s=>!s.Empty && Resident.Plain(s)!=null).GroupBy(Resident.Plain).ToDictionary(g=>g.Key,g=>g.Sum(s=>s.StackSize));
            bool Goes(string code,int count)
            {
                bool raw=Raw.Any(r=>code.StartsWith(r,StringComparison.Ordinal));
                raw|=rising is { Land: true };
                if (raw && !(idle?.GetValueOrDefault(code)>=count) || !free.Remove((code,count))) return false;
                if (raw) idle[code]-=count;
                return true;
            }
            return CarryOver(v,who,duty,owner,trunk,Shelf.House,chest,Goes);
        }

        // #645. The next tree needs room in the chest of the wood cutter. In a camp from before there was a chest for what they find, that one
        // holds everything. Without room nobody fells a tree, and without a tree nobody has sticks for a fence. So what is no wood goes somewhere else.
        bool RoomForTrees(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (!Alone || home?.Places.GetValueOrDefault("store") is not { } store || store==Trunk || ChestAt(store,owner) is not { } chest || chest.Count(s=>s.Empty)>=Tight || who.FreePockets(duty)==0) return false;
            return CarryOver(v,who,duty,owner,store,home.Name,chest,(code,_)=>Handwork.Star(code,Handwork.Logs)==null && code is not ("stick" or "firewood" or Handwork.Grass) && !code.StartsWith("treeseed-",StringComparison.Ordinal));
        }

        // What takes the most room goes first. True when they began.
        bool CarryOver(Register v,Resident who,string duty,IPlayer owner,Site from,string whose,IInventory chest,System.Func<string,int,bool> goes)
        {
            var stacks=chest.Where(s=>!s.Empty && s.Itemstack.Collectible.Tool==null && Resident.Plain(s)!=null && Resident.Stocked(s).Holds==null).Select(s=>(Code:Resident.Plain(s),s.StackSize,Name:s.Itemstack.GetName(),Lights:Resident.Lights(s))).Where(s=>goes(s.Code,s.StackSize)).ToArray();
            if (stacks.Length==0 || Aside(v,owner) is not { } aside || aside.At==from) return false;
            if (!Piles.Contains(aside.At)) stacks=stacks.Where(s=>!s.Lights).ToArray(); // The guards look for torches where everybody's things lie, and not in the houses.
            if (stacks.Length==0) return false;
            var goods=stacks.GroupBy(s=>s.Code).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.Ordinal).SelectMany(g=>g).Take(Math.Min(who.FreePockets(duty),aside.Room))
                .GroupBy(s=>s.Code).Select(g=>new Parcel("game:"+g.Key,g.Sum(s=>s.StackSize),g.First().Name.ToLowerInvariant())).ToArray();
            who.StartErrand(duty,owner,new(from,aside.At,whose,goods));
            return true;
        }

        // The potter works in the shelter from the day it stands, wherever they worked before, and the animal breeder at the pen. True when they moved in.
        bool Occupy(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            string key=duty=="breeder" ? "trough" : "kiln";
            if (duty is not ("potter" or "breeder") || v.Buildings?.LastOrDefault(b=>b.Plan==(duty=="breeder" ? Pen : Kiln) && b.Done && !b.Quit) is not { } shelter) return false;
            var plan=Standing(shelter);
            Site At(Cell c) => new(c.X,c.Y,c.Z,shelter.At.Dimension);
            var main=duty=="breeder" ? plan.Pieces.Where(p=>p.Role=="manger").Select(p=>At(p.At)).FirstOrDefault() : plan.Pits.Select(p=>At(p with {Y=p.Y+1})).FirstOrDefault(); // The flame cell of a kiln.
            if (main==null || home?.Places.GetValueOrDefault(key)==main || v.Workplaces?.Any(w=>w.Person!=who.Read("identity") && w.Places.ContainsValue(main) && v.Active(w.Person,Hour)!=null)==true) return false;
            var chests=plan.Pieces.Where(p=>p.Role=="chest").Select(p=>At(p.At)).Where(c=>ChestAt(c,owner)!=null).ToArray();
            if (chests.Length<(Trade.All[duty].Stores ? 2 : 1)) return false;
            var wants=new Dictionary<string,Site> {[key]=main,["supply"]=chests[0]};
            if (Trade.All[duty].Stores) wants["store"]=chests[1];
            var places=who.Settle(duty,owner,v.Centre,new Chosen(who.GetName()).With(wants)).Places;
            if (places?.GetValueOrDefault(key)!=main) return false;
            if (Settle(who,duty,places) is { } news) Say(owner,news);
            return true;
        }
    }
}
