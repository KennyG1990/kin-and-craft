using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #187, #189. Short work beside the orders of a trade: a villager brings what they need from the store of somebody
    // else, or splits logs. They always carry something from one chest to another.
    public partial class Resident
    {
        sealed class SideJob : TradeBatch
        {
            internal Job Job;
            internal Dictionary<string,BlockPos> Places;
            internal Parcel[] Goods; // What they carry, or came for.
            internal string Whose; // Null when they split logs.
            internal string Makes; // #302. What they make of the goods.
            internal BlockPos Onto; // #360. Where they go on after a break, when nobody can stand beside the first place any more.
            internal int Hops; // #318. How many places they went on to.
            internal Vintagestory.API.Common.Entities.Entity Beast; // #365. What they are after, since when, and when they last turned to it.
            internal long Hunts, Turned; internal bool Lost; // It got away, or somebody else took it.
            internal bool Catches => Whose==VillageSample.Shelf.Wild;
            internal bool Stalks => Whose is VillageSample.Shelf.Game or VillageSample.Shelf.Stock; internal bool Slaughters => Whose==VillageSample.Shelf.Stock; // #205. The butcher and an animal of the pen.
            internal bool Fishes => Whose==VillageSample.Shelf.Pond; // #703
            internal bool Slain; internal string Name; // #203. They hunt it, and it is dead.
            internal bool Hung; // #483. The pot was over the fire already.
            internal int Cuts; // #320. How many blocks they have dug.
            internal HashSet<(int X,int Z)> Spoken; // Where nobody digs.
            internal string List => string.Join(" and ",Goods.Select(g=>g.ToString()));
        }
        SideJob aside;

        // A smith has their tools in the other pockets.
        static IEnumerable<ItemSlot> Pockets(IInventory pack,string duty) => duty=="smith" ? pack.Take(3) : pack;
        internal int Leftovers(string duty) => Carrier()?.Inventory is { } pack ? Pockets(pack,duty).Count(s=>!s.Empty) : 0;
        internal bool OnlyTimberLeft(string duty) => Carrier()?.Inventory is { } pack && Pockets(pack,duty).Where(s=>!s.Empty).All(s=>Plain(s) is { } code && CampStorage.IsTimber(code));
        internal CollectibleObject FirstLeft(string duty) => Carrier()?.Inventory is { } pack ? Pockets(pack,duty).FirstOrDefault(s=>!s.Empty)?.Itemstack.Collectible : null;
        internal int FreePockets(string duty) => Carrier()?.Inventory is { } pack && Pockets(pack,duty).All(s=>s.Empty) ? Pockets(pack,duty).Count() : 0;

        internal bool Told; // #482. A player gives them this order just now, and a potter who is asked makes a bowl.
        // What one order of this trade needs from its chests now.
        internal Trade Needs(string duty) => duty=="smith" ? Equipped(Carrier()?.Inventory,Asked==0 && !Told ? OurVillage?.Forges : null) : duty=="potter" && Asked==0 && !Told ? (OurVillage?.LacksPot==true ? Pottery.Pot : OurVillage?.FirebrickBatchFor(this) is >0 and var bricks ? Firebricks.KilnTrade(bricks) : Trade.All[duty]) : Trade.All[duty];
        internal static Stock[] Contents(IEnumerable<ItemSlot> chest) => chest.Select(Stocked).ToArray();

        // Places that nobody who works in this village can walk to are of no use.
        internal System.Func<Site,bool> Walkable(IPlayer owner,Site centre)
        {
            var floor=SurveyFloor(owner,centre);
            return at=>BlockFacing.HORIZONTALS.Any(d=>floor.ContainsKey(Block(at).AddCopy(d)));
        }

        // How much of this somebody is on their way for.
        internal int Promised(Site from,string code) => OpenOrder is {Carries: { } goods,Stage: "fetch"} note && note.Places["from"]==from ?
            goods.Where(g=>g.Code==code).Sum(g=>g.Count) : 0;
        internal bool Uses(Site at) => HeldPlaces().Contains(Block(at));

        internal void StartErrand(string duty,IPlayer owner,Errand errand) =>
            StartAside(Society.Actions.FetchJob(duty,NewTicket()),owner,new() {["from"]=Block(errand.From),["store"]=Block(errand.To)},errand.Goods,errand.Owner);

        static string NewTicket() => Guid.NewGuid().ToString("N");

        void StartAside(Job job,IPlayer owner,Dictionary<string,BlockPos> places,Parcel[] goods,string whose,string makes=null,bool loaded=false)
        {
            string duty=job.Duty;
            if (CannotStart(duty) is { } busy) throw new InvalidOperationException(busy);
            if (FreePockets(duty)==0 && !loaded) throw new InvalidOperationException("Need free pack slots");
            GetUp();
            var batch=new SideJob {Job=job,Ticket=job.Id,Stage=job.First,Slots=Array.Empty<int>(),Pack=Carrier().Inventory,
                Places=places,Goods=goods,Whose=whose,Makes=makes};
            // Their own chest. Somebody else goes on working at the one that they fetch from.
            AssignDuty(places["store"],owner,duty);
            aside=batch;
            Begin(batch,duty,owner,Going(batch));
        }

        void Begin(TradeBatch batch,string duty,IPlayer owner,string activity)
        {
            // It is no order of the trade. A glassmaker still knows where they broke the last bloomery.
            if (LastBloomery() is { } spent && Read("glassSite")==GlassLocation(spent,Read("glassOrder"))) Write("glassSite",GlassLocation(spent,batch.Ticket));
            Write(duty+"Order",batch.Ticket);
            Write("result","");
            Write(duty+"Problem","");
            Write("activity",activity);
            BeginExecution(duty,batch.Ticket,owner.PlayerUID);
            KeepOrder(duty);
        }

        string Shop(SideJob b) => VillageSample.Shelf.ShopName(b.Whose, GetName());
        string Going(SideJob b) => b.Stage switch
        {
            "fetch" or "take_logs" => $"Getting {b.List} from {Shop(b)}",
            "split" => "Splitting logs",
            "gather" => Gathered(b).Doing,
            "catch" => $"Catching a {b.Goods[0].Name}",
            "take_tool" => "Taking a pickaxe",
            "take_spear" => b.Slaughters ? "Taking a knife" : "Taking a spear",
            "take_net" => "Taking the dip net",
            "fish" => b.Goods[0].Count==0 ? "Clearing the gate of our pond" : "Fishing in our pond",
            "stow" or "deposit" when b.Fishes => b.Goods.All(g=>g.Count==0 || Netting.Is(g.Code)) && b.Hops==0 ? "Coming back from our pond" : "Bringing home the fish",
            "hunt" => (b.Slain ? "Cutting up a " : b.Slaughters ? "Slaughtering a " : "Hunting a ")+b.Goods[0].Name,
            "stow" when b.Stalks => "Bringing home the meat",
            "dig" when b.Whose == VillageSample.Shelf.Furnace => "Taking down the old furnace",
            "dig" => "Digging in the mine",
            "stow" => "Putting the pickaxe back",
            "take_goods" => $"Getting {b.List}",
            "make" => b.Makes==Grove ? "Planting trees" : b.Makes==SpareChest ? "Making another chest" : b.Makes==Coal.Order ? "Working at the charcoal pit" : b.Makes==StonePath ? "Laying a stone path" : b.Makes==Glazing.Work ? "Putting glass into our windows" : b.Makes==Garden.Work ? "Working in the garden" : b.Makes==Campfire.Order ? "Lighting the fire" : b.Makes==Bread.Water ? "Fetching water" : Bread.Flour(b.Makes) ? "Grinding "+Bread.Kind(b.Makes) : b.Makes==Firebricks.PowderFlint ? "Grinding calcined flint" : b.Makes==Firebricks.CalcinedFlint ? "Calcining flint" : b.Makes==Stew.Recipe ? "Cooking a stew" : b.Makes==Stew.Porridge ? "Cooking porridge" : Meat.Roasted(b.Makes) ? "Roasting "+Meat.Kind(b.Makes) : "Making "+Thing(NameOf(b.Makes)),
            _ => b.Lost ? $"Coming home without {(b.Catches || b.Stalks ? "the " : "")}{b.Name ?? b.Goods.FirstOrDefault()?.Name ?? "meat"}" : b.Catches ? $"Carrying a {b.Goods[0].Name} {(Pack.Pup(b.Goods[0].Code) ? "home" : "to the pen")}" : b.Whose==VillageSample.Shelf.Hay ? "Filling the trough" : b.Makes==Grove ? "Coming back from the new trees" : b.Makes==SpareChest ? "Coming back from the new chest" : b.Makes==StonePath ? "Coming back from the new path" : b.Makes==Glazing.Work ? "Coming back from the windows" : b.Makes==Garden.Work ? "Coming back from the garden" : b.Makes==Campfire.Order ? "Coming back from the fire" : b.Goods.Length==0 ? "Coming back from the mine" : b.Whose==null ? $"Storing {b.List}" : b.Stalks ? $"Bringing home {b.List}" : $"Bringing {b.List} from {Shop(b)}"
        };

        // Why there is nothing to carry any more, or null. Nobody can tell while the chest is open or out of sight.
        string NothingLeft(OrderNote note,IPlayer owner) => note.Mines || note.Fishes ? null :
            note.Stalks ? Carrier()?.Inventory.Any(s=>!s.Empty)==true || NextBeast(note.Slaughters,owner)!=null ? null : note.Slaughters ? "Our animals can spare none any more" : "No animal is left that I could hunt" :
            note.Catches ? HasBeast || OurVillage?.Quarry(this,owner,Block(note.Places["store"]),note.Carries[0].Code)!=null ? null : $"The {note.Carries[0].Name} got away" : note.Gathers ?
            OurVillage?.Shunned(note.Places["patch"].X,note.Places["patch"].Z)==true ? "It is not safe there" :
            note.Whose==VillageSample.Shelf.Oven ? Leftover(World,Block(note.Places["patch"]))!=null ? null : "Somebody else emptied the oven" : // #622
            note.Whose==VillageSample.Shelf.Furnace ? Remains(World,Block(note.Places["patch"]))!=null ? null : "Somebody else took the old furnace down" : // #673
            note.Whose==VillageSample.Shelf.Loose ? OurVillage?.Idle(note.Places["patch"],this)==true ? null : "Somebody still needs that chest" :
            note.Carries[0].Code=="game:"+Coal.Good ? OurVillage?.CoalNext==Coal.Next.Open ? null : "Somebody else took the charcoal" : // #638
            note.Carries[0].Code==Codes.Full(Find.Bedding) ? OurVillage?.LeftBehind(note.Places["patch"])==true ? null : "Somebody else took the old bed" :
            OurVillage?.Onward(this,owner,Codes.Short(note.Carries[0].Code),note.Places["patch"])==null ? $"Somebody else took the {note.Carries[0].Name}" : null :
            FreeProduction && ProductionParcel(note.Makes,note.Whose,note.Carries) ? null :
            Storehouse(World,Block(note.Places[note.Job.Operations[0].site]),owner) is { } chest &&
            (!chest.Any(s=>!s.Empty && note.Carries.Any(g=>g.Code==SmithCode(s))) ? note.Carries[0] : TooFew(note.Makes,note.Carries,chest)) is { } taken ? $"Somebody else took the {taken.Name}" : null;

        // #534. What is not there any more to make this even once, or null. With only a part of it nobody can begin.
        static Parcel TooFew(string makes,Parcel[] goods,IEnumerable<ItemSlot> chest) =>
            (makes==null ? null : Handwork.With(makes,goods.GroupBy(g=>Codes.Short(g.Code)).ToDictionary(g=>g.Key,g=>g.Sum(p=>p.Count))))?.From is not { } from ? null :
            goods.FirstOrDefault(g=>chest.Where(s=>!s.Empty && SmithCode(s)==g.Code).Sum(s=>s.StackSize)<from.Where(f=>Codes.Full(f.Code)==g.Code).Sum(f=>f.Count));

        void SideTick(float dt)
        {
            string duty=Read("job");
            try
            {
                var a=action;
                var b=aside;
                VerifyCook(InVillageWorld() && a!=null && b!=null && b.Ticket==Read(duty+"Order") && a.Identity==Read("identity") &&
                    a.WorldId==World.SavegameIdentifier && ReferenceEquals(World.GetEntityById(EntityId),this) && ReferenceEquals(b.Pack,Carrier().Inventory),
                    "Inspect interrupted side job");
                var owner=Founder.Beside(this,a.Owner);
                VerifyCook(HasPermit(OurVillage?.Permit(this,a.Owner,duty)),"Work agreement ended");
                if (a.Intent==null)
                {
                    if (a.Choice==null)
                    {
                        SurveyTrade(a,owner,Society.Actions.SitesOf(b.Job),name=>b.Places[name]);
                        a.Choice=Task.Run(()=>a.Engine.NextOf(b.Job,b.Stage));
                        return;
                    }
                    if (!AcceptChoice(a)) return;
                    a.Site=a.Intent.Target=="bed" ? AssignedBed(a) : a.Intent.Target=="patch" && b.Onto!=null ? b.Onto : b.Places[a.Intent.Target];
                    a.Gate=null;
                    a.Surveyed=false;
                    a.Crossings=0;
                    a.Face=null;
                    a.Returning=a.Intent.Offer.Verb!="walk" && !(a.Intent.Target=="bed" ? BesideBed(a.Site) : Footing(Pos.AsBlockPos) && AtWork(a.Site));
                    b.Last=0;
                }
                string verb=a.Intent.Offer.Verb;
                a.Time+=dt*Pace(a);
                if (BedStep(a,owner,dt)) return;
                bool after=(b.Catches || b.Stalks) && a.Intent.Target=="patch";
                if (after) Follow(a,b,owner);
                if (after && b.Lost)
                {
                    // They go home without one, and the order is over there.
                    Halt();
                    gaveUpHunt=World.ElapsedMilliseconds;
                    if (a.Time<1.5f) return;
                    a.Ticks=Math.Max(1,(int)(a.Time*4));
                    if (verb!="walk") { VerifyCook(verb==b.Stage,"Unexpected step at "+a.Intent.Target); b.Stage=Society.Actions.OutputOf(b.Job,verb); }
                    Acknowledge(true,false);
                    return;
                }
                VerifyCook(a.Time<300 && MayHandle(World,a.Site,owner),"Check "+a.Intent.Target);
                Write("activity",Going(b));
                if (verb=="walk" || a.Returning)
                {
                    if (PassageStep(a,owner,dt)) return;
                    if (!Footing(Pos.AsBlockPos) || !(after ? b.Stalks ? AtPrey(b) : Beside(b) : AtWork(a.Site))) { b.Last=0; Approach(a.Site,dt); return; }
                    Halt();
                    if (b.Last==0) b.Last=a.Time;
                    if (a.Time-(after ? 0 : b.Last)>=.25f) Arrive(a,b); // It walks on, so they do not wait long. The simulation counts a quarter of a second.
                    return;
                }
                VerifyCook(verb==b.Stage,"Unexpected step at "+a.Intent.Target);
                if (after && !(Footing(Pos.AsBlockPos) && (b.Stalks ? AtPrey(b) : Beside(b)))) { a.Returning=true; b.Last=0; return; } // It walked on.
                if (!after && Pushed(a,Footing(Pos.AsBlockPos) && AtWork(a.Site),b)) return;
                Pos.Yaw=(float)Math.Atan2(a.Site.X+.5-Pos.X,a.Site.Z+.5-Pos.Z);
                if (a.Time<1.5f+(verb=="split" ? .5f*b.Goods.Sum(g=>g.Count) : verb=="make" && b.Makes is not (StonePath or Garden.Work or Coal.Order or Glazing.Work) ? Math.Min(20,.25f*b.Goods.Sum(g=>g.Count)) : 0)) return;
                bool done=verb=="deposit";
                bool specific=false, complete=false;
                TrySpecificSide(a,b,owner,ref specific,ref complete);
                if (specific)
                {
                    KeepOrder(duty);
                    if (!complete) return;
                }
                else if (verb=="catch")
                {
                    if (a.Time-b.Last<Grab) return;
                    b.Last=a.Time;
                    if (!Snatch(a,b)) return;
                }
                else if (verb=="gather")
                {
                    if (a.Time-b.Last<Gathered(b).Each) return;
                    b.Last=a.Time;
                    bool handled=false, enough=false;
                    TrySpecificGather(a,b,owner,ref handled,ref enough);
                    if (!handled) enough=Gathered(b)==Find.Coals ? DigOut(a,b,owner) : b.Whose==VillageSample.Shelf.Oven ? Empty(a,b) : b.Whose==VillageSample.Shelf.Furnace ? TakeDown(a,b,owner) : b.Whose==VillageSample.Shelf.Loose ? TakeChest(a,b,owner) : Take(a,b,owner);
                    KeepOrder(duty);
                    if (!enough) return;
                }
                else if (verb=="dig")
                {
                    if (a.Time-b.Last<Blow) return;
                    b.Last=a.Time;
                    bool enough=Dig(a,b,owner);
                    KeepOrder(duty);
                    if (!enough) return;
                }
                else if (verb=="fish") // #703
                {
                    if (a.Time-b.Last<Netting.Each) return;
                    b.Last=a.Time;
                    bool enough=Dip(a,b);
                    KeepOrder(duty);
                    if (!enough) return;
                    Write("ambient","");
                }
                else if (verb=="take_tool") Equip(a,b,owner,duty);
                else if (verb is "take_spear" or "take_net") TakeArms(a,b,owner,duty);
                else if (verb=="hunt") { if (!Bring(a,b)) return; }
                else if (verb=="stow") PutBack(a,b,owner);
                else if (verb=="split") Split(a,b,owner);
                else if (verb=="make" && b.Makes==Grove) Plant(a,b,owner); // #410
                else if (verb=="make" && b.Makes==SpareChest) { if (!SetChest(a,b,owner)) return; } // #513
                else if (verb=="make" && b.Makes is StonePath or Garden.Work or Glazing.Work) // #439, #486, #661
                {
                    bool enough=b.Makes==StonePath ? Lay(a,b,owner) : b.Makes==Glazing.Work ? Glaze(a,b,owner) : Cultivate(a,b,owner);
                    KeepOrder(duty);
                    if (!enough) return;
                }
                else if (verb=="make" && (Meat.Roasted(b.Makes) || Stew.Cooks(b.Makes))) { if (!Roast(a,b,owner)) return; } // #477
                else if (verb=="make" && b.Makes==Coal.Order) // #638
                {
                    if (a.Time-b.Last<1.5f) return;
                    b.Last=a.Time;
                    bool enough=Stoke(a,b,owner);
                    KeepOrder(duty);
                    if (!enough) return;
                }
                else if (verb=="make" && b.Makes==Bread.Water) Fill(b,a.Site); // #622
                else if (verb=="make" && (Bread.Flour(b.Makes) || b.Makes==Firebricks.PowderFlint))
                {
                    if (a.Time-b.Last<Bread.Turn) return;
                    b.Last=a.Time;
                    bool enough=Mill(b,a.Site);
                    KeepOrder(duty);
                    if (!enough) return;
                }
                else if (verb=="make" && b.Makes==Firebricks.CalcinedFlint) { if (!Calcine(a,b,owner)) return; }
                else if (verb=="make" && b.Makes==Campfire.Order) { if (!Light(a,b,owner)) return; } // #506
                else if (verb=="make") { if (!Produce(a,b,owner)) return; }
                else if (b.Catches) { Write("unsettled",a.Intent.Token); b.Lost|=!HasBeast; if (!b.Lost) LetOut(a.Site); }
                else
                {
                    bool handled = false;
                    if (done) BeforeSideDeposit(a, b, owner, duty, ref handled);
                    if (!handled) Carry(a, b, owner, duty, !done);
                }
                a.Ticks=Math.Max(1,(int)(a.Time*4));
                if (done)
                {
                    aside=null;
                    Write("job","done");
                    Write("activity",b.Fishes ? b.Goods.Length==0 ? "Looked after our fishpond" : $"Brought home {b.List}" : b.Stalks ? b.Lost ? $"The {b.Name ?? "animal"} got away" : $"Brought home {b.List}" : b.Lost ? b.Catches ? $"The {b.Goods[0].Name} got away" : TookIt+b.Goods[0].Name : b.Catches ? $"Looking at our {b.Goods[0].Name}" : b.Whose==VillageSample.Shelf.Hay ? "The animals have food" : b.Makes==Grove ? "Planted new trees" : b.Makes==SpareChest ? "Put up another chest" : b.Makes==StonePath ? "Laid stones on our path" : b.Makes==Glazing.Work ? "Our windows have glass" : b.Makes==Garden.Work ? "Sowed our garden" : b.Makes==Campfire.Order ? "Lit our fire" : b.Makes==Coal.Order ? "Worked at the charcoal pit" : b.Goods.Length==0 ? b.Whose==VillageSample.Shelf.Furnace ? "Took down the old furnace" : "Nothing was left in the mine" : b.Whose==null ? $"Stored {b.List}" : $"Fetched {b.List} from {Shop(b)}");
                    Write("memory",b.Fishes ? b.Goods.Length==0 ? "I looked after our fishpond." : $"I caught fish in our pond, and brought home {b.List}." : b.Stalks ? b.Lost ? $"A {b.Name ?? "wild animal"} got away from me." : (b.Slaughters ? $"I slaughtered a {b.Name ?? "young animal"}, and put away {b.List}." : $"I went hunting, and brought home {b.List}.") : b.Makes==Stew.Recipe ? "I made a stew over our fire." : b.Makes==Stew.Porridge ? "I made porridge over our fire." : Meat.Roasted(b.Makes) ? $"I roasted {b.List} over our fire." : b.Lost ? b.Catches ? $"A {b.Goods[0].Name} got away from me." : $"I went for {b.Goods[0].Name}, and somebody else had taken them." : b.Catches ? Pack.Pup(b.Goods[0].Code) ? $"I took in a {b.Goods[0].Name}. It will watch over us." : $"I caught a {b.Goods[0].Name} for our pen." : b.Whose==VillageSample.Shelf.Hay ? "I gave our animals something to eat." : b.Makes==Grove ? "I planted new trees." : b.Makes==SpareChest ? "Our chests were full, so I made another one." : b.Makes==StonePath ? "I laid stones on our path." : b.Makes==Glazing.Work ? "I put glass into our windows." : b.Makes==Garden.Work ? "I sowed vegetables in our garden." : b.Makes==Bread.Water ? "I fetched water for the dough." : Bread.Flour(b.Makes) ? $"I ground {b.List} for our bread." : b.Makes==Firebricks.PowderFlint ? $"I ground {b.List} into powdered flint." : b.Makes==Firebricks.CalcinedFlint ? $"I calcined flint over charcoal." : b.Makes==Campfire.Order ? "I lit our fire for the evening." : b.Makes==Coal.Order ? "I worked at our charcoal pit." : b.Goods.Length==0 ? b.Whose==VillageSample.Shelf.Furnace ? "I took down an unused furnace." : "Our mine was worked out." : b.Whose==VillageSample.Shelf.Furnace ? $"I emptied the old furnace and brought {b.List} back." : b.Job.Procedure=="mining" ? $"I dug out {b.List} in our mine." : b.Places.ContainsKey("patch") ? $"I {Gathered(b).Did} {b.List}{(Gathered(b)==Find.Straw ? " for our next house" : "")}." : b.Makes!=null ? $"I made {b.List} for our next house." : b.Whose==null ? $"I split logs and stored {b.List}." : $"I fetched {b.List} from {Shop(b)}.");
                }
                else b.Stage=Society.Actions.OutputOf(b.Job,verb);
                if (done && ReedWork.Order(b.Ticket)) RememberBasket();
                Acknowledge(true,done);
            }
            catch (Exception ex)
            {
                if (!Usual(ex.Message)) World.Logger.Warning("Side job stopped: {0}",ex.ToString());
                if (aside?.Catches==true || aside?.Stalks==true || aside?.Fishes==true) gaveUpHunt=World.ElapsedMilliseconds;
                StopForReview(ex.Message);
                Write(duty+"Problem",ex.Message);
            }
        }

        partial void BeforeSideDeposit(Execution a, SideJob b, IPlayer owner, string duty, ref bool handled);
        partial void TrySpecificGather(Execution a, SideJob b, IPlayer owner, ref bool handled, ref bool enough);
        partial void TrySpecificSide(Execution a, SideJob b, IPlayer owner, ref bool specific, ref bool complete);

        // #909. Somebody broke it while they were on their way. Land that is not loaded says nothing about it.
        bool ChestGone(BlockPos at) => World.BlockAccessor.GetChunkAtBlockPos(at)!=null && World.BlockAccessor.GetBlockEntity(at) is not IBlockEntityContainer;
        const string NotThere=" is gone";

        // Between one chest and the pack. They take what is there, up to what they came for.
        void Carry(Execution a,SideJob b,IPlayer owner,string duty,bool take)
        {
            var at=a.Site;
            var chest=(take ? Storehouse(World,at,owner) : Takes(World,at,owner)) ??
                throw new InvalidOperationException(ChestGone(at) ? $"The chest at {Membership.DisplayLocation(World,at)}{NotThere}" : $"I cannot {(b.Whose==VillageSample.Shelf.Hay && !take ? "get to the trough" : "open the chest")} at {Membership.DisplayLocation(World,at)}");
            if (take && FreeProduction && ProductionParcel(b.Makes,b.Whose,b.Goods)) chest=b.Inputs=(InventoryGeneric)Ingredients(b.Goods);
            var room=Trough(World,at,owner)==chest ? chest.Take(1).ToArray() : chest.ToArray(); // #366. The food in a trough lies in its first slot.
            var pockets=(b.Places.ContainsKey("patch") ? Bag(b) : Pockets(b.Pack,duty)).ToArray();
            bool Has(ItemSlot s,Parcel g) => !s.Empty && SmithCode(s)==g.Code && Stocked(s).Holds==g.Holds;
            if (take)
            {
                VerifyCook(b.Makes==SpareChest || pockets.All(s=>s.Empty),"Empty the pack first");
                VerifyCook(b.Goods.Any(g=>chest.Any(s=>Has(s,g))),b.Goods[0].NoneLeft(Shop(b)));
                var few=TooFew(b.Makes,b.Goods,chest);
                VerifyCook(few==null,few?.NotEnough(Shop(b)) ?? "");
            }
            Write("unsettled",a.Intent.Token);
            if (take)
            {
                foreach (var good in b.Goods)
                {
                    int left=good.Count;
                    // The least worn tool, and otherwise the small rests first.
                    foreach (var from in chest.Where(s=>Has(s,good)).OrderByDescending(s=>Stocked(s).Left).ThenBy(s=>s.StackSize).ToArray())
                        foreach (var to in pockets.Where(s=>Has(s,good)).Concat(pockets.Where(s=>s.Empty)).ToArray())
                            if (left>0 && !from.Empty) left-=from.TryPutInto(World,to,Math.Min(left,from.StackSize));
                }
                b.Goods=b.Goods.Select(g=>g with {Count=pockets.Where(s=>Has(s,g)).Sum(s=>s.StackSize)}).Where(g=>g.Count>0).ToArray();
            }
            else
            {
                if (b.Makes==Garden.Work && b.Inputs!=null)
                    foreach (var from in pockets.Where(s=>!s.Empty && (Plain(s)?.StartsWith("seeds-",StringComparison.Ordinal)==true || Plain(s)==Garden.Tool)))
                    {
                        from.Itemstack=null;
                        from.MarkDirty();
                    }
                foreach (var from in pockets.Where(s=>!s.Empty))
                    foreach (var to in room.Where(s=>!s.Empty && s.CanTakeFrom(from)).OrderByDescending(s=>s.StackSize).Concat(room.Where(s=>s.Empty)).ToArray())
                        if (!from.Empty) from.TryPutInto(World,to,from.StackSize);
            }
            // A trough holds for the animals what the slot says that was changed last. After an empty one nobody would eat from it.
            foreach (var slot in b.Pack.Concat(room)) slot.MarkDirty();
            Carrier().storeInv();
            World.BlockAccessor.GetBlockEntity(at).MarkDirty(true);
            VerifyCook(take || pockets.All(s=>s.Empty),$"The {(b.Whose==VillageSample.Shelf.Hay ? "trough" : "chest")} at {Membership.DisplayLocation(World,at)} is full");
        }
    }
}
