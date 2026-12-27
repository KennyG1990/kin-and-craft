using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        static readonly MethodInfo OvenTryAddFuel = typeof(BlockEntityOven)
            .GetMethod("TryAddFuel", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(ItemSlot) }, null);
        static readonly MethodInfo OvenTryPut = typeof(BlockEntityOven)
            .GetMethod("TryPut", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(ItemSlot) }, null);
        static readonly FieldInfo OvenBakingData = typeof(BlockEntityOven)
            .GetField("bakingData", BindingFlags.Instance | BindingFlags.NonPublic);

        const string OvenCold = "The oven went cold before I could bake";
        static string Lost(string code) => Bread.Burnt(code) ? "The bread burned while I was away" :
            Bread.Raw(code) ? "The oven went cold before the bread was done" : null;

        static void VerifyBaker(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        sealed class BakerBatch : TradeBatch
        {
            internal BlockPos SupplyPos, OvenPos, StorePos;
            internal IInventory Store;
            internal int StartWaterCount, StartFirestarter;
            internal int ReserveCount, Loaves = 1;
            internal ItemStack Working, Reserve;
            // What they bake it from, wherever it is just now.
            internal string Kind { get; private set; }
            internal string Grain(BlockEntityOven oven = null) => Kind ??= Bread.Kind(Code(Pack[0])) ?? (oven == null ? null : Bread.Kind(Code(oven.Inventory[0]))) ??
                Bread.Kind(Code(From(0))) ?? throw new InvalidOperationException("The flour is gone");
            static string Code(ItemSlot s) => s.Itemstack?.Collectible.Code.ToString();
            internal int Water => Loaves * Bread.Litre;
        }
        BakerBatch bakerBatch;

        internal static bool ValidOven(IWorldAccessor world, BlockPos pos, IPlayer owner)
        {
            var map = world.BlockAccessor;
            if (pos == null || owner == null || pos.dimension != 0 || map.GetChunkAtBlockPos(pos) == null ||
                !MayHandle(world, pos, owner) ||
                world.Claims.TestAccess(owner, pos, EnumBlockAccessFlags.Use) != EnumWorldAccessResponse.Granted)
                return false;
            if (map.GetBlockEntity(pos) is not BlockEntityOven oven || oven.IsBurning || oven.HasFuel ||
                oven.HasBakeables || !oven.Inventory.All(s => s.Empty))
                return false;
            return BlockFacing.HORIZONTALS.Any(f => FootingCell(world, pos.AddCopy(f)));
        }

        static void RequireBakerStack(ItemSlot slot, string code, int minCount, string reason)
        {
            VerifyBaker(!slot.Empty && slot.StackSize >= minCount &&
                slot.Itemstack.Collectible.Code.ToString() == "game:" + code, reason);
        }

        static bool VerifyWaterCount(ItemStack stack, int expectedCount)
        {
            if (stack?.Block is not BlockLiquidContainerBase liquid) return false;
            var content = liquid.GetContent(stack);
            return expectedCount == 0
                ? content == null && liquid.IsEmpty(stack)
                : content?.Collectible?.Code?.ToString() == "game:waterportion" && content.StackSize == expectedCount;
        }

        static void TransferBaker(IWorldAccessor world, ItemSlot from, ItemSlot to, int count, string expectedCode, string reason)
        {
            int before = to.StackSize;
            VerifyBaker(!from.Empty && from.StackSize >= count && (to.Empty || to.CanTakeFrom(from)) &&
                from.TryPutInto(world, to, count) == count &&
                !to.Empty && to.StackSize == before + count &&
                to.Itemstack.Collectible.Code.ToString() == "game:" + expectedCode, reason);
            from.MarkDirty();
            to.MarkDirty();
        }

        // #125. A second bucket with water is the bakery's reserve. An empty working bucket
        // alone never supplies a recipe. Only an authorized refill can do that.
        static int ReserveWater(ItemSlot reserve)
        {
            if (reserve.StackSize != 1 || SmithCode(reserve) != "game:woodbucket" ||
                reserve.Itemstack.Block is not BlockLiquidContainerBase liquid) return 0;
            var water = liquid.GetContent(reserve.Itemstack);
            return water?.Collectible?.Code?.ToString() == "game:waterportion" &&
                water.StackSize >= 100 && water.StackSize <= liquid.CapacityLitres * 100 &&
                liquid.GetCurrentLitres(reserve.Itemstack) >= 1 ? water.StackSize : 0;
        }

        static void CheckBakerSupplies(BakerBatch b)
        {
            VerifyBaker(!b.From(0).Empty && Bread.Flour(SmithCode(b.From(0))) && b.From(0).StackSize >= b.Loaves, "Missing flour");
            RequireBakerStack(b.From(1), "woodbucket", 1, "Missing water bucket");
            RequireBakerStack(b.From(2), "firewood", 4, "Missing firewood");
            RequireBakerStack(b.From(3), "firestarter", 1, "Missing firestarter");
            VerifyBaker(b.From(3).StackSize == 1 &&
                b.From(3).Itemstack.Collectible.GetRemainingDurability(b.From(3).Itemstack) == b.StartFirestarter,
                "Firestarter changed before gather");
        }

        void RefillBaker(Execution a, BakerBatch b, IPlayer owner)
        {
            var supply = Storehouse(World, b.SupplyPos, owner);
            VerifyBaker(ReferenceEquals(supply, b.Supply) && !supply.PutLocked && !supply.TakeLocked &&
                b.Pack.All(s => s.Empty) && b.ReserveCount >= b.Water && ReserveWater(b.From(4)) == b.ReserveCount &&
                ReferenceEquals(b.From(4).Itemstack, b.Reserve) && ReferenceEquals(b.From(1).Itemstack, b.Working) &&
                b.Working.StackSize == 1 && VerifyWaterCount(b.Working, 0), "Check bakery water reserve and working bucket");
            CheckBakerSupplies(b);

            // Run both native operations on copies before committing either side.
            var from = b.Reserve.Clone();
            var to = b.Working.Clone();
            var water = ((BlockLiquidContainerBase)from.Block).TryTakeContent(from, b.Water);
            VerifyBaker(water?.StackSize == b.Water && water.Collectible?.Code?.ToString() == "game:waterportion" &&
                ((BlockLiquidContainerBase)to.Block).TryPutLiquid(to, water, b.Loaves) == b.Water &&
                VerifyWaterCount(from, b.ReserveCount - b.Water) && VerifyWaterCount(to, b.Water),
                "Cannot measure the bakery water");
            Write("unsettled", a.Intent.Token);
            b.From(4).Itemstack = from;
            b.From(1).Itemstack = to;
            b.Working = to;
            b.From(4).MarkDirty();
            b.From(1).MarkDirty();
            World.BlockAccessor.GetBlockEntity(b.SupplyPos).MarkDirty(true);
            VerifyBaker(VerifyWaterCount(b.From(4).Itemstack, b.ReserveCount - b.Water) &&
                VerifyWaterCount(b.From(1).Itemstack, b.Water), "Unconfirmed bakery refill");
        }

        (TradeBatch, BlockPos, string) PlanBaker(Trade trade, IPlayer owner, Site centre, Chosen chosen)
        {
            VerifyBaker(OvenTryAddFuel != null && OvenTryPut != null && OvenBakingData != null,
                "Clay oven API changed");
            BakerBatch batch = null;
            Search(trade, owner, centre, chosen, at =>
            {
                var supply = Storehouse(World, Block(at.Places["supply"]), owner);
                // An empty bucket in front of the one with water is the working bucket. It gets one litre from the other.
                int water = at.Slots[1];
                int working = FreeProduction ? -1 : supply.Take(water).ToList().FindIndex(s => SmithCode(s) == "game:woodbucket" &&
                    s.StackSize == 1 && VerifyWaterCount(s.Itemstack, 0));
                var b = new BakerBatch { SupplyPos = Block(at.Places["supply"]), OvenPos = Block(at.Places["oven"]),
                    StorePos = Block(at.Places["store"]), Supply = supply, Store = Storehouse(World, Block(at.Places["store"]), owner),
                    Slots = new[] { at.Slots[0], working < 0 ? water : working, at.Slots[2], at.Slots[3], working < 0 ? -1 : water } };
                ProductionInputs(b,trade);
                ItemSlot bucket = b.From(1), starter = b.From(3);
                b.ReserveCount = working < 0 ? 0 : ReserveWater(b.From(4));
                VerifyBaker(bucket.StackSize == 1 && bucket.Itemstack.Block is BlockLiquidContainerBase &&
                    (working < 0 || b.ReserveCount > 0), "Check the water buckets");
                b.StartWaterCount = working < 0 ? ((BlockLiquidContainerBase)bucket.Itemstack.Block).GetContent(bucket.Itemstack).StackSize : 0;
                // Bread is made from what there is most of on that place, and as much at one time as the oven holds.
                b.Loaves = Bread.Loaves(b.From(0).StackSize, working < 0 ? b.StartWaterCount : b.ReserveCount, Asked > 0 ? Asked : Bread.Oven);
                if (working >= 0) b.StartWaterCount = b.Water;
                VerifyBaker(b.From(2).Itemstack.Collectible.Attributes?.IsTrue("isClayOvenFuel") == true, "The firewood is not clay oven fuel");
                VerifyBaker(starter.StackSize == 1, "Place a single firestarter");
                VerifyBaker(ValidOven(World, b.OvenPos, owner), "Choose an empty, unlit clay oven with standing room");
                b.StartFirestarter = starter.Itemstack.Collectible.GetRemainingDurability(starter.Itemstack);
                b.Stage = b.ReserveCount > 0 ? "refill" : "gather";
                b.Working = bucket.Itemstack;
                b.Reserve = b.ReserveCount > 0 ? b.From(4).Itemstack : null;
                batch = b;
            });
            return (batch, batch.OvenPos, "Baking ordered.");
        }

        BlockPos BakerSite(BakerBatch b, string target) => target switch
        {
            "supply" => b.SupplyPos,
            "oven" => b.OvenPos,
            "store" => b.StorePos,
            _ => throw new InvalidOperationException("Unexpected baker target " + target)
        };

        bool AtBakerSite(BakerBatch b, string target) => Footing(Pos.AsBlockPos) && Adjacent(BakerSite(b, target));

        void BakerTick(float dt)
        {
            try
            {
                var a = action;
                var b = bakerBatch;
                VerifyBaker(InVillageWorld() && a != null && b != null && b.Ticket == Read("bakerOrder") &&
                    a.Identity == Read("identity") && a.WorldId == World.SavegameIdentifier && Pos.Dimension == 0 &&
                    ReferenceEquals(World.GetEntityById(EntityId), this) && ReferenceEquals(b.Pack, Carrier().Inventory),
                    "Inspect interrupted baker order");
                var owner = Founder.Beside(this,a.Owner);
                VerifyBaker(HasPermit(OurVillage?.Permit(this, a.Owner, "baker")),
                    "Baking agreement ended");
                if (a.Intent == null)
                {
                    if (a.Choice == null)
                    {
                        VerifyBaker(ReferenceEquals(Storehouse(World, b.SupplyPos, owner), b.Supply) &&
                            ReferenceEquals(Storehouse(World, b.StorePos, owner), b.Store), "Chests changed");
                        SurveyTrade(a,owner,Society.Actions.BakerSitesForOrder(),name => BakerSite(b, name));
                        a.Choice = Task.Run(() => a.Engine.NextBaker(b.Ticket, b.Stage, b.ReserveCount > 0));
                        return;
                    }
                    if (!AcceptChoice(a)) return;
                    a.Site = a.Intent.Target=="bed" ? AssignedBed(a) : BakerSite(b, a.Intent.Target);
                    a.Gate = null;
                    a.Surveyed = false;
                    a.Crossings = 0;
                    a.Face = null;
                    a.Returning = a.Intent.Offer.Verb != "walk" && !(a.Intent.Target=="bed" ? Adjacent(a.Site) : AtBakerSite(b, a.Intent.Target));
                    b.Last = 0;
                }
                a.Time += dt * Pace(a);
                if (BedStep(a,owner,dt)) return;
                VerifyBaker(a.Time < 300 && MayHandle(World, a.Site, owner), "Check " + a.Intent.Target);
                string verb = a.Intent.Offer.Verb;
                if (verb == "walk" || a.Returning)
                {
                    Write("activity",Toward(a.Intent.Target));
                    if (PassageStep(a, owner, dt)) return;
                    if (AtBakerSite(b, a.Intent.Target))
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
                        Approach(a.Site, dt);
                        if (!Assigned) Acknowledge(false, true);
                    }
                    return;
                }
                VerifyBaker(verb == b.Stage, "Unexpected step at " + a.Intent.Target);
                if (Pushed(a, AtBakerSite(b, a.Intent.Target), b)) return;
                Pos.Yaw = (float)Math.Atan2(a.Site.X + .5 - Pos.X, a.Site.Z + .5 - Pos.Z);
                // Sample quickly during active baking so the loaf is taken before charring.
                float interval = b.Stage == "bake" ? 0.05f : 0.3f;
                if (a.Time - b.Last < interval) return;
                b.Last = a.Time;
                if (!WorkBaker(a, b, owner)) return;
                bool done = verb == "deposit";
                b.Stage = Society.Actions.BakerOutput(verb);
                a.Ticks = Math.Max(1, (int)(a.Time * 4));
                if (done)
                {
                    bakerBatch = null;
                    int prior = Stat("orders");
                    if (prior > 0 && Read("work-" + prior) == "") Write("work-" + prior, Read("memory"));
                    Stat("orders", prior + 1);
                    Write("job", "done");
                    Write("activity", $"Delivered baked {b.Kind} bread");
                    Write("memory", $"I baked {(b.Loaves == 1 ? "" : $"{b.Loaves} loaves of ")}{b.Kind} bread in the clay oven at {Membership.DisplayLocation(World, b.OvenPos)} and delivered it to {Membership.DisplayLocation(World, b.StorePos)}.");
                    Write("work-" + (prior + 1), Read("memory"));
                    RememberWork("baker",b.Kind+"-bread",a.Site,b.Ticket);
                }
                Acknowledge(true, done);
            }
            catch (Exception ex)
            {
                World.Logger.Warning("Baker work stopped: {0}", ex.ToString());
                StopForReview(ex.Message);
                Write("bakerProblem", ex.Message);
            }
        }

        bool WorkBaker(Execution a, BakerBatch b, IPlayer owner)
        {
            var pack = b.Pack;
            var map = World.BlockAccessor;
            switch (b.Stage)
            {
                case "refill":
                    Write("activity", b.Loaves == 1 ? "Measuring one litre of bakery water" : $"Measuring {b.Loaves} litres of bakery water");
                    if (a.Time < 1f) return false;
                    try
                    {
                        RefillBaker(a, b, owner);
                    }
                    catch (InvalidOperationException ex) when (Read("unsettled") == "")
                    {
                        // No live slot was touched. Retire this offer in Society Sim.
                        // Once marked unsettled, only manual review can resolve an exception.
                        Write("bakerProblem", ex.Message);
                        Decline(ex.Message);
                        return false;
                    }
                    World.Logger.Notification("Bakery refill confirmed: {0} water portions transferred, {1} in reserve",
                        b.Water, b.ReserveCount - b.Water);
                    return true;

                case "gather":
                    Write("activity", "Gathering flour, water bucket and firewood");
                    if (a.Time < 1f) return false;
                    var supply = Storehouse(World, b.SupplyPos, owner);
                    VerifyBaker(ReferenceEquals(supply, b.Supply) && pack.All(s => s.Empty), "Check supply chest and pack");
                    CheckBakerSupplies(b);
                    VerifyBaker(ReferenceEquals(b.From(1).Itemstack, b.Working) &&
                        b.From(1).StackSize == 1 && b.From(1).Itemstack.Block is BlockLiquidContainerBase liquid &&
                        liquid.GetContent(b.From(1).Itemstack)?.Collectible?.Code?.ToString() == "game:waterportion" &&
                        liquid.GetContent(b.From(1).Itemstack)?.StackSize == b.StartWaterCount,
                        "Water bucket changed before gather");
                    Write("unsettled", a.Intent.Token);
                    TransferBaker(World, b.From(0), pack[0], b.Loaves, "flour-" + b.Grain(), "Cannot take flour");
                    Count(b.Loaves - 1); // The first one counted when the order began.
                    TransferBaker(World, b.From(1), pack[1], 1, "woodbucket", "Cannot take water bucket");
                    TransferBaker(World, b.From(2), pack[2], 4, "firewood", "Cannot take firewood");
                    TransferBaker(World, b.From(3), pack[3], 1, "firestarter", "Cannot take firestarter");
                    VerifyBaker(pack[1].Itemstack.Block is BlockLiquidContainerBase carriedLiquid &&
                        carriedLiquid.GetContent(pack[1].Itemstack)?.StackSize == b.StartWaterCount &&
                        b.From(1).Empty, "Cannot verify gathered water bucket");
                    VerifyBaker(!pack[3].Empty && pack[3].StackSize == 1 &&
                        pack[3].Itemstack.Collectible.GetRemainingDurability(pack[3].Itemstack) == b.StartFirestarter &&
                        b.From(3).Empty, "Cannot verify gathered firestarter");
                    Carrier().storeInv();
                    map.GetBlockEntity(b.SupplyPos).MarkDirty(true);
                    return true;

                case "mix_dough":
                    string grain = b.Grain();
                    Write("activity", $"Mixing {grain} dough with water");
                    if (a.Time < b.Loaves) return false;
                    RequireBakerStack(pack[0], "flour-" + grain, b.Loaves, "Missing carried flour");
                    RequireBakerStack(pack[1], "woodbucket", 1, "Missing carried water bucket");
                    VerifyBaker(pack[1].Itemstack.Block is BlockLiquidContainerBase bucket &&
                        bucket.GetContent(pack[1].Itemstack)?.Collectible?.Code?.ToString() == "game:waterportion" &&
                        bucket.GetContent(pack[1].Itemstack)?.StackSize == b.StartWaterCount,
                        "Carried water changed before mixing");
                    ItemSlot[] grid = { new DummySlot(pack[1].Itemstack.Clone()), new DummySlot(pack[0].Itemstack.Clone()) };
                    string mixed = "game:dough-" + grain;
                    var recipes = World.GridRecipes.Where(r => r.Enabled && r.Width == 2 && r.Height == 1 && r.Shapeless &&
                        r.RequiresTrait == null && r.Output?.ResolvedItemStack?.Collectible.Code.ToString() == mixed && r.Output.ResolvedItemStack.StackSize == 1 &&
                        r.ResolvedIngredients?.Length == 2 && r.Matches(owner, World, grid, 2)).Take(2).ToArray();
                    VerifyBaker(recipes.Length > 0, $"There is no recipe for {grain} dough");
                    var outSlot = new DummySlot();
                    recipes[0].GenerateOutputStack(grid, outSlot);
                    var dough = outSlot.Itemstack;
                    VerifyBaker(dough != null && dough.StackSize == 1 && dough.Collectible.Code.ToString() == mixed,
                        "Invalid dough recipe output");
                    dough.StackSize = b.Loaves;
                    Write("unsettled", a.Intent.Token);
                    VerifyBaker(Enumerable.Range(0, b.Loaves).All(_ => recipes[0].ConsumeInput(owner, grid, 2)) && grid[1].Empty && !grid[0].Empty &&
                        grid[0].Itemstack.Collectible.Code.ToString() == "game:woodbucket" &&
                        VerifyWaterCount(grid[0].Itemstack, b.StartWaterCount - b.Water),
                        "Dough recipe consumption did not deduct the water cleanly");
                    pack[1].Itemstack = grid[0].Itemstack;
                    pack[0].Itemstack = dough;
                    pack[0].MarkDirty();
                    pack[1].MarkDirty();
                    Carrier().storeInv();
                    return true;

                case "preheat":
                    if (StormNear(a, 180, "light the oven")) return false;
                    Write("activity", "Loading firewood and lighting clay oven");
                    if (a.Time < 4f) return false;
                    VerifyBaker(ValidOven(World, b.OvenPos, owner), "Clay oven unavailable for preheating");
                    RequireBakerStack(pack[2], "firewood", 4, "Missing carried firewood");
                    RequireBakerStack(pack[3], "firestarter", 1, "Missing carried firestarter");
                    VerifyBaker(pack[3].Itemstack.Collectible.GetRemainingDurability(pack[3].Itemstack) == b.StartFirestarter,
                        "Unexpected firestarter wear before oven ignition");
                    var heatOven = map.GetBlockEntity(b.OvenPos) as BlockEntityOven
                        ?? throw new InvalidOperationException("Missing clay oven block entity");
                    Write("unsettled", a.Intent.Token);
                    for (int i = 0; i < 4; i++)
                        VerifyBaker(OvenTryAddFuel.Invoke(heatOven, new object[] { pack[2] }) is true, "Clay oven rejected firewood");
                    VerifyBaker(pack[2].Empty && heatOven.HasFuel && heatOven.FuelSlot.StackSize == 4 && heatOven.CanIgnite(),
                        "Clay oven fuel state invalid");

                    pack[3].Itemstack.Collectible.DamageItem(World, this, pack[3], 1);
                    VerifyBaker(!pack[3].Empty && pack[3].StackSize == 1 &&
                        pack[3].Itemstack.Collectible.GetRemainingDurability(pack[3].Itemstack) == b.StartFirestarter - 1,
                        "Expected exact firestarter wear");
                    pack[3].MarkDirty();

                    VerifyBaker(heatOven.TryIgnite() && heatOven.IsBurning, "Clay oven failed to ignite");
                    heatOven.MarkDirty(true);
                    Carrier().storeInv();
                    return true;

                case "wait_heat":
                    var waitOven = map.GetBlockEntity(b.OvenPos) as BlockEntityOven
                        ?? throw new InvalidOperationException("Clay oven destroyed during preheat");
                    if (waitOven.IsBurning)
                    {
                        Write("activity", $"Preheating clay oven · {waitOven.ovenTemperature:0} C");
                        return false;
                    }
                    if (!waitOven.HasFuel && waitOven.ovenTemperature < 170f) { Spoil(OvenCold); return false; }
                    VerifyBaker(!waitOven.HasFuel, "Clay oven went out before the firewood was used up");
                    Write("activity", $"Clay oven heated to {waitOven.ovenTemperature:0} C");
                    return true;

                case "load_dough":
                    Write("activity", $"Placing {b.Grain()} dough inside clay oven");
                    if (a.Time < 0.5f) return false;
                    var putOven = map.GetBlockEntity(b.OvenPos) as BlockEntityOven
                        ?? throw new InvalidOperationException("Clay oven destroyed before loading dough");
                    if (!putOven.IsBurning && putOven.ovenTemperature < 165f) { Spoil(OvenCold); return false; }
                    VerifyBaker(!putOven.IsBurning && !putOven.HasFuel && !putOven.HasBakeables && putOven.ovenTemperature >= 165f,
                        "Clay oven not ready for dough");
                    string raised = "dough-" + b.Grain();
                    RequireBakerStack(pack[0], raised, b.Loaves, "Missing carried dough");
                    Write("unsettled", a.Intent.Token);
                    VerifyBaker(Enumerable.Range(0, b.Loaves).All(_ => OvenTryPut.Invoke(putOven, new object[] { pack[0] }) is true) && pack[0].Empty &&
                        putOven.HasBakeables && putOven.Inventory.Take(b.Loaves).All(s => SmithCode(s) == "game:" + raised),
                        "Clay oven rejected the dough");
                    putOven.MarkDirty(true);
                    Carrier().storeInv();
                    return true;

                case "bake":
                    var bakeOven = map.GetBlockEntity(b.OvenPos) as BlockEntityOven
                        ?? throw new InvalidOperationException("Clay oven destroyed while baking");
                    // #301. Whoever had to leave may come back too late. They take out what is there, and the oven is free again.
                    if (bakeOven.Inventory[0].Empty && Lost(SmithCode(pack[0])) is { } before) { Spoil(before); return false; }
                    VerifyBaker(!bakeOven.Inventory[0].Empty, "Dough vanished from clay oven");
                    string kind = b.Grain(bakeOven), loafCode = bakeOven.Inventory[0].Itemstack.Collectible.Code.ToString();
                    var loaves = bakeOven.Inventory.Take(b.Loaves).Where(s => !s.Empty).ToArray();
                    void TakeOut(string what, string why)
                    {
                        foreach (var from in loaves) TransferBaker(World, from, pack[0], 1, what, why);
                        if (OvenBakingData.GetValue(bakeOven) is OvenItemData[] data) foreach (var one in data) if (one != null) one.CurHeightMul = 1f;
                        bakeOven.MarkDirty(true);
                        Carrier().storeInv();
                    }
                    if (loaves.Any(s => SmithCode(s) != loafCode)) return false; // They are done one after the other.
                    if (Lost(loafCode) is { } lost && (Bread.Burnt(loafCode) || !bakeOven.IsBurning && bakeOven.ovenTemperature < 155f) && pack[0].Empty)
                    {
                        TakeOut(loafCode["game:".Length..], "Cannot take what is left in the oven");
                        Spoil(lost);
                        return false;
                    }
                    if (Bread.Raw(loafCode))
                    {
                        VerifyBaker(bakeOven.ovenTemperature >= 155f,
                            $"Clay oven cooled to {bakeOven.ovenTemperature:0} C before bread finished");
                        Write("activity", $"Baking {kind} bread · {bakeOven.ovenTemperature:0} C");
                        return false;
                    }
                    VerifyBaker(Bread.Done(loafCode) && pack[0].Empty, $"Unexpected oven product {loafCode}");
                    Write("unsettled", a.Intent.Token);
                    TakeOut($"bread-{kind}-perfect", "Cannot take baked loaf from oven");
                    return true;

                case "stow_tool":
                    Write("activity", "Returning water bucket and firestarter");
                    if (a.Time < 1f) return false;
                    var destSupply = Storehouse(World, b.SupplyPos, owner);
                    b.Clear(1, 3);
                    VerifyBaker(ReferenceEquals(destSupply, b.Supply) && b.From(1).Empty && b.From(3).Empty,
                        "Supply return slots occupied");
                    RequireBakerStack(pack[1], "woodbucket", 1, "Missing carried water bucket");
                    RequireBakerStack(pack[3], "firestarter", 1, "Missing carried firestarter");
                    Write("unsettled", a.Intent.Token);
                    TransferBaker(World, pack[1], b.From(1), 1, "woodbucket", "Cannot return water bucket");
                    TransferBaker(World, pack[3], b.From(3), 1, "firestarter", "Cannot return firestarter");
                    VerifyBaker(pack[1].Empty && pack[3].Empty &&
                        VerifyWaterCount(b.From(1).Itemstack, b.StartWaterCount - b.Water) &&
                        b.From(3).Itemstack.Collectible.GetRemainingDurability(b.From(3).Itemstack) == b.StartFirestarter - 1,
                        "Unconfirmed water bucket or firestarter state on return");
                    Carrier().storeInv();
                    map.GetBlockEntity(b.SupplyPos).MarkDirty(true);
                    return true;

                case "deposit":
                    string baked = $"bread-{b.Grain()}-perfect";
                    Write("activity", $"Storing baked {b.Kind} bread");
                    if (a.Time < 1f) return false;
                    var store = Storehouse(World, b.StorePos, owner);
                    VerifyBaker(ReferenceEquals(store, b.Store), "Store chest unavailable");
                    RequireBakerStack(pack[0], baked, b.Loaves, "Missing carried baked bread");
                    var free = store.FirstOrDefault(s => !s.Empty && s.CanTakeFrom(pack[0]) && s.StackSize + b.Loaves <= s.Itemstack.Collectible.MaxStackSize) ??
                        store.FirstOrDefault(s => s.Empty && s.CanTakeFrom(pack[0]));
                    if (free == null)
                    {
                        a.Engine.DestinationFull = true;
                        map.GetBlockEntity(b.StorePos).MarkDirty(true);
                        Carrier().storeInv();
                        Decline("Store full. I still have the bread.");
                        return false;
                    }
                    Write("unsettled", a.Intent.Token);
                    TransferBaker(World, pack[0], free, b.Loaves, baked, "Cannot store baked bread");
                    VerifyBaker(pack.All(s => s.Empty), "Pack not emptied after bread delivery");
                    Carrier().storeInv();
                    map.GetBlockEntity(b.StorePos).MarkDirty(true);
                    return true;

                default:
                    throw new InvalidOperationException("Unexpected baker operation " + b.Stage);
            }
        }
    }
}
