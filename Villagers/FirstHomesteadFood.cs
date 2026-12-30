using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // #825. Supper for a hungry founder while the first pot and bowl
        // are still missing. One ordinary gathering order, never a cooked meal.
        long nextFirstFood;

        internal static int FirstHelp(float saturation,int wanted,bool food,bool busy,
            string previous,string waiting,Piece[] left,Stock[] basket)
        {
            if (!float.IsFinite(saturation) || saturation is <0 or >300 || wanted<=0 || food || busy ||
                previous!="" || waiting!="" || !DoorWaiting(left,basket) ||
                !basket.Any(s=>s==default) || basket.Any(s=>s.Code==Codes.Full(FirstCot))) return 0;
            return Math.Min(wanted,4);
        }

        internal static bool SimpleFood(string goods,FoodNutritionProperties n)
        {
            return goods is {Length:>16} && goods.StartsWith("mushroom-",StringComparison.Ordinal) &&
                goods.EndsWith("-normal",StringComparison.Ordinal) &&
                Find.For(goods) is {Eaten:true,Grown:false,Ripens:false,Digs:false,Lays:0} &&
                n!=null && float.IsFinite(n.Satiety) && n.Satiety>0 &&
                float.IsFinite(n.Health) && n.Health>=0 && n.Intoxication==0 && n.Psychedelic==0;
        }

        // A marked GatherJob shares Society's ordinary survey, permission,
        // navigation, work and receipt path. A v4 order can never match it.
        internal static string PantryTicket(string id,bool second) =>
            (second?"f0825b":"f0825a")+id[6..12]+"8"+id[13..];

        internal static bool PantryOrder(string id) =>
            id is {Length:32} && Guid.TryParseExact(id,"N",out _) && id[12]=='8' &&
            id.StartsWith("f0825",StringComparison.OrdinalIgnoreCase) && id[5] is 'a' or 'b' or 'A' or 'B';

        internal static bool EmptyReturn(string first,string order,string state,string job,string result,string receipt) =>
            PantryOrder(first) && first[5]=='a' && first==order && state==order+" empty" && job=="done" &&
            result=="deposit completed" && receipt=="";

        // #835. A completed gathering trip may be followed by a new trip.
        // Both workers must still agree on its receipt. A missing or stalled
        // delivery never qualifies. Hunger and an empty larder are tested again.
        internal static bool PantryServed(string claimed,string order,string state,string job,string result,
            string stored,bool sameHome,bool emptyPack)
        {
            return sameHome && emptyPack && PantryOrder(claimed) && claimed==claimed.ToLowerInvariant() &&
                claimed==order && stored==claimed && state==claimed+" carrying" &&
                job=="done" && result=="deposit completed";
        }

        internal static bool PantryContents(Stock[] contents,string code,int count) =>
            contents is {Length:6} && count is >=0 and <=4 &&
            contents.All(s=>s==default || s.Code==code && s.Count is >0 and <=4 && s.Holds==null) &&
            contents.Sum(s=>s.Count)==count;

        internal static bool FreshDelivery(Stock[] before,Stock[] after,string code,int count) =>
            before is {Length:8} && after is {Length:8} && count is >=1 and <=4 &&
            before.All(s=>s.Code!=code) &&
            Enumerable.Range(0,8).All(i=>before[i]==after[i] || before[i]==default &&
                after[i].Code==code && after[i].Holds==null && after[i].Count==count) &&
            after.Count(s=>s.Code==code)==1;

        internal static int ReturningFood(string ticket,string state,bool lost,Stock[] pack,string code,int expected)
        {
            if (!PantryOrder(ticket) || expected is <1 or >4 || string.IsNullOrEmpty(code)) return -1;
            // SideJob.Lost is transient. Only our exact empty return marker and
            // six empty pockets can restore it after a suspension or a reload.
            if (state==ticket+" empty" && PantryContents(pack,code,0)) return 0;
            return !lost && state==ticket+" carrying" && PantryContents(pack,code,expected)?expected:-1;
        }

        internal static bool SameBin(Site at,string mark,bool foreign,bool linked,bool returning) =>
            at is {Dimension:0} && mark==$"{at.X} {at.Y} {at.Z} 0" && !foreign && (linked || returning);

        internal bool PantryRoom(Resident cook,IPlayer owner,Site at,string ticket,out IInventory box,bool returning=false)
        {
            box=null;
            if (Alone || CreativeConstruction || !Ours(cook) || !Current(cook) ||
                owner?.Entity?.Alive!=true || owner.WorldData?.CurrentGameMode!=EnumGameMode.Survival ||
                Read() is not { } v || v.Owner!=owner.PlayerUID || v.Centre.Dimension!=0 ||
                at?.Dimension!=0 || cook.Pos.Dimension!=0 || !cook.Alive || cook.Guest ||
                !SettlementLogic.InBounds(v.Centre,at.Dimension,at.X,at.Y,at.Z) ||
                cook.Read("cookOrder")!=ticket || cook.Read("firstFoodOwner")!=v.Owner ||
                cook.Read("firstFoodWorld")!=api.World.SavegameIdentifier ||
                api.World.BlockAccessor.GetBlock(Block(at)).Code?.ToString()!="game:stationarybasket-east" ||
                ChestAt(at,owner) is not {Count:8} slots || !slots.Any(s=>s.Empty) ||
                !returning && slots.Any(s=>s.Itemstack?.Collectible.Code.ToString()==cook.Read("firstFoodGood"))) return false;
            // A builder leaving or a cottage being cancelled cannot turn a
            // return into a permanent job. A return can only put the original
            // load back at the same permitted site, never a new workplace.
            string person=cook.Read("firstFoodBuilder");
            if (string.IsNullOrEmpty(person)) return false;
            bool foreign=v.Workplaces.Any(w=>w.Places.ContainsValue(at) && (w.Person!=person || w.Duty!="builder"));
            bool linked=!returning && v.Buildings?.FirstOrDefault(h=>h.Id==cook.Read("firstFoodHouse") && !h.Quit)
                is { } house && house.Person==person && FirstKitchen(v,cook.Read("identity"),Standing(house),owner) && Loaded(person) is {Alive:true} builder &&
                Ours(builder) && Current(builder) && builder.Read("firstPantry")==ticket &&
                FoodBasket(house.Id,builder.Read("firstBasket"),v.Centre)==at &&
                v.Home(person) is {Duty:"builder"} home && home.Places.ContainsValue(at);
            if (!SameBin(at,cook.Read("firstFoodBin"),foreign,linked,returning)) return false;
            box=slots;
            return true;
        }

        bool FoodOnHand(ItemSlot s)
        {
            if (s is not {Empty:false} || s.Itemstack?.Collectible is not { } item) return false;
            if (!Resident.Wholesome(item) && !Stew.Meal(item.Code.Path) && !Stew.Full(item.Code.Path)) return false;
            // Transitions can replace the actual stack. Inspect an isolated sample.
            var copy=new DummySlot(s.Itemstack.Clone(),s.Inventory);
            return Stew.Full(item.Code.Path) ? Resident.Serving(api.World,copy,out _)>0 &&
                Resident.Servings(api.World,copy)>0 : Resident.Satiety(api.World,copy,out _)>0;
        }

        // The starter basket is the one the worker actually made for this building.
        // No search through the player's other containers. No new workstation.
        static Site FoodBasket(string house,string mark,Site centre)
        {
            if (string.IsNullOrWhiteSpace(house) || centre is not {Dimension:0} ||
                mark?.Split(' ') is not [var entry,var x,var y,var z,var dim] || entry!=house ||
                !int.TryParse(x,out int a) || !int.TryParse(y,out int b) || !int.TryParse(z,out int c) ||
                dim!="0" || mark!=$"{house} {a} {b} {c} 0" ||
                Math.Abs((long)centre.X-a)>SettlementLogic.HorizontalRadius ||
                Math.Abs((long)centre.Y-b)>SettlementLogic.VerticalRadius ||
                Math.Abs((long)centre.Z-c)>SettlementLogic.HorizontalRadius ||
                !SettlementLogic.InBounds(centre,0,a,b,c)) return null;
            return new Site(a,b,c,0);
        }

        // Auto-discovery can reserve the unfinished cottage hearth for the
        // cook before a potter arrives. Keep that assignment unchanged.
        static bool StarterKitchen(Workshop home,string person,Plan plan,System.Func<Site,bool> cold)
        {
            if (home==null) return true;
            if (home.Person!=person || home.Duty!="cook" || home.Places?.Count!=1 ||
                !home.Places.TryGetValue("firepit",out var at) || at is not {Dimension:0} ||
                plan==null || !ExactCottage(plan,true) && !ExactCottage(plan,false) ||
                plan.Pieces.Where(p=>p.Role=="firepit").ToArray() is not [var pit] ||
                pit.At!=new Cell(at.X,at.Y,at.Z)) return false;
            return cold(at);
        }

        bool FirstKitchen(Register v,string id,Plan plan,IPlayer owner) =>
            StarterKitchen(v.Home(id),id,plan,p=>!KeptOut(p) && !ComesDown(v,p) &&
                !v.Workplaces.Any(w=>w.Person!=id && w.Places.ContainsValue(p)) &&
                Resident.ValidFirepit(api.World,Block(p),owner));

        bool FirstFood(Resident cook,IPlayer owner)
        {
            const string duty="cook";
            long now=api.World.ElapsedMilliseconds;
            if (now<nextFirstFood || Alone || CreativeConstruction || !cook.CanTend || cook.Guest ||
                cook.Helpless || cook.InBed || cook.Fights || cook.Careful || cook.Asked!=0 || cook.Told ||
                cook.Settling || Called(cook) || !Ours(cook) || !Current(cook) || !cook.ReadyForFoodTrip() ||
                cook.Read("unsettled")!="" || admitting.Count!=0 ||
                Read() is not { } v || v.Owner!=owner.PlayerUID || v.Centre.Dimension!=0 || cook.Pos.Dimension!=0 ||
                v.Buildings?.Where(b=>!b.Quit).ToArray() is not [{Done:false,Drawing:not null} house] ||
                house.Land || house.Room || house.Razes || house.Was!=null || string.IsNullOrEmpty(house.Person) ||
                api.World.PlayerByUid(v.Owner) is not IServerPlayer founder || !Founder.Here(founder) ||
                founder.Entity?.Alive!=true || founder.WorldData?.CurrentGameMode!=EnumGameMode.Survival ||
                founder.Entity.Pos.Dimension!=0 || !Around(founder,cook) ||
                founder.Entity.Pos.SquareDistanceTo(v.Centre.X+.5,v.Centre.Y,v.Centre.Z+.5)>24*24) return false;
            nextFirstFood=now+15000;
            string id=cook.Read("identity");
            if (v.History.Any(g=>g.AwaitingReceipt && !g.Released) ||
                v.Active(id,Hour)?.Terms is not { Duty:duty,Stays:true,Bed:{ } bed } || !UsableBed(owner,bed,null) ||
                Permit(cook,v.Owner,duty)==null || cook.FreePockets(duty)!=6 ||
                v.Active(house.Person,Hour)?.Terms.Duty!="builder" ||
                Loaded(house.Person) is not {Alive:true} builder || !Ours(builder) || !Current(builder) ||
                builder.OpenOrder!=null || builder.Assigned || builder.Pos.Dimension!=0 ||
                FoodBasket(house.Id,builder.Read("firstBasket"),v.Centre) is not { } at ||
                v.Home(house.Person) is not {Duty:"builder"} home || !home.Places.ContainsValue(at) ||
                v.Workplaces.Any(w=>w.Person!=house.Person && w.Places.ContainsValue(at)) ||
                Standing(house) is not {Name:"woodland cottage"} plan || !FirstKitchen(v,id,plan,owner) ||
                ChestAt(at,owner) is not {Count:8} box ||
                api.World.BlockAccessor.GetBlock(Block(at)).Code.ToString()!="game:stationarybasket-east" ||
                founder.InventoryManager?.GetHotbarInventory() is not { } bar ||
                founder.InventoryManager.GetOwnInventory("backpack") is not { } pack ||
                founder.InventoryManager.MouseItemSlot is not { } mouse) return false;

            var others=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=cook && r.Alive && Ours(r)).ToArray();
            bool busy=others.Any(r=>r.Uses(at) || r.Picks || r.OpenOrder?.Places?.Values.Contains(at)==true);
            bool fed=bar.Any(FoodOnHand) || pack.Any(FoodOnHand) || FoodOnHand(mouse) || box.Any(FoodOnHand);
            float hunger=founder.Entity.WatchedAttributes.GetTreeAttribute("hunger")?.GetFloat("currentsaturation",-1)??-1;
            string claimed=builder.Read("firstPantry"),prior=cook.Read("cookOrder");
            bool second=EmptyReturn(claimed,prior,cook.Read("firstFoodState"),cook.Read("job"),
                cook.Read("result"),cook.Read("firstFoodStored"));
            bool original=cook.Read("firstFoodOwner")==v.Owner &&
                cook.Read("firstFoodWorld")==api.World.SavegameIdentifier &&
                cook.Read("firstFoodBuilder")==house.Person && cook.Read("firstFoodHouse")==house.Id &&
                SameBin(at,cook.Read("firstFoodBin"),false,true,false);
            bool served=PantryServed(claimed,prior,cook.Read("firstFoodState"),cook.Read("job"),
                cook.Read("result"),cook.Read("firstFoodStored"),original,cook.Carries().All(s=>s.Empty));
            if (second && !original || !second && !served &&
                (prior!="" || cook.Read("firstFoodState")!="" || cook.Read("firstFoodStored")!="")) return false;
            int count=FirstHelp(hunger,StockLevel.Wanted(v.Wanted,Usual,duty),fed,busy,
                (second || served)?"":claimed,cook.Read("unsettled"),
                Resident.Missing(api.World,house,plan),Resident.Contents(box));
            if (count==0 || !Reach(cook,owner,v.Centre)(at)) return false;

            // Reuse the ordinary survey, work-site permissions, Society job, route,
            // pack and store. Restrict this order to a single stackable species.
            var wild=Fruits(v);
            foreach (var goods in wild.High.Keys.OrderByDescending(g=>wild.Count(g)).ThenBy(g=>g,StringComparer.Ordinal))
            {
                if (!goods.StartsWith("mushroom-",StringComparison.Ordinal) ||
                    api.World.GetBlock(new AssetLocation("game",goods)) is not { Id:>0 } food ||
                    !SimpleFood(goods,food.NutritionProps) || !Resident.Wholesome(food) ||
                    food.MaxStackSize<count || box.Any(s=>s.Itemstack?.Collectible.Code==food.Code) || !Fits(box,goods) || Beyond(cook,goods) ||
                    Patch(wild,v,cook,owner,goods,at,others,within:Wide*2) is not { } patch) continue;
                var pos=Block(patch.At);
                var map=api.World.BlockAccessor;
                if (map.GetChunkAtBlockPos(pos)==null || map.GetBlock(pos).Id!=food.Id ||
                    map.GetBlock(pos,BlockLayersAccess.Fluid).Id!=0 || !cook.MayTake(pos,Find.For(goods),owner,null))
                    continue;
                try
                {
                    if (patch.Count<=0) continue;
                    cook.StartFirstFood(owner,builder,house.Id,at,patch.At,goods,Math.Min(patch.Count,count),second || served);
                    nextFruits=0;
                    return true;
                }
                catch (InvalidOperationException e) { cook.Lacking(e.Message); return false; }
            }
            return false;
        }
    }

    public partial class Resident
    {
        internal void StartFirstFood(IPlayer owner,Resident builder,string house,Site at,Site patch,string goods,int count,bool second)
        {
            string ticket=Membership.PantryTicket(NewTicket(),second);
            if (ticket==Read("cookOrder") || ticket==builder.Read("firstPantry") || ticket==Read("firstFoodStored"))
                throw new InvalidOperationException("Choose a fresh pantry order.");
            var job=Society.Actions.GatherJob("cook",ticket);
            var goodsToFetch=new Parcel(Codes.Full(goods),count,Find.Name(goods,NameOf(goods)));
            Write("firstFoodBin",$"{at.X} {at.Y} {at.Z} 0");
            Write("firstFoodHouse",house);
            Write("firstFoodBuilder",builder.Read("identity"));
            Write("firstFoodWorld",World.SavegameIdentifier);
            Write("firstFoodOwner",owner.PlayerUID);
            Write("firstFoodGood",goodsToFetch.Code);
            Write("firstFoodState",ticket+" ready");
            builder.Write("firstPantry",ticket);
            StartAside(job,owner,new() {["patch"]=Block(patch),["store"]=Block(at)},new[] {goodsToFetch},null);
        }

        const string CheckFood="Check my food basket";
        bool PantryDestination(SideJob b,IPlayer owner,out IInventory store)
        {
            store=null;
            return b.Job.Id==b.Ticket && b.Job.Duty=="cook" && b.Whose==null &&
                b.Places.TryGetValue("store",out var at) && b.Goods is [{Count:>=1 and <=4}] &&
                b.Goods[0].Code==Read("firstFoodGood") && ReferenceEquals(Carrier()?.Inventory,b.Pack) &&
                OurVillage?.PantryRoom(this,owner,Spot(at),b.Ticket,out store)==true;
        }

        void GatherFood(Execution a,SideJob b,IPlayer owner,ref bool handled,ref bool enough)
        {
            VerifyCook(!handled,CheckFood);
            handled=true;
            VerifyCook(PantryDestination(b,owner,out _) && b.Places["patch"].Equals(a.Site) &&
                b.Onto==null && Adjacent(a.Site) && Footing(Pos.AsBlockPos),CheckFood);
            string code=b.Goods[0].Code;
            int n=b.Pack.Sum(s=>s.StackSize);
            VerifyCook(Membership.PantryContents(SampleSlots(b.Pack),code,n) && n<=b.Goods[0].Count &&
                Read("firstFoodState")==b.Ticket+(n==0?" ready":" carrying"),CheckFood);
            // No second patch. Take uses the ordinary harvesting, permissions and pack.
            b.Hops=Hops;
            Write("firstFoodState",b.Ticket+" gathering");
            enough=Take(a,b,owner);
            int after=b.Pack.Sum(s=>s.StackSize);
            VerifyCook(Membership.PantryContents(SampleSlots(b.Pack),code,after) && after>=n &&
                after<=n+1 && after<=b.Goods[0].Count,CheckFood);
            Write("firstFoodState",b.Ticket+(after>0?" carrying":enough && b.Lost?" empty":" ready"));
        }

        void DepositFood(Execution a,SideJob b,IPlayer owner,string duty,ref bool handled)
        {
            VerifyCook(!handled && duty=="cook",CheckFood);
            handled=true;
            VerifyCook(PantryDestination(b,owner,out var store) && b.Places["store"].Equals(a.Site),CheckFood);
            var before=SampleSlots(store);
            string code=b.Goods[0].Code;
            int n=Membership.ReturningFood(b.Ticket,Read("firstFoodState"),b.Lost,SampleSlots(b.Pack),code,b.Goods[0].Count);
            VerifyCook(n>=0,CheckFood);
            b.Lost=n==0;
            Carry(a,b,owner,duty,false);
            VerifyCook(FreePockets(duty)==6 && ReferenceEquals(OurVillage.ChestAt(Spot(a.Site),owner),store) &&
                (n>0 ? Membership.FreshDelivery(before,SampleSlots(store),code,n) : before.SequenceEqual(SampleSlots(store))),CheckFood);
            if (n>0) Write("firstFoodStored",b.Ticket);
        }

        // PutAway normally tries any chest in the settlement. It may only
        // run with a load when its first choice is still the starter basket.
        long checkPantryRoute;
        bool HoldPantry(OrderNote note)
        {
            if (recovery is not {Ending:true} r || r.Close!=null) return false;
            if (note.Duty!="cook" || !note.Gathers || !note.Places.TryGetValue("store",out var at) ||
                Carrier()?.Inventory is not { } pack) return true;
            if (pack.All(s=>s.Empty)) return false;
            var target=Block(at);
            if (r.Skipped.Contains(target) && World.ElapsedMilliseconds>=checkPantryRoute)
            {
                checkPantryRoute=World.ElapsedMilliseconds+30000;
                r.Skipped.Remove(target);
            }
            var village=OurVillage;
            var owner=Founder.Beside(this,Attributes.GetString(Key+"owner"));
            if (owner!=null && village!=null && !r.Skipped.Contains(target) &&
                (r.Chest==null || r.Chest.Equals(target)) &&
                village.PantryRoom(this,owner,at,note.Ticket,out _,returning:true) &&
                pack.Where(s=>!s.Empty).All(s=>(SmithCode(s)==Read("firstFoodGood") || SmithCode(s)==Meal.Rot) &&
                    Shelf(note,target,owner,-1,s)!=null)) return false;
            Halt();
            Write("activity",CheckFood);
            return true;
        }

        internal bool ReadyForFoodTrip()
        {
            double h=World.Calendar.TotalHours,day=World.Calendar.HoursPerDay;
            return !OnBreak && !Afraid && CannotStart("cook")==null && !Tired("cook") &&
                !Attributes.HasAttribute(Key+"slept") && Rest.Night(h,day,out _)<0 && Rest.Night(h+Quiet,day,out _)<0;
        }
    }
}
