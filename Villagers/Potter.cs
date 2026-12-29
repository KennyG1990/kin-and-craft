using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        static readonly MethodInfo ClayNextLayerMethod = typeof(BlockEntityClayForm)
            .GetMethod("NextNotMatchingRecipeLayer", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(int) }, null);
        static readonly MethodInfo ClayRemoveMethod = typeof(BlockEntityClayForm)
            .GetMethod("OnRemove", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(int), typeof(Vec3i), typeof(BlockFacing), typeof(int) }, null);
        static readonly MethodInfo ClayAddMethod = typeof(BlockEntityClayForm)
            .GetMethod("OnAdd", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(int), typeof(Vec3i), typeof(int) }, null);
        static readonly FieldInfo KilnStageField = typeof(BlockEntityPitKiln)
            .GetField("currentBuildStage", BindingFlags.Instance | BindingFlags.NonPublic);

        static void VerifyPotter(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        sealed class PotterBatch : TradeBatch
        {
            internal BlockPos SupplyPos, BenchPos, KilnPos, KilnRimPos, KilnStandPos, StorePos;
            internal IInventory Store;
            internal int StartDurability, RecipeId, ClaySteps, Clay=1, Bricks;
            internal string Vessel="bowl-blue"; // #482. Or a cooking pot / smith mold.
            internal bool IsFirebricks => Bricks > 0;
            internal int FiringCount => IsFirebricks ? Bricks : 1;
            internal string Raw => IsFirebricks ? Firebricks.RawBrick : Pottery.Raw(Vessel);
            internal string Fired => IsFirebricks ? Firebricks.BurnedBrick : Pottery.Fired(Vessel);
            internal string Called => IsFirebricks ? (Bricks == 1 ? "firebrick" : $"{Bricks} firebricks") : Pottery.Called(Vessel);
            internal override string Step => OrderNote.StepOf(Stage, 0, ClaySteps);
        }
        PotterBatch potterBatch;

        internal const string KilnCoverRequired = "Shelter the kiln from rain before ordering overnight pottery.";

        // A full-day agreement allows the potter to leave the fire unattended.
        // Use the same rain map and flame cell as BEBehaviorBurning.
        internal static bool KilnCoveredForShift(IWorldAccessor world, BlockPos pit, Grant grant) =>
            grant != null && (!grant.Terms.Nights ||
                world.BlockAccessor.GetRainMapHeightAt(pit.X,pit.Z) > pit.Y+1);

        internal static bool ValidKilnPit(IWorldAccessor world, BlockPos pos, IPlayer owner)
        {
            var map = world.BlockAccessor;
            if (pos == null || owner == null || pos.dimension != 0 || pos.Y < 1 ||
                map.GetChunkAtBlockPos(pos) == null || !MayHandle(world, pos, owner) ||
                world.Claims.TestAccess(owner, pos, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted ||
                world.Claims.TestAccess(owner, pos.UpCopy(), EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted)
                return false;
            return KilnShape(world, pos) && FindKilnStand(world, pos) != null && ClearKilnSurround(world,pos,owner);
        }

        // An empty pit of one block that a pit kiln can be built in.
        static bool KilnShape(IWorldAccessor world, BlockPos pos)
        {
            var map = world.BlockAccessor;
            var pitKiln = world.GetBlock(new AssetLocation("game:pitkiln"));
            if (pitKiln == null || map.GetChunkAtBlockPos(pos) == null || !Empty(map.GetBlock(pos)) || map.GetBlockEntity(pos) != null ||
                map.GetBlock(pos, 2).BlockId != 0 || map.GetBlock(pos.UpCopy()).Replaceable < 6000)
                return false;
            foreach (var face in BlockFacing.HORIZONTALS.Append(BlockFacing.DOWN))
            {
                var wall = pos.AddCopy(face);
                if (map.GetChunkAtBlockPos(wall) == null) return false;
                var block = map.GetBlock(wall);
                if (!block.CanAttachBlockAt(map, pitKiln, wall, face.Opposite, null) ||
                    block.GetCombustibleProperties(world, null, wall) != null)
                    return false;
            }
            return true;
        }

        // The flame is one cell above the pit. Native spread can enter a
        // neighbouring cell and ignite fuel touching any face of that cell.
        // Check before accepting the site and again before consuming materials.
        static bool ClearKilnSurround(IWorldAccessor world, BlockPos pit, IPlayer owner)
        {
            var map=world.BlockAccessor;
            var flame=pit.UpCopy();
            if (AroundFlame(flame).Any(cell=>map.GetBlockEntity(cell) is BlockEntityGroundStorage)) return false;
            return NearFlame(pit).All(p=>map.GetChunkAtBlockPos(p)!=null && (!(map.GetBlock(p) is var block &&
                block.GetCombustibleProperties(world,null,p)?.BurnDuration>0) || Weed(block) && MayWeed(world,p,owner)));
        }
        static IEnumerable<BlockPos> AroundFlame(BlockPos flame) => BlockFacing.ALLFACES.Where(f=>f!=BlockFacing.DOWN).Select(f=>flame.AddCopy(f)).Append(flame);
        // Every cell that the fire could reach, without the pit itself.
        static IEnumerable<BlockPos> NearFlame(BlockPos pit) => AroundFlame(pit.UpCopy()).SelectMany(cell=>BlockFacing.ALLFACES.Select(f=>cell.AddCopy(f)).Append(cell)).Where(p=>!p.Equals(pit)).Distinct();

        static (BlockPos Rim, BlockPos Stand)? FindKilnStand(IWorldAccessor world, BlockPos pos, System.Func<BlockPos, bool> reached = null)
        {
            var map = world.BlockAccessor;
            bool Walkable(BlockPos cell) => Footing(map, cell);
            foreach (var face in BlockFacing.HORIZONTALS)
            {
                var rim = pos.UpCopy().AddCopy(face);
                var stand = rim.AddCopy(face);
                if (Walkable(rim) && Walkable(stand) && reached?.Invoke(stand) != false) return (rim, stand);
            }
            return null;
        }

        ClayFormingRecipe FindClayRecipe(ItemStack clayStack, string vessel, int tradeClay)
        {
            if (clayStack == null || clayStack.Collectible?.Code?.ToString() != "game:clay-blue") return null;
            var all = ((ICoreServerAPI)Api).GetClayformingRecipes().Where(r => r.Enabled).ToArray();
            var info = all.Select(r => new Pottery.ClayRecipeInfo(
                r.RecipeId,
                r.Output?.ResolvedItemstack?.Collectible?.Code?.Domain == "game" ? r.Output.ResolvedItemstack.Collectible.Code.Path : null,
                r.Voxels?.Cast<bool>().Count(v => v) ?? 0,
                r.Output?.ResolvedItemstack?.StackSize ?? 0,
                r.Ingredient?.SatisfiesAsIngredient(clayStack, true) == true));
            var matched = Pottery.ResolveStart(info, vessel, tradeClay);
            return all.Single(r => r.RecipeId == matched.RecipeId);
        }

        static void RequireStack(ItemSlot slot, string code, int minCount, string reason)
        {
            VerifyPotter(!slot.Empty && slot.StackSize >= minCount &&
                slot.Itemstack.Collectible.Code.ToString() == "game:" + code, reason);
        }

        static void TransferPotter(IWorldAccessor world, ItemSlot from, ItemSlot to, int count, string expectedCode, string reason)
        {
            VerifyPotter(!from.Empty && from.StackSize >= count && to.Empty &&
                from.TryPutInto(world, to, count) == count &&
                !to.Empty && to.StackSize == count &&
                to.Itemstack.Collectible.Code.ToString() == "game:" + expectedCode, reason);
            from.MarkDirty();
            to.MarkDirty();
        }

        (TradeBatch, BlockPos, string) PlanPotter(Trade trade, IPlayer owner, Site centre, Chosen chosen)
        {
            VerifyPotter(ClayNextLayerMethod != null && ClayRemoveMethod != null && ClayAddMethod != null && KilnStageField != null,
                "Clayforming or pit kiln API changed");
            PotterBatch batch = null;
            var floor = SurveyFloor(owner, centre);
            bool bricks = Firebricks.IsBrickTrade(trade);
            Search(trade, owner, centre, chosen, at =>
            {
                var b = new PotterBatch { Stage = "gather", Slots = at.Slots, SupplyPos = Block(at.Places["supply"]),
                    BenchPos = bricks ? null : Block(at.Places["bench"]), KilnPos = Block(at.Places["kiln"]).DownCopy(), StorePos = Block(at.Places["store"]) };
                b.Supply = Storehouse(World, b.SupplyPos, owner);
                // #713. How much clay or how many bricks it takes is settled before a Creative village makes the inputs.
                if (bricks) { b.Bricks = trade.Goods[0].Count; b.Vessel = null; }
                else { b.Vessel = Pottery.Of(trade); b.Clay = trade.Goods[0].Count; }
                ProductionInputs(b,trade);
                b.Store = Storehouse(World, b.StorePos, owner);
                if (bricks)
                {
                    VerifyPotter(b.Bricks is >= 1 and <= Firebricks.BatchMax, "Invalid firebrick batch size");
                    RequireStack(b.From(0), Firebricks.RawBrick, b.Bricks, "Missing raw firebricks");
                    var rawStack = b.From(0).Itemstack;
                    var rawStorage = rawStack.Collectible.GetBehavior<CollectibleBehaviorGroundStorable>()?.StorageProps;
                    var rawCombust = rawStack.Collectible.GetCombustibleProperties(World, rawStack, null);
                    VerifyPotter(rawStorage != null && rawStorage.MaxFireable >= b.Bricks &&
                        rawCombust?.SmeltingType == EnumSmeltType.Fire &&
                        rawCombust.SmeltedStack?.ResolvedItemstack?.Collectible?.Code?.ToString() == "game:" + Firebricks.BurnedBrick,
                        "Raw firebricks firing specification invalid");
                }
                else
                {
                    var recipe = FindClayRecipe(b.From(0).Itemstack, b.Vessel, b.Clay);
                    VerifyPotter(recipe != null, "Missing clayforming recipe for a " + b.Called);
                    b.RecipeId = recipe.RecipeId;
                }
                var starter = b.From(4);
                VerifyPotter(starter.StackSize == 1, "Place a single firestarter");
                b.StartDurability = starter.Itemstack.Collectible.GetRemainingDurability(starter.Itemstack);
                if (!bricks)
                    VerifyPotter(World.Claims.TestAccess(owner, b.BenchPos, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted &&
                        Vacant(b.BenchPos) && World.BlockAccessor.GetBlockEntity(b.BenchPos) == null,
                        "Choose a clear clayforming surface with standing room");
                VerifyPotter(ValidKilnPit(World, b.KilnPos, owner), "Invalid pit kiln site");
                (b.KilnRimPos, b.KilnStandPos) = FindKilnStand(World, b.KilnPos, floor.ContainsKey) ??
                    throw new InvalidOperationException("No standing space near pit kiln");
                batch = b;
            });
            return (batch, batch.KilnPos, bricks ? "Firebricks ordered." : "Pottery ordered.");
        }

        // The flame cells above every empty one block pit that can be reached. They are level with the floor.
        IEnumerable<BlockPos> KilnPits(IEnumerable<BlockPos> floor) => floor.SelectMany(stand =>
            BlockFacing.HORIZONTALS.Where(f => Footing(stand.AddCopy(f))).Select(f => stand.AddCopy(f, 2)))
            .Distinct().Where(flame => KilnShape(World, flame.DownCopy())).ToArray();

        // Why a pit cannot be fired now, or null.
        string KilnBusy(BlockPos pit, IPlayer owner) =>
            !ClearKilnSurround(World, pit, owner) ? "too close to something that burns" :
            !KilnCoveredForShift(World, pit, OurVillage?.Agreement(this)) ?
                "open to the rain. A fire that burns overnight needs shelter" :
            !ValidKilnPit(World, pit, owner) ? "locked or not yours to use" : null;

        BlockPos PotterSite(PotterBatch b, string target) => target switch
        {
            "supply" => b.SupplyPos,
            "bench" => b.BenchPos,
            "kiln" => b.KilnRimPos,
            "store" => b.StorePos,
            _ => throw new InvalidOperationException("Unexpected potter target " + target)
        };

        bool AtPotterSite(PotterBatch b, string target)
        {
            var cell = Pos.AsBlockPos;
            if (!Footing(cell)) return false;
            return target == "kiln" ? cell.Equals(b.KilnStandPos) : Adjacent(PotterSite(b, target));
        }

        BlockPos PotterLookPoint(PotterBatch b, string target) => target == "kiln" ? b.KilnPos : PotterSite(b, target);

        void PotterTick(float dt)
        {
            try
            {
                var a = action;
                var b = potterBatch;
                VerifyPotter(InVillageWorld() && a != null && b != null && b.Ticket == Read("potterOrder") &&
                    a.Identity == Read("identity") && a.WorldId == World.SavegameIdentifier && Pos.Dimension == 0 &&
                    ReferenceEquals(World.GetEntityById(EntityId), this) && ReferenceEquals(b.Pack, Carrier().Inventory),
                    "Inspect interrupted potter order");
                var owner = Founder.Beside(this,a.Owner);
                VerifyPotter(HasPermit(OurVillage?.Permit(this, a.Owner, "potter")),
                    "Potter agreement ended");
                if (a.Intent == null)
                {
                    if (a.Choice == null)
                    {
                        VerifyPotter(ReferenceEquals(Storehouse(World, b.SupplyPos, owner), b.Supply) &&
                            ReferenceEquals(Storehouse(World, b.StorePos, owner), b.Store), "Chests changed");
                        SurveyTrade(a,owner,Society.Actions.PotterSitesForOrder(b.IsFirebricks),name => PotterSite(b, name));
                        a.Choice = Task.Run(() => a.Engine.NextPotter(b.Ticket, b.Stage, b.IsFirebricks));
                        return;
                    }
                    if (!AcceptChoice(a)) return;
                    a.Site = a.Intent.Target=="bed" ? AssignedBed(a) : PotterSite(b, a.Intent.Target);
                    a.Gate = null;
                    a.Surveyed = false;
                    a.Crossings = 0;
                    a.Face = null;
                    a.Returning = a.Intent.Offer.Verb != "walk" && !(a.Intent.Target=="bed" ? BesideBed(a.Site) : AtPotterSite(b, a.Intent.Target));
                    b.Last = 0;
                }
                a.Time += dt * Pace(a);
                if (BedStep(a,owner,dt)) return;
                VerifyPotter(a.Time < 300 && MayHandle(World, a.Site, owner), "Check " + a.Intent.Target);
                string verb = a.Intent.Offer.Verb;
                if (verb == "walk" || a.Returning)
                {
                    Write("activity",Toward(a.Intent.Target));
                    if (PassageStep(a, owner, dt)) return;
                    if (AtPotterSite(b, a.Intent.Target))
                    {
                        Halt();
                        if (b.Last == 0) b.Last = a.Time;
                        if (a.Time - b.Last >= .25f &&
                            Math.Abs(ServerPos.Motion.X) < 0.001 && Math.Abs(ServerPos.Motion.Z) < 0.001)
                            Arrive(a, b);
                    }
                    else
                    {
                        b.Last = 0;
                        Approach(a.Site, dt, a.Intent.Target == "kiln" ? b.KilnStandPos : null);
                        if (!Assigned) Acknowledge(false, true);
                    }
                    return;
                }
                VerifyPotter(verb == b.Stage, "Unexpected step at " + a.Intent.Target);
                if (Pushed(a, AtPotterSite(b, a.Intent.Target), b)) return;
                var look = PotterLookPoint(b, a.Intent.Target);
                Pos.Yaw = (float)Math.Atan2(look.X + .5 - Pos.X, look.Z + .5 - Pos.Z);
                if (a.Time - b.Last < .3f) return;
                b.Last = a.Time;
                if (!WorkPotter(a, b, owner)) return;
                bool done = verb == "deposit";
                b.Stage = Society.Actions.PotterOutput(verb, b.IsFirebricks);
                a.Ticks = Math.Max(1, (int)(a.Time * 4));
                if (done)
                {
                    potterBatch = null;
                    int prior = Stat("orders");
                    if (prior > 0 && Read("work-" + prior) == "") Write("work-" + prior, Read("memory"));
                    Stat("orders", prior + 1);
                    Write("job", "done");
                    if (b.IsFirebricks)
                    {
                        Write("activity", "Delivered " + b.Called);
                        Write("memory", $"I fired {b.Called} in the pit kiln at {Membership.DisplayLocation(World, b.KilnPos)}, and stored them at {Membership.DisplayLocation(World, b.StorePos)}.");
                        Write("work-" + (prior + 1), Read("memory"));
                        RememberWork("potter", "firebricks", a.Site, b.Ticket);
                    }
                    else
                    {
                        Write("activity", "Delivered fired " + b.Called);
                        Write("memory", $"I formed a blue {b.Called} at {Membership.DisplayLocation(World, b.BenchPos)}, fired it in the pit kiln at {Membership.DisplayLocation(World, b.KilnPos)}, and stored it at {Membership.DisplayLocation(World, b.StorePos)}.");
                        Write("work-" + (prior + 1), Read("memory"));
                        RememberWork("potter", Pottery.WorkKey(b.Vessel), a.Site, b.Ticket);
                    }
                }
                Acknowledge(true, done);
            }
            catch (Exception ex)
            {
                if (!Usual(ex.Message)) World.Logger.Warning("Potter work stopped: {0}", ex.ToString());
                StopForReview(ex.Message);
                Write("potterProblem", ex.Message);
            }
        }

        bool WorkPotter(Execution a, PotterBatch b, IPlayer owner)
        {
            var pack = b.Pack;
            switch (b.Stage)
            {
                case "gather":
                    Write("activity", b.IsFirebricks ? $"Gathering {b.Called}, kiln fuel and firestarter" : "Gathering clay, kiln fuel and firestarter");
                    if (a.Time < 1f) return false;
                    VerifyPotter(ValidKilnPit(World, b.KilnPos, owner), "Pit kiln site invalid");
                    VerifyPotter(KilnCoveredForShift(World, b.KilnPos, a.Engine.Survey.Grant), KilnCoverRequired);
                    var supply = Storehouse(World, b.SupplyPos, owner);
                    VerifyPotter(ReferenceEquals(supply, b.Supply) && pack.All(s => s.Empty), "Check supply chest and pack");
                    if (b.IsFirebricks) RequireStack(b.From(0), Firebricks.RawBrick, b.Bricks, "Missing raw firebricks");
                    else RequireStack(b.From(0), "clay-blue", b.Clay, "Missing clay-blue");
                    RequireStack(b.From(1), "drygrass", 10, "Missing drygrass");
                    RequireStack(b.From(2), "stick", 8, "Missing stick");
                    RequireStack(b.From(3), "firewood", 4, "Missing firewood");
                    b.StartDurability = RefreshTool(b, 4, "firestarter", 2, "firestarter");
                    Write("unsettled", a.Intent.Token);
                    if (b.IsFirebricks) TransferPotter(World, b.From(0), pack[5], b.Bricks, Firebricks.RawBrick, "Cannot take raw firebricks");
                    else TransferPotter(World, b.From(0), pack[0], b.Clay, "clay-blue", "Cannot take blue clay");
                    TransferPotter(World, b.From(1), pack[1], 10, "drygrass", "Cannot take dry grass");
                    TransferPotter(World, b.From(2), pack[2], 8, "stick", "Cannot take sticks");
                    TransferPotter(World, b.From(3), pack[3], 4, "firewood", "Cannot take firewood");
                    TransferPotter(World, b.From(4), pack[4], 1, "firestarter", "Cannot take firestarter");
                    VerifyPotter(!pack[4].Empty && pack[4].StackSize == 1 &&
                        pack[4].Itemstack.Collectible.GetRemainingDurability(pack[4].Itemstack) == b.StartDurability &&
                        b.From(4).Empty, "Cannot verify gathered firestarter");
                    Carrier().storeInv();
                    World.BlockAccessor.GetBlockEntity(b.SupplyPos).MarkDirty(true);
                    return true;

                case "form":
                    VerifyPotter(!b.IsFirebricks, "Firebricks do not use clayforming");
                    var map = World.BlockAccessor;
                    var recipe = ((ICoreServerAPI)Api).GetClayformingRecipes().SingleOrDefault(r => r.Enabled && r.RecipeId == b.RecipeId);
                    VerifyPotter(recipe != null && recipe.Output?.ResolvedItemstack?.Collectible?.Code?.ToString() == "game:" + b.Raw,
                        "Clayforming recipe disappeared");
                    if (map.GetBlockEntity(b.BenchPos) is not BlockEntityClayForm cf)
                    {
                        Write("activity", "Placing blue clay on forming bench");
                        PullWeeds(new[] {b.BenchPos}, owner);
                        VerifyPotter(map.GetBlock(b.BenchPos).Id == 0 && map.GetBlockEntity(b.BenchPos) == null,
                            "Clayforming surface is occupied");
                        RequireStack(pack[0], "clay-blue", 1, "Missing carried blue clay");
                        var clayFormBlock = World.GetBlock(new AssetLocation("game:clayform"))
                            ?? throw new InvalidOperationException("Missing clayform block");
                        Write("unsettled", a.Intent.Token);
                        map.SetBlock(clayFormBlock.Id, b.BenchPos);
                        cf = map.GetBlockEntity(b.BenchPos) as BlockEntityClayForm
                            ?? throw new InvalidOperationException("Failed to initialize clayform block entity");
                        cf.PutClay(pack[0]);
                        cf.OnReceivedClientPacket(owner, 1001, SerializerUtil.Serialize(b.RecipeId));
                        VerifyPotter(cf.SelectedRecipe?.RecipeId == b.RecipeId &&
                            cf.SelectedRecipe?.Output?.ResolvedItemstack?.Collectible?.Code?.ToString() == "game:" + b.Raw,
                            "Failed to bind clayforming recipe");
                        cf.MarkDirty(true);
                        Carrier().storeInv();
                        return false;
                    }
                    VerifyPotter(cf.SelectedRecipe?.RecipeId == b.RecipeId &&
                        cf.SelectedRecipe?.Output?.ResolvedItemstack?.Collectible?.Code?.ToString() == "game:" + b.Raw,
                        "Clayforming recipe changed mid-work");
                    int layer = (int)ClayNextLayerMethod.Invoke(cf, new object[] { 0 });
                    int edits = 0;
                    while (layer < recipe.Pattern.Length && edits < 4)
                    {
                        bool acted = false;
                        for (int x = 0; x < 16 && edits < 4; x++)
                        for (int z = 0; z < 16 && edits < 4; z++)
                        {
                            if (cf.Voxels[x, layer, z] && !recipe.Voxels[x, layer, z])
                            {
                                VerifyPotter((bool)ClayRemoveMethod.Invoke(cf, new object[] { layer, new Vec3i(x, layer, z), BlockFacing.UP, 0 }),
                                    "Failed removing excess clay voxel");
                                b.ClaySteps++;
                                edits++;
                                acted = true;
                            }
                            else if (!cf.Voxels[x, layer, z] && recipe.Voxels[x, layer, z])
                            {
                                if (cf.AvailableVoxels <= 0 && !pack[0].Empty)
                                {
                                    Write("unsettled", a.Intent.Token);
                                    cf.PutClay(pack[0]);
                                    Carrier().storeInv();
                                }
                                VerifyPotter(cf.AvailableVoxels > 0, "Insufficient clay voxels");
                                VerifyPotter((bool)ClayAddMethod.Invoke(cf, new object[] { layer, new Vec3i(x, layer, z), 0 }),
                                    "Failed adding clay voxel");
                                b.ClaySteps++;
                                edits++;
                                acted = true;
                            }
                        }
                        if (!acted) break;
                        layer = (int)ClayNextLayerMethod.Invoke(cf, new object[] { 0 });
                    }
                    Stat("claySteps", b.ClaySteps);
                    Write("activity", $"Forming {b.Called} · step {b.ClaySteps}");
                    cf.MarkDirty(true);
                    layer = (int)ClayNextLayerMethod.Invoke(cf, new object[] { 0 });
                    if (layer < recipe.Pattern.Length) return false;

                    while (!pack[0].Empty) cf.PutClay(pack[0]); // What is left of it goes in, too.
                    cf.CheckIfFinished(owner, 0);
                    var formed = map.GetBlockEntity(b.BenchPos) as BlockEntityGroundStorage;
                    VerifyPotter(formed != null && !formed.Inventory[0].Empty &&
                        formed.Inventory[0].Itemstack.Collectible.Code.ToString() == "game:" + b.Raw &&
                        pack[5].Empty, "Expected finished raw " + b.Called);
                    TransferPotter(World, formed.Inventory[0], pack[5], 1, b.Raw, "Cannot collect raw " + b.Called);
                    VerifyPotter(formed.Inventory.All(s => s.Empty), "Bench ground storage not empty");
                    map.SetBlock(0, b.BenchPos);
                    Carrier().storeInv();
                    return true;

                case "build_kiln":
                    Write("activity", "Building and lighting pit kiln");
                    if (a.Time < 1f) return false;
                    PullWeeds(NearFlame(b.KilnPos).Append(b.KilnPos), owner);
                    VerifyPotter(ValidKilnPit(World, b.KilnPos, owner), "Pit kiln site invalid");
                    VerifyPotter(KilnCoveredForShift(World, b.KilnPos, a.Engine.Survey.Grant), KilnCoverRequired);
                    RequireStack(pack[1], "drygrass", 10, "Missing carried drygrass");
                    RequireStack(pack[2], "stick", 8, "Missing carried sticks");
                    RequireStack(pack[3], "firewood", 4, "Missing carried firewood");
                    RequireStack(pack[4], "firestarter", 1, "Missing carried firestarter");
                    int fireCount = b.FiringCount;
                    RequireStack(pack[5], b.Raw, fireCount, "Missing carried raw " + b.Called);
                    VerifyPotter(pack[4].Itemstack.Collectible.GetRemainingDurability(pack[4].Itemstack) == b.StartDurability,
                        "Unexpected firestarter wear before ignition");

                    var rawStack = pack[5].Itemstack;
                    var rawStorage = rawStack.Collectible.GetBehavior<CollectibleBehaviorGroundStorable>()?.StorageProps;
                    var rawCombust = rawStack.Collectible.GetCombustibleProperties(World, rawStack, null);
                    VerifyPotter(rawStorage != null && rawStorage.MaxFireable >= fireCount &&
                        rawCombust?.SmeltingType == EnumSmeltType.Fire &&
                        rawCombust.SmeltedStack?.ResolvedItemstack?.Collectible?.Code?.ToString() == "game:" + b.Fired,
                        "Raw " + b.Called + " firing specification invalid");

                    var pitBlock = World.GetBlock(new AssetLocation("game:pitkiln")) as BlockPitkiln
                        ?? throw new InvalidOperationException("Missing pit kiln block");
                    Write("unsettled", a.Intent.Token);
                    World.BlockAccessor.SetBlock(pitBlock.Id, b.KilnPos);
                    var pk = World.BlockAccessor.GetBlockEntity(b.KilnPos) as BlockEntityPitKiln
                        ?? throw new InvalidOperationException("Missing pit kiln block entity");
                    TransferPotter(World, pack[5], pk.Inventory[0], fireCount, b.Raw, "Cannot load raw " + b.Called + " into pit kiln");
                    pk.DetermineStorageProperties(new DummySlot(pk.Inventory[0].Itemstack));
                    pk.DetermineBuildStages();
                    VerifyPotter(pitBlock.BuildStagesByBlock.TryGetValue("*", out var stages) && stages.Length == 11,
                        "Unexpected pit kiln build stages");

                    foreach (var stage in stages)
                    {
                        ItemSlot sourceSlot = null;
                        ItemStack matchedMat = null;
                        foreach (var mat in stage.Materials)
                        {
                            var cand = pack.Skip(1).Take(3).FirstOrDefault(s => !s.Empty &&
                                s.Itemstack.Equals(World, mat.ItemStack, GlobalConstants.IgnoredStackAttributes) &&
                                s.StackSize >= mat.ItemStack.StackSize);
                            if (cand != null) { sourceSlot = cand; matchedMat = mat.ItemStack; break; }
                        }
                        VerifyPotter(sourceSlot != null && matchedMat != null, "Missing pit kiln material for stage " + stage.ElementName);
                        int need = matchedMat.StackSize;
                        for (int j = 4; j < pk.Inventory.Count && need > 0; j++)
                        {
                            int moved = sourceSlot.TryPutInto(World, pk.Inventory[j], need);
                            if (moved > 0)
                            {
                                pk.Inventory[j].MarkDirty();
                                need -= moved;
                            }
                        }
                        VerifyPotter(need == 0, "Insufficient space in pit kiln build inventory");
                        sourceSlot.MarkDirty();
                    }
                    VerifyPotter(pack[1].Empty && pack[2].Empty && pack[3].Empty, "Unused kiln fuel remained in pack");
                    KilnStageField.SetValue(pk, stages.Length);
                    pk.DetermineBuildStages();
                    VerifyPotter(pk.IsComplete && pk.CanIgnite && pk.BurnTimeHours >= 1f, "Pit kiln incomplete or cannot ignite");

                    pack[4].Itemstack.Collectible.DamageItem(World, this, pack[4], 1);
                    VerifyPotter(!pack[4].Empty && pack[4].StackSize == 1 &&
                        pack[4].Itemstack.Collectible.GetRemainingDurability(pack[4].Itemstack) == b.StartDurability - 1,
                        "Expected exact firestarter wear");
                    pack[4].MarkDirty();

                    pk.TryIgnite(owner);
                    VerifyPotter(pk.Lit && pk.GetBehavior<BEBehaviorBurning>()?.IsBurning == true &&
                        pk.BurningUntilTotalHours > World.Calendar.TotalHours,
                        "Pit kiln failed to ignite");
                    pk.MarkDirty(true);
                    Carrier().storeInv();
                    return true;

                case "fire":
                    var fireBe = World.BlockAccessor.GetBlockEntity(b.KilnPos);
                    if (fireBe is BlockEntityPitKiln activeKiln)
                    {
                        VerifyPotter(activeKiln.Lit && activeKiln.GetBehavior<BEBehaviorBurning>()?.IsBurning == true &&
                            activeKiln.IsComplete, "Pit kiln extinguished before firing completed");
                        if (RecheckFiring(a)) return false;
                        double hoursLeft = Math.Max(0, activeKiln.BurningUntilTotalHours - World.Calendar.TotalHours);
                        Write("activity", $"Firing {b.Called} in pit kiln · {hoursLeft:0.0}h left");
                        return false;
                    }
                    if (fireBe is BlockEntityGroundStorage firedGround)
                    {
                        VerifyPotter(!firedGround.Inventory[0].Empty && firedGround.Inventory[0].StackSize == b.FiringCount &&
                            firedGround.Inventory[0].Itemstack.Collectible.Code.ToString() == "game:" + b.Fired,
                            "Incomplete or spoiled firing: expected fired " + b.Called);
                        Write("activity", "Pit kiln finished firing");
                        return true;
                    }
                    throw new InvalidOperationException("Pit kiln missing or spoiled during firing");

                case "retrieve":
                    Write("activity", $"Retrieving {(b.IsFirebricks ? b.Called : "fired " + b.Called)} from pit kiln");
                    if (a.Time < 1f) return false;
                    var doneGround = World.BlockAccessor.GetBlockEntity(b.KilnPos) as BlockEntityGroundStorage;
                    VerifyPotter(doneGround != null && !doneGround.Inventory[0].Empty && pack[5].Empty,
                        "Missing fired " + b.Called + " in pit kiln");
                    Write("unsettled", a.Intent.Token);
                    TransferPotter(World, doneGround.Inventory[0], pack[5], b.FiringCount, b.Fired, "Cannot retrieve fired " + b.Called);
                    VerifyPotter(doneGround.Inventory.All(s => s.Empty), "Pit kiln storage not emptied");
                    World.BlockAccessor.SetBlock(0, b.KilnPos);
                    Carrier().storeInv();
                    return true;

                case "stow_tool":
                    Write("activity", "Returning firestarter to supply chest");
                    if (a.Time < 1f) return false;
                    var destSupply = Storehouse(World, b.SupplyPos, owner);
                    b.Clear(4);
                    VerifyPotter(ReferenceEquals(destSupply, b.Supply) && b.From(4).Empty, "Supply firestarter slot occupied");
                    RequireStack(pack[4], "firestarter", 1, "Missing carried firestarter");
                    Write("unsettled", a.Intent.Token);
                    TransferPotter(World, pack[4], b.From(4), 1, "firestarter", "Cannot return firestarter");
                    VerifyPotter(pack[4].Empty &&
                        b.From(4).Itemstack.Collectible.GetRemainingDurability(b.From(4).Itemstack) == b.StartDurability - 1,
                        "Unconfirmed firestarter return wear");
                    Carrier().storeInv();
                    World.BlockAccessor.GetBlockEntity(b.SupplyPos).MarkDirty(true);
                    return true;

                case "deposit":
                    Write("activity", "Storing " + (b.IsFirebricks ? b.Called : "fired " + b.Called));
                    if (a.Time < 1f) return false;
                    var store = Storehouse(World, b.StorePos, owner);
                    VerifyPotter(ReferenceEquals(store, b.Store), "Store chest unavailable");
                    int storeCount = b.FiringCount;
                    RequireStack(pack[5], b.Fired, storeCount, "Missing carried fired " + b.Called);
                    int capacity = 0;
                    int maxStack = pack[5].Itemstack.Collectible.MaxStackSize;
                    foreach (var s in store)
                    {
                        if (!s.CanTakeFrom(pack[5])) continue;
                        capacity += s.Empty ? maxStack : Math.Max(0, s.GetRemainingSlotSpace(pack[5].Itemstack));
                    }
                    if (capacity < storeCount)
                    {
                        a.Engine.DestinationFull = true;
                        World.BlockAccessor.GetBlockEntity(b.StorePos).MarkDirty(true);
                        Carrier().storeInv();
                        Decline($"Store full. I still have the {(b.IsFirebricks ? b.Called : "fired " + b.Called)}.");
                        return false;
                    }
                    Write("unsettled", a.Intent.Token);
                    foreach (var dest in store.Where(s => !s.Empty && s.CanTakeFrom(pack[5]) && s.GetRemainingSlotSpace(pack[5].Itemstack) > 0)
                        .Concat(store.Where(s => s.Empty && s.CanTakeFrom(pack[5]))).ToArray())
                    {
                        if (pack[5].Empty) break;
                        int moved = pack[5].TryPutInto(World, dest, pack[5].StackSize);
                        if (moved > 0) dest.MarkDirty();
                    }
                    pack[5].MarkDirty();
                    VerifyPotter(pack.All(s => s.Empty), "Pack not emptied after delivery");
                    Carrier().storeInv();
                    World.BlockAccessor.GetBlockEntity(b.StorePos).MarkDirty(true);
                    return true;

                default:
                    throw new InvalidOperationException("Unexpected potter operation " + b.Stage);
            }
        }
    }
}
