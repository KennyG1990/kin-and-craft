using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #163. The builder's work. What stands in the world is what is done, so nothing about single pieces is saved.
    public partial class Resident
    {
        sealed class BuilderBatch : TradeBatch
        {
            internal BlockPos SupplyPos, SitePos;
            internal Load Palette; // Transient choices, never inventory. Rebuilt after loading a save.
            internal bool AtFront; // Stand on the front itself if no side can be reached (#708).
            internal string House;
            internal Cell? Exit; // Where they started. They can always get back to it.
            internal Construction.Move? Move;
            internal float Since, Spent; // On this piece, and on all before it.
            internal long Again; // They do not look for the next piece before that. A look costs a lot. (#349)
            internal int Missed, Left, Put; // Tries for this piece, pieces that do not stand yet, and what they put down of this load.
            internal Task<(int[] Order,Piece Off)> Rethought; // Another order for the rest, when they cannot go on with this one. Off: what has to go for that first.
            internal Piece Reopen; // #885. This part came too early and closes in another one.
            internal bool Another; // They have another order now, and may have to fetch something else for it.
            internal bool Tired, Raised, Clearing, Resumed; // Resumed: after a break nobody knows how much of this load stands already.
            // Raised: something that a house cannot do without came with this load. Clearing: nothing is left to build.
            internal int Taken; // Blocks to stand on that they took away.
            internal string Laden; // #559. Site + foothold signature when they took this load. Null when somebody else was building too, and the load counts on them.
            internal readonly HashSet<Cell> Vain=new(); // The parts that they found no way to since then.
            internal readonly Queue<Cell> Unbury=new(); // #829. Higher footholds to peel before reaching a buried block.
            internal (int Put,int Times) Turned; // #349. How often somebody closed their way since they last put something in.
            internal string Trade; // #202. They furnish a room for this trade of theirs. Null when a builder builds.
            internal Task<(Placed[] Layout,string Problem)> Thought;
            internal readonly List<Site> Full=new(); // #411. Chests that had no room for the rest of this load.
            internal string Helper; // #349. They help the builder of this house, and this is their own trade.
            internal bool OnTheSide => Trade!=null || Helper!=null;
            internal string Duty => Trade ?? Helper ?? "builder";
            internal Job Job => Helper!=null ? Society.Actions.HelpJob(Helper,Ticket) : Trade==null ? Society.Actions.JobOf("builder",Ticket) : Society.Actions.FurnishJob(Trade,Ticket);
            // Every piece is a step further, so they try again as often after each.
            internal override string Step => OrderNote.StepOf(Stage,Left,0);
        }
        BuilderBatch builderBatch;

        internal static string Plain(ItemSlot slot) => slot.Empty ? null : Plain(slot.Itemstack.Collectible.Code);
        static string Plain(AssetLocation code) => code?.Domain=="game" ? code.Path : code?.ToString() is { } own && Material.Ours(own) ? own : null;

        // Whether something stands in this cell of a building. Grass, flowers, snow and a torch on a wall give way to it.
        internal static bool Built(IBlockAccessor map,BlockPos p)
        {
            var block=map.GetBlock(p);
            return block.Id!=0 && block.Replaceable<6000 && !block.IsLiquid() && !Weed(block) && !Hung(block);
        }
        internal static Piece[] Missing(IWorldAccessor world,Building house,Plan plan)
        {
            if (house.Quit) return Array.Empty<Piece>();
            var at=new BlockPos(house.At.Dimension);
            // Land that is not loaded looks like air. There nothing is gone yet.
            bool Still(Piece p) => world.BlockAccessor.GetChunkAtBlockPos(at.Set(p.At.X,p.At.Y,p.At.Z))==null || Stands(world.BlockAccessor.GetBlock(at),p.Look);
            bool keepGlass=Glasshouse.Is(house.Plan);
            // #454. First the whole floor goes, and then comes the earth.
            if (house.Razes)
            {
                bool floor=plan.Pieces.Any(p=>p.Goes && Growth.Boards(p.Look) && Still(p));
                return house.InOrder(plan).Where(p=>p.Goes ? Still(p) : !floor && !Built(world.BlockAccessor,at.Set(p.At.X,p.At.Y,p.At.Z))).ToArray();
            }
            return house.InOrder(plan).Where(p=>p.Goes ? Still(p) : p.Ground ? !house.Evened && p.Digs==Earth(world.BlockAccessor.GetBlock(at.Set(p.At.X,p.At.Y,p.At.Z))) && (p.Digs || !Built(world.BlockAccessor,at)) :
                p.Floor ? Bare(world.BlockAccessor,at.Set(p.At.X,p.At.Y,p.At.Z)) : !Stands(world.BlockAccessor.GetBlock(at.Set(p.At.X,p.At.Y,p.At.Z)),p.Role,keepGlass) && !(p.Role=="bars" && Hangs(p)) && !(p.Role=="gate" && Drawn(p))).ToArray();
            // #872. Somebody has put a draw gate into the place of this one. It is empty there while that gate is up.
            bool Drawn(Piece p) => GateWinch.All(world.Api).Any(w=>w.Pos.dimension==house.At.Dimension && w.Middle is { } gate && Math.Abs(p.At.Y-gate.Y)<=1.5 && w.Below(at.Set(p.At.X,p.At.Y,p.At.Z)));
            // #627. The gate is up most of the day, and then its bars hang above the places where somebody put them.
            bool Hangs(Piece p)
            {
                var column=plan.Pieces.Where(o=>o.Role=="bars" && o.At.X==p.At.X && o.At.Z==p.At.Z).ToArray();
                int low=column.Min(o=>o.At.Y);
                string State(int y) => world.BlockAccessor.GetBlock(at.Set(p.At.X,y,p.At.Z)) is BlockGateBars bars ? bars.Variant["state"] : null;
                // #664. One that lacks a bar comes down on its winch. Nobody puts anything below it until then.
                return DrawGate.Hangs(low,column.Length,State) || DrawGate.Partly(low,column.Length,State) && plan.Pieces.Any(o=>o.Role=="winch" && Stands(world.BlockAccessor.GetBlock(at.Set(o.At.X,o.At.Y,o.At.Z)),o.Role));
            }
        }

        // #237. Ground that nobody made and that somebody digs out with a shovel. Rock stays as it is.
        static readonly HashSet<string> earth=new() {"soil","forestfloor","gravel","dirtygravel","muddygravel","sludgygravel","sand","sandwavy","peat","rawclay","creativegrass"};
        internal static bool Earth(Block block) => block.Code?.Domain=="game" && earth.Contains(block.FirstCodePart());
        // What comes out of this fills a hollow and stays there.
        internal static bool Soil(Block block) => block.Code?.Domain=="game" && block.FirstCodePart() is "soil" or "forestfloor";
        // Whether a floor can still be laid here. Under furniture it stays as it is.
        static bool Bare(IBlockAccessor map,BlockPos p)
        {
            var block=map.GetBlock(p);
            return (!Built(map,p) || Earth(block)) && !Built(map,p.UpCopy());
        }
        // The cells of a part that have to be empty before it comes.
        static IEnumerable<Cell> Room(Piece piece) => piece.Floor || piece.Clears ? Array.Empty<Cell>() : piece.Takes();
        // What comes out of the ground there, and whether it still goes into their pack.
        ItemStack[] Earth(BlockPos p,IPlayer owner) => World.BlockAccessor.GetBlock(p) is {Id: >0} block ? block.GetDrops(World,p,owner) ?? Array.Empty<ItemStack>() : Array.Empty<ItemStack>();
        bool Holds(IInventory pack,ItemStack[] more) => more.All(m=>pack.Any(s=>s.Empty || s.Itemstack.Equals(World,m,GlobalConstants.IgnoredStackAttributes) && s.StackSize+m.StackSize<=m.Collectible.MaxStackSize));
        // A wall may be of any firm block that somebody builds with. A greenhouse pane always needs real glass (#581).
        internal static bool Stands(Block block,string role,bool keepGlass=false) => block.Id!=0 && (keepGlass && Material.Pane(role) ?
            Glasshouse.AllowsBlock(block.SideSolid.All,block.BlockMaterial==EnumBlockMaterial.Glass,Plain(block.Code),role,true) :
            Material.Stands(role,Plain(block.Code) ?? "") ||
            role is "wall" or "window" && block.SideSolid.All && block.BlockMaterial is EnumBlockMaterial.Stone or EnumBlockMaterial.Wood or
                EnumBlockMaterial.Brick or EnumBlockMaterial.Ceramic or EnumBlockMaterial.Glass or EnumBlockMaterial.Metal);
        // Something else in the place of a part.
        static BlockPos InTheWay(IWorldAccessor world,Building house,IEnumerable<Piece> missing) => missing.SelectMany(Room).Except(missing.Where(p=>p.Clears).Select(p=>p.At))
            .Select(c=>new BlockPos(c.X,c.Y,c.Z,house.At.Dimension)).FirstOrDefault(p=>Built(world.BlockAccessor,p));

        // Not something with a life of its own, such as a painted or labelled block.
        static bool Ordinary(ItemSlot slot) => Plain(slot) is { } code && Material.Plainly(code,slot.Itemstack.Attributes?.Select(a=>a.Key) ?? Array.Empty<string>());
        static Dictionary<string,int> Contents(IInventory box) => box.Where(Ordinary).GroupBy(Plain).ToDictionary(g=>g.Key,g=>g.Sum(s=>s.StackSize));
        // Whether the rest of their load goes back into a chest that has no empty slot.
        bool TakesBack(IEnumerable<ItemSlot> box,IEnumerable<ItemSlot> load) => load.Where(s=>!s.Empty).GroupBy(Plain).All(g=>
            box.Where(s=>!s.Empty && s.CanTakeFrom(g.First())).Sum(s=>s.Itemstack.Collectible.MaxStackSize-s.StackSize)>=g.Sum(s=>s.StackSize));
        internal string NameOf(string code) => Recipes.Find(World,code) is { } what ? new ItemStack(what).GetName() : code;
        // Crates of different wood do not go into one slot.
        internal int StackOf(string code) => Material.Adorned(code) ? 1 : Recipes.Find(World,code)?.MaxStackSize ?? 1;

        // #302. What people can make of what grows. There are boards of old oak, and no such trees.
        internal bool Makes(string code,IReadOnlyDictionary<string,string[]> style) => Handwork.Of(code)!=null && Handwork.Suits(code,style) && Handwork.Rock(code)==null && (Handwork.Wood(code) is not { Length: >0 } wood || Grows(wood));
        internal bool Grows(string wood) => World.GetBlock(new AssetLocation("game",Handwork.Logs.Replace("*",wood)))!=null;

        // What somebody already has with them for this house does not have to be made or brought once more. (#349, #350)
        internal Load LoadFor(Building house,Plan plan,IInventory chest,bool helps=false) =>
            OurVillage is { CreativeConstruction:true } village ? village.Palette(house,plan) :
            LoadOf(house,plan,OurVillage?.Left(house,Contents(chest),this,(b,p,lies)=>LoadOf(b,p,lies,false)) ?? Contents(chest),helps);
        Load LoadOf(Building house,Plan plan,IReadOnlyDictionary<string,int> lies,bool helps)
        {
            var missing=Missing(World,house,plan);
            var crew=Crew(house.Id);
            var carried=crew.SelectMany(r=>r.Packed()).ToArray();
            int most=crew.Length>0 || OurVillage?.Many(house)==true ? Together.Lot : int.MaxValue;
            var stand=Steps(World,house,plan);
            var holds=FillOf(World.BlockAccessor,house.At.Dimension);
            int heldDue=Together.EffectiveStanding(house.Order,plan,missing,stand,holds)-stand.Length;
            Load Of(IReadOnlyDictionary<string,int> goods,int standing) => Together.Take(house,plan,missing,carried,standing+heldDue,goods,StackOf,
                missing.Count(p=>p.Digs && Soil(World.BlockAccessor.GetBlock(At(p.At)))),house.Land ? c=>Makes(c,plan.Style) : null,most,!helps);
            if (helps) return Of(lies,0);
            Construction work=null; Cell front=default;
            bool Comes(Cell c)
            {
                if (work==null) (work,front)=(new(FillOf(World.BlockAccessor,house.At.Dimension,house.Plan==PondPlan.Name),(fill,more,from)=>SiteWays(plan,fill,more,from)),At(OurVillage.Front(house,plan)));
                return work.Take(front,new[] {c},front)!=null;
            }
            Cell[] Unbury(Cell[] targets)
            {
                if (work==null) (work,front)=(new(FillOf(World.BlockAccessor,house.At.Dimension),(fill,more,from)=>SiteWays(plan,fill,more,from)),At(OurVillage.Front(house,plan)));
                return work.Unbury(front,stand,targets,front);
            }
            var standingSteps=stand.Select(c=>(c,Plain(World.BlockAccessor.GetBlock(At(c)).Code))).ToArray();
            var result=Load.OrSwap(lies,standingSteps,missing,Of,Comes,Unbury);
            if (crew.Length==0 && result.Goods.Count>0 && !Together.Actionable(house,plan,missing,stand,holds,result.Goods,result.Used) &&
                Load.Swap(standingSteps,missing,result.Goods,result.Used,_=>true)==null)
                return result with {Goods=new()};
            return result;
        }

        // #225. The blocks that they stand on, as long as they are there. What somebody else put there is not theirs.
        internal static Cell[] Steps(IWorldAccessor world,Building house,Plan plan) => (house.Steps ?? Array.Empty<int>()).Select(n=>Footholds.Place(plan,n))
            .Where(c=>Plain(world.BlockAccessor.GetBlock(new BlockPos(c.X,c.Y,c.Z,house.At.Dimension)).Code) is { } code && Material.Fits(Footholds.Role,code)).ToArray();

        // Those that they do not need any more.
        Cell[] Spare(Building house,Plan plan,Piece[] missing) => Steps(World,house,plan).Except(Footholds.Due(house.Order,plan,missing)).ToArray();

        // Where they may put a block to stand on: where nothing grows, and not on the land of somebody else.
        internal static System.Predicate<Cell> Clear(IWorldAccessor world,IBlockAccessor map,Site middle,IPlayer owner,int reach)
        {
            if (owner==null) return _=>false;
            int wide=reach+16;
            var around=new Cuboidi(middle.X-wide,0,middle.Z-wide,middle.X+wide,map.MapSizeY,middle.Z+wide);
            bool shared=world.Claims.All?.Any(c=>c.Areas?.Any(a=>a.Intersects(around))==true)==true ||
                world.Claims.TestAccess(owner,new BlockPos(middle.X,middle.Y,middle.Z,middle.Dimension),EnumBlockAccessFlags.BuildOrBreak)!=EnumWorldAccessResponse.Granted;
            return c=>new BlockPos(c.X,c.Y,c.Z,middle.Dimension) is var at && !Built(map,at) &&
                (!shared || world.Claims.TestAccess(owner,at,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted);
        }

        (TradeBatch,BlockPos,string) PlanBuilder(Trade trade,IPlayer owner,Site centre,Chosen chosen)
        {
            var service=OurVillage;
            var (house,plan)=service.HouseFor(this);
            var front=service.Front(house,plan);
            chosen["site"]=Spot(front);
            // #328. A camp has everything for its house in one chest. They dig first, and that takes nothing out of any chest. Without
            // this they took the closest one for that, and looked there for the walls ever after.
            if (service.Trunk is { } trunk && service.ChestAt(trunk,owner)!=null) chosen["supply"]=trunk;
            if (chosen.ContainsKey("supply") || service.CreativeConstruction) trade=trade.With(0,""); // It may be empty. The builder says what the house needs then.
            BuilderBatch batch=null;
            Search(trade,owner,centre,chosen,at=>
            {
                var chest=Block(at.Places["supply"]);
                if (Short(house,plan,chest,owner) is { } problem) throw new InvalidOperationException(problem);
                batch=new BuilderBatch {Stage="gather",Slots=at.Slots,SupplyPos=chest,SitePos=front,House=house.Id,Supply=Storehouse(World,chest,owner)};
            });
            service.Keep(house with {Person=Read("identity"),Evened=house.Evened || house.Ground!=null && !Missing(World,house,plan).Any(p=>p.Ground)});
            return (batch,front,$"Building the {plan.Name}.");
        }

        // Why they cannot take anything along for this building now, or null.
        internal string Short(Building house,Plan plan,BlockPos chest,IPlayer owner)
        {
            var missing=Missing(World,house,plan);
            if (InTheWay(World,house,missing) is { } p) return $"{new ItemStack(World.BlockAccessor.GetBlock(p)).GetName()} at {Membership.DisplayLocation(World,p)} is in the way of the {plan.Name}";
            var load=LoadFor(house,plan,Storehouse(World,chest,owner));
            return load.Goods.Count>0 || Spare(house,plan,missing).Length>0 || Load.Bare(house.Order,plan,missing,Steps(World,house,plan)) ? null :
                $"The {plan.Name} still needs {load.Wanting(NameOf)}. Put it into the chest at {Membership.DisplayLocation(World,chest)}";
        }

        BlockPos BuilderSite(BuilderBatch b,string target) => target switch
        {
            "supply" or "store" => b.SupplyPos,
            "site" => b.SitePos,
            _ => throw new InvalidOperationException("Unexpected builder target "+target)
        };

        void BuilderTick(float dt)
        {
            try
            {
                var a=action;
                var b=builderBatch;
                VerifyCook(InVillageWorld() && a!=null && b!=null && b.Ticket==Read(b.Duty+"Order") && a.Identity==Read("identity") &&
                    a.WorldId==World.SavegameIdentifier && ReferenceEquals(World.GetEntityById(EntityId),this) && ReferenceEquals(b.Pack,Carrier().Inventory),
                    "Inspect interrupted building order");
                var service=OurVillage;
                var owner=Founder.Beside(this,a.Owner);
                VerifyCook(HasPermit(service?.Permit(this,a.Owner,b.Duty)),"Building agreement ended");
                if (a.Intent==null)
                {
                    if (a.Choice==null)
                    {
                        VerifyCook(ReferenceEquals(Storehouse(World,b.SupplyPos,owner),b.Supply),"Supply chest changed");
                        SurveyTrade(a,owner,Society.Actions.SitesOf(b.Job),name=>BuilderSite(b,name));
                        a.Choice=Task.Run(()=>a.Engine.NextOf(b.Job,b.Stage));
                        return;
                    }
                    if (!AcceptChoice(a)) return;
                    a.Site=a.Intent.Target=="bed" ? AssignedBed(a) : BuilderSite(b,a.Intent.Target);
                    a.Gate=null;
                    a.Surveyed=false;
                    a.Crossings=0;
                    a.Face=null;
                    if (b.AtFront && a.Intent.Target=="site") a.Face=(a.Site,a.Site.Copy());
                    a.Returning=a.Intent.Offer.Verb!="walk" && !(a.Intent.Target=="bed" ? BesideBed(a.Site) : Footing(Pos.AsBlockPos) && (b.AtFront && a.Intent.Target=="site" ? Pos.AsBlockPos.Equals(a.Site) : Adjacent(a.Site)));
                    b.Last=0;
                    b.Exit=null;
                    b.Move=null;
                    b.Since=b.Spent=0;
                    b.Missed=0;
                    b.Tired=false;
                }
                string verb=a.Intent.Offer.Verb;
                a.Time+=dt*Pace(a);
                if (BedStep(a,owner,dt)) return;
                if (verb=="walk" || a.Returning)
                {
                    VerifyCook(a.Time<300 && MayHandle(World,a.Site,owner),"Check "+a.Intent.Target);
                    Write("activity",(a.Intent.Target=="site",b.Trade==null) switch { (true,true) => "Walking to the building site", (false,true) => b.Full.Count>0 ? "Carrying the rest to another chest" : "Walking to the building materials",
                        (true,false) => $"Going into the room for my {Furnishing.Rooms[b.Trade]}", _ => $"Walking to the chest with the things for my {Furnishing.Rooms[b.Trade]}" });
                    if (PassageStep(a,owner,dt)) return;
                    var front=b.AtFront && a.Intent.Target=="site" ? a.Site : null;
                    if (!Footing(Pos.AsBlockPos) || !(front!=null ? Pos.AsBlockPos.Equals(front) : Adjacent(a.Site)))
                    {
                        b.Last=0;
                        Approach(a.Site,dt,front);
                        return;
                    }
                    Halt();
                    if (b.Last==0) b.Last=a.Time;
                    if (a.Time-b.Last>=.25f) Arrive(a,b);
                    return;
                }
                VerifyCook(verb==b.Stage,"Unexpected building step");
                if (verb is "gather" or "deposit" && Pushed(a,Footing(Pos.AsBlockPos) && Adjacent(a.Site),b)) return; // #304
                if (verb switch { "build" or "furnish" => !Raise(a,b,service,owner,dt), "look" => !LookAround(a,b,service,owner,dt), _ => !Handle(a,b,service,owner) }) return;
                a.Time+=b.Spent;
                a.Ticks=Math.Max(1,(int)(a.Time*4));
                if (b.Tired) { Acknowledge(false,false); return; } // The rest of it comes tomorrow.
                bool done=verb=="deposit";
                b.Stage=Society.Actions.OutputOf(b.Job,verb);
                if (done && b.Trade!=null)
                {
                    builderBatch=null;
                    var (room,things)=service.House(b.House);
                    bool ready=Missing(World,room,things).Length==0;
                    string at=Membership.DisplayLocation(World,b.SitePos);
                    Write("job","done");
                    Write("activity",ready ? $"Set up my {things.Name}" : $"Worked on my {things.Name}");
                    Write("memory",ready ? $"I set up my own {things.Name} at {at}." : $"I began to set up my {things.Name} at {at}.");
                    if (ready) service.Furnished(this,room);
                }
                else if (done && b.Helper!=null) Helped(b,service);
                else if (done)
                {
                    builderBatch=null;
                    var (house,plan)=service.House(b.House);
                    var rest=Missing(World,house,plan);
                    bool finished=rest.Length==0 && Steps(World,house,plan).Length==0;
                    int prior=Stat("orders");
                    if (prior>0 && Read("work-"+prior)=="") Write("work-"+prior,Read("memory"));
                    Stat("orders",prior+1);
                    Write("job","done");
                    string where=Membership.DisplayLocation(World,b.SitePos);
                    Write("activity",finished && house.Quit ? $"Cleared up at the {plan.Name}" : finished ? house.Razes ? "Took down the old house" : $"Finished the {plan.Name}" : $"Worked on the {plan.Name}");
                    Write("memory",finished && house.Quit ? $"I took away what I stood on at {where}." : finished ? $"I finished the {plan.Name} at {where}." : $"I worked on the {plan.Name} at {where}.");
                    Write("work-"+(prior+1),Read("memory"));
                    RememberWork("builder",plan.Name.Replace(' ','-'),b.SitePos,b.Ticket);
                    if (finished && house.Quit) service.Forget(house);
                    else if (finished) service.Finished(this,house,plan);
                    // Nobody has to wait for a floor or a chair before they move in.
                    else if (b.Raised && rest.Length>0 && rest.All(p=>p.Comfort)) service.Stands(this,house,plan,rest,LoadFor(house,plan,b.Supply).Wanting(NameOf));
                }
                Acknowledge(true,done);
            }
            catch (Exception ex)
            {
                if (!Usual(ex.Message)) World.Logger.Warning("Building work stopped: {0}",ex.ToString());
                StopForReview(ex.Message);
                Write((builderBatch?.Duty ?? "builder")+"Problem",ex.Message);
            }
        }

        const string Unwanted="Nobody wants this building any more";

        // At the chest: takes the next load, or puts back what is left of it.
        bool Handle(Execution a,BuilderBatch b,Membership service,IPlayer owner)
        {
            bool take=b.Stage=="gather";
            var at=take ? b.SupplyPos : a.Site;
            VerifyCook(Footing(Pos.AsBlockPos) && Adjacent(at),"Check the chest with building materials");
            Pos.Yaw=(float)Math.Atan2(at.X+.5-Pos.X,at.Z+.5-Pos.Z);
            Write("activity",!take ? "Putting the rest back" : b.Trade==null ? "Taking building materials" : $"Taking the things for my {Furnishing.Rooms[b.Trade]}");
            if (a.Time<1.5f) return false;
            var chest=Storehouse(World,at,owner);
            VerifyCook(at.Equals(b.SupplyPos) ? ReferenceEquals(chest,b.Supply) : chest!=null,"Supply chest changed");
            var pack=b.Pack;
            void Kept()
            {
                foreach (var slot in pack.Concat(chest)) slot.MarkDirty();
                Carrier().storeInv();
                World.BlockAccessor.GetBlockEntity(at).MarkDirty(true);
            }
            Write("unsettled",a.Intent.Token);
            // True when they keep nothing.
            bool Unload()
            {
                foreach (var from in pack.Where(s=>!s.Empty))
                    foreach (var to in chest.Where(s=>!s.Empty && s.CanTakeFrom(from)).Concat(chest.Where(s=>s.Empty)))
                        if (!from.Empty) from.TryPutInto(World,to,from.StackSize);
                return pack.All(s=>s.Empty);
            }
            string full=$"The chest at {Membership.DisplayLocation(World,b.SupplyPos)} is full";
            if (take)
            {
                if (b.Trade!=null) VerifyCook(Unload(),full); // Their own tools. They get them back with everything else that lies there.
                VerifyCook(pack.All(s=>s.Empty),"Empty the pack first");
                VerifyCook(b.Helper!=null || service.Planned(b.House),Unwanted); // Whoever helps may come when it has just been finished.
                var (house,plan)=service.House(b.House);
                var load=LoadFor(house,plan,chest,b.Helper!=null && !InCharge(Crew(house.Id)));
                VerifyCook(load.Goods.Count>0 || b.Helper!=null || Crew(house.Id).Length>0 || Missing(World,house,plan) is var rest && (Spare(house,plan,rest).Length>0 || Load.Bare(house.Order,plan,rest,Steps(World,house,plan))),$"The {plan.Name} still needs {load.Wanting(NameOf)}");
                if (service.CreativeConstruction) b.Palette=load;
                else foreach (var (code,count) in load.Goods)
                {
                    int left=count;
                    foreach (var from in chest.Where(s=>Plain(s)==code && Ordinary(s)))
                        foreach (var to in pack.Where(s=>s.Empty || Plain(s)==code))
                            if (left>0 && !from.Empty) left-=from.TryPutInto(World,to,Math.Min(left,from.StackSize));
                    VerifyCook(left==0,"Cannot carry the building materials");
                }
                service.Keep(house with {Used=load.Used});
                b.Laden=Crew(house.Id).Length==0 ? Together.SiteSignature(Missing(World,house,plan),Steps(World,house,plan)) : null;
            }
            else if (!Unload())
            {
                // #411. What the chest has no room for goes into another one of the camp.
                Kept();
                b.Full.Add(Spot(at));
                var next=service.RoomFor(pack.First(s=>!s.Empty),owner,Spot(b.SupplyPos),b.Full);
                VerifyCook(next!=null,full);
                MoveOn(a,Block(next));
                b.Last=0;
                return false;
            }
            Kept();
            return true;
        }

        // What of their load they can use for this piece, or null.
        static Dictionary<string,int> Packed(BuilderBatch b) => b.Pack.Where(s=>Plain(s)!=null).GroupBy(Plain).ToDictionary(g=>g.Key,g=>g.Sum(s=>s.StackSize));
        ItemSlot MaterialFor(BuilderBatch b,Building house,Piece piece,Piece[] missing=null)
        {
            // Recheck authority at placement. Nothing from the palette goes into the pack,
            // even if the founder leaves or switches modes in the middle of this order.
            if (b.Palette is { } palette)
            {
                string chosen=piece.Role==Footholds.Role ? "packeddirt" : Load.For(piece,palette.Goods,palette.Used);
                if (chosen!=null && Recipes.Find(World,chosen) is { } item && Villages.Sold(World,item) is { } stack)
                    return new DummySlot(stack);
            }
            return (piece.Role==Footholds.Role ? Load.Stand(missing,Packed(b),house.Used) : Load.For(piece,Packed(b),house.Used)) is { } code ? b.Pack.First(s=>Plain(s)==code) : null;
        }

        // At the site. True when they can put down nothing more and are back where they started.
        bool Raise(Execution a,BuilderBatch b,Membership service,IPlayer owner,float dt)
        {
            var (house,plan)=service.House(b.House);
            if (service.CreativeConstruction) b.Palette??=service.Palette(house,plan);
            else if (b.Palette!=null)
            {
                b.Palette=null;
                b.Move=null;
                b.Laden=null; // Revisit the supply chest before building in Survival.
            }
            b.Since+=dt;
            if (b.Move is not { } move)
            {
                if (World.ElapsedMilliseconds<b.Again) return false;
                b.Again=World.ElapsedMilliseconds+500;
                bool fresh=b.Exit==null;
                if (fresh) PullWeeds(plan,house.At.Dimension);
                var missing=Missing(World,house,plan);
                // #349. Who else builds here, and what they are on the way to.
                var crew=b.Trade==null ? Crew(house.Id) : Array.Empty<Resident>(); bool lead=b.Helper==null || InCharge(crew);
                var claimed=crew.Select(r=>r.builderBatch?.Move?.What).Where(p=>p!=null).ToArray();
                var work=Site(house,plan,owner,crew);
                if (fresh) b.Exit=b.Trade!=null ? At(b.SitePos) : work.Exit(At(Pos.AsBlockPos),At(b.SitePos),missing);
                // #395. Nobody gives up while the others get on with it.
                if (crew.Length>0 && missing.Length<b.Left) b.Since=Math.Min(b.Since,Patient);
                b.Left=missing.Length;
                b.Clearing=missing.Length==0;
                bool Has(Piece p) => p.Clears || MaterialFor(b,house,p)!=null;
                bool Lost(Piece p) => Room(p).Any(c=>Built(World.BlockAccessor,At(c)));
                bool Can(Piece p) => Has(p) && !Lost(p) && !Load.Early(p,missing) && (!p.Floor && !p.Clears || Holds(b.Pack,Earth(At(p.At),owner)));
                var able=crew.Length==0 && lead ? Load.Usable(Together.Closed(missing),Can,Lost,PondPlan.InRows(house.Plan)) : Together.Usable(Together.Section(house.Order,plan,missing,claimed),Can,Has,crew.SelectMany(r=>r.Packed()),house.Used,Lost,Ringwork.OfWall(house.Plan));
                // One after the other. When somebody stands in the way for a while, they think of an order in which others come first. (#373, #227)
                var usable=(house.Order==null ? able : able.Take(crew.Length==0 ? 1 : 12)).ToArray();
                bool inWay=crew.Length>0 && At(Pos.AsBlockPos)!=b.Exit && Together.InWay(house.Plan,At(Pos.AsBlockPos),missing); // #858. Then they wait outside.
                // Before the next part there may be blocks to put down to stand on, or to take away.
                var (stand,due)=(Steps(World,house,plan),Footholds.Due(house.Order,plan,missing));
                var away=stand.Except(due).Where(c=>Holds(b.Pack,new[] {new ItemStack(World.BlockAccessor.GetBlock(At(c)))})).ToArray();
                // What somebody else put there holds them just as well, if it is a whole block.
                var holds=FillOf(World.BlockAccessor,house.At.Dimension,house.Plan==PondPlan.Name);
                var up=due.Except(stand).Where(c=>holds(c) is not {Open: false,Top: 1}).Select(Footholds.Piece).ToArray();
                // The builder sees to what they all stand on.
                if (!lead) { b.Unbury.Clear(); if (up.Length>0) usable=Array.Empty<Piece>(); (away,up)=(Array.Empty<Cell>(),Array.Empty<Piece>()); }
                while (b.Unbury.Count>0 && !stand.Contains(b.Unbury.Peek())) b.Unbury.Dequeue();
                bool peeling=false;
                if (lead && b.Unbury.Count>0)
                {
                    var nextPeel=b.Unbury.Peek();
                    if (Holds(b.Pack,new[] {new ItemStack(World.BlockAccessor.GetBlock(At(nextPeel)))}) && work.Take(At(Pos.AsBlockPos),new[] {nextPeel},b.Exit.Value)!=null)
                    {
                        away=new[] {nextPeel};
                        up=Array.Empty<Piece>();
                        usable=Array.Empty<Piece>();
                        peeling=true;
                    }
                    else b.Unbury.Clear();
                }
                bool blocked=up.Length>0 && Built(World.BlockAccessor,At(up[0].At));
                if (!peeling && up.Length>0) usable=!blocked && MaterialFor(b,house,up[0],missing)!=null ? up[..1] : Array.Empty<Piece>();
                if (lead && !peeling && away.Length+up.Length+usable.Length==0 && b.Unbury.Count==0)
                {
                    var standingNow=stand.Select(c=>(c,Plain(World.BlockAccessor.GetBlock(At(c)).Code))).ToArray();
                    if (Load.Swap(standingNow,missing,Packed(b),house.Used,c=>work.Take(At(Pos.AsBlockPos),new[] {c},b.Exit.Value)!=null) is { } lent)
                        away=new[] {lent};
                    else if (Load.SwapPath(standingNow,missing,Packed(b),house.Used,targets=>work.Unbury(At(Pos.AsBlockPos),stand,targets,b.Exit.Value)) is { Length: >0 } peel &&
                             Holds(b.Pack,new[] {new ItemStack(World.BlockAccessor.GetBlock(At(peel[0])))}))
                    {
                        foreach (var cell in peel) b.Unbury.Enqueue(cell);
                        away=new[] {b.Unbury.Peek()};
                    }
                }
                var view=a.Engine.Survey;
                b.Tired=view.Night<0 && WorkNight(view.Grant,World.Calendar.TotalHours,out _)>=0;
                if (b.Tired) (usable,blocked)=(Array.Empty<Piece>(),false);
                if (b.Reopen is { } early)
                {
                    var opens=missing.Contains(early) || b.Tired || !Holds(b.Pack,Earth(At(early.At),owner)) ? null : work.Next(At(Pos.AsBlockPos),new[] {Growth.Away(early)},b.Exit.Value);
                    if (opens==null) b.Reopen=null; else b.Move=opens;
                }
                if (b.Move!=null) { }
                else if (!b.Tired && away.Length>0 && work.Take(At(Pos.AsBlockPos),away,b.Exit.Value) is { } off) b.Move=off;
                // Somebody else has with them what comes next.
                else if (usable.Length==0 && !blocked && crew.Length>0 && !b.Tired && missing.Length>0 && !inWay && Lingers(b,missing,Has)) { Write("activity",Others); return false; }
                else if (usable.Length==0 && !blocked)
                {
                    if (At(Pos.AsBlockPos)==b.Exit)
                    {
                        // Somebody who helps may be up there still. Then it stays there until they are down. (#349)
                        bool used=!b.Tired && away.Length>0 && crew.Length>0 && Site(house,plan,owner,Array.Empty<Resident>()).Take(At(Pos.AsBlockPos),away,b.Exit.Value)!=null;
                        if (used && b.Since<30) { Write("activity",Others); return false; }
                        if (!b.Tired && away.Length>0 && !used) { service.Leave(this,house,plan,away); b.Taken++; }
                        // #559. When others have built here since they loaded up, or were going to, they only fetch the right things.
                        if (Together.StaleLoadFault(b.Put,b.Taken,b.Tired,b.Resumed,b.Another,missing.Length,b.Helper!=null,crew.Length,b.Laden,Together.SiteSignature(missing,stand)))
                        {
                            World.Logger.Warning("Builder {0} carried non-actionable load for {1}: [{2}]",GetName(),plan.Name,string.Join(", ",Packed(b).Select(kv=>$"{kv.Value}x {kv.Key}")));
                            VerifyCook(false,$"I cannot get any further with the {plan.Name}. {Hindrance(b,house,missing,up)}");
                        }
                        return true;
                    }
                    b.Move=new(null,b.Exit.Value);
                }
                else
                {
                    // Somebody may stand there. Another piece can come first then.
                    var free=usable.Where(p=>!Taken(p,this)).ToArray();
                    // #456. Where they found no way a moment ago they do not go again, as long as there is something else.
                    var open=b.Vain.Count==0 ? free : free.Where(p=>!b.Vain.Contains(p.At)).ToArray();
                    // #885. Nobody closes in a part that comes before this one and does not stand yet.
                    var closes=new Dictionary<Piece,bool>();
                    bool Closes(Piece p) => crew.Length>0 && house.Order!=null && p.Role!=Footholds.Role && (closes.TryGetValue(p,out bool shut) ? shut : closes[p]=work.Shuts(p,missing.TakeWhile(q=>q!=p).Where(q=>!Lost(q)),b.Exit.Value));
                    b.Move=blocked ? null : (crew.Length>0 || Ringwork.OfWall(house.Plan) ? work.Next(At(Pos.AsBlockPos),open.Where(p=>!Closes(p)).Take(1),b.Exit.Value) : null) ?? work.Next(At(Pos.AsBlockPos),open.Where(p=>!Closes(p)),b.Exit.Value) ??
                        (lead && open.Length<free.Length ? work.Next(At(Pos.AsBlockPos),free.Where(p=>!Closes(p)),b.Exit.Value) : null);
                    if (b.Move==null && b.Helper!=null)
                    {
                        if (!inWay && Lingers(b,missing,Has)) { Write("activity",Others); return false; }
                        if (At(Pos.AsBlockPos)==b.Exit) return true;
                        b.Move=new(null,b.Exit.Value);
                    }
                    if (b.Move==null && inWay) b.Move=new(null,b.Exit.Value);
                    // #876. Nothing can come any more when they could not get back afterwards. So they return to another place from now on.
                    if (b.Move==null && b.Trade==null && b.Since>=4 && b.Exit is { } gone && !work.Returns(At(Pos.AsBlockPos),gone) && work.Exit(At(Pos.AsBlockPos),At(b.SitePos),missing) is var other && other!=gone)
                    {
                        World.Logger.VerboseDebug("Village: {0} cannot get back to {1} any more, where they began with the {2}, and returns to {3} from now on.",GetName(),gone,plan.Name,other);
                        b.Exit=other;
                        b.Since=0;
                        return false;
                    }
                    if (b.Move==null)
                    {
                        if ((blocked || free.Length>0) && house.Order!=null && claimed.Length==0) Rethink(b,house,plan,missing,service);
                        else if (usable.Length>0 && crew.Length==0 && house.Order!=null && b.Since>=Patient) Rethink(b,house,plan,missing,service,missing.Where(p=>Taken(p,this)).ToArray());
                        if (b.Since is >=4 and <4.5f) World.Logger.VerboseDebug("Village: {0} waits. {1}. {2} parts can come now, {3} of them are free.",GetName(),NoRoom(house,plan,usable),usable.Length,free.Length);
                        Write("activity",crew.Length>0 && free.Length>0 ? Others : "Waiting for room to build");
                        AskForRoom(usable.Where(p=>!free.Contains(p)).Take(1).SelectMany(p=>p.Takes()).Select(At),b.Since>12);
                        VerifyCook(b.Since<(claimed.Length>0 || b.Rethought is { IsCompleted: false } ? 90 : 30),blocked ? $"{new ItemStack(World.BlockAccessor.GetBlock(At(up[0].At))).GetName()} at {Membership.DisplayLocation(World,At(up[0].At))} is where I have to stand to get on with the {plan.Name}" :
                            NoRoom(house,plan,usable));
                        return false;
                    }
                }
                move=b.Move.Value;
                b.Rethought=null; // What they thought of before that is old now.
                b.Since=b.Again=0;
                b.Spent+=a.Time;
                a.Time=0;
                a.Site=At(move.From).AddCopy(BlockFacing.EAST);
                a.Face=null;
                a.Gate=null;
                a.Surveyed=false;
                a.Crossings=a.Counted=a.Before=a.Replans=0;
            }
            // #371. Whoever came in at an edge reaches over it with a shoulder. They stand in the middle before a part goes there.
            bool leans=At(Pos.AsBlockPos)==move.From && path==null && !move.Away && move.What is { Clears: false } part && Reaches(part);
            if (At(Pos.AsBlockPos)!=move.From || path!=null || leans)
            {
                VerifyCook(b.Since<60+a.Length,$"I cannot get to the next part of the {plan.Name}");
                // #349. Somebody else has closed the way there. They look for another part.
                if (b.Turned.Put!=b.Put) { b.Turned=(b.Put,0); b.Vain.Clear(); }
                if (a.Replans>1 && path==null && b.Trade==null && b.Turned.Times<5 && Crew(house.Id).Length>0) { World.Logger.VerboseDebug("Village: {0} at {1} turns round. No way to {2} for {3} at {4}. {5} times.",GetName(),Pos.XYZ,move.From,move.What?.Kind,move.What?.At,b.Turned.Times); b.Turned.Times++; if (move.What!=null) b.Vain.Add(move.What.At); b.Move=null; return false; }
                Write("activity",Doing(b,plan,move.What));
                if (!PassageStep(a,owner,dt)) Approach(a.Site,dt,At(move.From));
                if (At(Pos.AsBlockPos)==move.From && path==null && !leans) b.Since=0;
                return false;
            }
            if (move.What==null) { b.Move=null; return false; }
            var at=At(move.What.At);
            Pos.Yaw=(float)Math.Atan2(at.X+.5-Pos.X,at.Z+.5-Pos.Z);
            Write("activity",Doing(b,plan,move.What));
            if (b.Since*Pace(a)<(move.What.Floor || move.What.Digs ? 2 : 1.2f)) return false; // Digging takes longer.
            b.Move=null;
            b.Since=0;
            // #349. Somebody may have walked in since they set out, or stands on what comes away.
            if (Crew(house.Id) is {Length: >0} beside && b.Trade==null && Site(house,plan,owner,beside) is var now &&
                (move.Away ? now.Take(At(Pos.AsBlockPos),new[] {move.What.At},b.Exit.Value)==null : !now.Safe(move.What,b.Exit.Value,move.From))) { World.Logger.VerboseDebug("Village: {0} at {1} leaves out {2} at {3}. The others are at {4}.",GetName(),move.From,move.What.Kind,move.What.At,string.Join(" ",beside.Select(r=>r.GetName()+" "+At(r.Pos.AsBlockPos)))); return false; }
            if (move.Away)
            {
                if (PickUp(owner,at)) { if (b.Unbury.Count>0 && b.Unbury.Peek()==move.What.At) b.Unbury.Dequeue(); service.Stepped(house,plan,move.What.At,false); b.Missed=0; b.Taken++; }
                else if (++b.Missed>=20) { b.Unbury.Clear(); service.Leave(this,house,plan,new[] {move.What.At}); b.Missed=0; }
                return false;
            }
            if (move.What.Clears)
            {
                if (Excavate(owner,at,move.What)) { b.Missed=0; b.Put++; service.Touched(house); }
                else VerifyCook(++b.Missed<20,move.What.Goes ? $"I cannot take away the {Material.Name(move.What.Look,1)} at {Membership.DisplayLocation(World,at)} for the {plan.Name}" :
                    $"I cannot level the ground for the {plan.Name} at {Membership.DisplayLocation(World,at)}");
                return false;
            }
            if (Room(move.What).Any(c=>Built(World.BlockAccessor,At(c))) || move.What.Floor && !Bare(World.BlockAccessor,at) || Taken(move.What) || MaterialFor(b,house,move.What,move.What.Role==Footholds.Role ? Missing(World,house,plan) : null) is not { } slot)
            {
                VerifyCook(++b.Missed<20,$"Something is in the way of the {plan.Name}");
                return false;
            }
            Place(owner,move.What,slot);
            b.Missed=0;
            b.Put++;
            if (move.What.Role==Footholds.Role) service.Stepped(house,plan,move.What.At,true);
            else { b.Raised|=!move.What.Comfort && !move.What.Ground; service.Touched(house); }
            return false;
        }

        // #345. Who stands where the next part goes, or where nobody gets to.
        string NoRoom(Building house,Plan plan,Piece[] usable)
        {
            if (usable.Length==0) return $"I cannot get to the next part of the {plan.Name}";
            var next=usable[0]; var at=At(next.At);
            string part=Material.Name(next.Role,1), place=Membership.DisplayLocation(World,at);
            return InMyWay(next,this) is { } who ? $"{who.GetName()}{Blocking}{part} of the {plan.Name} goes, at {place}" : $"I cannot get to the next {part} of the {plan.Name}, at {place}";
        }

        // Why there is nothing that they can put down next, for whoever has to help them.
        string Hindrance(BuilderBatch b,Building house,Piece[] missing,Piece[] up)
        {
            string Place(Cell c) => Membership.DisplayLocation(World,At(c));
            if (missing.OrderBy(p=>p.Stage).FirstOrDefault(p=>!p.Floor) is not { } next) next=missing[0];
            if (up.Length>0) next=up[0];
            string part=Material.Name(next.Role,1);
            return Room(next).Where(c=>Built(World.BlockAccessor,At(c))).Take(1).Select(c=>$"{new ItemStack(World.BlockAccessor.GetBlock(At(c))).GetName()} at {Place(c)} is in the way of the next {part}.").FirstOrDefault() ??
                $"I have nothing with me for the next {part}, at {Place(next.At)}.";
        }

        // Somebody else changed something there, so the order that they had in mind does not work any more. Later: the parts where somebody
        // stands. Others come before those, but only when everything else can still be built then.
        void Rethink(BuilderBatch b,Building house,Plan plan,Piece[] missing,Membership service,Piece[] later=null)
        {
            if (b.Rethought==null)
            {
                service.InSight(house.At.Dimension,plan.Pieces.Select(p=>p.At));
                var fill=FillOf(World.GetLockFreeBlockAccessor(),house.At.Dimension,house.Plan==PondPlan.Name);
                var standing=plan.Pieces.Except(missing).ToArray();
                var steps=Steps(World,house,plan);
                var exit=b.Exit.Value; bool adds=house.Was!=null; var before=house.Razes ? service.Before(house) : null;
                var free=Clear(World,World.GetLockFreeBlockAccessor(),house.At,Founder.Beside(this,Attributes.GetString(Key+"owner")),32);
                var (rows,steady)=service.RowsOf(house,plan);
                var was=house.Order;
                b.Rethought=Task.Run(()=>
                {
                    if (before!=null) return (Growth.Raze(plan,before,standing,exit,fill,(f,more,from)=>SiteWays(plan,f,more,from),free,steps),(Piece)null);
                    // #861. The bank of a wall is their ladder. Whoever went down for more logs may not get up again, and then a block to stand on has to do.
                    int[] Think(Piece[] stands,System.Func<Cell,Fill> land)
                    {
                        foreach (bool lift in steady ? new[] {true} : new[] {false,true}) foreach (int wait in later==null ? new[] {0} : Rehearsal.Waits) foreach (var rank in rows)
                        {
                            var mind=new Rehearsal(land,(p,f,more,from)=>SiteWays(p,f,more,from),lift ? free : _=>false) {Later=later,Wait=wait,Rank=rank};
                            if ((adds ? Growth.Order(plan,stands,exit,land,(p,f,more,from)=>SiteWays(p,f,more,from),free,steps,later,wait) : mind.Build(plan,exit,out _,stands,steps)==null ? mind.Order : null) is { } order) return order;
                        }
                        return null;
                    }
                    if (Think(standing,fill) is { } simply) return (simply,null);
                    return later==null && Construction.Reopen(plan,was,missing,exit,fill,(f,more,from)=>SiteWays(plan,f,more,from),Think) is { } opened ? opened : (null,null);
                });
            }
            else if (b.Rethought.IsCompletedSuccessfully && b.Rethought.Result is ({ } order,var off) && (off!=null || !order.SequenceEqual(house.Order)))
            {
                service.Keep(house with {Order=order});
                if ((b.Reopen=off)!=null) World.Logger.VerboseDebug("Village: {0} takes away {1} at {2} for a moment. It closes in another part of the {3}.",GetName(),off.Kind,off.At,plan.Name);
                b.Rethought=null;
                b.Another=true;
            }
        }
        const float Patient=8;

        // The block that they stood on goes back into their pack.
        bool PickUp(IPlayer owner,BlockPos at)
        {
            var map=World.BlockAccessor;
            var block=map.GetBlock(at);
            var stack=new ItemStack(Material.Like(block.Code.Path,"cob-") ? World.GetBlock(new AssetLocation("game",Handwork.Cob)) : block); // #689. Grass grows on it in the rain.
            if (Plain(block.Code) is not { } code || !Material.Fits(Footholds.Role,code) || !Holds(Carrier().Inventory,new[] {stack}) ||
                World.Claims.TestAccess(owner,at,EnumBlockAccessFlags.BuildOrBreak)!=EnumWorldAccessResponse.Granted) return false;
            var to=Carrier().Inventory.FirstOrDefault(s=>!s.Empty && s.Itemstack.Equals(World,stack,GlobalConstants.IgnoredStackAttributes) && s.StackSize<s.Itemstack.Collectible.MaxStackSize) ?? Carrier().Inventory.First(s=>s.Empty);
            if (block.GetSounds(map,at)?.GetBreakSound(EnumTool.Pickaxe) is { } sound) World.PlaySoundAt(sound,at,0);
            map.SetBlock(0,at);
            map.TriggerNeighbourBlockUpdate(at);
            map.MarkBlockDirty(at);
            if (OurVillage.CreativeConstruction) return true;
            if (to.Empty) to.Itemstack=stack; else to.Itemstack.StackSize++;
            to.MarkDirty();
            Carrier().storeInv();
            return true;
        }

        // #287. The earth that is in the way goes into their pack, and so does a part of an old house (#199).
        bool Excavate(IPlayer owner,BlockPos at,Piece what)
        {
            var map=World.BlockAccessor;
            var block=map.GetBlock(at);
            if (what.Goes && map.GetBlockEntity(at) is IBlockEntityContainer { Inventory: { } keeps } && keeps.Any(s=>!s.Empty)) return false; // What lies in there would be lost.
            var dug=Earth(at,owner);
            if (!(what.Goes ? Stands(block,what.Look) : Earth(block)) || !Holds(Carrier().Inventory,dug) || World.Claims.TestAccess(owner,at,EnumBlockAccessFlags.BuildOrBreak)!=EnumWorldAccessResponse.Granted) return false;
            if (block.GetSounds(map,at)?.GetBreakSound(what.Goes ? EnumTool.Axe : EnumTool.Shovel) is { } digging) World.PlaySoundAt(digging,at,0);
            map.SetBlock(0,at);
            map.TriggerNeighbourBlockUpdate(at);
            map.MarkBlockDirty(at);
            Pocket(dug,at);
            Carrier().storeInv();
            return true;
        }
        // Clay does not give the same amount each time. What they cannot carry stays there.
        void Pocket(ItemStack[] dug,BlockPos at)
        {
            foreach (var more in dug)
            {
                var to=Carrier().Inventory.FirstOrDefault(s=>!s.Empty && s.Itemstack.Equals(World,more,GlobalConstants.IgnoredStackAttributes) && s.StackSize+more.StackSize<=more.Collectible.MaxStackSize) ??
                    Carrier().Inventory.FirstOrDefault(s=>s.Empty);
                if (to==null) { World.SpawnItemEntity(more.Clone(),at.ToVec3d().Add(.5,1.2,.5)); continue; }
                if (to.Empty) to.Itemstack=more.Clone(); else to.Itemstack.StackSize+=more.StackSize;
                to.MarkDirty();
            }
        }

        static string Doing(BuilderBatch b,Plan plan,Piece what=null) => what?.Goes==true && plan.Name=="old house" ? "Taking down the old house" : what?.Goes==true && what==(b.Reopen is { } early ? Growth.Away(early) : null) ? "Opening the place of a part that was left out" : what?.Goes==true ? Material.Roof(what.Look) ? "Taking down a part of the old roof" : "Making a doorway to the new room" : what?.Ground==true ? $"Levelling the ground for the {plan.Name}" : b.Clearing && b.Trade==null ? $"Clearing up at the {plan.Name}" : b.Trade==null ? $"Building the {plan.Name}" : $"Setting up my {plan.Name}";

        // Grass and flowers do not grow on inside the house, nor where its walls will be.
        void PullWeeds(Plan plan,int dimension)
        {
            var map=World.BlockAccessor;
            foreach (var p in plan.Floor.SelectMany(c=>new[] {c,c with {Y=c.Y+1}}).Concat(plan.Space).Concat(plan.Pieces.Where(q=>q.Ground || q.Floor).Select(q=>q.At)).Distinct().Select(c=>new BlockPos(c.X,c.Y,c.Z,dimension)))
                Pull(map,p);
        }

        // A body in the way. Nobody is ever walled in.
        bool Taken(Piece piece,Entity except=null) => InMyWay(piece,except)!=null;
        bool Reaches(Piece piece) => piece.Takes().Any(c=>World.GetIntersectingEntities(At(c),new[] {new Cuboidf(0,0,0,1,1,1)},e=>e==this).Length>0);
        Entity InMyWay(Piece piece,Entity except=null) => piece.Takes().SelectMany(c=>World.GetIntersectingEntities(At(c),new[] {new Cuboidf(0,0,0,1,1,1)},
            e=>e.Alive && e!=except && e is EntityAgent and not EntityPlayer { Player.WorldData.CurrentGameMode: EnumGameMode.Spectator } && !e.Code.Path.StartsWith("butterfly",StringComparison.Ordinal))).FirstOrDefault();

        void Place(IPlayer owner,Piece piece,ItemSlot slot)
        {
            var map=World.BlockAccessor;
            var cells=piece.Takes().Select(At).ToArray();
            VerifyCook((piece.Floor || cells.All(c=>!Built(map,c))) && cells.All(c=>World.Claims.TestAccess(owner,c,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted),
                "Something stands in the way of the building");
            string code=Material.Placed(piece.Role,Plain(slot),piece.Side);
            Block Find(string name) => World.GetBlock(new AssetLocation(Codes.Full(name))) ?? throw new InvalidOperationException("Unknown building part "+name);
            var (block,at)=(Find(code),cells[0]);
            var other=piece.Role is "bed" or "manger" ? Find(code.Replace("-head-","-feet-")) : null;
            var dug=piece.Floor && Earth(map.GetBlock(at)) ? Earth(at,owner) : Array.Empty<ItemStack>();
            if (dug.Length>0 && map.GetBlock(at).GetSounds(map,at)?.GetBreakSound(EnumTool.Shovel) is { } digging) World.PlaySoundAt(digging,at,0);
            var stack=slot.TakeOut(1);
            Pocket(dug,at);
            if (piece.Role=="firepit") stack=null; // It is made of the grass and lit with the wood, which they keep.
            slot.MarkDirty();
            Carrier().storeInv();
            if (piece.Role=="door")
            {
                map.SetBlock(block.Id,at,stack);
                // As if somebody in front of the house had put it there.
                var (own,side)=(owner.Entity.Pos,BlockFacing.FromCode(piece.Side).Normali);
                var door=map.GetBlockEntity(at)?.GetBehavior<BEBehaviorDoor>() ?? throw new InvalidOperationException("The door did not open");
                door.OnBlockPlaced(stack,owner,new BlockSelection {Position=at,HitPosition=new Vec3d(own.X-at.X-side.X,0,own.Z-at.Z-side.Z)});
                door.doorBh.placeMultiblockParts(World,at);
                door.Blockentity.MarkDirty(true);
            }
            else map.SetBlock(block.Id,at,stack);
            if (other!=null) map.SetBlock(other.Id,cells[1],stack);
            if (piece.Role=="chest" && map.GetBlockEntity(at) is BlockEntityGenericTypedContainer box)
            {
                var front=BlockFacing.FromCode(piece.Side).Normali;
                box.MeshAngle=(float)Math.Atan2(front.X,front.Z);
                box.MarkDirty(true);
            }
            foreach (var cell in cells)
            {
                map.TriggerNeighbourBlockUpdate(cell);
                map.MarkBlockDirty(cell);
            }
            VerifyCook(cells.All(c=>Built(map,c)),$"The {Material.Name(piece.Role,1)} did not stay");
            if (block.GetSounds(map,at)?.Place is { } sound) World.PlaySoundAt(sound,at,0);
        }

        // Everywhere they can go around a building, also when some more pieces stand.
        internal static Ways SiteWays(Plan plan,System.Func<Cell,Fill> fill,IEnumerable<Piece> more,Cell from,float height=float.NaN,
            System.Func<Ground,Cell,float,BlockFacing,(Cell At,Cell Exit)?> gate=null)
        {
            return Construction.Around(plan,fill,more,from,height,gate==null ? null : (ground,c,level,n)=>gate(ground,c,level,BlockFacing.HORIZONTALS[n]));
        }
    }
}
