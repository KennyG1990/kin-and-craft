using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        static readonly (string site,Type type)[] SmithSites = {
            ("yard",null), ("fire",typeof(BlockEntityFirepit)), ("mold",typeof(BlockEntityIngotMold)),
            ("forge",typeof(BlockEntityForge)), ("anvil",typeof(BlockEntityAnvil)), ("bench",null), ("store",null)
        };
        static BlockPos Block(Site p) => new(p.X,p.Y,p.Z,p.Dimension);
        static Site Spot(BlockPos p) => new(p.X,p.Y,p.Z,p.dimension);

        // Every place that this villager's running order needs. Nobody else may use them until it ends.
        IEnumerable<BlockPos> HeldPlaces() => (Read("job") switch
        {
            "smith" => smithBatch?.Places.Values.Select(Block),
            "arborist" when arboristBatch is { } b => new[] {b.ToolsPos,b.StorePos},
            "potter" when potterBatch is { } b => new[] {b.SupplyPos,b.BenchPos,b.KilnPos,b.StorePos},
            "glass" when glassBatch is { } b => new[] {b.SupplyPos,b.BloomeryPos,b.StorePos},
            "cook" when cookBatch is { } b => new[] {b.SupplyPos,b.FirepitPos,b.StorePos},
            "baker" when bakerBatch is { } b => new[] {b.SupplyPos,b.OvenPos,b.StorePos},
            "mill" when shipment is { } d => new[] {d.Source,d.Mill,d.Store},
            _ => null
        }) ?? Enumerable.Empty<BlockPos>();

        static string SmithKind(BlockEntity be) => be switch { BlockEntityAnvil=>"anvil", BlockEntityForge=>"forge",
            BlockEntityFirepit=>"firepit", BlockEntityIngotMold=>"mold", BlockEntityGenericTypedContainer=>"chest", _=>null };

        // Why a station cannot take a new order now, or null.
        static string SmithBusy(BlockEntity be) => be switch
        {
            BlockEntityFirepit f => f.IsBurning ? "still burning" : f.IsSmoldering ? "still warm" : f.Inventory.All(s=>s.Empty) ? null : "not empty",
            BlockEntityIngotMold m => m.ShatteredLeft ? "broken" : m.FillLevelLeft==0 && m.ContentsLeft==null ? null : "not empty",
            BlockEntityForge f => f.IsBurning ? "still burning" : f.Inventory.All(s=>s.Empty) ? null : "not empty",
            BlockEntityAnvil a => a.WorkItemStack==null ? null : "not empty",
            _ => null
        };

        // The stations of this village as the smith's search sees them.
        ShopPart[] SmithParts(Site centre,IPlayer owner)
        {
            var seen=SettlementScan.Stations((ICoreServerAPI)Api,centre).Select(s=>(s.At,s.Entity,Kind:SmithKind(s.Entity)))
                .Where(s=>s.Kind!=null).ToArray();
            var anvils=seen.Where(s=>s.Kind=="anvil").Select(s=>Spot(s.At)).ToArray();
            if (anvils.Length==0) return Array.Empty<ShopPart>();
            var taken=((ICoreServerAPI)Api).World.LoadedEntities.Values.OfType<Resident>()
                .Where(r=>!ReferenceEquals(r,this) && r.Alive).SelectMany(r=>r.HeldPlaces()).Select(Spot).ToHashSet();
            var floor=SurveyFloor(owner);
            // Asking about locks is slow, so ask only where a workshop could be.
            return seen.Where(s=>anvils.Any(a=>SmithShop.Near(Spot(s.At),a))).Select(s=>
            {
                var (p,be,kind)=s;
                var box=(be as IBlockEntityContainer)?.Inventory;
                string busy=taken.Contains(Spot(p)) ? "in use by another villager" :
                    !MayHandle(World,p,owner) || ReservedMill(p) ? "locked or not yours to use" :
                    box!=null && World.AllOnlinePlayers.Any(box.HasOpened) ? "open" :
                    kind=="chest" && Storehouse(World,p,owner)==null ? "a kind that villagers cannot use yet" :
                    BlockFacing.HORIZONTALS.Any(d=>floor.ContainsKey(p.AddCopy(d))) ? SmithBusy(be) :
                    "out of reach. It may be too far away, or behind a wall or a step";
                return kind!="chest" ? new ShopPart(kind,Spot(p),busy) : new ShopPart(kind,Spot(p),busy,
                    box.Take(3).Select(i=>(SmithCode(i),i.StackSize)).ToArray(),box.Any(i=>i.Empty),
                    box.All(i=>i.Empty || SmithCode(i)=="game:hammer-copper"));
            }).ToArray();
        }

        static void VerifySmith(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        sealed class SmithBatch
        {
            internal string Ticket,Stage="gather";
            internal BlockEntity[] Stations;
            internal IReadOnlyDictionary<string,Site> Places;
            internal Site Aisle,Face;
            internal bool Planned;
            internal BlockPos At(string site) => Block(Places[site]);
            internal IInventory Pack;
            internal int Part,Blows;
            internal float Last;
            internal ItemStack Metal;
        }
        SmithBatch smithBatch;

        BlockEntity[] InspectSmith(SmithBatch b,IPlayer owner)
        {
            return SmithSites.Select(s=>{
                var p=b.At(s.site);
                var be=World.BlockAccessor.GetBlockEntity(p);
                VerifySmith(MayHandle(World,p,owner) && (s.type==null ? Storehouse(World,p,owner)!=null :
                    s.type.IsInstanceOfType(be) && (be is not IBlockEntityContainer c ||
                    !World.AllOnlinePlayers.Any(c.Inventory.HasOpened))),"Check access to "+s.site);
                return be;
            }).ToArray();
        }

        static void SmithTool(ItemSlot slot,string code,int uses)
        {
            RequireGoods(slot,code);
            VerifySmith(slot.StackSize==1 &&
                slot.Itemstack.Collectible.GetRemainingDurability(slot.Itemstack)>uses,"Replace worn "+code);
        }

        void CheckSmithPack(IInventory pack)
        {
            if (Read("smithOrder")=="")
                VerifySmith(pack==null || (pack.Count==6 && pack.All(s=>s.Empty)),"Need six free pack slots");
            else VerifySmith(pack!=null && pack.Count==6 && pack.Take(3).All(s=>s.Empty),"Check smith pack");
        }

        // Read only. A rejected request leaves even the previous ticket and pack intact.
        void CheckSmithBatch(SmithBatch b,IPlayer owner,IInventory pack)
        {
            var yard=Storehouse(World,b.At("yard"),owner);
            var bench=Storehouse(World,b.At("bench"),owner);
            var store=Storehouse(World,b.At("store"),owner);
            VerifySmith(yard.Count>=6 && bench.Count>=2,"Check workshop chests");
            RequireGoods(yard[0],"firewood");
            RequireGoods(yard[1],"charcoal",10);
            RequireGoods(yard[2],"nugget-nativecopper",20);
            var tools=Read("smithOrder")=="" ? yard : pack;
            SmithTool(tools[3],"firestarter",2);
            SmithTool(tools[4],"tongs",2);
            RequireGoods(tools[5],"crucible-blue-fired");
            SmithTool(bench[0],"hammer-copper",HammerBlows.Length);
            RequireGoods(bench[1],"stick");
            VerifySmith(bench[1].StackSize==1,"Place one handle at the bench");
            VerifySmith(store.Any(s=>s.Empty && s.CanTakeFrom(bench[0])),"Need a free hammer slot");
            foreach (var site in new[] {"fire","mold","forge","anvil"})
                VerifySmith(SmithBusy(World.BlockAccessor.GetBlockEntity(b.At(site)))==null,"Check the "+site);
            VerifySmith(ForgeStand(b,owner).Face!=null,"Clear a place to stand at the forge");
        }

        (Site Face,Site Aisle) ForgeStand(SmithBatch b,IPlayer owner)
        {
            var floor=SurveyFloor(owner);
            return SmithShop.Stand(b.Places["forge"],b.Places["anvil"],c=>floor.ContainsKey(Block(c)));
        }

        internal string StartSmith(IPlayer owner,Site centre)
        {
            VerifySmith(InTestWorld() && Read("trade")=="Smith" && !Assigned && !Settling && !HasDelivery &&
                (Read("smithOrder")=="" || (Read("job")=="done" && Read("result")=="deposit completed")) &&
                Society.Installed,"Smith unavailable");
            var pack=GetBehavior<EntityBehaviorVillagerInv>()?.Inventory;
            CheckSmithPack(pack);
            SmithBatch batch=null;
            var (places,problem)=SmithShop.Find(Spot(Pos.AsBlockPos),SmithParts(centre,owner),
                at=>Membership.DisplayLocation(World,Block(at)),found=>
                {
                    batch=new SmithBatch { Ticket=Guid.NewGuid().ToString("N"),Places=found };
                    try
                    {
                        batch.Stations=InspectSmith(batch,owner);
                        CheckSmithBatch(batch,owner,pack);
                        return null;
                    }
                    catch (InvalidOperationException e) { return e.Message; }
                });
            VerifySmith(places!=null,problem);
            batch.Pack=Carrier().Inventory;
            AssignDuty(batch.At("anvil"),owner,"smith");
            smithBatch=batch;
            Write("smithOrder",batch.Ticket);
            Write("result","");
            Stat("blows",0);
            action=new Execution { Identity=Read("identity"), Owner=owner.PlayerUID, WorldId=World.SavegameIdentifier,
                Engine=new Society.Actions(World.SavegameIdentifier,Read("identity"),"smith-"+batch.Ticket) };
            Api.Event.OnEntityDespawn+=EndExecution;
            return "Copper hammer ordered. "+batch.Ticket;
        }

        // Before the forge, when its working face touches the anvil. After the anvil, when leaving it.
        void PlanAisle(SmithBatch b,string target,IPlayer owner)
        {
            b.Planned=true;
            var anvil=b.Places["anvil"];
            if (target=="forge")
            {
                (b.Face,b.Aisle)=ForgeStand(b,owner);
                VerifySmith(b.Face!=null,"Clear a place to stand at the forge");
            }
            else if (b.Stage=="haft" && Spot(Pos.AsBlockPos) is var here && SmithShop.Beside(here,anvil))
            {
                b.Aisle=SmithShop.Aisle(here,anvil,c=>Footing(Block(c)));
                VerifySmith(b.Aisle!=null,"Clear the aisle beside the anvil");
            }
        }

        // The surveyed shop has a level floor. A foot on the low anvil can be
        // in an adjacent cell at the same integer Y while still above that floor.
        bool SmithFooting(BlockPos cell) =>
            Pos.AsBlockPos.Equals(cell) && Math.Abs(Pos.Y-cell.Y)<.05 &&
            Math.Abs(Pos.X-cell.X-.5)<.30 && Math.Abs(Pos.Z-cell.Z-.5)<.30 && Footing(cell);

        void SmithTick(float dt)
        {
            try
            {
                var a=action;
                var b=smithBatch;
                VerifySmith(InTestWorld() && a!=null && b!=null && b.Ticket==Read("smithOrder") &&
                    a.Identity==Read("identity") && a.WorldId==World.SavegameIdentifier && Pos.Dimension==0 &&
                    ReferenceEquals(World.GetEntityById(EntityId),this) && ReferenceEquals(b.Pack,Carrier().Inventory),
                    "Inspect interrupted smith order");
                var owner=World.PlayerByUid(a.Owner);
                VerifySmith(HasPermit(Membership.For((ICoreServerAPI)Api)?.Permit(this,a.Owner,"smith")),
                    "Smith agreement ended");
                if (a.Intent==null)
                {
                    if (a.Choice==null)
                    {
                        VerifySmith(InspectSmith(b,owner).SequenceEqual(b.Stations),"Workshop changed");
                        SurveyTrade(a,owner,Society.Actions.SmithSitesForOrder(),b.At);
                        a.Choice=Task.Run(()=>a.Engine.NextSmith(b.Ticket,b.Stage));
                        return;
                    }
                    if (!AcceptChoice(a)) return;
                    a.Site=a.Intent.Target=="bed" ? AssignedBed(a) : b.At(a.Intent.Target);
                    a.Gate=null;
                    a.Surveyed=false;
                    a.Crossings=0;
                    b.Part=0;
                    b.Last=0;
                    b.Aisle=b.Face=null;
                    b.Planned=false;
                }
                a.Time+=dt;
                if (BedStep(a,owner,dt)) return;
                VerifySmith(a.Time<300 && MayHandle(World,a.Site,owner),"Check "+a.Intent.Target);
                string verb=a.Intent.Offer.Verb;
                if (verb=="walk")
                {
                    Write("activity","Walking to "+a.Intent.Target);
                    if (PassageStep(a,owner,dt)) return;
                    if (!b.Planned) PlanAisle(b,a.Intent.Target,owner);
                    if (b.Part==0 && b.Aisle!=null)
                    {
                        var aisle=Block(b.Aisle);
                        VerifySmith(Footing(aisle),"Clear the aisle beside the anvil");
                        if (!SmithFooting(aisle))
                        {
                            Approach(aisle.SouthCopy(),dt,aisle);
                            return;
                        }
                        Halt();
                        b.Part=1;
                    }
                    var face=b.Face==null ? null : Block(b.Face);
                    if (Adjacent(a.Site) && SmithFooting(Pos.AsBlockPos) && (face==null || Pos.AsBlockPos.Equals(face)))
                    {
                        Halt();
                        if (a.Time>=.25f) Acknowledge(true,false);
                    }
                    else Approach(a.Site,dt,face);
                    return;
                }
                VerifySmith(verb==b.Stage,"Changed smith operation");
                if (!Adjacent(a.Site) || !SmithFooting(Pos.AsBlockPos))
                {
                    // Movement can settle a fraction past the approach radius between receipts.
                    // Recenter on the same clear face only before touching any goods.
                    var face=Pos.AsBlockPos;
                    VerifySmith(Adjacent(a.Site) && Footing(face) && Read("unsettled")=="" &&
                        b.Part==0 && a.Time<5 && Math.Abs(Pos.Y-face.Y)<.05,
                        "Check floor position at "+a.Intent.Target);
                    Approach(a.Site,dt,face);
                    return;
                }
                if (path!=null) Halt();
                Pos.Yaw=(float)Math.Atan2(a.Site.X+.5-Pos.X,a.Site.Z+.5-Pos.Z);
                if (a.Time-b.Last<(verb=="shape" ? .75f : .3f)) return;
                b.Last=a.Time;
                VerifySmith(InspectSmith(b,owner).SequenceEqual(b.Stations),"Workshop changed");
                Write("unsettled",a.Intent.Token);
                int part=b.Part;
                bool completed=WorkSmith(a,b,owner);
                if (part!=b.Part || completed) Carrier().storeInv();
                if (!completed) return;
                bool done=verb=="deposit";
                b.Stage=Society.Actions.SmithOutput(verb);
                a.Ticks=Math.Max(1,(int)(a.Time*4));
                if (done)
                {
                    Stat("orders",Stat("orders")+1);
                    Write("memory","I made a copper hammer and delivered it to "+Membership.DisplayLocation(World,a.Site)+".");
                    Write("work-"+Stat("orders"),Read("memory"));
                    RememberWork("smith","hammer-copper",a.Site,b.Ticket);
                    Write("job","done");
                    Write("activity","Delivered one copper hammer");
                }
                Acknowledge(true,done);
            }
            catch(Exception ex)
            {
                World.Logger.Warning("Smith work stopped: {0}",ex.ToString());
                StopForReview(ex.Message);
                Write("smithProblem",ex.Message);
            }
        }
    }
}
