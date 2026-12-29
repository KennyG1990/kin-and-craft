using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #386. A camp eats together in the evening, at its fire. Only camps: what lies in the chests of a player's village belongs to the player.
    // What somebody lacks is decided here until KennyG1990/society-sim#311 and #589 can do it, as with the needs of children (#461).
    internal sealed partial class Membership
    {
        internal bool Hungry; // They want to eat, and there is nothing.
        double nextLarder; Food[] larder=Array.Empty<Food>();

        // What there is to eat in the chests that everybody here uses, and in that of the baker. Camps from before #495 have their bread between the tools. What a cook has in a pot comes with #444.
        // A pot counts for as many as can eat from it. Out: only for those for whom a bowl lies beside it.
        internal Food[] Larder(Register v,IPlayer owner,bool bowls=false) => Kitchen(v).Concat((v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Duty is "baker" or "arborist").Select(w=>w.Places.GetValueOrDefault(w.Duty=="baker" ? "store" : "tools"))).Where(p=>p!=null).Distinct()
            .SelectMany(p=>(ChestAt(p,owner) ?? Enumerable.Empty<ItemSlot>()).Where(s=>!s.Empty).Select(s=>(s.Itemstack.Collectible.Code,Satiety:Resident.Satiety(api.World,s,out double fresh),fresh,s.StackSize))
                .Where(f=>f.Satiety>0).Concat(Pots(ChestAt(p,owner),bowls)).GroupBy(f=>f.Code.ToString()).Select(g=>new Food(p,g.Key,g.Sum(f=>f.StackSize),g.Average(f=>f.Satiety),g.Min(f=>f.fresh)))).ToArray();

        IEnumerable<(AssetLocation Code,double Satiety,double fresh,int StackSize)> Pots(IInventory chest,bool bowls)
        {
            int left=chest==null ? 0 : bowls ? chest.Where(s=>!s.Empty && Stew.Bowl(Resident.Plain(s)) && Resident.IsEmptyBowl(s.Itemstack)).Sum(s=>s.StackSize) : int.MaxValue;
            foreach (var s in chest?.Where(s=>!s.Empty && Stew.Full(Resident.Plain(s))).ToArray() ?? Array.Empty<ItemSlot>())
            {
                int feeds=Math.Min(left,Stew.Portions(Resident.Servings(api.World,s),Resident.Serving(api.World,s,out double fresh)));
                if (feeds<=0) continue;
                left-=feeds;
                yield return (s.Itemstack.Collectible.Code,Hunger.Meal,fresh,feeds);
            }
        }

        internal Resident[] Eaters(Register v) => api.World.LoadedEntities.Values.OfType<Resident>().Where(p=>p is not Child && p.Alive && LivesHere(p.Read("identity")) && Ours(p)).ToArray();

        // Who did not get to a chest, or got nothing out of it, and until when they leave it alone.
        readonly Dictionary<(string Who,Site Chest),double> unserved=new();
        internal void Unserved(Resident who,Site chest) { if (chest!=null) unserved[(who.Read("identity"),chest)]=Hour+1; }
        bool Serves(Resident who,Site chest) => !unserved.TryGetValue((who.Read("identity"),chest),out double until) || Hour>=until || until-Hour>2;
        // What somebody has just picked is not there for the next one.
        internal void Eaten(string goods,BlockPos at)
        {
            if (fruits?.High.TryGetValue(goods,out var there)!=true || Centre is not { } c) return;
            int x=at.X-c.X+Wide, z=at.Z-c.Z+Wide;
            if (x is >=0 and <=2*Wide && z is >=0 and <=2*Wide) there[x,z]=0;
        }

        // Whether somebody is still eating or on the way to it. Whoever has eaten stays at the fire that long.
        internal bool Table { get; private set; }

        // Each second, after the children have had their turn.
        internal void WatchMeals()
        {
            if (!Alone || dayActive || Read() is not { } v || Rights(v) is not { } self) return;
            var people=Eaters(v);
            foreach (var p in people) p.Starve();
            WatchRot(v,self,people);
            var due=people.Where(p=>p.Meal==null && !p.InBed && Hunger.Due(Hour%Day,Hour-p.Ate,p.Fed)).ToArray();
            bool come=false; Table=people.Any(p=>p.Meal is { Rotten: false } && !p.Full);
            if (due.Length==0) { Hungry=false; return; }
            // Somebody may have it with them from a meal that was broken off.
            if (Hour>=nextLarder || nextLarder-Hour>1) { nextLarder=Hour+.05; larder=Larder(v,self,true); foreach (var on in people.Where(p=>!p.Served).Select(p=>p.Meal).Where(m=>m?.Chest!=null)) larder=Less(larder,on.Chest,on.Code,on.Count); }
            int waiting=due.Length;
            foreach (var p in due)
            {
                bool own=p.Provisions()!=null;
                var store=larder.Where(f=>f.Count>0 && Serves(p,f.Chest)).ToArray();
                if (!own && store.Length==0) { Hungry=larder.All(f=>f.Count<=0) && !people.Any(o=>o.Meal!=null); continue; } // Nobody waits at an empty chest. They go on with what they do.
                Hungry=false;
                if (p.Tends!=null || p.Keeps!=null || Shunned(v.Centre.X,v.Centre.Z)) continue;
                called.Add(p.Read("identity")); // They end what they are at.
                come=true;
                if (!p.CanTend) continue; // Some of it is for them, too.
                if (own) { p.Meal=new(null,null,0,SeatFor(v,p,people)); continue; }
                if (Hunger.Pick(store,p.Fed,waiting--) is not { } take) continue;
                larder=Less(larder,take.What.Chest,take.What.Code,take.Count);
                p.Meal=new(take.What.Chest,take.What.Code,take.Count,SeatFor(v,p,people));
            }
            Table|=come;
        }

        static Food[] Less(Food[] store,Site chest,string code,int count) => store.Select(f=>f.Chest==chest && f.Code==code ? f with {Count=f.Count-count} : f).ToArray();

        // #484. Where a bowl goes after the meal: into the chest that it came from, or another one with room for it.
        internal Site Rack(Site from,ItemSlot bowl) => Read() is not { } v || Rights(v) is not { } self ? null :
            Kitchen(v).OrderBy(p=>p!=from).FirstOrDefault(p=>ChestAt(p,self)?.Any(s=>s.Empty || s.CanTakeFrom(bowl))==true);

        // Around the fire, not on the seat of somebody else. In the rain they eat at home.
        Site SeatFor(Register v,Resident who,Resident[] people)
        {
            var home=v.Active(who.Read("identity"),Hour)?.Terms.Bed;
            bool wet=api.ModLoader.GetModSystem<WeatherSystemBase>()?.GetPrecipitation(new Vec3d(v.Centre.X,v.Centre.Y,v.Centre.Z))>.1f;
            if (wet && home!=null && Indoors(home)) return home;
            var taken=people.Where(p=>p!=who).Select(p=>p.Meal?.Seat).Where(s=>s!=null).ToHashSet();
            var around=(from x in Enumerable.Range(-3,7) from z in Enumerable.Range(-3,7) from y in new[] {0,1,-1} let far=x*x+z*z where far is >=4 and <=10 orderby Math.Abs(far-5),Math.Abs(y)
                select new Site(v.Centre.X+x,v.Centre.Y+y,v.Centre.Z+z,v.Centre.Dimension)).Where(s=>taken.All(t=>Math.Abs(t.X-s.X)+Math.Abs(t.Z-s.Z)>1) && who.Sits(Block(s))).ToArray();
            return around.OrderBy(s=>Math.Pow(s.X+.5-who.Pos.X,2)+Math.Pow(s.Z+.5-who.Pos.Z,2)).FirstOrDefault() ?? home;
        }

        // Where ripe berries and good mushrooms are. They grow under trees too, where the map of the rain ends at the leaves.
        Lying fruits; double nextFruits;
        Lying Fruits(Register v)
        {
            if (fruits!=null && Hour<nextFruits && nextFruits-Hour<=1) return fruits;
            nextFruits=Hour+.5;
            var map=api.World.BlockAccessor; var at=new BlockPos(v.Centre.Dimension); var high=new Dictionary<string,int[,]>();
            for (int x=0;x<=2*Wide;x++) for (int z=0;z<=2*Wide;z++)
            {
                at.Set(v.Centre.X-Wide+x,v.Centre.Y,v.Centre.Z-Wide+z);
                int land=map.GetTerrainMapheightAt(at);
                for (int up=0;up<3;up++)
                {
                    if (Math.Abs(land+up-v.Centre.Y)>8 || Gives(map.GetBlock(at.Set(at.X,land+up,at.Z))) is not { Find: { Eaten: true } } it || !Resident.Ready(api.World,at,it.Find)) continue;
                    if (it.Find.Grown && Resident.Tilled(map.GetBlock(at.DownCopy())) && !OurBed(at)) break; // It belongs to a player.
                    if (!high.TryGetValue(it.Goods,out var there)) high[it.Goods]=there=new int[2*Wide+1,2*Wide+1];
                    there[x,z]=land+up;
                    break;
                }
            }
            return fruits=new(high);
        }

        // Food comes before stones and boards, for two of them at a time. True when they went for it.
        const int Pickers=2;
        bool Provision(Register v,Resident who,string duty,IPlayer owner)
        {
            if (!Alone || duty=="guard" || who.FreePockets(duty)==0) return false;
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            // Meat that is there gets done before it spoils, whoever is hungry.
            if (RoastMeat(v,who,duty,owner,people)) return true;
            int eaters=Eaters(v).Length; double lacks=Hunger.Lacks(Larder(v,owner),eaters)-Cooked(v,owner);
            // #205. The last ones they bred are no better than the first, so they go when there is little to eat or the pen is full.
            if (duty is "butcher" or "cook" && RawMeat(v,owner,people) is var raw && Slaughter(v,who,duty,v.Home(who.Read("identity")),owner,people,Meat.Lacks(lacks,raw),raw==0)) return true;
            if (GoFishing(v,who,duty,owner,people,Meat.Lacks(lacks,RawMeat(v,owner,people)))) return true; // #703. Their own pond is closer than any deer.
            if (lacks<=0) return false;
            if (GoHunting(v,who,duty,owner,people,Meat.Lacks(lacks,RawMeat(v,owner,people)))) return true; // Raw meat only helps when somebody roasts it.
            if (people.Count(r=>r.Picks)>=Pickers) return false;
            var chests=Piles.Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null).ToArray();
            var land=Fruits(v);
            foreach (string goods in land.High.Keys.OrderByDescending(g=>land.Count(g)).ThenBy(g=>g,StringComparer.Ordinal))
            {
                if (chests.FirstOrDefault(c=>Fits(c.Chest,goods)) is not { Chest: { } } to || Patch(land,v,who,owner,goods,to.At,people) is not { } patch) continue;
                nextFruits=0;
                return who.Gather(duty,owner,to.At,patch.At,goods,Math.Clamp((int)Math.Ceiling(lacks/80),6,Find.For(goods).Trip));
            }
            return false;
        }
    }

    // Chest: where it comes from, or nothing when they have it with them already.
    internal sealed record Meal(Site Chest,string Code,int Count,Site Seat)
    {
        internal const string Rot="game:rot";
        internal bool Rotten => Code==Rot; // #503. They throw it away, and the seat is the place for that.
    }

    public partial class Resident
    {
        // Food that does somebody good as it is. Fresh: how long it still is.
        internal static double Satiety(IWorldAccessor world,ItemSlot slot,out double fresh)
        {
            fresh=double.MaxValue;
            if (!slot.Empty && Stew.Meal(Plain(slot))) return Serving(world,slot,out fresh)*Servings(world,slot); // #484
            if (slot.Empty || !Wholesome(slot.Itemstack.Collectible) || Meat.Raw(Plain(slot))) return 0; // Raw fish waits for the fire.
            double left=1; var what=slot.Itemstack.Collectible; double all=what.NutritionProps.Satiety;
            if (what.UpdateAndGetTransitionState(world,slot,EnumTransitionType.Perish) is { } rots) (fresh,left)=(rots.FreshHoursLeft,1-rots.TransitionLevel);
            return left<.5 || slot.Empty || slot.Itemstack.Collectible!=what ? 0 : all*left; // It may have rotted away just now.
        }
        internal static bool Wholesome(CollectibleObject what) => what?.NutritionProps is { Satiety: >0,Health: >=0,Intoxication: <=0 } food && !(what.Attributes?["nutritionPropsWhenInMeal"]?["psychedelic"].AsFloat()>0);
        // A bush has berries only when they are ripe.
        internal static bool Ready(IWorldAccessor world,BlockPos at,Find find) => !find.Ripens || world.BlockAccessor.GetBlockEntity(at)?.GetBehavior<BEBehaviorFruitingBush>()?.BState.Growthstate==EnumFruitingBushGrowthState.Ripe;
        // What a player gets for it. The bush stays, and has new berries after some months.
        static ItemStack Harvest(IWorldAccessor world,BlockPos at)
        {
            if (world.BlockAccessor.GetBlockEntity(at) is not { } plant || plant.GetBehavior<BEBehaviorFruitingBush>() is not { } bush) return null;
            var fruit=bush.GetRipeDrops(null)?.FirstOrDefault(s=>s.StackSize>0);
            bush.BState.Growthstate=EnumFruitingBushGrowthState.Mature;
            bush.BState.TransitionHoursLeft=bush.GetHoursForNextStage();
            bush.BState.MeshDirty=true;
            plant.MarkDirty(true);
            return fruit;
        }
        internal bool Picks => OpenOrder is { Gathers: true, Carries: { Length: >0 } } note && Find.For(note.Carries[0].Code["game:".Length..])?.Eaten==true;

        // How they are fed, and when they ate last, in hours of the world. Somebody from before there were meals begins with a full stomach.
        internal double Fed { get => Attributes.GetDouble(Key+"fed",100); private set => Attributes.SetDouble(Key+"fed",value); }
        internal double Ate { get => Attributes.GetDouble(Key+"ate",-1000); private set => Attributes.SetDouble(Key+"ate",value); }
        internal void Starve()
        {
            double hour=World.Calendar.TotalHours, since=Attributes.GetDouble(Key+"hungered",-1);
            if (since>=0 && hour-since is >=0 and <.04) return;
            Attributes.SetDouble(Key+"hungered",hour);
            if (since<0 || since>hour) return;
            Fed=Hunger.After(Fed,Math.Min(1,hour-since),InBed); // Nobody knows what was while the land was not loaded.
            string says=Fed>=Hunger.Low ? "" : OurVillage?.Hungry==true ? "nothing" : "yes";
            if (Read("hungry")!=says) Write("hungry",says);
        }

        Meal meal; long mealSince; float eating; bool seated; // Whether they have set out for their seat. Where they end up is good enough.
        Site rack; long rackSince; // #484. Where they are taking their bowl back to.
        internal bool Full { get; private set; } // They have eaten, and sit with the others.
        internal Meal Meal { get => meal; set => (meal,mealSince,eating,seated,Full,rack,Served)=(value,World.ElapsedMilliseconds,0,false,false,null,false); }
        internal bool Served { get; private set; } // What they eat is not in the chest any more.
        // Food in their pack, or what is left of it, and nothing else.
        internal bool Scraps(string duty) => CanTend && Carrier()?.Inventory is { } pack && Pockets(pack,duty).Where(s=>!s.Empty).ToArray() is { Length: >0 } all && all.All(s=>s.Itemstack.Collectible is var c && (c.NutritionProps!=null || c.Code.Path=="rot" || Stew.Meal(c.Code.Path) || Stew.Bowl(c.Code.Path)));
        const int Overdue=150000; // So long they take for the way at most.
        internal bool Sits(BlockPos at) => Footing(at);

        // Food that they carry, such as from a meal that something broke off.
        internal ItemSlot Provisions() => Carrier()?.Inventory is { } pack ? Pockets(pack,Read("trade") is { } t ? Duties.Training(t) : null).FirstOrDefault(s=>Satiety(World,s,out _)>0) : null;

        // True while they get their food, are on the way to the fire, or eat.
        bool Eat(Membership authority,float dt)
        {
            if (meal is not { } m) return false;
            if (authority==null || !CanTend) { Meal=null; return false; }
            if (rack!=null) return ClearUp(authority);
            if (m.Rotten) return ThrowAway(m,authority);
            if (Full)
            {
                if (!authority.Table || (eating+=dt)>Company) { Write("ambient",""); Write("activity",""); return ClearUp(authority); }
                if (authority.Centre is { } warm) FacePoint(new Vec3d(warm.X+.5,warm.Y,warm.Z+.5),dt);
                Write("activity","Sitting with the others");
                Write("ambient","balanced-sitfloor");
                return true;
            }
            if (World.ElapsedMilliseconds-mealSince>Overdue && eating<=0) { authority.Unserved(this,m.Chest); Meal=null; return false; }
            var food=Provisions();
            if (food==null)
            {
                if (m.Chest==null || eating>0) { Meal=null; return false; } // Somebody took it away.
                if (Reaches(m.Chest))
                {
                    if (Serve(m,authority)) return Served=true;
                    authority.Unserved(this,m.Chest);
                    Meal=null;
                    return false;
                }
                if (ambientPause>0) return false;
                if (SideOf(m.Chest,authority) is not { } side || AmbientAtTarget(side)) { authority.Unserved(this,m.Chest); Meal=null; return false; }
                GoTo(side,"Getting something to eat",authority);
                return true;
            }
            if (m.Seat!=null && !seated && eating<=0 && !Near(m.Seat) && ResolveWalkableTarget(new BlockPos(m.Seat.X,m.Seat.Y,m.Seat.Z,m.Seat.Dimension)) is { } seat && !AmbientAtTarget(seat))
            {
                seated=true;
                ambientPause=0;
                GoTo(seat,"Going to eat with the others",authority);
                return true;
            }
            // There, or as close as they get.
            if (authority.Centre is { } fire) FacePoint(new Vec3d(fire.X+.5,fire.Y,fire.Z+.5),dt);
            Write("activity",Stew.Meal(Plain(food)) ? "Eating "+Dish(food) : "Eating "+Find.Name(SmithCode(food)["game:".Length..],food.Itemstack.GetName().ToLowerInvariant()));
            Write("ambient","balanced-sitfloor");
            if ((eating+=dt)<Bites) return true;
            double satiety=Satiety(World,food,out _); int takes=Math.Clamp((int)Math.Ceiling((100-Fed)*Hunger.Meal/100/Math.Max(1,satiety)),1,food.StackSize);
            if (Stew.Meal(Plain(food))) food.Itemstack=Emptied(World,food.Itemstack); else food.TakeOut(takes);
            food.MarkDirty(); Carrier().storeInv();
            Fed=Hunger.Fed(Fed,satiety*takes);
            Ate=World.Calendar.TotalHours;
            Write("hungry","");
            if (authority.Centre is { } middle && Math.Abs(middle.X+.5-Pos.X)+Math.Abs(middle.Z+.5-Pos.Z)<8) { Full=true; eating=0; return true; }
            Write("ambient",""); Write("activity","");
            return ClearUp(authority);
        }
        const float Bites=20, Company=90;

        // #484. The bowl goes back into a chest. True while they are on the way there. When they do not get there, it goes with the next thing that they put away.
        bool ClearUp(Membership authority)
        {
            var pack=Carrier()?.Inventory; var bowl=pack?.FirstOrDefault(s=>!s.Empty && Stew.Bowl(Plain(s)));
            if (bowl!=null && rack==null) (rack,rackSince)=(authority.Rack(meal?.Chest,bowl),World.ElapsedMilliseconds);
            if (bowl==null || rack==null || World.ElapsedMilliseconds-rackSince>60000) { Meal=null; return false; }
            if (Reaches(rack))
            {
                if (authority.ResolveOwner() is { } self && authority.ChestAt(rack,self) is { } chest && (chest.FirstOrDefault(s=>!s.Empty && s.CanTakeFrom(bowl)) ?? chest.FirstOrDefault(s=>s.Empty)) is { } to)
                {
                    bowl.TryPutInto(World,to,bowl.StackSize);
                    bowl.MarkDirty(); to.MarkDirty(); Carrier().storeInv();
                    if (pack.Any(s=>s!=bowl && !s.Empty && Stew.Bowl(Plain(s)))) { rack=null; return true; } // One more, from a meal that something broke off.
                }
                Meal=null;
                return false;
            }
            if (ambientPause>0) return false;
            if (SideOf(rack,authority) is not { } side || AmbientAtTarget(side)) { Meal=null; return false; }
            GoTo(side,"Putting my bowl back",authority);
            return true;
        }
        // #520. The side of a chest that is closest on foot, and not as the crow flies. Null when they cannot get to any.
        BlockPos SideOf(Site p,Membership authority) => authority.ResolveOwner() is { } self ? SurveyFloor(self,new[] {new BlockPos(p.X,p.Y,p.Z,p.Dimension)}).Keys.FirstOrDefault() : null;
        bool Reaches(Site p) => p.Dimension==Pos.Dimension && Math.Abs(p.Y-Pos.Y)<1.8 && Math.Pow(p.X+.5-Pos.X,2)+Math.Pow(p.Z+.5-Pos.Z,2)<3.2;

        // Out of the chest into their pack. Nothing gets lost when something comes between.
        bool Serve(Meal m,Membership authority)
        {
            if (authority.ResolveOwner() is not { } self || authority.ChestAt(m.Chest,self) is not { } chest || Carrier()?.Inventory is not { } pack) return false;
            var to=Pockets(pack,Duties.Training(Read("trade"))).FirstOrDefault(s=>s.Empty);
            if (to!=null && Stew.Full(m.Code.Split(':')[^1])) { if (!Ladle(chest,to)) return false; Carrier().storeInv(); return true; } // #484
            if (to==null || chest.FirstOrDefault(s=>!s.Empty && s.Itemstack.Collectible.Code.ToString()==m.Code && Satiety(World,s,out _)>0) is not { } from) return false;
            to.Itemstack=from.TakeOut(Math.Min(m.Count,from.StackSize));
            from.MarkDirty(); to.MarkDirty(); Carrier().storeInv();
            return !to.Empty;
        }
    }
}
