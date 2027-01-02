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
        static string Sheltering(Use craft) => craft.Purpose!=null ? Purposes.Of(craft.Purpose).Called : craft.Name==Barn ? "a store" : craft.Name==Pen ? "a pen for animals" : craft.Name==Garden.Name ? "a vegetable garden" : craft.Name==Garden.Field ? "a field of grain" : craft.Name==Bakehouse ? "a bakehouse" : craft.Name==Coal.Name ? "a charcoal pit" : craft.Name==Smithy ? "a smithy" : craft.Name==Glassworks ? "a glassworks" : Glasshouse.Is(craft.Name) ? "a greenhouse" : "a shelter for a "+craft.Name;

        // #581. A village builds a glasshouse only when it has a glassmaker and real glass (or quartz ready at a bloomery).
        bool CanBuildGlasshouse(Register v,Grant[] members,IPlayer self,out bool already)
        {
            already=v.Buildings?.Any(b=>Glasshouse.Is(b.Plan) && !b.Quit)==true;
            bool hasGlassmaker=members.Any(g=>g.Terms.Duty=="glass" && g.Current(Hour));
            var sites=(v.Workplaces ?? Array.Empty<Workshop>()).SelectMany(w=>w.Places.Values).Concat(Piles).Append(Trunk)
                .Concat(SettlementScan.Stations(api,v.Estate).Where(s=>s.Entity is Vintagestory.GameContent.BlockEntityGenericTypedContainer && (!Alone || Grounds(s.At))).Select(s=>Place(s.At)))
                .Where(p=>p!=null).Distinct();
            int glassCount=sites.Select(p=>ChestAt(p,self)).Where(c=>c!=null).Sum(c=>Glasshouse.CountGlass(Resident.Contents(c)));
            bool hasFurnace=v.Workplaces?.Any(w=>w.Duty=="glass" && w.Places.ContainsKey("bloomery") && w.Places.TryGetValue("supply",out var sup) &&
                ChestAt(sup,self) is { } sc && Resident.Contents(sc).Any(s=>s.Code=="game:ore-quartz" && s.Count>=4))==true;
            return Glasshouse.MayPlan(hasGlassmaker,glassCount,hasFurnace,already);
        }

        // What they want a shelter for, or null.
        Use Craft(Register v,Grant[] members,IPlayer self)
        {
            // #355. The chests are full of what they found and of what was left of a house.
            bool Due(string plan) => Hour>=sheltered.GetValueOrDefault(plan);
            if (Due(Barn) && Piles is { Length: >0 } piles && piles.Select(p=>ChestAt(p,self)).Where(c=>c!=null).ToArray() is { Length: >0 } chests && (v.Buildings?.Count(b=>b.Plan==Barn && !b.Quit) ?? 0) is var barns &&
                (barns<Barns && chests.All(c=>c.Count(s=>s.Empty)<Tight) || Sorting.Store(chests.Select(c=>Shelved(c)).ToArray(),barns,members.Length))) return new(Barn,("chest",4));
            // #529. One garden and one field for each twelve of them, and one of everything else.
            int Wants(string plan) => plan is Garden.Name or Garden.Field ? Hunger.Beds(members.Length) : 1;
            bool Few(string plan) => (v.Buildings?.Count(b=>b.Plan==plan && !b.Quit) ?? 0)<Wants(plan);
            // #897. Whoever has a place to work that the player gave them needs no other one.
            bool Lacks(string plan,string duty) => Due(plan) && Few(plan) && members.Any(g=>g.Terms.Duty==duty && g.Current(Hour) && (Alone || v.Home(g.Terms.Person)?.Duty!=duty));
            if (Lacks(Pen,"breeder")) return new(Pen,("manger",1),("chest",1));
            // #486. Vegetables grow slowly, so they begin with them before anybody is hungry.
            Use beds=(Due(Garden.Name) && Few(Garden.Name) ? Plot(Garden.Name) : null) ?? (Lacks(Garden.Field,"farmer") ? Plot(Garden.Field) : null); // #620
            if (Lacks(Bakehouse,"baker") && Harvested(v,self)) beds=new(Bakehouse,("oven",1),("quern",1),("chest",2)); // #622
            // #639. As soon as there is copper for a tool. #638. Without charcoal they can begin nothing.
            if (beds==null && Lacks(Smithy,"smith") && HasCopper(v,self)) beds=new(Smithy,("forge",1),("anvil",1),("mold",1),("firepit",1),("chest",3));
            // #661. When there is quartz for a first fire and a window that waits for glass.
            if (beds==null && Lacks(Glassworks,"glass") && Shut.Length>0 && InChests(v,self,Glazing.Quartz)>=Glazing.Melt) beds=new(Glassworks,("bloomery",1),("flue",1),("chest",2));
            if (beds==null && (Lacks(Coal.Name,"smith") && HasCopper(v,self) || Lacks(Coal.Name,"glass") && Placed(v,Glassworks)) && members.Any(g=>g.Terms.Duty=="arborist" && g.Current(Hour))) beds=new(Coal.Name,("pit",Coal.Pits));
            if (Lacks(Kiln,"potter"))
            {
                bool clay=Stores(v,self).Any(s=>s.Goods.Any(g=>(g.Code=="game:"+Clay || g.Code=="game:"+Firebricks.FireClay && Placed(v,Glassworks)) && g.Count>0)) || Look(v).High.ContainsKey(Clay) || Placed(v,Glassworks) && Look(v).High.ContainsKey(Firebricks.FireClay); // The builder may have dug it out under a house.
                if (clay) return new(Kiln,("pit",1),("chest",2));
            }
            if (beds!=null) return beds;
            // #930. When everything else stands they lay out more fields, until the grain lasts from one harvest to the next.
            // A field that the player gave the farmer is one of them (#897). It is not one that they laid out themselves.
            var farmers=members.Where(g=>g.Terms.Duty=="farmer" && g.Current(Hour)).ToArray();
            if (farmers.Length>0 && Due(Garden.Field) && Sacks(Garden.Field) is { Length: >0 } sacks)
            {
                var fields=(v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Plan==Garden.Field && !b.Quit).ToArray();
                bool given=farmers.Any(g=>v.Home(g.Terms.Person) is { Duty: "farmer" } home && home.Places.GetValueOrDefault("field") is { } at && !fields.Any(b=>Known(b)?.Space.Any(c=>c.X==at.X && c.Z==at.Z)==true));
                if (fields.Length+(given ? 1 : 0)<Hunger.Fields(members.Length,Lean(sacks[0]))) return Plot(Garden.Field);
            }
            // #875. After two days in the open they want walls around their work.
            if (ClosedShop.Wants(members.Where(g=>g.Current(Hour)).Select(g=>g.Terms.Duty).ToHashSet(),v.Buildings,Hour,Day,b=>WorkedIn(v,b),b=>Full(v,b),Due) is { } move) return new(move.Plan,Purposes.Of(move.Purpose).Needs?.Needs ?? Array.Empty<(string,int)>()) {Purpose=move.Purpose};
            return Due(Glasshouse.Plan) && CanBuildGlasshouse(v,members,self,out _) ? new(Glasshouse.Plan,("chest",1)) : null;
        }

        // The chests take nails, and nobody there makes nails. A quern takes a hammer and a chisel, and an oven clay that nobody makes yet.
        void Bring(Use craft)
        {
            if (Read() is not { } v || Villages.Of(api) is not { } all || all.CampOf(v.Id) is not { } camp) return;
            // #897. A player could give up a building again and again, and keep what they brought for it. So there is that only once for each one that stands.
            // #911, #944. In a camp a player could build on or rezone a planned workshop before it starts. Keep track across restarts so goods come only once.
            if (CampTools.ConsumeMovedWorkshop(camp.Moved,craft.Name,out var restMoved))
            {
                all.Keep(camp with {Moved=restMoved});
                return;
            }
            int given=camp.Given?.GetValueOrDefault(craft.Name) ?? 0;
            if (!Alone && given>(v.Buildings?.Count(b=>b.Plan==craft.Name && b.Done && !b.Quit) ?? 0)) return;
            var packs=new Dictionary<string,int>(camp.Packs ?? new());
            if (craft.Of("chest")>0) packs["chest-east"]=packs.GetValueOrDefault("chest-east")+craft.Of("chest");
            if (craft.Name==Bakehouse) foreach (string thing in new[] {"quern-granite","clayoven-north","woodbucket"}) packs[thing]=packs.GetValueOrDefault(thing)+1;
            if (craft.Name==Smithy) foreach (string thing in new[] {"forge","anvil-copper","ingotmold-blue-fired","tongs","crucible-blue-fired"}) packs[thing]=packs.GetValueOrDefault(thing)+1; // #639
            if (craft.Name==Glassworks) foreach (var (thing,n) in new[] {("bloomerybase-north",1),("bloomerychimney",1),("pickaxe-copper",1),(Glazing.Brick,Glazing.Spares)}) packs[thing]=packs.GetValueOrDefault(thing)+n; // #661, #675
            else if (craft.Of("bloomery")>0) packs[GlassParts.BrickPath]=packs.GetValueOrDefault(GlassParts.BrickPath)+GlassParts.StartingFirebricks;
            if (craft.Name is Garden.Name or Garden.Field) BringSeeds(v,packs,craft.Name);
            all.Keep(camp with {Packs=packs,Given=new(camp.Given ?? new()) {[craft.Name]=given+1}});
        }

        // Whether somebody who lives here has their trade in this building.
        bool WorkedIn(Register v,Building b) => ClosedShop.Moves.FirstOrDefault(m=>m.Plan==b.Plan) is { } move && ClosedShop.Places(move,Standing(b),false) is { } places &&
            v.Workplaces?.Any(w=>w.Duty==move.Duty && w.Places.ContainsValue(new(places.Main.X,places.Main.Y,places.Main.Z,b.At.Dimension)) && v.Active(w.Person,Hour)!=null)==true;
        // Whether no more animals live in this pen.
        bool Full(Register v,Building b) => Standing(b).Pieces.FirstOrDefault(p=>p.Role=="manger") is { } trough && Animals(PenAt(new(trough.At.X,trough.At.Y,trough.At.Z,b.At.Dimension)),b.At.Dimension).Length>=Herd.Most;

        // #875. What stands in a building of the pattern book comes when its roof is on.
        void Furnish(Register v,Building house)
        {
            if (Villages.Of(api) is not { } all || all.CampOf(v.Id) is not { } camp) return;
            var plan=Standing(house); var packs=new Dictionary<string,int>(camp.Packs ?? new());
            var brings=ClosedShop.Brings(plan,Sold(house),out var none);
            foreach (var (code,count) in brings) packs[code]=packs.GetValueOrDefault(code)+count;
            all.Keep(camp with {Packs=packs});
            Keep(house with {Unfurnished=false});
            if (none.Length>0) api.Logger.Warning("The game has nothing for these parts of a building: {0}",string.Join(", ",none));
            api.Logger.Notification("Village: for {0} at {1} they brought {2}.",plan.Name,Location(Front(house,plan)),string.Join(", ",brings.Select(g=>g.Value+" "+g.Key)));
        }

        static bool Placed(Register v,string plan) => v.Buildings?.Any(b=>b.Plan==plan && b.Done && !b.Quit)==true;

        // #355. Where people put what they find: the chest that they began with, and those in their stores. One with room comes first.
        const int Tight=4, Barns=3;
        static readonly string[] Raw={"log-","plank","drygrass","hay-","stick","firewood","stone-","clay-","soil-"}; // Something can still be made of these.
        internal Site[] Piles
        {
            get
            {
                if (Read() is not { } v || Villages.Of(api)?.CampOf(v.Id) is not { } camp) return Array.Empty<Site>();
                // #473, #555. Completed storehouse chests precede the arborist's heap so general finds stop crowding timber storage.
                var trees=(v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Duty=="arborist").Select(w=>w.Places.GetValueOrDefault("store")).Where(p=>p!=null && p!=camp.Trunk).ToHashSet();
                Site heap=camp.Heap ?? trees.FirstOrDefault() ?? (Alone ? null : FirstChest(v)); // #892. Until they have one for all of them, the chest of whoever was hired first.
                var barns=(v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Plan==Barn && b.Done && !b.Quit).SelectMany(b=>Standing(b).Pieces.Where(p=>p.Role=="chest").Select(p=>new Site(p.At.X,p.At.Y,p.At.Z,b.At.Dimension))).ToArray();
                if (heap==null && barns.Length==0) return Array.Empty<Site>();
                return CampStorage.OrderPiles(barns,heap,trees);
            }
        }
        // #441. Everybody in a camp works out of these, also at once. #631: and out of those in their houses that nobody works from. With all
        // others full they stood in front of the last one with room, as long as somebody carried something there.
        internal bool Shares(Site chest) => Trunk==chest || Piles.Contains(chest) || Common(chest) && Read() is { } v && v.Workplaces?.Any(w=>w.Places.ContainsValue(chest))!=true &&
            api.World.BlockAccessor.GetBlockEntity(new BlockPos(chest.X,chest.Y,chest.Z,chest.Dimension)) is Vintagestory.GameContent.BlockEntityGenericTypedContainer;
        // Also those of a store that is not finished. Nobody makes a workplace of them.
        internal Site[] Shelves => Read() is not { } v ? Array.Empty<Site>() : (v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Plan==Barn && !b.Done && !b.Quit)
            .SelectMany(b=>Standing(b).Pieces.Where(p=>p.Role=="chest").Select(p=>new Site(p.At.X,p.At.Y,p.At.Z,b.At.Dimension))).Concat(Piles.Where(p=>v.Workplaces?.Any(w=>w.Places.ContainsValue(p))!=true && !Stopgap(v,p))).ToArray();
        // With each store they want as much again of everything that the land has.
        int Plenty => Math.Max(1,1+(Piles.Length-1)/4);
        internal Site Pile => Piles is { Length: >0 } all ? Rights(Read()) is { } self && all.FirstOrDefault(p=>ChestAt(p,self)?.Count(s=>s.Empty)>=Tight) is { } room ? room : all[0] : null;

        // #411. Another chest of a camp that takes this too: first those for what they find, the one with the most room, and then the
        // nearest that nobody works from.
        internal Site RoomFor(ItemSlot goods,IPlayer self,Site from,IReadOnlyCollection<Site> not)
        {
            if (Read() is not { } v) return null;
            var trees=Timbers(v,self).Select(t=>t.At).ToHashSet();
            bool timber=CampStorage.IsTimber(Resident.Plain(goods)); string kind=KindOf(goods.Itemstack?.Collectible);
            int Room(Site at)
            {
                if (not.Contains(at) || ChestAt(at,self) is not { } chest) return 0;
                int empty=chest.Count(s=>s.Empty);
                bool merges=chest.Any(s=>!s.Empty && s.CanTakeFrom(goods));
                if (!timber && !CampStorage.AcceptsNonTimber(empty,merges,trees.Contains(at),Tight)) return 0;
                return merges || empty>0 ? 1+empty : 0;
            }
            return Piles.Where(p=>Room(p)>0).OrderBy(p=>trees.Contains(p)).ThenByDescending(p=>Suits(p,kind,self)).ThenByDescending(Room).FirstOrDefault() ??
                Nobodys(v).Where(p=>!ComesDown(v,p) && Room(p)>0).OrderBy(p=>Math.Abs(p.X-from.X)+Math.Abs(p.Z-from.Z)).FirstOrDefault();
        }

        // #513. Where they put what is in the way at a house: with what they find, and when it is full there into the nearest chest that
        // nobody works from. The logs of the next tree need room, too, and so does the next meal in the chest of a house.
        (Site At,int Room)? Aside(Register v,IPlayer self,Site exclude=null,bool allowTimberDest=true,string kind=null,int over=0)
        {
            var trees=Timbers(v,self).Select(t=>t.At).ToHashSet();
            int Room(Site at) => at!=Trunk && at!=exclude && (allowTimberDest || !trees.Contains(at)) && ChestAt(at,self) is { } chest ? chest.Count(s=>s.Empty)-(trees.Contains(at) ? Tight : 0) : 0;
            var all=Piles.Select(p=>(At:p,Room:Room(p))).OrderBy(p=>trees.Contains(p.At)).ThenByDescending(p=>p.Room>1 ? Suits(p.At,kind,self) : 0).ThenByDescending(p=>p.Room>=Tight).Concat(Nobodys(v).Where(p=>!ComesDown(v,p)).OrderBy(p=>Math.Abs(p.X-v.Centre.X)+Math.Abs(p.Z-v.Centre.Z)).Select(p=>(At:p,Room:Room(p)-2)));
            foreach (var one in all) if (one.Room>over) return one;
            return null;
        }

        // The chests that nobody works from, such as those in the houses.
        IEnumerable<Site> Nobodys(Register v)
        {
            var used=(v.Workplaces ?? Array.Empty<Workshop>()).SelectMany(w=>w.Places.Values).Append(Trunk).Concat(Piles).ToHashSet();
            return SettlementScan.Stations(api,v.Estate).Where(s=>s.Entity is Vintagestory.GameContent.BlockEntityGenericTypedContainer && (Grounds(s.At) || Spares.Contains(Place(s.At)))).Select(s=>Place(s.At)).Distinct().Where(p=>!used.Contains(p) && !KeptOut(p) && Common(p));
        }

        // #419. Whoever still has something in their pack can begin nothing at all, so it goes into a chest. A guard keeps their weapon.
        bool Unburden(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (duty=="guard" || who.Leftovers(duty) is not (> 0 and var many)) return false;
            var trees=Timbers(v,owner).Select(t=>t.At).ToHashSet();
            bool timberOnly=who.OnlyTimberLeft(duty); var piles=Piles.ToHashSet(); string kind=who.FirstLeft(duty) is { } first ? KindOf(first) : null;
            var chest=Piles.Append(home?.Places.GetValueOrDefault("store")).Concat((v.Workplaces ?? Array.Empty<Workshop>()).Select(w=>w.Places.GetValueOrDefault("store")))
                .Where(p=>p!=null).Distinct().OrderBy(trees.Contains).ThenByDescending(p=>piles.Contains(p) ? 1+Suits(p,kind,owner) : 0)
                .FirstOrDefault(p=>ChestAt(p,owner) is { } box && CampStorage.FreeFor(box.Count(s=>s.Empty),trees.Contains(p),timberOnly,Tight)>=many);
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
            var open=Open(v); bool gathers=open.Length>0 && open.All(b=>b.Land);
            foreach (var house in open)
            {
                var plan=Standing(house);
                string Short(string c) => c?.StartsWith("game:",StringComparison.Ordinal)==true ? c["game:".Length..] : c;
                var load=who.Needing(house,plan,chest);
                string Of(string kind) => Short(load.Kinds?.GetValueOrDefault(kind)) ?? (Material.Topped(kind.Split('.')[0]) && load.Kinds?.ContainsKey("roof")==true ? Handwork.For(kind,load.Kinds,plan.Style,"oak") : null);
                needs.AddRange(Resident.Missing(api.World,house,plan).SelectMany(p=>Material.Takes(p.Kind)).GroupBy(t=>t.Item1).Select(g=>(!Glasshouse.Is(house.Plan) && g.Key is "window" or "glass" && Of(g.Key)==null ? "wall" : g.Key,g.Sum(t=>t.Item2),Of(g.Key)))); // Without glass they close it.
                takes.UnionWith(load.Goods.Keys.Concat(house.Used.Values).Select(Short));
            }
            if (needs.Count>0) needs.Add((Footholds.Role,32,null)); // To stand on.
            var free=Material.Surplus(chest.Where(s=>!s.Empty && Resident.Plain(s)!=null).Select(s=>(Resident.Plain(s),s.StackSize)),needs,takes.Contains).ToList();
            // Raw goods stay as long as this house can take them, and where they gather everything themselves so does all that somebody can make something of. Nothing is made for one that they brought along.
            if (open.Any(b=>!b.Land)) idle??=chest.Where(s=>!s.Empty && Resident.Plain(s)!=null).GroupBy(Resident.Plain).ToDictionary(g=>g.Key,g=>g.Sum(s=>s.StackSize));
            bool Goes(string code,int count)
            {
                bool raw=Raw.Any(r=>code.StartsWith(r,StringComparison.Ordinal));
                raw|=gathers;
                if (raw && !(idle?.GetValueOrDefault(code)>=count) || !free.Remove((code,count))) return false;
                if (raw) idle[code]-=count;
                return true;
            }
            return CarryOver(v,who,duty,owner,trunk,Shelf.House,chest,Goes);
        }

        // #645, #555. What is not timber leaves the store of the wood cutter as soon as another chest of the community has room.
        bool RoomForTrees(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (who.FreePockets(duty)==0) return false;
            Site own=home?.Places.GetValueOrDefault("store");
            var candidates=own!=null ? Timbers(v,owner).OrderByDescending(t=>t.At==own) : Timbers(v,owner);
            foreach (var (of,store,chest) in candidates)
            {
                if (store==Trunk) continue;
                // What somebody is fetching from here already, nobody else sets out for.
                var leaving=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r) && r.OpenOrder is { Carries: { } } note && note.Places.ContainsValue(store) && note.Places["store"]!=store)
                    .SelectMany(r=>r.OpenOrder.Carries).Select(c=>c.Code).ToHashSet();
                bool Here(string code) => !leaving.Contains(Codes.Full(code));
                if (CarryOver(v,who,duty,owner,store,of.Name,chest,(code,_)=>Here(code) && !CampStorage.IsTimber(code),allowTimberDest: false)) return true;
                // #856. They wait for a tree, and nothing of it fits in here.
                var stacks=chest.Where(s=>!s.Empty && Resident.Plain(s)!=null).Select(s=>(Resident.Plain(s),s.StackSize)).ToArray();
                if (chest.Count(s=>s.Empty)<=Tight && (SticksWanted || WoodWanted!=null || stacks.Where(s=>Handwork.Star(s.Item1,Handwork.Logs)!=null).Sum(s=>s.StackSize)<Timber) &&
                    CampStorage.Sheds(stacks,WoodWanted) is var goes && CarryOver(v,who,duty,owner,store,of.Name,chest,(code,count)=>Here(code) && goes(code,count),allowTimberDest: false)) return true;
            }
            return false;
        }

        // What takes the most room goes first. True when they began.
        bool CarryOver(Register v,Resident who,string duty,IPlayer owner,Site from,string whose,IInventory chest,System.Func<string,int,bool> goes,bool allowTimberDest=true)
        {
            var stacks=chest.Where(s=>!s.Empty && s.Itemstack.Collectible.Tool==null && Resident.Plain(s)!=null && Resident.Stocked(s).Holds==null).Select(s=>(Code:Resident.Plain(s),s.StackSize,Name:s.Itemstack.GetName(),Lights:Resident.Lights(s),Kind:KindOf(s.Itemstack.Collectible))).Where(s=>goes(s.Code,s.StackSize)).ToArray();
            if (stacks.Length==0) return false;
            string leads=stacks.GroupBy(s=>s.Kind).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.Ordinal).First().Key;
            if (Aside(v,owner,from,allowTimberDest,leads) is not { } aside || aside.At==from) return false;
            if (Piles.Length>4) stacks=stacks.Where(s=>s.Kind==leads).ToArray(); // With only a few chests they take along whatever is in the way.
            if (!Piles.Contains(aside.At)) stacks=stacks.Where(s=>!s.Lights).ToArray(); // The guards look for torches where everybody's things lie, and not in the houses.
            if (stacks.Length==0) return false;
            var goods=stacks.GroupBy(s=>s.Code).OrderByDescending(g=>g.First().Kind==leads).ThenByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.Ordinal).SelectMany(g=>g).Take(Math.Min(who.FreePockets(duty),aside.Room))
                .GroupBy(s=>s.Code).Select(g=>new Parcel(Codes.Full(g.Key),g.Sum(s=>s.StackSize),g.First().Name.ToLowerInvariant())).ToArray(); // #666
            who.StartErrand(duty,owner,new(from,aside.At,whose,goods));
            return true;
        }

        // The potter, the baker, the smith and the glassmaker work in the shelter from the day it stands, wherever they worked before, and the animal breeder at the pen. True when they moved in.
        bool Occupy(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            var (key,place,role)=duty switch { "breeder"=>("trough",Pen,"manger"), "baker"=>("oven",Bakehouse,"oven"), "smith"=>("anvil",Smithy,"anvil"), "glass"=>("bloomery",Glassworks,"bloomery"), "potter"=>("kiln",Kiln,null), _=>default };
            if (key==null || v.Buildings?.LastOrDefault(b=>b.Plan==place && b.Done && !b.Quit) is not { } shelter) return false;
            var plan=Standing(shelter);
            Site At(Cell c) => new(c.X,c.Y,c.Z,shelter.At.Dimension);
            int Off(Site c,Site from) => shelter.Pattern==null ? 0 : Math.Abs(c.X-from.X)+Math.Abs(c.Z-from.Z)+4*Math.Abs(c.Y-from.Y); // #875. A larger building has more chests than they need, so these are the nearest ones.
            var main=role!=null ? plan.Pieces.Where(p=>p.Role==role).Select(p=>At(p.At)).FirstOrDefault() : plan.Pits.Select(p=>At(p with {Y=p.Y+1})).FirstOrDefault(); // The flame cell of a kiln.
            if (main==null || home?.Places.GetValueOrDefault(key)==main || v.Workplaces?.Any(w=>w.Person!=who.Read("identity") && w.Places.ContainsValue(main) && v.Active(w.Person,Hour)!=null)==true) return false;
            var chests=plan.Pieces.Where(p=>p.Role=="chest").Select(p=>At(p.At)).Where(c=>ChestAt(c,owner)!=null).OrderBy(c=>Off(c,main)).ToArray();
            string[] uses=duty=="smith" ? new[] {"yard","bench","store"} : Trade.All[duty].Stores ? new[] {"supply","store"} : new[] {"supply"};
            if (chests.Length<uses.Length) return false;
            var wants=uses.Select((u,i)=>(u,chests[i])).Append((key,main)).ToDictionary(w=>w.Item1,w=>w.Item2);
            var places=who.Settle(duty,owner,v.Centre,new Chosen(who.GetName()).With(wants)).Places;
            if (places?.GetValueOrDefault(key)!=main) return false;
            if (Settle(who,duty,places) is { } news) Say(owner,news);
            return true;
        }
    }
}
