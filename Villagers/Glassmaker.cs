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
        static readonly FieldInfo BloomeryInvField = typeof(BlockEntityBloomery)
            .GetField("bloomeryInv", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo BloomeryUntilField = typeof(BlockEntityBloomery)
            .GetField("burningUntilTotalDays", BindingFlags.Instance | BindingFlags.NonPublic);

        static void VerifyGlass(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        sealed class GlassBatch : TradeBatch
        {
            internal BlockPos SupplyPos, BloomeryPos, StorePos;
            internal IInventory Store;
            internal int StartFirestarter, StartPickaxe, BrickCount = GlassParts.BaseBricks + GlassParts.ChimneyBricks, BaseSlot = -1, ChimneySlot = -1;
            internal bool Replacement, HaveBase, HaveChimney, BasePlaced;
            internal int Fires = 1; // #661. How many times four quartz and a piece of charcoal go in at once.
            internal BlockEntityBloomery BuiltBase;
            internal readonly List<(EntityItem Item,string Code,int Count)> Drops = new();
        }
        GlassBatch glassBatch;

        static bool FootingCell(IWorldAccessor world, BlockPos cell) => Footing(world.BlockAccessor, cell);

        internal static bool ValidBloomery(IWorldAccessor world, BlockPos pos, IPlayer owner)
        {
            var map = world.BlockAccessor;
            var top = pos?.UpCopy();
            if (pos == null || owner == null || pos.dimension != 0 || map.GetChunkAtBlockPos(pos) == null ||
                !MayHandle(world, pos, owner) || !MayHandle(world, top, owner) ||
                world.Claims.TestAccess(owner, pos, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted ||
                world.Claims.TestAccess(owner, top, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted)
                return false;
            if (map.GetBlock(pos) is not BlockBloomery || map.GetBlock(top).Code?.Path != "bloomerychimney")
                return false;
            if (map.GetBlockEntity(pos) is not BlockEntityBloomery be || be.IsBurning)
                return false;
            if (BloomeryInvField?.GetValue(be) is not IInventory inv || inv.Count != 3 || !inv.All(s => s.Empty))
                return false;
            return BlockFacing.HORIZONTALS.Any(f => FootingCell(world, pos.AddCopy(f)));
        }

        // #673. Cold, unlit bloomery that still holds finished glass or leftover items and can be broken by a worker.
        internal static bool AbandonedFurnace(IWorldAccessor world, BlockPos pos, IPlayer owner)
        {
            var map = world.BlockAccessor;
            if (pos == null || owner == null || pos.dimension != 0 || map.GetChunkAtBlockPos(pos) == null ||
                !MayHandle(world, pos, owner) ||
                world.Claims.TestAccess(owner, pos, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted)
                return false;
            var top = pos.UpCopy();
            if (map.GetBlock(top).Code?.Path == "bloomerychimney" &&
                (!MayHandle(world, top, owner) ||
                 world.Claims.TestAccess(owner, top, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted))
                return false;
            if (map.GetBlock(pos) is not BlockBloomery ||
                map.GetBlockEntity(pos) is not BlockEntityBloomery be || be.IsBurning)
                return false;
            if (BloomeryInvField?.GetValue(be) is not IInventory inv || inv.All(s => s.Empty))
                return false;
            return BlockFacing.HORIZONTALS.Any(f => FootingCell(world, pos.AddCopy(f)));
        }

        static void RequireGlassStack(ItemSlot slot, string code, int minCount, string reason)
        {
            VerifyGlass(!slot.Empty && slot.StackSize >= minCount &&
                slot.Itemstack.Collectible.Code.ToString() == "game:" + code, reason);
        }

        static void TransferGlass(IWorldAccessor world, ItemSlot from, ItemSlot to, int count, string expectedCode, string reason)
        {
            VerifyGlass(!from.Empty && from.StackSize >= count && to.Empty &&
                from.TryPutInto(world, to, count) == count &&
                !to.Empty && to.StackSize == count &&
                to.Itemstack.Collectible.Code.ToString() == "game:" + expectedCode, reason);
            from.MarkDirty();
            to.MarkDirty();
        }

        // A new bloomery in the place of the last one, out of its own bricks or finished parts.
        static readonly Trade Rebuild = GlassParts.RebuildTrade(Trade.All["glass"], GlassParts.BaseBricks + GlassParts.ChimneyBricks);

        // Why they cannot build there, or null.
        string NoRoom(BlockPos last, IPlayer owner) =>
            World.BlockAccessor.GetBlockEntity(last) is BlockEntityBloomery || BuildableGlass(last, owner, false) ? null :
            $"There is no room for a new bloomery at {Membership.DisplayLocation(World, last)}. Nothing and nobody may stand there.";

        (TradeBatch, BlockPos, string) PlanGlass(Trade trade, IPlayer owner, Site centre, Chosen chosen)
        {
            VerifyGlass(BloomeryInvField != null && BloomeryUntilField != null, "Bloomery API changed");
            GlassBatch batch = null;
            void Check(Found at, bool rebuild)
            {
                var b = new GlassBatch { Replacement = rebuild, Stage = rebuild ? "take_bricks" : "gather", Slots = at.Slots,
                    SupplyPos = Block(at.Places["supply"]), BloomeryPos = Block(at.Places["bloomery"]), StorePos = Block(at.Places["store"]) };
                b.Supply = Storehouse(World, b.SupplyPos, owner);
                ProductionInputs(b,rebuild ? Rebuild : trade);
                b.Store = Storehouse(World, b.StorePos, owner);
                ItemSlot quartz = b.From(0), fuel = b.From(1), starter = b.From(2), pick = b.From(3), bricks = b.From(4);
                var quartzCombust = quartz.Itemstack.Collectible.GetCombustibleProperties(World, quartz.Itemstack, null);
                VerifyGlass(quartzCombust != null &&
                    quartzCombust.MeltingPoint >= BlockEntityBloomery.MinTemp &&
                    quartzCombust.MeltingPoint < BlockEntityBloomery.MaxTemp &&
                    quartzCombust.SmeltedRatio == 4 &&
                    quartzCombust.SmeltedStack?.ResolvedItemstack?.Collectible?.Code?.ToString() == "game:glass-plain" &&
                    quartzCombust.SmeltedStack.ResolvedItemstack.StackSize == 2,
                    "Invalid quartz bloomery smelting specification");
                var fuelCombust = fuel.Itemstack.Collectible.GetCombustibleProperties(World, fuel.Itemstack, null);
                VerifyGlass(fuelCombust != null && fuelCombust.BurnTemperature >= 1200 && fuelCombust.BurnDuration > 30f,
                    "Invalid charcoal bloomery fuel specification");
                VerifyGlass(starter.StackSize == 1 && pick.StackSize == 1, "Place a single firestarter and copper pickaxe");
                if (rebuild)
                {
                    bool placedNow = World.BlockAccessor.GetBlock(b.BloomeryPos) is BlockBloomery;
                    if (FreeProduction)
                    {
                        b.BrickCount = placedNow ? GlassParts.ChimneyBricks : GlassParts.BaseBricks + GlassParts.ChimneyBricks;
                        b.BaseSlot = -1;
                        b.ChimneySlot = -1;
                        b.HaveBase = false;
                        b.HaveChimney = false;
                        b.BasePlaced = placedNow;
                    }
                    else
                    {
                        var plan = GlassParts.Plan(b.Supply.Select(Stocked).ToArray(), placedNow);
                        VerifyGlass(plan.Ready, $"Need {plan.Missing} to rebuild");
                        b.BrickCount = plan.BricksNeeded;
                        b.BaseSlot = plan.BaseSlot;
                        b.ChimneySlot = plan.ChimneySlot;
                        b.HaveBase = plan.HaveBase;
                        b.HaveChimney = plan.HaveChimney;
                        b.BasePlaced = placedNow;
                    }
                }
                VerifyGlass(bricks.Empty || bricks.StackSize - (rebuild ? b.BrickCount : 0) + 12 <= bricks.Itemstack.Collectible.MaxStackSize,
                    "Leave room for twelve recovered firebricks");
                VerifyGlass(rebuild ? CanRebuild(b.BloomeryPos, owner, out _) : ValidBloomery(World, b.BloomeryPos, owner),
                    "Choose an empty, unlit bloomery with a chimney and standing room");
                b.StartFirestarter = starter.Itemstack.Collectible.GetRemainingDurability(starter.Itemstack);
                b.StartPickaxe = pick.Itemstack.Collectible.GetRemainingDurability(pick.Itemstack);
                b.Fires = Math.Clamp(Math.Min(OurVillage?.Fires(this) ?? 1, Math.Min(quartz.StackSize / 4, fuel.StackSize)), 1, Glazing.Fires);
                batch = b;
            }
            // Breaking the bloomery is part of the work. When there is no other, they build a new one in its place.
            // #673. Fall back to village-remembered bloomery sites when the previous glassmaker died.
            var known = KnownBloomeries().ToArray();
            var pick = chosen.GetValueOrDefault("bloomery");
            var last = pick != null ? known.FirstOrDefault(b => Spot(b) == pick)
                : known.FirstOrDefault(b => CanRebuild(b, owner, out _)) ?? LastBloomery() ?? known.FirstOrDefault();
            bool here = last != null && (pick == null || pick == Spot(last));
            bool spent = known.Any(b => (pick == null || Spot(b) == pick) && CanRebuild(b, owner, out _));
            string problem = null, none = $"This village has no {trade.Name}.";
            if (!spent || pick == null)
            {
                try { Search(trade, owner, centre, chosen, at => Check(at, false)); }
                catch (InvalidOperationException e) when (spent) { problem = e.Message; }
                catch (InvalidOperationException e) when (here && NoRoom(last, owner) != null)
                {
                    throw new InvalidOperationException((pick == null && e.Message != none ? e.Message + " " : "") + NoRoom(last, owner));
                }
            }
            if (batch == null)
            {
                try
                {
                    Search(Rebuild, owner, centre, chosen, at => Check(at, true));
                }
                catch (InvalidOperationException e) when (problem != null && problem != none)
                {
                    throw new InvalidOperationException(problem + " " + e.Message);
                }
            }
            return (batch, batch.BloomeryPos, "Glassmaking ordered.");
        }

        BlockPos GlassSite(GlassBatch b, string target) => target switch
        {
            "supply" => b.SupplyPos,
            "bloomery" => b.BloomeryPos,
            "store" => b.StorePos,
            _ => throw new InvalidOperationException("Unexpected glassmaker target " + target)
        };

        bool AtGlassSite(GlassBatch b, string target) => Footing(Pos.AsBlockPos) && Adjacent(GlassSite(b, target));

        void GlassTick(float dt)
        {
            try
            {
                var a = action;
                var b = glassBatch;
                VerifyGlass(InVillageWorld() && a != null && b != null && b.Ticket == Read("glassOrder") &&
                    a.Identity == Read("identity") && a.WorldId == World.SavegameIdentifier && Pos.Dimension == 0 &&
                    ReferenceEquals(World.GetEntityById(EntityId), this) && ReferenceEquals(b.Pack, Carrier().Inventory),
                    "Inspect interrupted glassmaker order");
                var owner = Founder.Beside(this,a.Owner);
                VerifyGlass(HasPermit(OurVillage?.Permit(this, a.Owner, "glass")),
                    "Glassmaking agreement ended");
                if (a.Intent == null)
                {
                    if (a.Choice == null)
                    {
                        VerifyGlass(ReferenceEquals(Storehouse(World, b.SupplyPos, owner), b.Supply) &&
                            ReferenceEquals(Storehouse(World, b.StorePos, owner), b.Store), "Chests changed");
                        SurveyTrade(a,owner,Society.Actions.GlassSitesForOrder(),name => GlassSite(b, name));
                        a.Choice = Task.Run(() => a.Engine.NextGlass(b.Ticket, b.Stage, b.Replacement));
                        return;
                    }
                    if (!AcceptChoice(a)) return;
                    a.Site = a.Intent.Target=="bed" ? AssignedBed(a) : GlassSite(b, a.Intent.Target);
                    a.Gate = null;
                    a.Surveyed = false;
                    a.Crossings = 0;
                    a.Face = null;
                    a.Returning = a.Intent.Offer.Verb != "walk" && !(a.Intent.Target=="bed" ? BesideBed(a.Site) : AtGlassSite(b, a.Intent.Target));
                    b.Last = 0;
                }
                a.Time += dt * Pace(a);
                if (BedStep(a,owner,dt)) return;
                VerifyGlass(a.Time < 300 && MayHandle(World, a.Site, owner), "Check " + a.Intent.Target);
                string verb = a.Intent.Offer.Verb;
                if (verb == "walk" || a.Returning)
                {
                    Write("activity",Toward(a.Intent.Target));
                    if (PassageStep(a, owner, dt)) return;
                    if (AtGlassSite(b, a.Intent.Target))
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
                VerifyGlass(verb == b.Stage, "Unexpected step at " + a.Intent.Target);
                if (Pushed(a, AtGlassSite(b, a.Intent.Target), b)) return;
                Pos.Yaw = (float)Math.Atan2(a.Site.X + .5 - Pos.X, a.Site.Z + .5 - Pos.Z);
                if (a.Time - b.Last < .3f) return;
                b.Last = a.Time;
                if (!WorkGlass(a, b, owner)) return;
                bool done = verb == "deposit";
                b.Stage = Society.Actions.GlassOutput(verb);
                a.Ticks = Math.Max(1, (int)(a.Time * 4));
                if (done)
                {
                    glassBatch = null;
                    int prior = Stat("orders");
                    if (prior > 0 && Read("work-" + prior) == "") Write("work-" + prior, Read("memory"));
                    Stat("orders", prior + 1);
                    Write("job", "done");
                    Write("glassSite",GlassLocation(b.BloomeryPos,b.Ticket));
                    Write("activity", "Delivered plain glass");
                    Write("memory", $"I smelted quartz in the bloomery at {Membership.DisplayLocation(World, b.BloomeryPos)} and delivered plain glass to {Membership.DisplayLocation(World, b.StorePos)}.");
                    Write("work-" + (prior + 1), Read("memory"));
                    RememberWork("glass","plain-glass",a.Site,b.Ticket);
                }
                Acknowledge(true, done);
            }
            catch (Exception ex)
            {
                if (!Usual(ex.Message)) World.Logger.Warning("Glassmaker work stopped: {0}", ex.ToString());
                StopForReview(ex.Message);
                Write("glassProblem", ex.Message);
            }
        }

        bool WorkGlass(Execution a, GlassBatch b, IPlayer owner)
        {
            var pack = b.Pack;
            var map = World.BlockAccessor;
            switch (b.Stage)
            {
                case "take_bricks":
                case "craft_base":
                case "craft_chimney":
                case "place_base":
                case "place_chimney":
                    return RebuildGlass(a,b,owner);
                case "gather":
                    Write("activity", "Gathering quartz, charcoal and tools");
                    if (a.Time < 1f) return false;
                    var supply = Storehouse(World, b.SupplyPos, owner);
                    VerifyGlass(ReferenceEquals(supply, b.Supply) && pack.All(s => s.Empty), "Check supply chest and pack");
                    RequireGlassStack(b.From(0), "ore-quartz", 4 * b.Fires, "Missing quartz");
                    RequireGlassStack(b.From(1), "charcoal", b.Fires, "Missing charcoal");
                    b.StartFirestarter = RefreshTool(b, 2, "firestarter", 2, "firestarter");
                    b.StartPickaxe = RefreshTool(b, 3, "pickaxe-copper", 2, "copper pickaxe");
                    Write("unsettled", a.Intent.Token);
                    TransferGlass(World, b.From(0), pack[0], 4 * b.Fires, "ore-quartz", "Cannot take quartz");
                    TransferGlass(World, b.From(1), pack[1], b.Fires, "charcoal", "Cannot take charcoal");
                    TransferGlass(World, b.From(2), pack[2], 1, "firestarter", "Cannot take firestarter");
                    TransferGlass(World, b.From(3), pack[3], 1, "pickaxe-copper", "Cannot take copper pickaxe");
                    VerifyGlass(!pack[2].Empty && pack[2].StackSize == 1 &&
                        pack[2].Itemstack.Collectible.GetRemainingDurability(pack[2].Itemstack) == b.StartFirestarter &&
                        b.From(2).Empty, "Cannot verify gathered firestarter");
                    VerifyGlass(!pack[3].Empty && pack[3].StackSize == 1 &&
                        pack[3].Itemstack.Collectible.GetRemainingDurability(pack[3].Itemstack) == b.StartPickaxe &&
                        b.From(3).Empty, "Cannot verify gathered copper pickaxe");
                    Carrier().storeInv();
                    map.GetBlockEntity(b.SupplyPos).MarkDirty(true);
                    return true;

                case "load":
                    Write("activity", "Loading and lighting bloomery");
                    if (a.Time < 1f) return false;
                    VerifyGlass(ValidBloomery(World, b.BloomeryPos, owner), "Bloomery unavailable for loading");
                    RequireGlassStack(pack[0], "ore-quartz", 4 * b.Fires, "Missing carried quartz");
                    RequireGlassStack(pack[1], "charcoal", b.Fires, "Missing carried charcoal");
                    RequireGlassStack(pack[2], "firestarter", 1, "Missing carried firestarter");
                    VerifyGlass(pack[2].Itemstack.Collectible.GetRemainingDurability(pack[2].Itemstack) == b.StartFirestarter,
                        "Unexpected firestarter wear before ignition");

                    var loadBe = map.GetBlockEntity(b.BloomeryPos) as BlockEntityBloomery
                        ?? throw new InvalidOperationException("Missing bloomery block entity");
                    var loadInv = BloomeryInvField?.GetValue(loadBe) as IInventory
                        ?? throw new InvalidOperationException("Missing bloomery inventory");
                    VerifyGlass(loadInv.Count == 3 && loadInv.All(s => s.Empty), "Bloomery not empty");
                    VerifyGlass(loadBe.CanAdd(pack[0].Itemstack, 4), "Bloomery rejected quartz");
                    Write("unsettled", a.Intent.Token);
                    TransferGlass(World, pack[0], loadInv[1], 4, "ore-quartz", "Cannot load quartz into bloomery");
                    if (b.Fires > 1)
                    {
                        // An empty one takes six pieces of anything. How much quartz it holds the game says only when some is in there.
                        int more = 4 * (b.Fires - 1);
                        VerifyGlass(loadBe.CanAdd(pack[0].Itemstack, more) && pack[0].TryPutInto(World, loadInv[1], more) == more && pack[0].Empty &&
                            loadInv[1].StackSize == 4 * b.Fires, "Bloomery rejected quartz");
                        pack[0].MarkDirty();
                    }
                    VerifyGlass(loadBe.CanAdd(pack[1].Itemstack, b.Fires), "Bloomery rejected charcoal");
                    TransferGlass(World, pack[1], loadInv[0], b.Fires, "charcoal", "Cannot load charcoal into bloomery");
                    VerifyGlass(loadBe.CanIgnite(), "Bloomery cannot ignite");

                    pack[2].Itemstack.Collectible.DamageItem(World, this, pack[2], 1);
                    VerifyGlass(!pack[2].Empty && pack[2].StackSize == 1 &&
                        pack[2].Itemstack.Collectible.GetRemainingDurability(pack[2].Itemstack) == b.StartFirestarter - 1,
                        "Expected exact firestarter wear");
                    pack[2].MarkDirty();

                    VerifyGlass(loadBe.TryIgnite() && loadBe.IsBurning, "Bloomery failed to ignite");
                    loadInv[0].MarkDirty();
                    loadInv[1].MarkDirty();
                    loadBe.MarkDirty(true);
                    Carrier().storeInv();
                    return true;

                case "fire":
                    if (map.GetBlock(b.BloomeryPos) is not BlockBloomery ||
                        map.GetBlockEntity(b.BloomeryPos) is not BlockEntityBloomery fireBe)
                        throw new InvalidOperationException("Bloomery destroyed before firing completed");
                    if (map.GetBlock(b.BloomeryPos.UpCopy()).Code?.Path != "bloomerychimney")
                        throw new InvalidOperationException("Bloomery chimney lost before firing completed");
                    if (fireBe.IsBurning)
                    {
                        double untilDays = (double)BloomeryUntilField.GetValue(fireBe);
                        if (RecheckFiring(a)) return false;
                        double hoursLeft = Math.Max(0, (untilDays - World.Calendar.TotalDays) * World.Calendar.HoursPerDay);
                        Write("activity", $"Smelting quartz in bloomery · {hoursLeft:0.0}h left");
                        return false;
                    }
                    var fireInv = BloomeryInvField?.GetValue(fireBe) as IInventory
                        ?? throw new InvalidOperationException("Missing bloomery inventory");
                    VerifyGlass(fireInv[0].Empty && fireInv[1].Empty && !fireInv[2].Empty &&
                        fireInv[2].StackSize == 2 * b.Fires && fireInv[2].Itemstack.Collectible.Code.ToString() == "game:glass-plain",
                        $"Expected {2 * b.Fires} plain glass blocks in bloomery output");
                    Write("activity", "Bloomery finished smelting");
                    return true;

                case "break_bloomery":
                    Write("activity", "Breaking fired bloomery with copper pickaxe");
                    if (a.Time < 1f) return false;
                    var breakBlock = map.GetBlock(b.BloomeryPos);
                    var breakBe = map.GetBlockEntity(b.BloomeryPos) as BlockEntityBloomery;
                    var breakInv = breakBe != null ? BloomeryInvField?.GetValue(breakBe) as IInventory : null;
                    VerifyGlass(breakBlock is BlockBloomery && breakBe != null && !breakBe.IsBurning &&
                        breakInv != null && !breakInv[2].Empty && breakInv[2].StackSize == 2 * b.Fires &&
                        breakInv[2].Itemstack.Collectible.Code.ToString() == "game:glass-plain",
                        "Expected unlit smelted bloomery with plain glass");
                    RequireGlassStack(pack[3], "pickaxe-copper", 1, "Missing carried copper pickaxe");
                    VerifyGlass(pack[3].Itemstack.Collectible.GetRemainingDurability(pack[3].Itemstack) == b.StartPickaxe,
                        "Unexpected pickaxe wear before breaking bloomery");
                    Write("unsettled", a.Intent.Token);
                    OurVillage?.RememberBloomery(Spot(b.BloomeryPos));
                    var sel = new BlockSelection
                    {
                        Position = b.BloomeryPos.Copy(),
                        Face = BlockFacing.UP,
                        HitPosition = new Vec3d(.5, .5, .5),
                        Block = breakBlock
                    };
                    bool broken = BreakAndTrack(b,sel,owner);
                    VerifyGlass(broken && map.GetBlock(b.BloomeryPos).Id == 0 && map.GetBlock(b.BloomeryPos.UpCopy()).Id == 0,
                        "Bloomery did not break cleanly");
                    VerifyGlass(!pack[3].Empty && pack[3].StackSize == 1 &&
                        pack[3].Itemstack.Collectible.Code.ToString() == "game:pickaxe-copper" &&
                        pack[3].Itemstack.Collectible.GetRemainingDurability(pack[3].Itemstack) == b.StartPickaxe - 1,
                        "Expected exact copper pickaxe wear");
                    pack[3].MarkDirty();
                    Carrier().storeInv();
                    return true;

                case "collect":
                    Write("activity", "Collecting plain glass from bloomery ruins");
                    if (a.Time < 1f) return false;
                    CollectGlass(a,b);
                    Carrier().storeInv();
                    return true;

                case "stow_tool":
                    Write("activity", "Returning firestarter and copper pickaxe");
                    if (a.Time < 1f) return false;
                    var destSupply = Storehouse(World, b.SupplyPos, owner);
                    b.Clear(2, 3);
                    VerifyGlass(ReferenceEquals(destSupply, b.Supply) && b.From(2).Empty && b.From(3).Empty,
                        "Supply tool slots occupied");
                    RequireGlassStack(pack[2], "firestarter", 1, "Missing carried firestarter");
                    RequireGlassStack(pack[3], "pickaxe-copper", 1, "Missing carried copper pickaxe");
                    var bricks = pack[5].StackSize;
                    RequireGlassStack(pack[5],"burnedbrick-fire",1,"Missing recovered firebricks");
                    // The furnace was real even when its charge came from Creative.
                    var salvage=b.Inputs==null ? b.From(4) : destSupply.FirstOrDefault(s=>
                        s.CanTakeFrom(pack[5]) && s.GetRemainingSlotSpace(pack[5].Itemstack)>=bricks)
                        ?? throw new InvalidOperationException("No room to return the firebricks");
                    int priorBricks=salvage.StackSize;
                    VerifyGlass(salvage.CanTakeFrom(pack[5]) &&
                        salvage.GetRemainingSlotSpace(pack[5].Itemstack)>=bricks,
                        "No room to return the firebricks");
                    Write("unsettled", a.Intent.Token);
                    VerifyGlass(pack[5].TryPutInto(World,salvage,bricks)==bricks && pack[5].Empty &&
                        salvage.StackSize==priorBricks+bricks,"Check recovered brick transfer");
                    pack[5].MarkDirty();
                    salvage.MarkDirty();
                    Stat("glassBricks",bricks);
                    TransferGlass(World, pack[2], b.From(2), 1, "firestarter", "Cannot return firestarter");
                    TransferGlass(World, pack[3], b.From(3), 1, "pickaxe-copper", "Cannot return copper pickaxe");
                    VerifyGlass(pack[2].Empty && pack[3].Empty &&
                        b.From(2).Itemstack.Collectible.GetRemainingDurability(b.From(2).Itemstack) == b.StartFirestarter - 1 &&
                        b.From(3).Itemstack.Collectible.GetRemainingDurability(b.From(3).Itemstack) == b.StartPickaxe - 1,
                        "Unconfirmed tool return durability");
                    Carrier().storeInv();
                    map.GetBlockEntity(b.SupplyPos).MarkDirty(true);
                    return true;

                case "deposit":
                    Write("activity", "Storing plain glass");
                    if (a.Time < 1f) return false;
                    var store = Storehouse(World, b.StorePos, owner);
                    VerifyGlass(ReferenceEquals(store, b.Store), "Store chest unavailable");
                    RequireGlassStack(pack[4], "glass-plain", 2 * b.Fires, "Missing carried plain glass");
                    Write("unsettled", a.Intent.Token);
                    int fillable = 0;
                    foreach (var s in store)
                    {
                        if (!s.CanTakeFrom(pack[4])) continue;
                        int cap = s.Empty ? pack[4].Itemstack.Collectible.MaxStackSize : s.Itemstack.Collectible.MaxStackSize - s.StackSize;
                        if (cap > 0) fillable += cap;
                    }
                    if (fillable < 2 * b.Fires)
                    {
                        Write("unsettled", "");
                        a.Engine.DestinationFull = true;
                        map.GetBlockEntity(b.StorePos).MarkDirty(true);
                        Carrier().storeInv();
                        Decline("Store full. I still have the glass.");
                        return false;
                    }
                    int remaining = 2 * b.Fires;
                    foreach (var s in store)
                    {
                        if (remaining <= 0) break;
                        if (!s.CanTakeFrom(pack[4])) continue;
                        int cap = s.Empty ? pack[4].Itemstack.Collectible.MaxStackSize : s.Itemstack.Collectible.MaxStackSize - s.StackSize;
                        if (cap <= 0) continue;
                        int moved = pack[4].TryPutInto(World, s, Math.Min(remaining, cap));
                        if (moved > 0)
                        {
                            s.MarkDirty();
                            remaining -= moved;
                        }
                    }
                    VerifyGlass(remaining == 0 && pack.All(s => s.Empty), "Pack not emptied after glass delivery");
                    pack[4].MarkDirty();
                    Carrier().storeInv();
                    map.GetBlockEntity(b.StorePos).MarkDirty(true);
                    return true;

                default:
                    throw new InvalidOperationException("Unexpected glassmaker operation " + b.Stage);
            }
        }
    }
}
