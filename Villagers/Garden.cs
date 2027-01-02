using System;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        const string Seedling = "game:sapling-oak-free", SnowySeedling = "game:sapling-oak-snow"; // #929. The same tree with snow on it.
        // The selected nursery chest and seed bed must share a working position.
        // A stale selection after a reload is never reconstructed from coordinates.
        sealed record Nursery(BlockPos Source, IInventory Slots, ItemSlot Input, ItemStack Seed, int Count, BlockPos Bed, Block Soil);
        sealed record SeedlingCheck(BlockPos Bed, BlockPos Stand);
        Nursery nursery;
        SeedlingCheck seedlingCheck;

        bool CanPlant(Nursery n, IPlayer owner)
        {
            if (n == null || !InVillageWorld() || !Alive || (Assigned && !n.Source.Equals(Station)) ||
                n.Source.dimension != n.Bed.dimension || n.Source.Y != n.Bed.Y ||
                n.Source.Z != n.Bed.Z || n.Source.X != n.Bed.X + 2 ||
                !ReferenceEquals(Storehouse(World,n.Source,owner),n.Slots) ||
                n.Input is DummySlot && !FreeProduction || !ReferenceEquals(n.Input.Itemstack,n.Seed) || n.Seed.StackSize != n.Count ||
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
            if (Assigned || HasDelivery || Settling || slots == null || slots.Count == 0 || (!FreeProduction && slots[0].Empty))
                throw new InvalidOperationException("Worker or seed stock unavailable.");
            var seed=FreeProduction ? new DummySlot(Ingredient("treeseed-oak",1)) : slots[0];
            var n = new Nursery(chest.Copy(),slots,seed,seed.Itemstack,seed.StackSize,soil.UpCopy(),
                World.BlockAccessor.GetBlock(soil));
            if (!CanPlant(n,owner))
                throw new InvalidOperationException($"Need oak seeds and clear, lit soil two blocks west of the chest. Selected {Membership.DisplayLocation(World,soil)}, {n.Soil.Code}, fertility {n.Soil.Fertility}, sunlight {World.BlockAccessor.GetLightLevel(n.Bed,EnumLightLevelType.OnlySunLight)}.");
            AssignDuty(n.Source,owner,"garden");
            seedlingCheck = null;
            nursery = n;
            Write("activity","Checking the nursery");
            return "Oak planting requested.";
        }

        internal string CheckSeedling(IPlayer owner, BlockPos target)
        {
            if (!InVillageWorld() || !Alive || Assigned || HasDelivery || Settling || target == null)
                throw new InvalidOperationException("Worker or nursery target unavailable.");
            var map = World.BlockAccessor;
            if (map.GetChunkAtBlockPos(target) == null)
                throw new InvalidOperationException("Nursery area is not loaded.");
            var hitCode = map.GetBlock(target)?.Code?.ToString();
            var bed = hitCode is Seedling or SnowySeedling or "game:log-grown-oak-ud"
                ? target.Copy()
                : map.GetBlock(target).Fertility > 0
                    ? target.UpCopy()
                    : throw new InvalidOperationException("Look at a nursery soil bed, oak seedling, or oak tree.");
            while (bed.Y > 1 && map.GetBlock(bed)?.Code?.ToString() == "game:log-grown-oak-ud" &&
                   map.GetBlock(bed.DownCopy())?.Code?.ToString() == "game:log-grown-oak-ud")
                bed = bed.DownCopy();
            var floor = bed.DownCopy();
            if (!MayHandle(World, bed, owner) || !MayHandle(World, floor, owner))
                throw new InvalidOperationException("Nursery bed outside village authority.");
            var stand = (from dx in Enumerable.Range(-4, 9)
                         from dz in Enumerable.Range(-4, 9)
                         where dx != 0 || dz != 0
                         orderby dx * dx + dz * dz, (dx == 1 && dz == 0) ? 0 : 1
                         select new BlockPos(bed.X + dx, bed.Y, bed.Z + dz, bed.dimension))
                .FirstOrDefault(cand => MayHandle(World, cand, owner) && Footing(cand) && ClearSite(cand, owner));
            if (stand == null)
                throw new InvalidOperationException("No clear approach to the nursery bed.");
            AssignDuty(bed, owner, "garden");
            nursery = null;
            seedlingCheck = new SeedlingCheck(bed, stand);
            Write("activity", "Checking the seedling");
            return "Seedling check requested.";
        }

        void GardenTick(Execution a, IPlayer owner, float dt)
        {
            if (seedlingCheck != null)
            {
                SeedlingCheckTick(a, owner, dt);
                return;
            }
            var n = nursery;
            if (!CanPlant(n,owner)) { nursery = null; seedlingCheck = null; Decline("Nursery changed or no longer available"); return; }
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
            a.Time += dt * Pace(a);
            if (a.Intent.Offer.Verb == "walk")
            {
                if (near)
                {
                    Halt();
                    if (a.Time >= .25f && Math.Abs(ServerPos.Motion.X) < 0.001 && Math.Abs(ServerPos.Motion.Z) < 0.001)
                        Acknowledge(true,false);
                }
                else
                {
                    Write("activity","Walking to the nursery");
                    Approach(n.Source,dt,n.Bed.EastCopy());
                    if (!Assigned) Acknowledge(false,true);
                }
                return;
            }
            if (!near || Pos.SquareDistanceTo(n.Bed.X+.5,n.Bed.Y,n.Bed.Z+.5) < .65 || a.Intent.Offer.Verb != "plant")
            {
                nursery = null;
                seedlingCheck = null;
                Decline("Need access to both soil and seed chest");
                return;
            }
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
                n.Seed.Item.OnHeldInteractStart(n.Input,this,hit,null,true,ref handling);
                map.GetBlockEntity(n.Source).MarkDirty(true);
                if (n.Input.StackSize != n.Count-1 ||
                    map.GetBlock(n.Bed).Code.ToString() is not (Seedling or SnowySeedling) ||
                    map.GetBlockEntity(n.Bed) is not BlockEntitySapling { plantedFromSeed:true, stage:EnumTreeGrowthStage.Seed })
                {
                    nursery = null;
                    StopForReview("Oak seed or placement unconfirmed");
                    return;
                }
            }
            catch (Exception ex) { nursery = null; StopForReview("Planting interrupted: "+ex.GetType().Name); return; }
            finally { Controls.ShiftKey = shift; }
            Write("job","done");
            Write("seedling","seed");
            Write("activity","Planted an oak seed");
            Stat("orders",Stat("orders")+1);
            Write("memory","I planted an oak seed at "+Membership.DisplayLocation(World,n.Bed)+".");
            Write("work-"+Stat("orders"),Read("memory"));
            RememberWork("garden","oak-seed",n.Bed);
            nursery = null;
            Acknowledge(true,true);
        }

        void SeedlingCheckTick(Execution a, IPlayer owner, float dt)
        {
            var c = seedlingCheck;
            if (c == null || !InVillageWorld() || !Alive || !c.Bed.Equals(Station) ||
                !MayHandle(World, c.Bed, owner) || !MayHandle(World, c.Bed.DownCopy(), owner) ||
                !MayHandle(World, c.Stand, owner) || !Footing(c.Stand) || !ClearSite(c.Stand, owner))
            {
                nursery = null;
                seedlingCheck = null;
                Decline("Nursery bed no longer accessible");
                return;
            }
            bool near = Pos.AsBlockPos.Equals(c.Stand) &&
                Pos.SquareDistanceTo(c.Stand.X + .5, c.Stand.Y, c.Stand.Z + .5) <= .0256 &&
                Math.Abs(c.Stand.X - c.Bed.X) <= 4 && Math.Abs(c.Stand.Z - c.Bed.Z) <= 4 && c.Stand.Y == c.Bed.Y;
            if (a.Intent == null && a.Choice == null)
            {
                string site = $"{c.Bed.dimension}-{c.Bed.X}-{c.Bed.Y}-{c.Bed.Z}";
                var option = near
                    ? new Offer("inspect", site, 2, 0, new Effect("order", 100))
                    : new Offer("walk", site, 1, 1, new Effect("access", 100));
                a.Choice = Task.Run(() => a.Engine.Choose(option));
                return;
            }
            if (a.Choice != null && !AcceptChoice(a)) return;
            a.Time += dt * Pace(a);
            if (a.Intent.Offer.Verb == "walk")
            {
                if (near)
                {
                    Halt();
                    if (a.Time >= .25f && Math.Abs(ServerPos.Motion.X) < 0.001 && Math.Abs(ServerPos.Motion.Z) < 0.001)
                        Acknowledge(true, false);
                }
                else
                {
                    Write("activity", "Walking to inspect seedling");
                    Approach(c.Stand.EastCopy(), dt, c.Stand);
                    if (!Assigned) Acknowledge(false, true);
                }
                return;
            }
            if (!near || a.Intent.Offer.Verb != "inspect")
            {
                nursery = null;
                seedlingCheck = null;
                Decline("Seedling check interrupted");
                return;
            }
            Write("activity", "Checking oak seedling");
            if (a.Time < .25f) return;
            a.Time = 0;
            if (++a.Ticks < a.Intent.Offer.Duration) return;

            var map = World.BlockAccessor;
            var block = map.GetBlock(c.Bed);
            var code = block?.Code?.ToString();
            var be = map.GetBlockEntity(c.Bed) as BlockEntitySapling;
            var soil = map.GetBlock(c.Bed.DownCopy());
            int sun = map.GetLightLevel(c.Bed, EnumLightLevelType.OnlySunLight);

            string stage = null;
            string activity = null;
            if (code == "game:log-grown-oak-ud")
            {
                stage = "mature";
                activity = "Confirmed mature oak tree";
            }
            else if (code is Seedling or SnowySeedling && be is { plantedFromSeed: true } &&
                     soil != null && soil.Fertility > 0 && sun > 0)
            {
                if (be.stage == EnumTreeGrowthStage.Sapling)
                {
                    stage = "sprouted";
                    activity = "Confirmed sprouted oak sapling";
                }
                else if (be.stage == EnumTreeGrowthStage.Seed)
                {
                    stage = "seed";
                    activity = "Confirmed living oak seed";
                }
            }

            if (stage == null)
            {
                Write("seedling", "lost");
                nursery = null;
                seedlingCheck = null;
                Decline("Seedling missing or not thriving at " + Membership.DisplayLocation(World, c.Bed));
                return;
            }

            Write("job", "done");
            Write("seedling", stage);
            Write("activity", activity);
            Stat("checks", Stat("checks") + 1);
            Write("memory", $"I confirmed the {stage} oak at {Membership.DisplayLocation(World, c.Bed)}.");
            Write("check-" + Stat("checks"), Read("memory"));
            nursery = null;
            seedlingCheck = null;
            Acknowledge(true, true);
        }
    }
}
