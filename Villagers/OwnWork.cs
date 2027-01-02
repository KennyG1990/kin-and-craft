using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        Dictionary<string,int> usual;
        Dictionary<string,int> Usual => usual ??= api.Assets.Get("kinandcraft:config/villagerstock.json").ToObject<Dictionary<string,int>>();

        // Somebody who lives here and is free sees for themselves what has to be done in their trade.
        internal void LookForWork(Resident who)
        {
            if (Duties.Training(who.Read("trade")) is not { } duty || !Trade.All.TryGetValue(duty,out var trade)) return;
            if (duty is "potter" or "smith") trade=who.Needs(duty); // #482, #639. A pot or a tool, when nobody has one.
            try
            {
                if (dayActive || who.Fights || Called(who)) return;
                var v=Read();
                string id=who.Read("identity");
                if (v?.Active(id,Hour)?.Terms is not { } terms || terms.Duty!=duty || !Current(who) ||
                    Rights(v) is not { } owner || who.Pos.Dimension!=v.Centre.Dimension) return;
                var house=duty=="builder" ? Own(v,who) ?? v.Buildings?.FirstOrDefault(b=>!b.Done && !b.Room && b.Person==id) : null;
                if (duty!="builder" && !terms.Stays && who.Asked==0) return;
                // #302. While a camp gathers for a house, nobody takes a break between two jobs.
                bool rising=Rising(v)!=null || Saving(v,owner);
                // Nor while there is a house that they can help with. (#349)
                bool lend=house==null && !rising && Open(v).Any(Many);
                if (!who.MayWork(duty,house!=null || who.Asked>0,rising || lend)) return;
                who.Careful=Families.With(id) is { } pair && pair.Mother==id && Care.Careful(pair.Due,Hour,Carrying,Day);
                var home=v.Home(id) is { } own && own.Duty==duty ? own : null;
                long goods=Goods(home,owner);
                // Changing modes changes supply even if no chest changed. Don't reuse a
                // five-minute "missing materials" failure from Survival in Creative.
                if (CreativeConstruction) goods^=long.MinValue;
                Parcel logs=null; // To split.
                string stuck=null;
                bool plenty=false;
                try
                {
                    if ((house==null || who.Scraps(duty)) && Unburden(v,who,duty,home,owner)) { who.Write("lacking",""); return; } // #419
                    if (MakeChest(v,who,duty,owner)) { who.Write("lacking",""); return; } // #513
                    if (house==null && TakeUp(v,who,duty,owner)) { who.Write("lacking",""); return; } // #452
                    if (house==null && Provision(v,who,duty,owner)) { who.Write("lacking",""); return; } // #472
                    if (house==null && Tend(v,who,duty,owner)) { who.Write("lacking",""); return; } // #486
                    if (house==null && Kindle(v,who,duty,owner,api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray())) { who.Write("lacking",""); return; } // #526
                    if (house==null && ClearOldFurnace(v,who,duty,home,owner)) { who.Write("lacking",""); return; } // #673
                    if (duty=="arborist" && (!CreativeConstruction && NewAxe(v,who,duty,home,owner) || RoomForTrees(v,who,duty,home,owner))) { who.Write("lacking",""); return; } // #640, #645
                    if (Provide(v,who,duty,home,owner)) { who.Write("errand",who.Read(duty+"Order")); who.Write("lacking",""); return; } // What their own trade has no place for does not matter now.
                    if (house==null && BurnCoal(v,who,duty,owner)) { who.Write("lacking",""); return; } // #638
                    if (house==null && duty=="glass" && api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray() is var peers && (Glaze(v,who,duty,owner,peers) || Clear(v,who,duty,home,owner,peers))) { who.Write("lacking",""); return; } // #661, #673
                    if (house==null && Help(v,who,duty,owner)) { who.Write("lacking",""); return; } // #349
                    if ((rising && duty!="arborist" || lend) && house==null && who.OnBreak) return; // From their own trade they do.
                    if (house==null && Occupy(v,who,duty,home,owner)) return;
                    if (house==null && ForBread(v,who,duty,home,owner)) { who.Write("lacking",""); return; } // #622
                    if (!CreativeConstruction && house==null && ForForge(v,who,duty,home,owner)) { who.Write("lacking",""); return; } // #639
                    if (!CreativeConstruction && house==null && ForGlass(v,who,duty,home,owner)) { who.Write("lacking",""); return; } // #661
                    if (!CreativeConstruction && house==null && ForFirebricks(v,who,duty,home,owner)) { who.Write("lacking",""); return; } // #672
                    if (!who.Careful && Catch(who,duty,home,owner)) { who.Write("lacking",""); return; } // #365. It will not be there for long.
                    if (house==null && Plant(v,who,duty,owner)) { who.Write("lacking",""); return; } // #410
                    if (duty=="farmer") // #620
                    {
                        if (!Alone && !who.Careful && !who.Tried(goods))
                        {
                            bool began=Till(v,who,duty,home,owner);
                            if (began) who.Started();
                            who.Write("lacking","");
                            if (began) return;
                        }
                        LayUp(v,who,duty,owner);
                        return;
                    }
                    if (duty=="butcher") // #205
                    {
                        if (!Alone && !who.Tried(goods))
                            try { Butchery(v,who,duty,home,owner); who.Write("lacking",""); }
                            catch (InvalidOperationException e) { who.Lacking(e.Message); }
                        if (who.OpenOrder==null) LayUp(v,who,duty,owner);
                        return;
                    }
                    if (home==null && house==null && Furnish(v,who,duty,owner)) return;
                    if (who.Careful && who.Asked==0 && duty=="arborist") return; // #459
                    // #425. What a mod gives them to make. For whoever has a trade of our own it comes on top.
                    if (house==null && Craft(v,who,duty,home,owner)) { who.Write("lacking",""); return; }
                    if (Crafters.Has(duty)) { LayUp(v,who,duty,owner); return; }
                    // #404. The first house of a camp is planned within seconds, and nobody goes for stones just before that.
                    if (house==null && duty=="builder" && who.Asked==0 && (homeThinking!=null || noPlace==0 && !(v.Buildings?.Length>0) && Brings(v))) return;
                    if (house==null && !CreativeConstruction && FirstGoods(v,who,duty,home,owner)) { who.Write("lacking",""); return; } // #913
                    // #318. Whoever has no place for their own trade yet, or nothing to do there, brings home what the land has.
                    if (house==null && (home==null || duty=="builder")) { if (LayUp(v,who,duty,owner) || duty=="builder") return; }
                    if (house!=null)
                    {
                        // #528. Whoever can do nothing for their own building gathers for the others.
                        try { if (!StillToBuild(who,house,home,owner)) return; }
                        catch (InvalidOperationException)
                        {
                            if (!Provide(v,who,duty,home,owner,true)) throw;
                            who.Write("errand",who.Read(duty+"Order"));
                            who.Write("lacking","");
                            return;
                        }
                    }
                    // What the player asked for comes first, unless it does not work now.
                    else if (who.Asked==0 || duty=="arborist" && who.Tried(goods))
                    {
                        // Somebody has the chest open. It may be full.
                        if (Looking(home)) return;
                        int wanted=StockLevel.Wanted(v.Wanted,Usual,duty), there=InStore(trade,home,owner);
                        if (duty=="baker") wanted=BreadFor(v); // #622
                        if (duty=="smith") wanted=Math.Max(Alone ? 0 : wanted,Forges!=null ? there+1 : 0); // #639, #897
                        if (duty=="glass") wanted=Math.Max(Alone ? 0 : wanted,WantsGlass(v,owner) ? there+1 : 0); // #661, #897
                        // #317. #692. Whoever found no tree looks again until there is enough to begin something. Until then nobody begins anything.
                        if (duty=="arborist" && CampTools.NeedsTimberTarget(rising,who.Read("treeless")=="yes")) wanted=Math.Max(wanted,Timber);
                        if (duty=="arborist" && (WoodWanted!=null || SticksWanted)) wanted=Math.Max(wanted,there+1); // #604, #659
                        if (duty=="potter" && Firebricks.IsBrickTrade(trade)) wanted=Math.Max(wanted,there+trade.Goods[0].Count); // #672
                        else if (duty=="potter" && trade!=Pottery.Pot) wanted=Math.Max(wanted,there+LacksBowls(v,owner));
                        if (wanted==0) { LayUp(v,who,duty,owner); return; } // They only work when the player asks.
                        // As much as the village wants. If somebody is waiting for something, they make some more.
                        var awaited=duty=="arborist" || there>=wanted ? Awaited(v,trade,home,owner) : new();
                        if (awaited.Contains("firewood")) logs=who.ToSplit(home,owner,out stuck);
                        plenty=logs==null && there>=wanted && (awaited.Count==0 || there>=StockLevel.Spare*wanted);
                        if (plenty && stuck==null) { LayUp(v,who,duty,owner); return; }
                    }
                    // #675. If the bloomery is broken and fewer than 12 firebricks remain, stop collecting quartz/charcoal and help instead.
                    if (duty=="glass" && who.Asked==0 && home!=null && !CanWorkGlass(v,who,home,owner))
                    {
                        who.Lacking("I need 12 firebricks before I can rebuild the bloomery");
                        LayUp(v,who,duty,owner);
                        return;
                    }
                    if (logs!=null || plenty) goods=~goods;
                    var errand=!CreativeConstruction && house==null && logs==null && !plenty ? ErrandFor(v,who,duty,home,owner,ways=>
                    {
                        foreach (var way in ways) goods=goods*31+way.From.GetHashCode()+way.Goods.Sum(g=>g.Count);
                        return !who.Tried(goods); // Looking for a way costs a lot more than all of this.
                    }) : null;
                    // Nothing changed since the last time it did not work, so it will not work now.
                    if (who.Tried(goods)) { if (house==null) LayUp(v,who,duty,owner); else Meanwhile(v,who,duty,home,owner); return; }
                    if (plenty) throw new InvalidOperationException(stuck);
                    if (who.GaveUp(duty) is { } reason)
                    {
                        bool theirs=who.Fetched is { } last && last.Ticket==who.Read(duty+"Order");
                        if (theirs) goods=who.Fetched.Value.Goods; // Another errand may still work.
                        // #696. What they could not bring for a building says nothing about their own trade.
                        if (theirs || who.Read("errand")!=who.Read(duty+"Order")) throw new InvalidOperationException(reason);
                    }
                    if (errand!=null || logs!=null)
                    {
                        if (errand!=null) who.StartErrand(duty,owner,errand);
                        else who.Split(home,owner,logs);
                        who.Fetched=(who.Read(duty+"Order"),goods);
                        return;
                    }
                    if (!CreativeConstruction && house==null && FromTheLand(v,who,duty,home,owner)) { who.Write("lacking",""); return; } // #318
                    if (duty=="breeder") { Feed(who,duty,home,owner); who.Started(); return; } // #366
                    bool waiting=chosenPaused; // For somebody else.
                    chosenPaused=true;
                    IReadOnlyDictionary<string,Site> places;
                    try { who.StartOrder(duty,owner,v.Centre,new Chosen(who.GetName(),home),out places); }
                    finally { chosenPaused=waiting; }
                    who.Started();
                    if (duty=="arborist") who.Write("treeless","");
                    if (Settle(who,duty,places) is { } news) Say(owner,news);
                }
                catch (InvalidOperationException e)
                {
                    bool soon=e.Message==Resident.Looking; // They know more in a moment, so they ask again with the next look.
                    if (!soon) who.Failed(goods,home==null || e.Message==TimberChoice.WaitNearby);
                    if (house!=null && who.OpenOrder==null && Meanwhile(v,who,duty,home,owner)) return;
                    if (duty=="arborist" && !soon) who.Write("treeless",who.NoTree ? "yes" : ""); // #409
                    // There may be a chest now that is meant for them. They see at the next look what that changes.
                    if (home!=null && trade.Stores && trade.Goods.Any(g=>!home.Places.ContainsKey(g.Place)) &&
                        who.Settle(duty,owner,v.Centre,new Chosen(who.GetName(),home)).Places is { } more && home.Grown(more) is var grown && !grown.Same(home))
                    {
                        Settle(who,duty,grown.Places);
                        Say(owner,$"{who.GetName()} uses {string.Join(" and ",trade.Keeps.Where(o=>grown.Places.ContainsKey(o.Place) && !home.Places.ContainsKey(o.Place))
                            .Select(o=>"the "+Spot((o.Name,grown.Places[o.Place]))))} from now on.");
                        return;
                    }
                    string says=house is {Land:true} ? Trade.Gathers(e.Message,Trade.Awaits(Members(v).Any(g=>g.Terms.Duty=="arborist"),ToolChest(v,"saw",owner)!=null)) : !Alone && home!=null ? e.Message : duty=="cook" ? CookLacks(v,owner) : Trade.AtCamp(duty,e.Message);
                    if (who.Lacking(says)) Say(owner,$"{who.GetName()}: {says.TrimEnd('.')}.");
                }
            }
            catch (Exception ex) { api.Logger.Warning("A villager found no work: {0}",ex.ToString()); }
        }

        // #441. Another builder works out of the chest with the goods, often until a whole house stands. Until then a builder with a house of their own does what everybody else does.
        // #932. So they do while somebody stands idle on the building site.
        bool Meanwhile(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if ((home?.Places.GetValueOrDefault("supply") ?? Trunk) is not { } chest || !who.Occupied(duty) && !api.World.LoadedEntities.Values.OfType<Resident>().Any(r=>r!=who && r.Alive && Ours(r) && r.Uses(chest))) return false;
            try
            {
                bool brings=false;
                if (!Help(v,who,duty,owner) && !(brings=Provide(v,who,duty,home,owner,true)) && !LayUp(v,who,duty,owner)) return false;
                if (brings) who.Write("errand",who.Read(duty+"Order"));
                who.Write("lacking","");
                return true;
            }
            catch (InvalidOperationException) { return false; } // What keeps them from their own house is what they say.
        }

        IEnumerable<IInventory> Chests(Workshop home) => (home?.Places.Values ?? Enumerable.Empty<Site>())
            .Select(p=>new BlockPos(p.X,p.Y,p.Z,p.Dimension)).Distinct()
            .Select(p=>(api.World.BlockAccessor.GetBlockEntity(p) as IBlockEntityContainer)?.Inventory).Where(i=>i!=null);

        // Changes with everything that lies in the chests of a workplace, and with who may use the place.
        long Goods(Workshop home,IPlayer owner)
        {
            long all=17;
            foreach (var p in home?.Places.Values ?? Enumerable.Empty<Site>())
                all=all*31+(Resident.MayHandle(api.World,new BlockPos(p.X,p.Y,p.Z,p.Dimension),owner) ? 1 : 2);
            foreach (var slot in Chests(home).SelectMany(i=>i)) all=all*31+(slot.Empty ? 0 : slot.Itemstack.Collectible.Id*1000L+slot.StackSize);
            return all;
        }

        bool Looking(Workshop home,string place="store") => home?.Places.TryGetValue(place,out var at)==true &&
            api.World.BlockAccessor.GetBlockEntity(new BlockPos(at.X,at.Y,at.Z,at.Dimension)) is IBlockEntityContainer box &&
            api.World.AllOnlinePlayers.Any(p=>box.Inventory.HasOpened(p));

        int InStore(Trade trade,Workshop home,IPlayer owner) => trade.Place=="trough" ? InTrough(home,owner) :
            home?.Places.TryGetValue("store",out var at)==true && ChestAt(at,owner) is { } store ?
                StockLevel.Count(trade,store.Where(s=>!s.Empty).Select(s=>(s.Itemstack.Collectible.Code.ToString(),s.StackSize))) : 0;

        // Null when nobody may use it.
        internal IInventory ChestAt(Site at,IPlayer owner) => KeptOut(at) || InBedroom(at) ? null : Resident.Storehouse(api.World,new BlockPos(at.X,at.Y,at.Z,at.Dimension),owner);

        // What lies in the chests that somebody works from. One that they do not know yet, or that is open now, is left out.
        Dictionary<string,Stock[]> Supplies(Trade trade,Workshop home,IPlayer owner)
        {
            var found=new Dictionary<string,Stock[]>();
            var v=Read();
            int hearths=HearthFirewood(v);
            var trunk=Trunk;
            foreach (string place in trade.Goods.Select(g=>g.Place).Distinct())
                if (home?.Places.TryGetValue(place,out var at)==true && ChestAt(at,owner) is { } chest)
                {
                    var goods=Resident.Contents(chest);
                    if (hearths>0 && at==trunk) goods=CampTools.ReserveFirewood(goods,hearths);
                    found[place]=goods;
                }
            return found;
        }

        // The stores of everybody who works in this village. A chest that somebody works from is none.
        Shelf[] Stores(Register v,IPlayer owner)
        {
            var all=v.Workplaces ?? Array.Empty<Workshop>();
            var used=all.SelectMany(w=>w.Places.Where(p=>p.Key!="store").Select(p=>p.Value)).ToHashSet();
            return all.Where(w=>w.Places.TryGetValue("store",out var at) && !used.Contains(at)).GroupBy(w=>w.Places["store"]).Select(g=>g.First())
                .Select(w=>(Of:w,Chest:ChestAt(w.Places["store"],owner))).Where(s=>s.Chest!=null)
                .Select(s=>new Shelf(s.Of.Places["store"],s.Of.Name,Resident.Contents(s.Chest)))
                // #326. What the people of a camp found in the land is for all of them.
                .Concat(Piles.Where(p=>all.All(w=>!w.Places.ContainsValue(p))).Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(p=>p.Chest!=null).Select(p=>new Shelf(p.At,Shelf.Common,Resident.Contents(p.Chest)))).ToArray();
        }

        // #187. What this villager could bring from somewhere in the village before they begin, or null.
        // Worth is asked once, before anybody looks for a way.
        Errand ErrandFor(Register v,Resident who,string duty,Workshop home,IPlayer owner,System.Func<List<Errand>,bool> worth=null)
        {
            var trade=who.Needs(duty);
            var own=Supplies(trade,home,owner);
            if (Errand.Missing(trade,own,true).Length==0) return null;
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive).ToArray();
            // Somebody else is working from the same chest.
            foreach (string place in own.Keys.Where(p=>people.Any(r=>r.Uses(home.Places[p]))).ToArray()) own.Remove(place);
            var stores=Stores(v,owner).ToList();
            // #657. Firewood needed for the hearths of all unfinished houses stays in the builder's chest across meat, stew, campfire, and porridge.
            if (duty=="cook" && Trunk is { } fireTrunk && stores.All(s=>s.At!=fireTrunk) && ChestAt(fireTrunk,owner) is { } fireTrunkChest)
            {
                var trunkWood=Resident.Contents(fireTrunkChest).Where(s=>s.Code=="game:firewood").ToArray();
                if (trunkWood.Length>0) stores.Add(new Shelf(fireTrunk,Shelf.House,trunkWood));
            }
            if (HearthFirewood(v) is >0 and var hearthWood && Trunk is { } trunk)
                stores=stores.Select(s=>s.At==trunk ? s with {Goods=CampTools.ReserveFirewood(s.Goods,hearthWood)} : s).ToList();
            // #671. Neither smith nor glassmaker fetches charcoal out of a chest that the other works from.
            if (duty is "smith" or "glass")
            {
                var rival=(v.Workplaces ?? Array.Empty<Workshop>())
                    .Where(w=>w.Person!=home.Person && w.Duty is "smith" or "glass")
                    .SelectMany(w=>w.Places.Values).ToHashSet();
                if (rival.Count>0) stores=Errand.Without(stores,rival,"game:charcoal").ToList();
            }
            // #202. What else lies in the chest that their furniture came from is for them, too.
            if (v.Buildings?.LastOrDefault(b=>b.Room && b.Done && b.Person==home.Person && b.Plan==duty)?.From is { } from && stores.All(s=>s.At!=from) &&
                v.Workplaces?.Any(w=>w.Places.ContainsValue(from))!=true && ChestAt(from,owner) is { } moved)
                stores.Add(new(from,Shelf.Moved,Resident.Contents(moved)));
            var ways=new List<Errand>(); // The best one first, then what is left without that store.
            // Whoever is fetching something already is counted as that.
            var fetching=people.Where(r=>r.OpenOrder?.Carries!=null).Select(r=>r.Read("identity")).ToHashSet();
            var others=new System.Lazy<(string Code,int Short)[]>(()=>Short(v,Working(v,home),owner).Where(w=>!fetching.Contains(w.Person))
                .SelectMany(w=>Errand.Missing(Trade.All[w.Duty],Supplies(Trade.All[w.Duty],w,owner))).Select(m=>(m.What.Code,m.Short)).ToArray());
            while (Errand.Plan(trade,home.Places,own,stores,(at,code)=>people.Sum(r=>r.Promised(at,code)),who.FreePockets(duty),
                code=>others.Value.Where(o=>o.Code==code).Sum(o=>o.Short)) is { } way)
            {
                ways.Add(way);
                if (stores.RemoveAll(s=>s.At==way.From)==0) break;
            }
            if (ways.Count==0 || worth?.Invoke(ways)==false) return null;
            var walkable=Reach(who,owner,v.Centre);
            return ways.FirstOrDefault(w=>walkable(w.From) && walkable(w.To));
        }

        // The same after an order of the player, if they did not choose other places for it.
        bool Willing(Resident who,string duty,Workshop home,Chosen chosen) =>
            duty!="builder" && home?.Duty==duty && who.CannotStart(duty)==null && !who.Tired(duty) && chosen.All(c=>chosen.Owns(c.Key));
        Errand Fetches(Register v,Resident who,string duty,Workshop home,Chosen chosen,IPlayer owner) =>
            Willing(who,duty,home,chosen) ? ErrandFor(v,who,duty,home,owner) : null;

        IEnumerable<Workshop> Working(Register v,Workshop home) =>
            (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Person!=home.Person && v.Active(w.Person,Hour)?.Terms.Duty==w.Duty);

        // Those who want to begin an order: the player asked for it, or the village has too little of what they make.
        IEnumerable<Workshop> Short(Register v,IEnumerable<Workshop> users,IPlayer owner)
        {
            var asked=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && r.Asked>0).Select(r=>r.Read("identity")).ToHashSet();
            return users.Where(w=>asked.Contains(w.Person) || InStore(Trade.All[w.Duty],w,owner)<StockLevel.Wanted(v.Wanted,Usual,w.Duty));
        }

        // What one of them needs and the other one makes, and nobody has. It has to get there: the others can fetch it, or
        // they already work from the chest where it is stored.
        static IEnumerable<string> Between(Workshop maker,Workshop user,Trade needs,Dictionary<string,Stock[]> own,Shelf[] stores) =>
            maker.Places.TryGetValue("store",out var at) ? Errand.Wanted(Trade.All[maker.Duty],needs,own,stores,
                place=>stores.Any(s=>s.At==at) || user.Places.GetValueOrDefault(place)==at) : Enumerable.Empty<string>();

        // Whether somebody will make this without being told.
        bool Makes(Register v,Workshop maker,string code,IPlayer owner)
        {
            int wanted=StockLevel.Wanted(v.Wanted,Usual,maker.Duty);
            return wanted>0 && v.Active(maker.Person,Hour)?.Terms.Stays==true && Loaded(maker.Person) is { } who &&
                (InStore(Trade.All[maker.Duty],maker,owner)<StockLevel.Spare*wanted || code=="firewood" && who.ToSplit(maker,owner,out _)!=null);
        }

        // What this trade makes and somebody else is waiting for: they would work with it, and find it nowhere.
        HashSet<string> Awaited(Register v,Trade maker,Workshop home,IPlayer owner)
        {
            var users=home==null ? Array.Empty<Workshop>() : Working(v,home).Where(w=>Errand.Feeds(maker,Trade.All[w.Duty])).ToArray();
            if (users.Length==0) return new();
            var stores=Stores(v,owner);
            return Short(v,users,owner).SelectMany(w=>Between(home,w,Trade.All[w.Duty],Supplies(Trade.All[w.Duty],w,owner),stores)).ToHashSet();
        }

        // What the player asked for has to wait for others in the village: what is missing, and who makes it. Null when
        // something is missing that nobody here makes.
        string WaitsFor(Register v,Resident who,string duty,Workshop home,Chosen chosen,IPlayer owner)
        {
            if (!Willing(who,duty,home,chosen)) return null;
            var trade=who.Needs(duty);
            var own=Supplies(trade,home,owner);
            var stores=Stores(v,owner);
            if (!Errand.Alone(trade,own)) return null;
            var makers=Working(v,home).ToArray();
            var from=Errand.Missing(trade,own).Select(m=>(What:m.What,Who:makers.FirstOrDefault(w=>
                Between(w,home,trade,own,stores).Contains(m.What.Code) && Makes(v,w,m.What.Code,owner)))).ToArray();
            return from.Length==0 || from.Any(f=>f.Who==null) ? null :
                string.Join(" and ",from.Select(f=>$"{f.What.Name} from {f.Who.Name}"));
        }

        // keep, keep <number>, keep <trade> <number>
        string KeepCommand(Register v,string[] words)
        {
            var trades=Usual.Keys.OrderBy(k=>k).ToArray();
            if (words.Length>1)
            {
                Require(words.Length is 2 or 3 && int.TryParse(words[^1],out _) && (words.Length==2 || trades.Contains(words[1])),
                    "Use keep, then one of "+string.Join(", ",trades)+", and how many the village should have. With 0 they only work when you ask.");
                int count=Math.Clamp(int.Parse(words[^1]),0,StockLevel.Most);
                var said=new Dictionary<string,int>(v.Wanted ?? new());
                foreach (string duty in words.Length==3 ? new[] {words[1]} : trades) said[duty]=count;
                Store(v,v with {Wanted=said});
                v=Read();
                if (count==0)
                    foreach (var one in api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>v.Active(r.Read("identity"),Hour)?.Terms is { } t && said.GetValueOrDefault(t.Duty,1)==0))
                        one.Forget();
            }
            return "The village keeps: "+string.Join(", ",trades.Select(t=>$"{t} {StockLevel.Wanted(v.Wanted,Usual,t)}"))+".";
        }
    }

    public partial class Resident
    {
        const int Again=15000, Next=2000, Later=300000, Blind=60000;
        const double Break=1, Quiet=2; // Hours between two orders of their own, and before they go to bed.
        long nextLook;
        readonly Dictionary<long,long> failed=new(); // What did not work, and until when they leave it alone.
        internal (string Ticket,long Goods)? Fetched; // The last thing they left for, and what the chests held then.

        // The window asks every two seconds while it is open, and says when it closes. A slow computer can miss a few.
        // Until then they do not walk away, unless they are asked for work.
        long talking;
        internal bool InTalk => World.ElapsedMilliseconds<talking;
        string talker; // #270. Nobody else ends their talk.
        internal void Listen(string who,int ms=15000) => (talking,talker)=(World.ElapsedMilliseconds+ms,who);
        internal void TalkEnds(string who) { if (who==talker) talking=0; }

        // Orders of the player that came while they were busy.
        internal int Asked => Stat("asked");
        internal void Ask() => Stat("asked",Math.Min(Asked+1,9));
        void Count(int many) { if (Asked>0 && many>0) Stat("asked",Math.Max(0,Asked-many)); }
        internal void Forget() { if (Asked>0) Stat("asked",0); }

        // Free, awake, and not asked about it all the time. Their own work leaves them a break and the evening.
        internal bool OnBreak => World.Calendar.TotalHours-WatchedAttributes.GetDouble(Key+"finished",double.MinValue) is >=0 and <Break;
        internal bool MayWork(string duty,bool ordered,bool urgent=false)
        {
            if (World.ElapsedMilliseconds<nextLook || InTalk && !ordered) return false;
            // Whoever still has something to do looks again right after it, and does not stand around first.
            bool busy=MountedOn!=null || CannotStart(duty)!=null;
            nextLook=World.ElapsedMilliseconds+(busy ? Next : Again);
            double hour=World.Calendar.TotalHours, day=World.Calendar.HoursPerDay;
            if (busy || Tired(duty) || Attributes.HasAttribute(Key+"slept") || Rest.Night(hour,day,out _)>=0) return false;
            // #546. Whoever has a day of their own keeps to it. In their free hours they do not work, whoever asks, unless there is nothing left to eat.
            if (Day is { } set)
                return set.At(hour,day)==TimeFor.Leisure ? Read("hungry")=="nothing" :
                    set.Begins(hour,day,WatchedAttributes.GetDouble(Key+"lasts",Lasting.Usual)) && (ordered || urgent || !OnBreak || set.At(hour,day)==TimeFor.Work);
            return ordered || Rest.Night(hour+Quiet,day,out _)<0 && (urgent || !OnBreak);
        }

        internal bool Tired(string duty) => Spent(duty,1);
        // Too tired for so many more orders of this kind today.
        internal bool Spent(string duty,int orders) => Stat("energy")<orders*Society.Actions.Effort(duty);

        internal void Started()
        {
            Count(1);
            failed.Clear();
            Write("lacking","");
        }
        bool mishap; // Their goods spoiled because they had to run, or nobody was near the place. The workplace is as good as before.
        // Without a workplace nobody can see that something changed. Then they try again sooner.
        internal void Failed(long goods,bool blind=false)
        {
            foreach (long old in failed.Where(f=>f.Value<=World.ElapsedMilliseconds).Select(f=>f.Key).ToArray()) failed.Remove(old);
            failed[goods]=World.ElapsedMilliseconds+(blind || mishap ? Blind : Later);
            mishap=false;
        }
        // #932. Somebody stands where the next part of their own house goes. The reason that they gave is gone as soon as they do something else.
        long occupiedUntil;
        internal bool Occupied(string duty) => World.ElapsedMilliseconds<occupiedUntil && occupiedUntil-World.ElapsedMilliseconds<=Blind || Read(duty+"Problem").Contains(Blocking,StringComparison.Ordinal);
        internal bool Tried(long goods) => failed.TryGetValue(goods,out long until) && World.ElapsedMilliseconds<until;

        // Why they brought everything back. They try again after a while.
        internal string GaveUp(string duty)
        {
            if (Read("result")!="order returned" || Read("gaveUp")==Read(duty+"Order")) return null;
            string ticket=Read(duty+"Order");
            Write("gaveUp",ticket);
            if (Read("returnedAside")==ticket && Fetched?.Ticket!=ticket) return null; // #696. A failed errand for another chest says nothing about their own trade.
            return Read(duty+"Problem") is {Length: >0} why ? why : "I had to stop my work";
        }

        // True when this is news.
        internal bool Lacking(string what)
        {
            if (!InBed) Write("activity",what);
            if (Read("lacking")==what) return false;
            Write("lacking",what);
            return true;
        }
    }
}
