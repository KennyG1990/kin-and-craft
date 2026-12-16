using System;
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
        // #23. Only the surveyed isolated workshop. Never infer a workshop in a player save.
        static readonly (string site,int x,int z,Type type)[] SmithSites = {
            ("yard",48,24,null), ("fire",47,30,typeof(BlockEntityFirepit)),
            ("mold",47,31,typeof(BlockEntityIngotMold)), ("forge",47,32,typeof(BlockEntityForge)),
            ("anvil",49,32,typeof(BlockEntityAnvil)), ("bench",50,32,null), ("store",51,28,null)
        };
        static BlockPos SmithSite(string site)
        {
            var p=SmithSites.Single(s=>s.site==site);
            return new BlockPos(512000+p.x,4,512000+p.z,0);
        }

        static void VerifySmith(bool ok,string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        sealed class SmithBatch
        {
            internal string Ticket,Stage="gather";
            internal BlockEntity[] Stations;
            internal IInventory Pack;
            internal int Part,Blows;
            internal float Last;
            internal ItemStack Metal;
        }
        SmithBatch smithBatch;

        BlockEntity[] InspectSmith(IPlayer owner)
        {
            return SmithSites.Select(s=>{
                var p=SmithSite(s.site);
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

        // Read only. A rejected request leaves even the previous ticket and pack intact.
        void CheckSmithBatch(IPlayer owner, IInventory pack)
        {
            var yard=Storehouse(World,SmithSite("yard"),owner);
            var bench=Storehouse(World,SmithSite("bench"),owner);
            var store=Storehouse(World,SmithSite("store"),owner);
            VerifySmith(yard.Count>=6 && bench.Count>=2,"Check workshop chests");
            RequireGoods(yard[0],"firewood");
            RequireGoods(yard[1],"charcoal",10);
            RequireGoods(yard[2],"nugget-nativecopper",20);
            var tools=yard;
            if (Read("smithOrder")=="")
                VerifySmith(pack==null || (pack.Count==6 && pack.All(s=>s.Empty)),"Need six free pack slots");
            else
            {
                VerifySmith(pack!=null && pack.Count==6 && pack.Take(3).All(s=>s.Empty),"Check smith pack");
                tools=pack;
            }
            SmithTool(tools[3],"firestarter",2);
            SmithTool(tools[4],"tongs",2);
            RequireGoods(tools[5],"crucible-blue-fired");
            SmithTool(bench[0],"hammer-copper",HammerBlows.Length);
            RequireGoods(bench[1],"stick");
            VerifySmith(bench[1].StackSize==1,"Place one handle at the bench");
            VerifySmith(store.Any(s=>s.Empty && s.CanTakeFrom(bench[0])),"Need a free hammer slot");
            var pit=(BlockEntityFirepit)World.BlockAccessor.GetBlockEntity(SmithSite("fire"));
            var mold=(BlockEntityIngotMold)World.BlockAccessor.GetBlockEntity(SmithSite("mold"));
            var forge=(BlockEntityForge)World.BlockAccessor.GetBlockEntity(SmithSite("forge"));
            var anvil=(BlockEntityAnvil)World.BlockAccessor.GetBlockEntity(SmithSite("anvil"));
            VerifySmith(!pit.IsBurning && !pit.IsSmoldering && pit.Inventory.All(s=>s.Empty),"Need a cold empty hearth");
            VerifySmith(mold.FillLevelLeft==0 && mold.ContentsLeft==null && !mold.ShatteredLeft,"Check the ingot mold");
            VerifySmith(!forge.IsBurning && forge.Inventory.All(s=>s.Empty),"Need an idle empty forge");
            VerifySmith(anvil.WorkItemStack==null,"Empty the anvil first");
        }

        internal string StartSmith(IPlayer owner)
        {
            VerifySmith(InTestWorld() && Read("trade")=="Smith" && !Assigned && !Settling && !HasDelivery &&
                (Read("smithOrder")=="" || (Read("job")=="done" && Read("result")=="deposit completed")) &&
                Society.Installed && !ReservedMill(SmithSite("anvil")),"Smith unavailable");
            var sites=InspectSmith(owner);
            CheckSmithBatch(owner,GetBehavior<EntityBehaviorVillagerInv>()?.Inventory);
            var pack=Carrier().Inventory;
            var batch=new SmithBatch { Ticket=Guid.NewGuid().ToString("N"),Stations=sites,Pack=pack };
            AssignDuty(SmithSite("anvil"),owner,"smith");
            smithBatch=batch;
            Write("smithOrder",batch.Ticket);
            Write("result","");
            Stat("blows",0);
            action=new Execution { Identity=Read("identity"), Owner=owner.PlayerUID, WorldId=World.SavegameIdentifier,
                Engine=new Society.Actions(World.SavegameIdentifier,Read("identity"),"smith-"+batch.Ticket) };
            Api.Event.OnEntityDespawn+=EndExecution;
            return "Copper hammer ordered. "+batch.Ticket;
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
                        VerifySmith(InspectSmith(owner).SequenceEqual(b.Stations),"Workshop changed");
                        SurveyTrade(a,owner,Society.Actions.SmithSitesForOrder(),SmithSite);
                        a.Choice=Task.Run(()=>a.Engine.NextSmith(b.Ticket,b.Stage));
                        return;
                    }
                    if (!AcceptChoice(a)) return;
                    a.Site=a.Intent.Target=="bed" ? AssignedBed(a) : SmithSite(a.Intent.Target);
                    a.Gate=null;
                    a.Surveyed=false;
                    a.Crossings=0;
                    b.Part=0;
                    b.Last=0;
                }
                a.Time+=dt;
                if (BedStep(a,owner,dt)) return;
                VerifySmith(a.Time<300 && MayHandle(World,a.Site,owner),"Check "+a.Intent.Target);
                string verb=a.Intent.Offer.Verb;
                if (verb=="walk")
                {
                    Write("activity","Walking to "+a.Intent.Target);
                    if (PassageStep(a,owner,dt)) return;
                    // Cross the bench/forge row through the clear aisle. Going straight
                    // across the anvil lets the native traverser step up onto its edge.
                    if (b.Part==0 && (a.Intent.Target=="forge" || b.Stage=="haft"))
                    {
                        var workFace=SmithSite("forge").EastCopy();
                        var aisle=workFace.NorthCopy();
                        VerifySmith(Footing(aisle),"Clear the aisle beside the anvil");
                        if (!SmithFooting(aisle))
                        {
                            Approach(workFace,dt,aisle);
                            return;
                        }
                        Halt();
                        b.Part=1;
                    }
                    if (Adjacent(a.Site) && SmithFooting(Pos.AsBlockPos))
                    {
                        Halt();
                        if (a.Time>=.25f) Acknowledge(true,false);
                    }
                    else Approach(a.Site,dt);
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
                VerifySmith(InspectSmith(owner).SequenceEqual(b.Stations),"Workshop changed");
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
