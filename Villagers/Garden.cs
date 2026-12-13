using System;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        // The selected nursery chest and seed bed must share a working position.
        // A stale selection after a reload is never reconstructed from coordinates.
        sealed record Nursery(BlockPos Source, IInventory Slots, ItemStack Seed, int Count, BlockPos Bed, Block Soil);
        Nursery nursery;

        bool CanPlant(Nursery n, IPlayer owner)
        {
            if (n == null || !InTestWorld() || !Alive || (Assigned && !n.Source.Equals(Station)) ||
                n.Source.dimension != n.Bed.dimension || n.Source.Y != n.Bed.Y ||
                n.Source.Z != n.Bed.Z || n.Source.X != n.Bed.X + 2 ||
                !ReferenceEquals(Storehouse(World,n.Source,owner),n.Slots) ||
                !ReferenceEquals(n.Slots[0].Itemstack,n.Seed) || n.Seed.StackSize != n.Count ||
                n.Count < 1 || n.Seed.Item is not ItemTreeSeed || n.Seed.Collectible.Code.ToString() != "game:treeseed-oak")
                return false;
            var map = World.BlockAccessor;
            var floor = n.Bed.DownCopy();
            return MayHandle(World,n.Bed,owner) && MayHandle(World,floor,owner) &&
                World.Claims.TestAccess(owner,floor,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted &&
                ClearSite(n.Bed,owner) && Footing(n.Bed.EastCopy()) &&
                ReferenceEquals(map.GetBlock(floor),n.Soil) && n.Soil.Fertility > 0 &&
                map.GetBlockEntity(n.Bed) == null && map.GetBlock(n.Bed.UpCopy()).Id == 0 &&
                map.GetLightLevel(n.Bed,EnumLightLevelType.OnlySunLight) > 0 &&
                World.GetIntersectingEntities(n.Bed,new[] { new Cuboidf(0,0,0,1,2,1) },e=>e.Alive && !ReferenceEquals(e,this)).Length == 0;
        }

        internal string PlantOak(IPlayer owner, BlockPos chest, IInventory slots, BlockPos soil)
        {
            if (Assigned || HasDelivery || Settling || slots == null || slots.Count == 0 || slots[0].Empty)
                throw new InvalidOperationException("Worker or seed stock unavailable.");
            var n = new Nursery(chest.Copy(),slots,slots[0].Itemstack,slots[0].StackSize,soil.UpCopy(),
                World.BlockAccessor.GetBlock(soil));
            if (!CanPlant(n,owner))
                throw new InvalidOperationException($"Need oak seeds and clear, lit soil two blocks west of the chest. Selected {Membership.DisplayLocation(World,soil)}, {n.Soil.Code}, fertility {n.Soil.Fertility}, sunlight {World.BlockAccessor.GetLightLevel(n.Bed,EnumLightLevelType.OnlySunLight)}.");
            AssignDuty(n.Source,owner,"garden");
            nursery = n;
            Write("activity","Checking the nursery");
            return "Oak planting requested.";
        }

        void GardenTick(Execution a, IPlayer owner, float dt)
        {
            var n = nursery;
            if (!CanPlant(n,owner)) { Decline("Nursery changed or no longer available"); return; }
            bool near = Adjacent(n.Bed) && Adjacent(n.Source) &&
                Pos.SquareDistanceTo(n.Bed.X+1.5,n.Bed.Y,n.Bed.Z+.5) <= .0256;
            if (a.Intent == null && a.Choice == null)
            {
                string site = $"{n.Bed.dimension}-{n.Bed.X}-{n.Bed.Y}-{n.Bed.Z}";
                var option = near ? new Offer("plant",site,4,0,new Effect("order",100))
                    : new Offer("walk",site,1,1,new Effect("access",100));
                a.Choice = Task.Run(() => a.Engine.Choose(option));
                return;
            }
            if (a.Choice != null && !AcceptChoice(a)) return;
            a.Time += dt;
            if (a.Intent.Offer.Verb == "walk")
            {
                if (near)
                {
                    Halt();
                    if (a.Time >= .25f) Acknowledge(true,false);
                }
                else
                {
                    Write("activity","Walking to the nursery");
                    Approach(n.Source,dt,n.Bed.EastCopy());
                    if (!Assigned) Acknowledge(false,true);
                }
                return;
            }
            if (!near || Pos.SquareDistanceTo(n.Bed.X+.5,n.Bed.Y,n.Bed.Z+.5) < .65 || a.Intent.Offer.Verb != "plant") { Decline("Need access to both soil and seed chest"); return; }
            Write("activity","Planting oak");
            if (a.Time < .25f) return;
            a.Time = 0;
            if (++a.Ticks < a.Intent.Offer.Duration) return;
            var map = World.BlockAccessor;
            var hit = new BlockSelection { Position = n.Bed.DownCopy(), Face = BlockFacing.UP,
                HitPosition = new Vec3d(.5,1,.5), Block = n.Soil };
            var handling = EnumHandHandling.NotHandled;
            bool shift = Controls.ShiftKey;
            Write("unsettled",a.Intent.Token);
            try
            {
                Controls.ShiftKey = true;
                n.Seed.Item.OnHeldInteractStart(n.Slots[0],this,hit,null,true,ref handling);
                map.GetBlockEntity(n.Source).MarkDirty(true);
                if (n.Slots[0].StackSize != n.Count-1 ||
                    map.GetBlock(n.Bed).Code.ToString() != "game:sapling-oak-free" ||
                    map.GetBlockEntity(n.Bed) is not BlockEntitySapling { plantedFromSeed:true, stage:EnumTreeGrowthStage.Seed })
                {
                    StopForReview("Oak seed or placement unconfirmed");
                    return;
                }
            }
            catch (Exception ex) { StopForReview("Planting interrupted: "+ex.GetType().Name); return; }
            finally { Controls.ShiftKey = shift; }
            Write("job","done");
            Write("activity","Planted an oak seed");
            Stat("orders",Stat("orders")+1);
            Write("memory","I planted an oak seed at "+Membership.DisplayLocation(World,n.Bed)+".");
            Write("work-"+Stat("orders"),Read("memory"));
            nursery = null;
            Acknowledge(true,true);
        }
    }
}
