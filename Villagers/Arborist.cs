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
        static void VerifyArborist(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        sealed class ArboristBatch : TradeBatch
        {
            internal string BaseCode;
            internal BlockPos ToolsPos, TreePos, StorePos;
            internal IInventory Store;
            internal ItemStack Axe;
            internal int StartDurability, WoodBlocks, CollectedLogs;
            internal BlockPos[] TreeBlocks;
            internal HashSet<long> SpawnedDropIds = new();
        }
        ArboristBatch arboristBatch;
        const int MaxTrunk = 32;

        static bool IsMarkedWood(Block block) =>
            block?.Code?.Domain == "game" &&
            block.BlockMaterial == EnumBlockMaterial.Wood &&
            block.Code.Path.StartsWith("log-grown-", StringComparison.Ordinal);

        static bool IsMarkedLeaf(Block block) =>
            block?.Code?.Domain == "game" &&
            block.BlockMaterial == EnumBlockMaterial.Leaves &&
            (block.Code.Path.StartsWith("leaves-", StringComparison.Ordinal) ||
             block.Code.Path.StartsWith("leavesbranchy-", StringComparison.Ordinal));

        (BlockPos[] Blocks, int WoodBlocks, string BaseCode) InspectMarkedTree(IPlayer owner, BlockPos basePos, ItemStack axeStack)
        {
            var map = World.BlockAccessor;
            VerifyArborist(basePos != null && basePos.dimension == 0 && map.GetChunkAtBlockPos(basePos) != null &&
                MayHandle(World, basePos, owner) &&
                World.Claims.TestAccess(owner, basePos, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted,
                "Check marked tree access");
            var baseBlock = map.GetBlock(basePos);
            VerifyArborist(IsMarkedWood(baseBlock), "Target block is not a natural tree trunk");
            var axe = axeStack?.Item as ItemAxe;
            VerifyArborist(axe != null && axeStack.Collectible.Code.ToString() == "game:axe-felling-copper" &&
                axeStack.StackSize == 1, "Need a copper felling axe");
            var found = axe.FindTree(World, basePos, out _, out int woodTier);
            int toolTier = axe.GetToolTier(new DummySlot(axeStack));
            VerifyArborist(found.Count > 0 && found.Count <= 250 && toolTier >= woodTier - 3 && toolTier >= baseBlock.RequiredMiningTier,
                "Tree or axe tier invalid");
            var blocks = found.Distinct().Select(p => p.Copy()).ToArray();
            int woodBlocks = 0;
            foreach (var p in blocks)
            {
                VerifyArborist(p.dimension == 0 && map.GetChunkAtBlockPos(p) != null && MayHandle(World, p, owner) &&
                    World.Claims.TestAccess(owner, p, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted,
                    "Check tree block permissions");
                var block = map.GetBlock(p);
                if (IsMarkedWood(block)) woodBlocks++;
                else VerifyArborist(IsMarkedLeaf(block), "Unexpected non-tree block inside tree boundary");
            }
            VerifyArborist(woodBlocks is >= 1 and <= MaxTrunk, "Unexpected trunk block count");
            VerifyArborist(axe.GetRemainingDurability(axeStack) > woodBlocks, "Replace worn axe-felling-copper");
            VerifyArborist(BlockFacing.HORIZONTALS.Any(face => Footing(basePos.AddCopy(face))), "No standing space at tree base");
            return (blocks, woodBlocks, baseBlock.Code.ToString());
        }

        static bool SameTreeSet(BlockPos[] expected, BlockPos[] actual)
        {
            if (expected == null || actual == null || expected.Length != actual.Length) return false;
            var set = new HashSet<BlockPos>(expected);
            return actual.All(set.Contains);
        }

        (TradeBatch, BlockPos, string) PlanArborist(Trade trade, IPlayer owner, Site centre, IReadOnlyDictionary<string, Site> chosen)
        {
            ArboristBatch batch = null;
            var floor = SurveyFloor(owner);
            var around = new Dictionary<BlockPos, Dictionary<BlockPos, int>>(); // What is in sight of each tool chest.
            Search(trade, owner, centre, chosen, at =>
            {
                var b = new ArboristBatch { Stage = "equip", Slots = at.Slots, ToolsPos = Block(at.Places["tools"]),
                    TreePos = Block(at.Places["tree"]), StorePos = Block(at.Places["store"]) };
                b.Supply = Storehouse(World, b.ToolsPos, owner);
                b.Store = Storehouse(World, b.StorePos, owner);
                b.Axe = b.From(0).Itemstack;
                b.StartDurability = b.Axe.Collectible.GetRemainingDurability(b.Axe);
                (b.TreeBlocks, b.WoodBlocks, b.BaseCode) = InspectMarkedTree(owner, b.TreePos, b.Axe);
                VerifyArborist(at.Places["tree"] == chosen.GetValueOrDefault("tree") || !b.TreeBlocks.Any(TouchesBuilding),
                    "It is part of a building");
                VerifyArborist(b.Store.Count(s => s.Empty) >= trade.Fell(b.WoodBlocks).Free,
                    "Store needs free slots for harvested timber");
                // They look around again at every stop, so each one must be in sight of the next.
                if (!around.TryGetValue(b.ToolsPos, out var seen)) around[b.ToolsPos] = seen = SurveyFrom(owner, floor, b.ToolsPos);
                VerifyArborist(Beside(seen, b.TreePos) && Beside(seen, b.StorePos) &&
                    Beside(SurveyFrom(owner, floor, b.TreePos, b.ToolsPos), b.ToolsPos),
                    "It is too far to walk from the chests");
                batch = b;
            });
            return (batch, batch.TreePos, "Timber harvest ordered.");
        }

        static bool Beside(Dictionary<BlockPos, int> floor, BlockPos at) => BlockFacing.HORIZONTALS.Any(f => floor.ContainsKey(at.AddCopy(f)));

        // What someone who works at this place can walk to.
        Dictionary<BlockPos, int> SurveyFrom(IPlayer owner, Dictionary<BlockPos, int> floor, BlockPos at, params BlockPos[] targets) =>
            BlockFacing.HORIZONTALS.Select(f => at.AddCopy(f)).FirstOrDefault(floor.ContainsKey) is { } stand ?
                SurveyFloor(owner, targets.Length > 0 ? targets : null, stand) : new();

        // How many trunk blocks fall with the one at this place.
        int TrunkSize(BlockPos at) => World.GetItem(new AssetLocation("game:axe-felling-copper")) is ItemAxe axe ?
            axe.FindTree(World, at, out _, out _).Distinct().Count(p => IsMarkedWood(World.BlockAccessor.GetBlock(p))) : 0;

        // The lowest trunk block of every grown tree beside a place where the villager can stand.
        IEnumerable<BlockPos> Trunks(IEnumerable<BlockPos> floor)
        {
            var map = World.BlockAccessor;
            return floor.SelectMany(stand => BlockFacing.HORIZONTALS.Select(f => stand.AddCopy(f))).Distinct()
                .Where(p => IsMarkedWood(map.GetBlock(p)) &&
                    map.GetBlock(p.DownCopy()).BlockMaterial is EnumBlockMaterial.Soil or EnumBlockMaterial.Sand or EnumBlockMaterial.Gravel).ToArray();
        }

        // Trees only touch what grows or lies there by itself. Anything else may be held up by the tree, or hold it.
        bool TouchesBuilding(BlockPos at)
        {
            var map = World.BlockAccessor;
            return IsMarkedWood(map.GetBlock(at)) && BlockFacing.ALLFACES.Select(f => map.GetBlock(at.AddCopy(f))).Any(n =>
                n.Id != 0 && !n.IsLiquid() && !IsMarkedWood(n) && !(n.BlockMaterial is EnumBlockMaterial.Leaves or EnumBlockMaterial.Plant or
                    EnumBlockMaterial.Soil or EnumBlockMaterial.Sand or EnumBlockMaterial.Gravel or EnumBlockMaterial.Snow or
                    EnumBlockMaterial.Ice || (n.BlockMaterial == EnumBlockMaterial.Stone &&
                    (n.Code.Path.StartsWith("rock-", StringComparison.Ordinal) || n.Code.Path.StartsWith("loose", StringComparison.Ordinal)))));
        }

        BlockPos ArboristSite(ArboristBatch b, string target) => target switch
        {
            "tools" => b.ToolsPos,
            "tree" => b.TreePos,
            "store" => b.StorePos,
            _ => throw new InvalidOperationException("Unexpected arborist target " + target)
        };

        void ArboristTick(float dt)
        {
            try
            {
                var a = action;
                var b = arboristBatch;
                VerifyArborist(InTestWorld() && a != null && b != null && b.Ticket == Read("arboristOrder") &&
                    a.Identity == Read("identity") && a.WorldId == World.SavegameIdentifier && Pos.Dimension == 0 &&
                    ReferenceEquals(World.GetEntityById(EntityId), this) && ReferenceEquals(b.Pack, Carrier().Inventory),
                    "Inspect interrupted arborist order");
                var owner = World.PlayerByUid(a.Owner);
                VerifyArborist(HasPermit(Membership.For((ICoreServerAPI)Api)?.Permit(this, a.Owner, "arborist")),
                    "Arborist agreement ended");
                if (a.Intent == null)
                {
                    if (a.Choice == null)
                    {
                        VerifyArborist(ReferenceEquals(Storehouse(World, b.ToolsPos, owner), b.Supply) &&
                            ReferenceEquals(Storehouse(World, b.StorePos, owner), b.Store), "Chests changed");
                        SurveyTrade(a,owner,Society.Actions.ArboristSitesForOrder(),name => ArboristSite(b, name));
                        a.Choice = Task.Run(() => a.Engine.NextArborist(b.Ticket, b.Stage));
                        return;
                    }
                    if (!AcceptChoice(a)) return;
                    a.Site = a.Intent.Target=="bed" ? AssignedBed(a) : ArboristSite(b, a.Intent.Target);
                    a.Gate = null;
                    a.Surveyed = false;
                    a.Crossings = 0;
                    a.Returning = a.Intent.Offer.Verb != "walk" && !(a.Intent.Target=="bed" ? Adjacent(a.Site) : Adjacent(a.Site) && Footing(Pos.AsBlockPos));
                    b.Last = 0;
                }
                a.Time += dt;
                if (BedStep(a,owner,dt)) return;
                VerifyArborist(a.Time < 300 && MayHandle(World, a.Site, owner), "Check " + a.Intent.Target);
                string verb = a.Intent.Offer.Verb;
                if (verb == "walk" || a.Returning)
                {
                    Write("activity", "Walking to " + a.Intent.Target);
                    if (PassageStep(a, owner, dt)) return;
                    if (Adjacent(a.Site) && Footing(Pos.AsBlockPos))
                    {
                        Halt();
                        if (a.Time >= .25f) Arrive(a, b);
                    }
                    else
                    {
                        Approach(a.Site, dt);
                        if (!Assigned) Acknowledge(false, true);
                    }
                    return;
                }
                VerifyArborist(verb == b.Stage && Adjacent(a.Site) && Footing(Pos.AsBlockPos),
                    "Check standing position at " + a.Intent.Target);
                Pos.Yaw = (float)Math.Atan2(a.Site.X + .5 - Pos.X, a.Site.Z + .5 - Pos.Z);
                if (a.Time - b.Last < .3f) return;
                b.Last = a.Time;
                if (!WorkArborist(a, b, owner)) return;
                bool done = verb == "deposit";
                b.Stage = Society.Actions.ArboristOutput(verb);
                a.Ticks = Math.Max(1, (int)(a.Time * 4));
                if (done)
                {
                    arboristBatch = null;
                    int prior = Stat("orders");
                    if (prior > 0 && Read("work-" + prior) == "") Write("work-" + prior, Read("memory"));
                    Stat("orders", prior + 1);
                    Write("job", "done");
                    Write("activity", "Delivered harvested timber");
                    Write("memory", $"I felled marked timber ({b.WoodBlocks} logs) at {Membership.DisplayLocation(World, b.TreePos)} and delivered it to {Membership.DisplayLocation(World, b.StorePos)}.");
                    Write("work-" + (prior + 1), Read("memory"));
                    RememberWork("arborist","logs",a.Site,b.Ticket);
                }
                Acknowledge(true, done);
            }
            catch (Exception ex)
            {
                World.Logger.Warning("Arborist work stopped: {0}", ex.ToString());
                StopForReview(ex.Message);
                Write("arboristProblem", ex.Message);
            }
        }

        bool WorkArborist(Execution a, ArboristBatch b, IPlayer owner)
        {
            var pack = b.Pack;
            switch (b.Stage)
            {
                case "equip":
                    Write("activity", "Taking copper felling axe");
                    if (a.Time < 1f) return false;
                    var tools = Storehouse(World, b.ToolsPos, owner);
                    VerifyArborist(ReferenceEquals(tools, b.Supply) && ReferenceEquals(b.From(0).Itemstack, b.Axe) &&
                        pack.All(s => s.Empty), "Check felling axe and pack");
                    var treeCheck = InspectMarkedTree(owner, b.TreePos, b.From(0).Itemstack);
                    VerifyArborist(SameTreeSet(b.TreeBlocks, treeCheck.Blocks) && treeCheck.WoodBlocks == b.WoodBlocks &&
                        treeCheck.BaseCode == b.BaseCode, "Marked tree changed");
                    Write("unsettled", a.Intent.Token);
                    VerifyArborist(b.From(0).TryPutInto(World, pack[0], 1) == 1 && !pack[0].Empty &&
                        pack[0].StackSize == 1 && pack[0].Itemstack.Collectible.Code.ToString() == "game:axe-felling-copper" &&
                        pack[0].Itemstack.Collectible.GetRemainingDurability(pack[0].Itemstack) == b.StartDurability &&
                        b.From(0).Empty, "Cannot equip copper felling axe");
                    b.Axe = pack[0].Itemstack;
                    b.From(0).MarkDirty();
                    pack[0].MarkDirty();
                    Carrier().storeInv();
                    World.BlockAccessor.GetBlockEntity(b.ToolsPos).MarkDirty(true);
                    return true;

                case "fell":
                    Write("activity", "Felling marked timber");
                    if (a.Time < 1.5f) return false;
                    VerifyArborist(ReferenceEquals(pack[0].Itemstack, b.Axe) && pack[0].StackSize == 1 &&
                        ReferenceEquals(Storehouse(World, b.StorePos, owner), b.Store), "Check equipped axe and store");
                    var liveTree = InspectMarkedTree(owner, b.TreePos, pack[0].Itemstack);
                    VerifyArborist(SameTreeSet(b.TreeBlocks, liveTree.Blocks) && liveTree.WoodBlocks == b.WoodBlocks &&
                        liveTree.BaseCode == b.BaseCode, "Marked tree changed before felling");
                    var entities = ((ICoreServerAPI)Api).World.LoadedEntities;
                    var beforeIds = entities.Values.OfType<EntityItem>().Select(e => e.EntityId).ToHashSet();
                    var sel = new BlockSelection
                    {
                        Position = b.TreePos.Copy(),
                        Face = BlockFacing.UP,
                        HitPosition = new Vec3d(.5, .5, .5),
                        Block = World.BlockAccessor.GetBlock(b.TreePos)
                    };
                    Write("unsettled", a.Intent.Token);
                    bool felled = ((ItemAxe)b.Axe.Item).OnBlockBrokenWith(World, this, pack[0], sel, 1f);
                    VerifyArborist(felled, "Axe failed to fell tree");
                    foreach (var pos in b.TreeBlocks)
                        VerifyArborist(World.BlockAccessor.GetBlock(pos).Id == 0, "Tree block remained after felling at " + pos);
                    VerifyArborist(!pack[0].Empty && pack[0].StackSize == 1 &&
                        pack[0].Itemstack.Collectible.Code.ToString() == "game:axe-felling-copper" &&
                        pack[0].Itemstack.Collectible.GetRemainingDurability(pack[0].Itemstack) == b.StartDurability - b.WoodBlocks,
                        "Expected exact felling axe wear");
                    b.Axe = pack[0].Itemstack;
                    b.SpawnedDropIds = entities.Values.OfType<EntityItem>()
                        .Where(e => e.Alive && !beforeIds.Contains(e.EntityId) && e.Pos.Dimension == 0 &&
                            Math.Abs(e.ServerPos.X - (b.TreePos.X + .5)) <= 8 &&
                            Math.Abs(e.ServerPos.Z - (b.TreePos.Z + .5)) <= 8 &&
                            Math.Abs(e.ServerPos.Y - b.TreePos.Y) <= 12)
                        .Select(e => e.EntityId)
                        .ToHashSet();
                    pack[0].MarkDirty();
                    Carrier().storeInv();
                    return true;

                case "collect":
                    Write("activity", "Collecting felled timber drops");
                    if (a.Time < 1f) return false;
                    var worldEntities = ((ICoreServerAPI)Api).World.LoadedEntities;
                    int logs = 0;
                    Write("unsettled", a.Intent.Token);
                    foreach (long id in b.SpawnedDropIds)
                    {
                        if (!worldEntities.TryGetValue(id, out var ent) || ent is not EntityItem ei || !ei.Alive || ei.Slot.Empty)
                            continue;
                        string dropCode = ei.Slot.Itemstack.Collectible.Code.ToString();
                        int dropCount = ei.Slot.StackSize;
                        bool isLog = dropCode.StartsWith("game:log-placed-", StringComparison.Ordinal);
                        var target = pack.Skip(1).FirstOrDefault(s => !s.Empty && s.CanTakeFrom(ei.Slot) &&
                            s.Itemstack.StackSize < s.Itemstack.Collectible.MaxStackSize)
                            ?? pack.Skip(1).FirstOrDefault(s => s.Empty && s.CanTakeFrom(ei.Slot));
                        VerifyArborist(target != null || !isLog, "Pack full while collecting timber");
                        if (target == null) continue;
                        int moved = ei.Slot.TryPutInto(World, target, dropCount);
                        VerifyArborist(moved == dropCount && ei.Slot.Empty, "Partial drop pickup " + dropCode);
                        if (isLog) logs += moved;
                        ei.Slot.MarkDirty();
                        target.MarkDirty();
                        ei.Die(EnumDespawnReason.PickedUp);
                    }
                    VerifyArborist(logs >= 1, "No log drops collected");
                    b.CollectedLogs = logs;
                    Carrier().storeInv();
                    return true;

                case "stow_tool":
                    Write("activity", "Returning copper felling axe");
                    if (a.Time < 1f) return false;
                    var destTools = Storehouse(World, b.ToolsPos, owner);
                    VerifyArborist(ReferenceEquals(destTools, b.Supply) && b.From(0).Empty &&
                        ReferenceEquals(pack[0].Itemstack, b.Axe), "Tool slot unavailable for return");
                    Write("unsettled", a.Intent.Token);
                    VerifyArborist(pack[0].TryPutInto(World, b.From(0), 1) == 1 &&
                        !b.From(0).Empty && b.From(0).StackSize == 1 &&
                        b.From(0).Itemstack.Collectible.Code.ToString() == "game:axe-felling-copper" &&
                        pack[0].Empty &&
                        b.From(0).Itemstack.Collectible.GetRemainingDurability(b.From(0).Itemstack) == b.StartDurability - b.WoodBlocks,
                        "Unconfirmed axe return");
                    b.Axe = b.From(0).Itemstack;
                    pack[0].MarkDirty();
                    b.From(0).MarkDirty();
                    Carrier().storeInv();
                    World.BlockAccessor.GetBlockEntity(b.ToolsPos).MarkDirty(true);
                    return true;

                case "deposit":
                    Write("activity", "Storing harvested timber");
                    if (a.Time < 1f) return false;
                    var store = Storehouse(World, b.StorePos, owner);
                    VerifyArborist(ReferenceEquals(store, b.Store), "Store chest unavailable");
                    Write("unsettled", a.Intent.Token);
                    for (int i = 1; i < pack.Count; i++)
                    {
                        var slot = pack[i];
                        if (slot.Empty) continue;
                        int qty = slot.StackSize;
                        var dest = store.FirstOrDefault(s => !s.Empty && s.CanTakeFrom(slot) &&
                            s.Itemstack.StackSize < s.Itemstack.Collectible.MaxStackSize)
                            ?? store.FirstOrDefault(s => s.Empty && s.CanTakeFrom(slot));
                        if (dest == null || slot.TryPutInto(World, dest, qty) != qty || !slot.Empty)
                        {
                            Write("unsettled", "");
                            a.Engine.DestinationFull = true;
                            World.BlockAccessor.GetBlockEntity(b.StorePos).MarkDirty(true);
                            Carrier().storeInv();
                            Decline("Store full. I still have the timber.");
                            return false;
                        }
                        slot.MarkDirty();
                        dest.MarkDirty();
                    }
                    VerifyArborist(pack.All(s => s.Empty), "Pack not emptied at store");
                    Carrier().storeInv();
                    World.BlockAccessor.GetBlockEntity(b.StorePos).MarkDirty(true);
                    return true;

                default:
                    throw new InvalidOperationException("Unexpected arborist operation " + b.Stage);
            }
        }
    }
}
