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
        static void VerifySmith(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        sealed class SmithBatch : TradeBatch
        {
            internal BlockEntity[] Stations;
            internal IReadOnlyDictionary<string,Site> Places;
            internal Site Aisle,Face;
            internal bool Planned,Passed,CreativeTools;
            internal BlockPos At(string site) => Block(Places[site]);
            internal int Part,Blows; // Within one step. Goods are already at the station then.
            internal ItemStack Metal;
            internal Forging Makes=Forging.All[0];
            internal List<Blow> Plan; // The blows that are left. After a restart they think of them again.
            internal override string Step => OrderNote.StepOf(Stage,Part,Blows);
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
            // They carry their own tools from one order to the next.
            var tools=pack==null || pack[3].Empty ? Enumerable.Range(3,3).Select(i=>b.From(i,yard)).ToArray() : pack.Skip(3).ToArray();
            SmithTool(tools[0],"firestarter",2);
            SmithTool(tools[1],"tongs",2);
            RequireGoods(tools[2],"crucible-blue-fired");
            VerifySmith(store!=null && store.Any(s=>s.Empty && s.CanTakeFrom(b.From(6,bench))),"Need a free hammer slot");
            foreach (var site in new[] {"fire","mold","forge","anvil"})
                VerifySmith(StationBusy(World,World.BlockAccessor.GetBlockEntity(b.At(site)))==null,"Check the "+site);
            VerifySmith(ForgeStand(b,owner).Face!=null,"Clear a place to stand at the forge");
        }

        (Site Face,Site Aisle) ForgeStand(SmithBatch b,IPlayer owner)
        {
            var forge=Block(b.Places["forge"]);
            var ways=Look(owner,Pos.AsBlockPos,new[] {forge}).Ways;
            return SmithShop.Stand(b.Places["forge"],b.Places["anvil"],c=>Footing(Block(c)) && ways.To(At(Block(c)))!=null);
        }

        // They carry their own tools from one order to the next, and need no others then.
        static Trade Equipped(IInventory pack,Forging makes=null)
        {
            var trade=(makes ?? Forging.All[0]).From(Trade.All["smith"]);
            return pack is {Count:>3} && !pack[3].Empty ? trade.With(-1,"firestarter","tongs","crucible-blue-fired") : trade;
        }

        (TradeBatch,BlockPos,string) PlanSmith(Trade trade,IPlayer owner,Site centre,Chosen chosen,IInventory pack)
        {
            CheckSmithPack(pack);
            var makes=Forging.Of(trade.Makes[0]);
            trade=Equipped(pack,makes);
            SmithBatch batch=null;
            Search(trade,owner,centre,chosen,at=>
            {
                var b=new SmithBatch { Stage="gather",Places=at.Places,Slots=at.Slots,Makes=makes };
                b.Stations=InspectSmith(b,owner);
                ProductionInputs(b,trade);
                b.CreativeTools=b.Inputs!=null && (pack==null || pack.Count<=3 || pack[3].Empty);
                CheckSmithBatch(b,owner,pack);
                batch=b;
            });
            return (batch,batch.At("anvil"),char.ToUpperInvariant(makes.Called[0])+makes.Called[1..]+" ordered.");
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
        // Snow on the floor lifts them a little, which is no harm (#265).
        bool SmithFooting(BlockPos cell) =>
            Pos.AsBlockPos.Equals(cell) && Math.Abs(Pos.Y-Level(cell))<.05 &&
            Math.Abs(Pos.X-cell.X-.5)<.30 && Math.Abs(Pos.Z-cell.Z-.5)<.30 && Footing(cell);

        void SmithTick(float dt)
        {
            try
            {
                var a=action;
                var b=smithBatch;
                VerifySmith(InVillageWorld() && a!=null && b!=null && b.Ticket==Read("smithOrder") &&
                    a.Identity==Read("identity") && a.WorldId==World.SavegameIdentifier && Pos.Dimension==0 &&
                    ReferenceEquals(World.GetEntityById(EntityId),this) && ReferenceEquals(b.Pack,Carrier().Inventory),
                    "Inspect interrupted smith order");
                var owner=Founder.Beside(this,a.Owner);
                VerifySmith(HasPermit(OurVillage?.Permit(this,a.Owner,"smith")),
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
                    a.Face=null;
                    a.Returning=a.Intent.Offer.Verb!="walk" && !(a.Intent.Target=="bed" ? BesideBed(a.Site) : Adjacent(a.Site) && SmithFooting(Pos.AsBlockPos));
                    b.Last=0;
                    b.Aisle=b.Face=null;
                    b.Planned=b.Passed=false;
                }
                a.Time+=dt*Pace(a);
                if (BedStep(a,owner,dt)) return;
                VerifySmith(a.Time<300 && MayHandle(World,a.Site,owner),"Check "+a.Intent.Target);
                string verb=a.Intent.Offer.Verb;
                if (verb=="walk" || a.Returning)
                {
                    Write("activity",Toward(a.Intent.Target));
                    if (PassageStep(a,owner,dt)) return;
                    if (!b.Planned) PlanAisle(b,a.Intent.Target,owner);
                    if (!b.Passed && b.Aisle!=null)
                    {
                        var aisle=Block(b.Aisle);
                        VerifySmith(Footing(aisle),"Clear the aisle beside the anvil");
                        if (!SmithFooting(aisle))
                        {
                            Approach(aisle.SouthCopy(),dt,aisle);
                            return;
                        }
                        Halt();
                        b.Passed=true;
                    }
                    var face=b.Face==null ? null : Block(b.Face);
                    if (Adjacent(a.Site) && SmithFooting(Pos.AsBlockPos) && (face==null || Pos.AsBlockPos.Equals(face)))
                    {
                        Halt();
                        if (a.Time>=.25f) Arrive(a,b);
                    }
                    // Something low beside this place, such as a bed, can still carry a foot. Then they go on to the middle.
                    else Approach(a.Site,dt,face ?? (Adjacent(a.Site) && Footing(Pos.AsBlockPos) ? Pos.AsBlockPos : null));
                    return;
                }
                VerifySmith(verb==b.Stage,"Changed smith operation");
                if (!Adjacent(a.Site) || !SmithFooting(Pos.AsBlockPos))
                {
                    // Movement can settle a fraction past the approach radius between receipts.
                    // Recenter on the same clear face only before touching any goods.
                    var face=Pos.AsBlockPos;
                    if (Adjacent(a.Site) && Footing(face) && Read("unsettled")=="" &&
                        b.Part==0 && a.Time<5 && Math.Abs(Pos.Y-Level(face))<.05) Approach(a.Site,dt,face);
                    else Pushed(a,false,b);
                    return;
                }
                if (path!=null) Halt();
                Pos.Yaw=(float)Math.Atan2(a.Site.X+.5-Pos.X,a.Site.Z+.5-Pos.Z);
                if (a.Time-b.Last<(verb=="shape" ? Math.Min(.5f,19f/Math.Max(38,b.Blows+(b.Plan?.Count ?? 0))) : .3f)) return; // Copper gets cold.
                b.Last=a.Time;
                VerifySmith(InspectSmith(b,owner).SequenceEqual(b.Stations),"Workshop changed");
                Write("unsettled",a.Intent.Token);
                int part=b.Part;
                bool completed=WorkSmith(a,b,owner);
                if (part!=b.Part || completed) Carrier().storeInv();
                if (!completed) return;
                bool done=verb=="deposit";
                b.Stage=Society.Actions.SmithOutput(verb);
                b.Part=b.Blows=0;
                a.Ticks=Math.Max(1,(int)(a.Time*4));
                if (done)
                {
                    Stat("orders",Stat("orders")+1);
                    Write("memory",$"I made a {b.Makes.Called} and delivered it to "+Membership.DisplayLocation(World,a.Site)+".");
                    Write("work-"+Stat("orders"),Read("memory"));
                    RememberWork("smith",b.Makes.Tool,a.Site,b.Ticket);
                    Write("job","done");
                    Write("activity","Delivered one "+b.Makes.Called);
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
