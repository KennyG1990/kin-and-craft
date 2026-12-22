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

        sealed class PotterBatch
        {
            internal string Ticket, Stage = "gather";
            internal BlockPos SupplyPos, BenchPos, KilnPos, KilnRimPos, KilnStandPos, StorePos;
            internal IInventory Supply, Store, Pack;
            internal int StartDurability, RecipeId, ClaySteps;
            internal float Last;
        }
        PotterBatch potterBatch;

        internal const string KilnCoverRequired = "Shelter the kiln from rain before ordering overnight pottery.";

        // A full-day agreement allows the potter to leave the fire unattended.
        // Use the same rain map and flame cell as BEBehaviorBurning.
        internal static bool KilnCoveredForShift(IWorldAccessor world, BlockPos pit, Grant grant) =>
            grant != null && (grant.Terms.Ends-grant.Terms.Starts <= 8.01 ||
                world.BlockAccessor.GetRainMapHeightAt(pit.X,pit.Z) > pit.Y+1);

        internal static bool ValidKilnPit(IWorldAccessor world, BlockPos pos, IPlayer owner)
        {
            var map = world.BlockAccessor;
            if (pos == null || owner == null || pos.dimension != 0 || pos.Y < 1 ||
                map.GetChunkAtBlockPos(pos) == null || !MayHandle(world, pos, owner) ||
                world.Claims.TestAccess(owner, pos, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted ||
                world.Claims.TestAccess(owner, pos.UpCopy(), EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted)
                return false;
            var pitKiln = world.GetBlock(new AssetLocation("game:pitkiln"));
            if (pitKiln == null || map.GetBlock(pos).Id != 0 || map.GetBlockEntity(pos) != null ||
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
            return FindKilnStand(world, pos) != null && ClearKilnSurround(world,pos);
        }

        // The flame is one cell above the pit. Native spread can enter a
        // neighbouring cell and ignite fuel touching any face of that cell.
        // Check before accepting the site and again before consuming materials.
        static bool ClearKilnSurround(IWorldAccessor world, BlockPos pit)
        {
            var map=world.BlockAccessor;
            var flame=pit.UpCopy();
            foreach (var cell in BlockFacing.ALLFACES.Select(f=>flame.AddCopy(f)).Append(flame))
            {
                if (cell.Equals(pit)) continue;
                if (map.GetChunkAtBlockPos(cell)==null) return false;
                if (map.GetBlockEntity(cell) is BlockEntityGroundStorage) return false;
                foreach (var face in BlockFacing.ALLFACES)
                {
                    var p=cell.AddCopy(face);
                    if (p.Equals(pit)) continue;
                    if (map.GetChunkAtBlockPos(p)==null ||
                        map.GetBlock(p).GetCombustibleProperties(world,null,p)?.BurnDuration>0)
                        return false;
                }
            }
            return true;
        }

        static (BlockPos Rim, BlockPos Stand)? FindKilnStand(IWorldAccessor world, BlockPos pos)
        {
            var map = world.BlockAccessor;
            bool Walkable(BlockPos cell) =>
                map.GetChunkAtBlockPos(cell) != null && map.GetBlock(cell).Id == 0 &&
                map.GetBlock(cell.UpCopy()).Id == 0 && map.GetBlock(cell.DownCopy()).SideSolid[BlockFacing.UP.Index];
            foreach (var face in BlockFacing.HORIZONTALS)
            {
                var rim = pos.UpCopy().AddCopy(face);
                var stand = rim.AddCopy(face);
                if (Walkable(rim) && Walkable(stand)) return (rim, stand);
            }
            return null;
        }

        ClayFormingRecipe FindBowlRecipe(ItemStack clayStack)
        {
            if (clayStack == null) return null;
            return ((ICoreServerAPI)Api).GetClayformingRecipes().FirstOrDefault(r =>
                r.Enabled && r.Ingredient.SatisfiesAsIngredient(clayStack, true) &&
                r.Output?.ResolvedItemstack?.Collectible?.Code?.ToString() == "game:bowl-blue-raw");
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

        internal string StartPotter(IPlayer owner, BlockPos supplyPos, IInventory supply, BlockPos benchPos, BlockPos kilnPos, BlockPos storePos, IInventory store)
        {
            VerifyPotter(InTestWorld() && Read("trade") == "Potter" && !Assigned && !Settling && !HasDelivery &&
                (Read("potterOrder") == "" || (Read("job") == "done" && Read("result") == "deposit completed")) &&
                Society.Installed && supplyPos != null && benchPos != null && kilnPos != null && storePos != null &&
                !supplyPos.Equals(storePos), "Potter unavailable");
            VerifyPotter(ClayNextLayerMethod != null && ClayRemoveMethod != null && ClayAddMethod != null && KilnStageField != null,
                "Clayforming or pit kiln API changed");
            VerifyPotter(ReferenceEquals(Storehouse(World, supplyPos, owner), supply) && supply.Count >= 5 &&
                ReferenceEquals(Storehouse(World, storePos, owner), store) && !ReservedMill(kilnPos),
                "Check supply and store chests");
            var existingPack = GetBehavior<EntityBehaviorVillagerInv>()?.Inventory;
            VerifyPotter(existingPack == null || (existingPack.Count == 6 && existingPack.All(s => s.Empty)),
                "Need six free pack slots");

            RequireStack(supply[0], "clay-blue", 1, "Need blue clay in slot 1 of supply chest");
            var recipe = FindBowlRecipe(supply[0].Itemstack);
            VerifyPotter(recipe != null, "Missing clayforming bowl recipe");
            RequireStack(supply[1], "drygrass", 10, "Need at least 10 dry grass in slot 2 of supply chest");
            RequireStack(supply[2], "stick", 8, "Need at least 8 sticks in slot 3 of supply chest");
            RequireStack(supply[3], "firewood", 4, "Need at least 4 firewood in slot 4 of supply chest");
            RequireStack(supply[4], "firestarter", 1, "Place one firestarter in slot 5 of supply chest");
            var starter = supply[4].Itemstack;
            int starterDur = starter.Collectible.GetRemainingDurability(starter);
            VerifyPotter(supply[4].StackSize == 1 && starterDur > 1, "Replace worn firestarter");

            var map = World.BlockAccessor;
            VerifyPotter(benchPos.dimension == 0 && map.GetChunkAtBlockPos(benchPos) != null &&
                MayHandle(World, benchPos, owner) &&
                World.Claims.TestAccess(owner, benchPos, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted &&
                map.GetBlock(benchPos).Id == 0 && map.GetBlockEntity(benchPos) == null &&
                map.GetBlock(benchPos.DownCopy()).SideSolid[BlockFacing.UP.Index] &&
                BlockFacing.HORIZONTALS.Any(f => Footing(benchPos.AddCopy(f))),
                "Choose a clear clayforming surface with standing room");
            VerifyPotter(ValidKilnPit(World, kilnPos, owner), "Invalid pit kiln site");
            var standInfo = FindKilnStand(World, kilnPos) ?? throw new InvalidOperationException("No standing space near pit kiln");
            VerifyPotter(store.Any(s => s.Empty && !store.PutLocked), "Store needs a free slot for fired pottery");

            var pack = Carrier().Inventory;
            var batch = new PotterBatch
            {
                Ticket = Guid.NewGuid().ToString("N"),
                SupplyPos = supplyPos.Copy(),
                BenchPos = benchPos.Copy(),
                KilnPos = kilnPos.Copy(),
                KilnRimPos = standInfo.Rim.Copy(),
                KilnStandPos = standInfo.Stand.Copy(),
                StorePos = storePos.Copy(),
                Supply = supply,
                Store = store,
                Pack = pack,
                StartDurability = starterDur,
                RecipeId = recipe.RecipeId
            };
            AssignDuty(kilnPos, owner, "potter");
            potterBatch = batch;
            Write("potterOrder", batch.Ticket);
            Write("result", "");
            Write("potterProblem", "");
            Stat("claySteps", 0);
            action = new Execution
            {
                Identity = Read("identity"),
                Owner = owner.PlayerUID,
                WorldId = World.SavegameIdentifier,
                Engine = new Society.Actions(World.SavegameIdentifier, Read("identity"), "potter-" + batch.Ticket)
            };
            Api.Event.OnEntityDespawn += EndExecution;
            return "Pottery ordered. " + batch.Ticket;
        }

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
                VerifyPotter(InTestWorld() && a != null && b != null && b.Ticket == Read("potterOrder") &&
                    a.Identity == Read("identity") && a.WorldId == World.SavegameIdentifier && Pos.Dimension == 0 &&
                    ReferenceEquals(World.GetEntityById(EntityId), this) && ReferenceEquals(b.Pack, Carrier().Inventory),
                    "Inspect interrupted potter order");
                var owner = World.PlayerByUid(a.Owner);
                VerifyPotter(HasPermit(Membership.For((ICoreServerAPI)Api)?.Permit(this, a.Owner, "potter")),
                    "Potter agreement ended");
                if (a.Intent == null)
                {
                    if (a.Choice == null)
                    {
                        VerifyPotter(ReferenceEquals(Storehouse(World, b.SupplyPos, owner), b.Supply) &&
                            ReferenceEquals(Storehouse(World, b.StorePos, owner), b.Store), "Chests changed");
                        SurveyTrade(a,owner,Society.Actions.PotterSitesForOrder(),name => PotterSite(b, name));
                        a.Choice = Task.Run(() => a.Engine.NextPotter(b.Ticket, b.Stage));
                        return;
                    }
                    if (!AcceptChoice(a)) return;
                    a.Site = a.Intent.Target=="bed" ? AssignedBed(a) : PotterSite(b, a.Intent.Target);
                    a.Gate = null;
                    a.Surveyed = false;
                    a.Crossings = 0;
                    b.Last = 0;
                }
                a.Time += dt;
                if (BedStep(a,owner,dt)) return;
                VerifyPotter(a.Time < 300 && MayHandle(World, a.Site, owner), "Check " + a.Intent.Target);
                string verb = a.Intent.Offer.Verb;
                if (verb == "walk")
                {
                    Write("activity", "Walking to " + a.Intent.Target);
                    if (PassageStep(a, owner, dt)) return;
                    if (AtPotterSite(b, a.Intent.Target))
                    {
                        Halt();
                        if (a.Time >= .25f) Acknowledge(true, false);
                    }
                    else
                    {
                        Approach(a.Site, dt, a.Intent.Target == "kiln" ? b.KilnStandPos : null);
                        if (!Assigned) Acknowledge(false, true);
                    }
                    return;
                }
                VerifyPotter(verb == b.Stage && AtPotterSite(b, a.Intent.Target),
                    "Check standing position at " + a.Intent.Target);
                var look = PotterLookPoint(b, a.Intent.Target);
                Pos.Yaw = (float)Math.Atan2(look.X + .5 - Pos.X, look.Z + .5 - Pos.Z);
                if (a.Time - b.Last < .3f) return;
                b.Last = a.Time;
                if (!WorkPotter(a, b, owner)) return;
                bool done = verb == "deposit";
                b.Stage = Society.Actions.PotterOutput(verb);
                a.Ticks = Math.Max(1, (int)(a.Time * 4));
                if (done)
                {
                    potterBatch = null;
                    int prior = Stat("orders");
                    if (prior > 0 && Read("work-" + prior) == "") Write("work-" + prior, Read("memory"));
                    Stat("orders", prior + 1);
                    Write("job", "done");
                    Write("activity", "Delivered fired bowl");
                    Write("memory", $"I formed a blue clay bowl at {Membership.DisplayLocation(World, b.BenchPos)}, fired it in the pit kiln at {Membership.DisplayLocation(World, b.KilnPos)}, and stored it at {Membership.DisplayLocation(World, b.StorePos)}.");
                    Write("work-" + (prior + 1), Read("memory"));
                    RememberWork("potter","blue-clay-bowl",a.Site,b.Ticket);
                }
                Acknowledge(true, done);
            }
            catch (Exception ex)
            {
                World.Logger.Warning("Potter work stopped: {0}", ex.ToString());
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
                    Write("activity", "Gathering clay, kiln fuel and firestarter");
                    if (a.Time < 1f) return false;
                    VerifyPotter(ValidKilnPit(World, b.KilnPos, owner), "Pit kiln site invalid");
                    VerifyPotter(KilnCoveredForShift(World, b.KilnPos, a.Engine.Survey.Grant), KilnCoverRequired);
                    var supply = Storehouse(World, b.SupplyPos, owner);
                    VerifyPotter(ReferenceEquals(supply, b.Supply) && pack.All(s => s.Empty), "Check supply chest and pack");
                    RequireStack(supply[0], "clay-blue", 1, "Missing clay-blue");
                    RequireStack(supply[1], "drygrass", 10, "Missing drygrass");
                    RequireStack(supply[2], "stick", 8, "Missing stick");
                    RequireStack(supply[3], "firewood", 4, "Missing firewood");
                    RequireStack(supply[4], "firestarter", 1, "Missing firestarter");
                    VerifyPotter(supply[4].StackSize == 1 &&
                        supply[4].Itemstack.Collectible.GetRemainingDurability(supply[4].Itemstack) == b.StartDurability,
                        "Firestarter changed before gather");
                    Write("unsettled", a.Intent.Token);
                    TransferPotter(World, supply[0], pack[0], 1, "clay-blue", "Cannot take blue clay");
                    TransferPotter(World, supply[1], pack[1], 10, "drygrass", "Cannot take dry grass");
                    TransferPotter(World, supply[2], pack[2], 8, "stick", "Cannot take sticks");
                    TransferPotter(World, supply[3], pack[3], 4, "firewood", "Cannot take firewood");
                    TransferPotter(World, supply[4], pack[4], 1, "firestarter", "Cannot take firestarter");
                    VerifyPotter(!pack[4].Empty && pack[4].StackSize == 1 &&
                        pack[4].Itemstack.Collectible.GetRemainingDurability(pack[4].Itemstack) == b.StartDurability &&
                        supply[4].Empty, "Cannot verify gathered firestarter");
                    Carrier().storeInv();
                    World.BlockAccessor.GetBlockEntity(b.SupplyPos).MarkDirty(true);
                    return true;

                case "form":
                    var map = World.BlockAccessor;
                    var recipe = ((ICoreServerAPI)Api).GetClayformingRecipes().SingleOrDefault(r => r.RecipeId == b.RecipeId);
                    VerifyPotter(recipe != null, "Clayforming recipe disappeared");
                    if (map.GetBlockEntity(b.BenchPos) is not BlockEntityClayForm cf)
                    {
                        Write("activity", "Placing blue clay on forming bench");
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
                        VerifyPotter(cf.SelectedRecipe?.RecipeId == b.RecipeId, "Failed to bind bowl clayforming recipe");
                        cf.MarkDirty(true);
                        Carrier().storeInv();
                        return false;
                    }
                    VerifyPotter(cf.SelectedRecipe?.RecipeId == b.RecipeId, "Clayforming recipe changed mid-work");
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
                    Write("activity", $"Forming clay bowl · step {b.ClaySteps}");
                    cf.MarkDirty(true);
                    layer = (int)ClayNextLayerMethod.Invoke(cf, new object[] { 0 });
                    if (layer < recipe.Pattern.Length) return false;

                    cf.CheckIfFinished(owner, 0);
                    var formed = map.GetBlockEntity(b.BenchPos) as BlockEntityGroundStorage;
                    VerifyPotter(formed != null && !formed.Inventory[0].Empty &&
                        formed.Inventory[0].Itemstack.Collectible.Code.ToString() == "game:bowl-blue-raw" &&
                        pack[5].Empty, "Expected finished raw blue bowl");
                    TransferPotter(World, formed.Inventory[0], pack[5], 1, "bowl-blue-raw", "Cannot collect raw bowl");
                    VerifyPotter(formed.Inventory.All(s => s.Empty), "Bench ground storage not empty");
                    map.SetBlock(0, b.BenchPos);
                    Carrier().storeInv();
                    return true;

                case "build_kiln":
                    Write("activity", "Building and lighting pit kiln");
                    if (a.Time < 1f) return false;
                    VerifyPotter(ValidKilnPit(World, b.KilnPos, owner), "Pit kiln site invalid");
                    VerifyPotter(KilnCoveredForShift(World, b.KilnPos, a.Engine.Survey.Grant), KilnCoverRequired);
                    RequireStack(pack[1], "drygrass", 10, "Missing carried drygrass");
                    RequireStack(pack[2], "stick", 8, "Missing carried sticks");
                    RequireStack(pack[3], "firewood", 4, "Missing carried firewood");
                    RequireStack(pack[4], "firestarter", 1, "Missing carried firestarter");
                    RequireStack(pack[5], "bowl-blue-raw", 1, "Missing carried raw bowl");
                    VerifyPotter(pack[4].Itemstack.Collectible.GetRemainingDurability(pack[4].Itemstack) == b.StartDurability,
                        "Unexpected firestarter wear before ignition");

                    var rawStack = pack[5].Itemstack;
                    var rawStorage = rawStack.Collectible.GetBehavior<CollectibleBehaviorGroundStorable>()?.StorageProps;
                    var rawCombust = rawStack.Collectible.GetCombustibleProperties(World, rawStack, null);
                    VerifyPotter(rawStorage != null && rawStorage.MaxFireable >= 1 &&
                        rawCombust?.SmeltingType == EnumSmeltType.Fire &&
                        rawCombust.SmeltedStack?.ResolvedItemstack?.Collectible?.Code?.ToString() == "game:bowl-blue-fired",
                        "Raw bowl firing specification invalid");

                    var pitBlock = World.GetBlock(new AssetLocation("game:pitkiln")) as BlockPitkiln
                        ?? throw new InvalidOperationException("Missing pit kiln block");
                    Write("unsettled", a.Intent.Token);
                    World.BlockAccessor.SetBlock(pitBlock.Id, b.KilnPos);
                    var pk = World.BlockAccessor.GetBlockEntity(b.KilnPos) as BlockEntityPitKiln
                        ?? throw new InvalidOperationException("Missing pit kiln block entity");
                    TransferPotter(World, pack[5], pk.Inventory[0], 1, "bowl-blue-raw", "Cannot load raw bowl into pit kiln");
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
                        Write("activity", $"Firing bowl in pit kiln · {hoursLeft:0.0}h left");
                        return false;
                    }
                    if (fireBe is BlockEntityGroundStorage firedGround)
                    {
                        VerifyPotter(!firedGround.Inventory[0].Empty && firedGround.Inventory[0].StackSize == 1 &&
                            firedGround.Inventory[0].Itemstack.Collectible.Code.ToString() == "game:bowl-blue-fired",
                            "Incomplete or spoiled firing: expected fired blue bowl");
                        Write("activity", "Pit kiln finished firing");
                        return true;
                    }
                    throw new InvalidOperationException("Pit kiln missing or spoiled during firing");

                case "retrieve":
                    Write("activity", "Retrieving fired bowl from pit kiln");
                    if (a.Time < 1f) return false;
                    var doneGround = World.BlockAccessor.GetBlockEntity(b.KilnPos) as BlockEntityGroundStorage;
                    VerifyPotter(doneGround != null && !doneGround.Inventory[0].Empty && pack[5].Empty,
                        "Missing fired bowl in pit kiln");
                    Write("unsettled", a.Intent.Token);
                    TransferPotter(World, doneGround.Inventory[0], pack[5], 1, "bowl-blue-fired", "Cannot retrieve fired bowl");
                    VerifyPotter(doneGround.Inventory.All(s => s.Empty), "Pit kiln storage not emptied");
                    World.BlockAccessor.SetBlock(0, b.KilnPos);
                    Carrier().storeInv();
                    return true;

                case "stow_tool":
                    Write("activity", "Returning firestarter to supply chest");
                    if (a.Time < 1f) return false;
                    var destSupply = Storehouse(World, b.SupplyPos, owner);
                    VerifyPotter(ReferenceEquals(destSupply, b.Supply) && destSupply[4].Empty, "Supply firestarter slot occupied");
                    RequireStack(pack[4], "firestarter", 1, "Missing carried firestarter");
                    Write("unsettled", a.Intent.Token);
                    TransferPotter(World, pack[4], destSupply[4], 1, "firestarter", "Cannot return firestarter");
                    VerifyPotter(pack[4].Empty &&
                        destSupply[4].Itemstack.Collectible.GetRemainingDurability(destSupply[4].Itemstack) == b.StartDurability - 1,
                        "Unconfirmed firestarter return wear");
                    Carrier().storeInv();
                    World.BlockAccessor.GetBlockEntity(b.SupplyPos).MarkDirty(true);
                    return true;

                case "deposit":
                    Write("activity", "Storing fired blue bowl");
                    if (a.Time < 1f) return false;
                    var store = Storehouse(World, b.StorePos, owner);
                    VerifyPotter(ReferenceEquals(store, b.Store), "Store chest unavailable");
                    RequireStack(pack[5], "bowl-blue-fired", 1, "Missing carried fired bowl");
                    Write("unsettled", a.Intent.Token);
                    var dest = store.FirstOrDefault(s => !s.Empty && s.CanTakeFrom(pack[5]) &&
                        s.Itemstack.StackSize < s.Itemstack.Collectible.MaxStackSize)
                        ?? store.FirstOrDefault(s => s.Empty && s.CanTakeFrom(pack[5]));
                    if (dest == null || pack[5].TryPutInto(World, dest, 1) != 1 || !pack[5].Empty)
                    {
                        Write("unsettled", "");
                        a.Engine.DestinationFull = true;
                        World.BlockAccessor.GetBlockEntity(b.StorePos).MarkDirty(true);
                        Carrier().storeInv();
                        Decline("Store full. I still have the fired bowl.");
                        return false;
                    }
                    pack[5].MarkDirty();
                    dest.MarkDirty();
                    VerifyPotter(pack.All(s => s.Empty), "Pack not emptied after bowl delivery");
                    Carrier().storeInv();
                    World.BlockAccessor.GetBlockEntity(b.StorePos).MarkDirty(true);
                    return true;

                default:
                    throw new InvalidOperationException("Unexpected potter operation " + b.Stage);
            }
        }
    }
}
