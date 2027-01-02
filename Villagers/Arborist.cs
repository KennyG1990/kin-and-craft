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
            // #691. Goes: they may go on to another tree. Again: they are on their way to it. Before: the wood of those that lie already.
            internal bool Goes, Again; internal int Before, Trees = 1; internal BlockPos Next, Was; internal BlockPos Trunk => Next ?? TreePos; internal bool Through => !Again && WoodBlocks == 0 && Before > 0; internal float Spent, Since;
            internal BlockPos[] TreeBlocks;
            internal bool Built; // Something that somebody built touches the tree, and the player chose it anyway.
            internal HashSet<long> SpawnedDropIds = new();
        }
        ArboristBatch arboristBatch;
        const int MaxTrunk = 32; // As much of a trunk as one goes home with. A bigger tree is felled in several goes. (#554)
        const int MaxTree = 2500; // The game follows a tree no further.

        static bool IsMarkedWood(Block block) =>
            block?.Code?.Domain == "game" &&
            block.BlockMaterial == EnumBlockMaterial.Wood &&
            block.Code.Path.StartsWith("log-grown-", StringComparison.Ordinal);

        static bool IsMarkedLeaf(Block block) =>
            block?.Code?.Domain == "game" &&
            block.BlockMaterial == EnumBlockMaterial.Leaves &&
            (block.Code.Path.StartsWith("leaves-", StringComparison.Ordinal) ||
             block.Code.Path.StartsWith("leavesbranchy-", StringComparison.Ordinal));

        (BlockPos[] Blocks, int WoodBlocks, string BaseCode, bool Built) InspectMarkedTree(IPlayer owner, BlockPos basePos, ItemStack axeStack)
        {
            var map = World.BlockAccessor;
            VerifyArborist(basePos != null && basePos.dimension == 0 && map.GetChunkAtBlockPos(basePos) != null &&
                MayHandle(World, basePos, owner) &&
                World.Claims.TestAccess(owner, basePos, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted,
                "Check marked tree access");
            var baseBlock = map.GetBlock(basePos);
            VerifyArborist(IsMarkedWood(baseBlock), "Target block is not a natural tree trunk");
            var axe = axeStack?.Item as ItemAxe;
            VerifyArborist(Fells(axeStack), "Need a copper felling axe");
            var found = axe.FindTree(World, basePos, out _, out int woodTier).Distinct().Select(p => p.Copy()).ToArray();
            int toolTier = axe.GetToolTier(new DummySlot(axeStack));
            VerifyArborist(found.Length is > 0 and <= MaxTree, "This tree is too big for us");
            VerifyArborist(toolTier >= woodTier - 3 && toolTier >= baseBlock.RequiredMiningTier, "Our axe is too soft for this tree");
            // They look at the whole tree, also when they fell only a part of it now. Nobody takes the crown off a tree that they may not finish.
            int trunk = 0;
            foreach (var p in found)
            {
                var block = map.GetBlock(p);
                bool wood = IsMarkedWood(block);
                VerifyArborist(p.dimension == 0 && map.GetChunkAtBlockPos(p) != null && (!wood || MayHandle(World, p, owner)) &&
                    World.Claims.TestAccess(owner, p, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted,
                    "Check tree block permissions");
                if (wood) trunk++;
                else VerifyArborist(IsMarkedLeaf(block), "Unexpected non-tree block inside tree boundary");
            }
            // The outermost pieces come first. All the leaves go at once, and as much wood as somebody can carry and as the axe lasts for.
            int most = Math.Min(Math.Min(trunk, MaxTrunk), axe.GetRemainingDurability(axeStack) - 1), woodBlocks = 0;
            VerifyArborist(trunk >= 1, "Unexpected trunk block count");
            VerifyArborist(most >= Math.Min(trunk, Trade.Worn), "Our axe is worn out");
            var blocks = found.Where(p => !IsMarkedWood(map.GetBlock(p)) || woodBlocks < most && ++woodBlocks > 0).ToArray();
            VerifyArborist(Faces(basePos).Length > 0, "No standing space at tree base"); // On a slope a little below or above it, too (#910).
            return (blocks, woodBlocks, baseBlock.Code.ToString(), found.Any(TouchesBuilding));
        }

        // #327. A tree can be another one by the time somebody stands before it. Leaves come and go, the wood of a neighbour
        // touches it, or the land beside it was still being made. They fell it as it is now, if they still may.
        const string OtherTree = "The tree that I chose is another one now";
        void CheckTree(ArboristBatch b, IPlayer owner, ItemStack axe)
        {
            var now = InspectMarkedTree(owner, b.Trunk, axe);
            VerifyArborist(now.BaseCode == b.BaseCode && (b.Built || !now.Built), OtherTree);
            VerifyArborist(b.Store.Count(s => s.Empty) >= Trade.All["arborist"].Fell(b.Before + now.WoodBlocks).Free,
                $"The chest at {Membership.DisplayLocation(World, b.StorePos)} is full"); // Somebody else has put something in it since.
            (b.TreeBlocks, b.WoodBlocks) = (now.Blocks, now.WoodBlocks);
        }

        // #409. No tree near or far that they could fell, whatever else is in order.
        internal bool NoTree { get; private set; }

        (TradeBatch, BlockPos, string) PlanArborist(Trade trade, IPlayer owner, Site centre, Chosen chosen)
        {
            ArboristBatch batch = null;
            int looked = 0, fit = 0;
            bool None(string problem) => fit == 0 && (looked > 0 || problem == Trade.Without(trade.Name));
            NoTree = false;
            void Find(Trade which) => Search(which, owner, centre, chosen, at =>
            {
                var b = new ArboristBatch { Stage = "equip", Slots = at.Slots, ToolsPos = Block(at.Places["tools"]),
                    TreePos = Block(at.Places["tree"]), StorePos = Block(at.Places["store"]) };
                b.Supply = Storehouse(World, b.ToolsPos, owner);
                ProductionInputs(b,trade);
                b.Store = Storehouse(World, b.StorePos, owner);
                b.Axe = b.From(0).Itemstack;
                b.StartDurability = b.Axe.Collectible.GetRemainingDurability(b.Axe);
                looked++;
                (b.TreeBlocks, b.WoodBlocks, b.BaseCode, b.Built) = InspectMarkedTree(owner, b.TreePos, b.Axe);
                VerifyArborist(at.Places["tree"] == chosen.GetValueOrDefault("tree") || !b.Built,
                    "It is part of a building");
                fit++;
                VerifyArborist(b.Store.Count(s => s.Empty) >= trade.Fell(b.WoodBlocks).Free,
                    "Store needs free slots for harvested timber");
                batch = b;
            });
            void Anywhere()
            {
                // #604. The house is of this wood and waits for it. Without such a tree it is any other one.
                if (trade.Only == null && !chosen.ContainsKey("tree") && OurVillage?.WoodWanted is { } wood)
                {
                    var any = trade;
                    trade = trade with { Only = wood };
                    try { Anywhere(); return; }
                    catch (InvalidOperationException none) when (none.Message != Looking) { if (none.Message != TimberChoice.WaitNearby && (NoTree || None(none.Message))) OurVillage.NothingOf(wood); }
                    finally { trade = any; }
                    looked = 0; NoTree = false;
                }
                nearShunned = false;
                try { Find(trade); }
                catch (InvalidOperationException near) when (!chosen.ContainsKey("tree"))
                {
                    if (TimberChoice.ShouldWaitForNearby(nearFound: !None(near.Message), nearShunned))
                    {
                        NoTree = false;
                        throw new InvalidOperationException(TimberChoice.WaitNearby);
                    }
                    if (OurVillage == null) throw;
                    // #413. Nothing is left that they can fell close by.
                    bool none = None(near.Message);
                    looked = 0;
                    try { Find(trade with { Reach = Trade.Afar }); }
                    catch (InvalidOperationException far)
                    {
                        NoTree = none && None(far.Message);
                        if (far.Message == Trade.Without(trade.Name)) throw new InvalidOperationException(near.Message);
                        throw;
                    }
                }
            }
            // #505. Rather a long way than a tree beside an animal that has driven them away again and again. When there is no other one they try it there.
            brave = OurVillage?.Haunts != true;
            try { Anywhere(); }
            catch (InvalidOperationException e) when (!brave && e.Message != Looking && e.Message != TimberChoice.WaitNearby)
            {
                brave = true;
                looked = fit = 0;
                NoTree = false;
                Anywhere();
            }
            dared = OurVillage?.Haunted(batch.TreePos.X, batch.TreePos.Z) == true;
            batch.Goes = Asked == 0 && !Told && !chosen.ContainsKey("tree") && !dared;
            return (batch, batch.TreePos, "Timber harvest ordered.");
        }

        // #640. The axe that a camp brought along, or one of flint that they made themselves.
        internal const string FlintAxe = Handwork.FlintAxe;
        internal static bool Fells(ItemStack s) => s is { StackSize: 1, Item: ItemAxe } && s.Collectible.Code.ToString() is "game:axe-felling-copper" or "game:" + FlintAxe;
        internal static bool Fells(ItemSlot s, int uses) => Fells(s.Itemstack) && s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack) > uses;

        // How many trunk blocks fall with the one at this place.
        int TrunkSize(BlockPos at) => World.GetItem(new AssetLocation("game:axe-felling-copper")) is ItemAxe axe ?
            axe.FindTree(World, at, out _, out _).Distinct().Count(p => IsMarkedWood(World.BlockAccessor.GetBlock(p))) : 0;

        // The lowest trunk block of every grown tree beside a place where the villager can stand.
        IEnumerable<BlockPos> Trunks(IEnumerable<BlockPos> floor, string only = null)
        {
            var map = World.BlockAccessor;
            var stands = floor.ToHashSet();
            // Where they can stand beside each other there is no trunk between, whatever the ground is like (#910).
            var all = stands.SelectMany(stand => BlockFacing.HORIZONTALS.Select(f => stand.AddCopy(f))).Where(p => !stands.Contains(p))
                .SelectMany(p => Enumerable.Range(-Wilds.Above, Wilds.Below + Wilds.Above + 1).Select(y => p.AddCopy(0, y, 0))).Distinct()
                .Where(p => Stem(map, p) && Of(p, only)).ToArray();
            if (all.Any(p => OurVillage?.Shunned(p.X, p.Z) == true && OurVillage?.Haunted(p.X, p.Z) != true))
                nearShunned = true;
            return all.Where(p => OurVillage?.Shunned(p.X, p.Z) != true && (brave || OurVillage?.Haunted(p.X, p.Z) != true)).ToArray();
        }
        // #604. Whether this trunk is of that wood. Without one any will do.
        bool Of(BlockPos p, string wood) => wood == null || World.BlockAccessor.GetBlock(p).Variant?["wood"] == wood;
        bool brave, dared, nearShunned; // Dared: they know what lives beside the tree that they chose.
        internal static bool Stem(IBlockAccessor map, BlockPos p) => IsMarkedWood(map.GetBlock(p)) &&
            map.GetBlock(p.DownCopy()).BlockMaterial is EnumBlockMaterial.Soil or EnumBlockMaterial.Sand or EnumBlockMaterial.Gravel;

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
                VerifyArborist(InVillageWorld() && a != null && b != null && b.Ticket == Read("arboristOrder") &&
                    a.Identity == Read("identity") && a.WorldId == World.SavegameIdentifier && Pos.Dimension == 0 &&
                    ReferenceEquals(World.GetEntityById(EntityId), this) && ReferenceEquals(b.Pack, Carrier().Inventory),
                    "Inspect interrupted arborist order");
                var owner = Founder.Beside(this,a.Owner);
                VerifyArborist(HasPermit(OurVillage?.Permit(this, a.Owner, "arborist")),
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
                    a.Site = a.Intent.Target=="bed" ? AssignedBed(a) : a.Intent.Target=="tree" ? b.Trunk : ArboristSite(b, a.Intent.Target);
                    a.Gate = null;
                    a.Surveyed = false;
                    a.Crossings = 0;
                    a.Face = null;
                    a.Returning = a.Intent.Offer.Verb != "walk" && !b.Through && !(a.Intent.Target=="bed" ? BesideBed(a.Site) : Adjacent(a.Site) && Footing(Pos.AsBlockPos));
                    b.Last = 0;
                }
                a.Time += dt * Pace(a);
                if (BedStep(a,owner,dt)) return;
                VerifyArborist(a.Time < 300 && MayHandle(World, a.Site, owner), "Check " + a.Intent.Target);
                string verb = a.Intent.Offer.Verb;
                if (verb == "walk" || a.Returning)
                {
                    Write("activity",Toward(a.Intent.Target));
                    if (PassageStep(a, owner, dt)) return;
                    if (Adjacent(a.Site) && Footing(Pos.AsBlockPos))
                    {
                        Halt();
                        if (a.Time < .25f) return;
                        if (b.Again) b.Spent += a.Time;
                        Arrive(a, b);
                    }
                    else
                    {
                        Approach(a.Site, dt);
                        if (!Assigned) Acknowledge(false, true);
                    }
                    return;
                }
                VerifyArborist(verb == b.Stage, "Unexpected step at " + a.Intent.Target);
                if (!(verb == "collect" && b.Through) && Pushed(a, Adjacent(a.Site) && Footing(Pos.AsBlockPos), b)) return;
                Pos.Yaw = (float)Math.Atan2(a.Site.X + .5 - Pos.X, a.Site.Z + .5 - Pos.Z);
                if (a.Time - b.Last < .3f) return;
                b.Last = a.Time;
                if (!WorkArborist(a, b, owner)) return;
                bool done = verb == "deposit";
                b.Stage = Society.Actions.ArboristOutput(verb);
                a.Ticks = Math.Clamp((int)((a.Time + b.Spent) * 4), 1, 1190);
                b.Spent = 0;
                if (done)
                {
                    arboristBatch = null;
                    int prior = Stat("orders");
                    if (prior > 0 && Read("work-" + prior) == "") Write("work-" + prior, Read("memory"));
                    Stat("orders", prior + 1);
                    Write("job", "done");
                    Write("activity", "Delivered harvested timber");
                    Write("memory", Trade.Felled(b.Trees, b.Before + b.WoodBlocks, Membership.DisplayLocation(World, b.Trunk), Membership.DisplayLocation(World, b.StorePos)));
                    Write("work-" + (prior + 1), Read("memory"));
                    RememberWork("arborist","logs",a.Site,b.Ticket);
                }
                Acknowledge(true, done);
            }
            catch (Exception ex)
            {
                if (!Usual(ex.Message)) World.Logger.Warning("Arborist work stopped: {0}", ex.ToString());
                StopForReview(ex.Message);
                Write("arboristProblem", ex.Message);
            }
        }

        // #554. The crown of a tree that is too big for one go. The game does the same when an axe breaks halfway: leaves fall, and the rest of the
        // trunk stays. Every piece of wood wears the axe once.
        void Lop(BlockPos[] pieces, ItemSlot axe)
        {
            float leaves = 1, twigs = .8f;
            foreach (var at in pieces)
            {
                var block = World.BlockAccessor.GetBlock(at);
                bool leaf = block.BlockMaterial == EnumBlockMaterial.Leaves, twig = block.Code.Path.Contains("branchy");
                World.BlockAccessor.BreakBlock(at, null, leaf ? leaves : twig ? twigs : 1);
                if (leaf && leaves > .03f) leaves *= .85f;
                if (twig && twigs > .015f) twigs *= .7f;
                if (block.BlockMaterial == EnumBlockMaterial.Wood) axe.Itemstack?.Collectible.DamageItem(World, this, axe, 1);
            }
        }

        bool WorkArborist(Execution a, ArboristBatch b, IPlayer owner)
        {
            var pack = b.Pack;
            switch (b.Stage)
            {
                case "equip":
                    Write("activity", "Taking the felling axe");
                    if (a.Time < 1f) return false;
                    var tools = Storehouse(World, b.ToolsPos, owner);
                    VerifyArborist(ReferenceEquals(tools, b.Supply) && pack.All(s => s.Empty), "Check felling axe and pack");
                    // #415. A camp has one axe. Somebody else may have made something with it, and put it back a little more worn.
                    if (!Fells(b.From(0), 1))
                    {
                        int there = Enumerable.Range(0, tools.Count).FirstOrDefault(n => Fells(tools[n], Trade.Worn), -1);
                        VerifyArborist(there >= 0, TookIt + "copper felling axe");
                        b.Slots = new[] { there };
                    }
                    b.Axe = b.From(0).Itemstack;
                    b.StartDurability = b.Axe.Collectible.GetRemainingDurability(b.Axe);
                    CheckTree(b, owner, b.From(0).Itemstack);
                    Write("unsettled", a.Intent.Token);
                    VerifyArborist(b.From(0).TryPutInto(World, pack[0], 1) == 1 && Fells(pack[0].Itemstack) &&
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
                    FellTree();
                    return true;

                case "collect":
                    if (b.Through) return true; // They have left the last tree alone, wherever they stand now.
                    if (a.Time < b.Since) b.Since = 0; // Somebody has pushed them.
                    if (b.Again)
                    {
                        Write("activity", "Felling marked timber");
                        if (a.Time - b.Since < 1.5f) return false;
                        try { CheckTree(b, owner, pack[0].Itemstack); }
                        catch (InvalidOperationException e) { LeaveIt(b, e.Message); return true; }
                        FellTree();
                        (b.Again, b.Since) = (false, a.Time);
                        Write("unsettled", "");
                        Remember(Describe("arborist"));
                        return false;
                    }
                    Write("activity", "Collecting felled timber drops");
                    if (a.Time - b.Since < 1f) return false;
                    if (b.SpawnedDropIds.Count > 0 && b.TreeBlocks != null && a.Time < 30f &&
                        b.TreeBlocks.Any(p => World.BlockAccessor.GetChunkAtBlockPos(p) == null))
                    {
                        Write("activity", "Waiting for timber area to load");
                        return false;
                    }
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
                    VerifyArborist(logs >= 1 || b.CollectedLogs + b.Before > 0, "No log drops collected");
                    b.CollectedLogs += logs;
                    if (Replant(b.Trunk, b.Pack, owner)) Write("activity", "Planting a new tree");
                    Carrier().storeInv();
                    return !GoOn(a, b, owner);

                void FellTree()
                {
                    VerifyArborist(ReferenceEquals(pack[0].Itemstack, b.Axe) && pack[0].StackSize == 1 &&
                        ReferenceEquals(Storehouse(World, b.StorePos, owner), b.Store), "Check equipped axe and store");
                    CheckTree(b, owner, pack[0].Itemstack);
                    var entities = ((ICoreServerAPI)Api).World.LoadedEntities;
                    var beforeIds = entities.Values.OfType<EntityItem>().Select(e => e.EntityId).ToHashSet();
                    var sel = new BlockSelection
                    {
                        Position = b.Trunk.Copy(),
                        Face = BlockFacing.UP,
                        HitPosition = new Vec3d(.5, .5, .5),
                        Block = World.BlockAccessor.GetBlock(b.Trunk)
                    };
                    Write("unsettled", a.Intent.Token);
                    if (b.TreeBlocks.Contains(b.Trunk))
                        VerifyArborist(((ItemAxe)b.Axe.Item).OnBlockBrokenWith(World, this, pack[0], sel, 1f), "Axe failed to fell tree");
                    else Lop(b.TreeBlocks, pack[0]);
                    foreach (var pos in b.TreeBlocks)
                        VerifyArborist(World.BlockAccessor.GetBlock(pos).Id == 0, "Tree block remained after felling at " + pos);
                    VerifyArborist(Fells(pack[0].Itemstack) &&
                        pack[0].Itemstack.Collectible.GetRemainingDurability(pack[0].Itemstack) == b.StartDurability - b.Before - b.WoodBlocks,
                        "Expected exact felling axe wear");
                    b.Axe = pack[0].Itemstack;
                    int Far(System.Func<BlockPos, int> along) => b.TreeBlocks.Max(p => Math.Abs(along(p) - along(b.Trunk)));
                    int wide = Math.Max(8, Math.Max(Far(p => p.X), Far(p => p.Z)) + 3), high = Math.Max(12, Far(p => p.Y) + 3);
                    b.SpawnedDropIds = entities.Values.OfType<EntityItem>()
                        .Where(e => e.Alive && !beforeIds.Contains(e.EntityId) && e.Pos.Dimension == 0 &&
                            Math.Abs(e.ServerPos.X - (b.Trunk.X + .5)) <= wide &&
                            Math.Abs(e.ServerPos.Z - (b.Trunk.Z + .5)) <= wide &&
                            Math.Abs(e.ServerPos.Y - b.Trunk.Y) <= high)
                        .Select(e => e.EntityId)
                        .ToHashSet();
                    pack[0].MarkDirty();
                    Carrier().storeInv();
                }

                case "stow_tool":
                    Write("activity", "Returning the felling axe");
                    if (a.Time < 1f) return false;
                    var destTools = Storehouse(World, b.ToolsPos, owner);
                    VerifyArborist(ReferenceEquals(destTools, b.Supply) &&
                        ReferenceEquals(pack[0].Itemstack, b.Axe), "Tool slot unavailable for return");
                    b.Clear(0);
                    if (!b.From(0).Empty)
                    {
                        World.BlockAccessor.GetBlockEntity(b.ToolsPos).MarkDirty(true);
                        Carrier().storeInv();
                        Decline($"The chest at {Membership.DisplayLocation(World, b.ToolsPos)} is full. I still have the felling axe.");
                        return false;
                    }
                    Write("unsettled", a.Intent.Token);
                    VerifyArborist(pack[0].TryPutInto(World, b.From(0), 1) == 1 &&
                        Fells(b.From(0).Itemstack) &&
                        pack[0].Empty &&
                        b.From(0).Itemstack.Collectible.GetRemainingDurability(b.From(0).Itemstack) == b.StartDurability - b.Before - b.WoodBlocks,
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
                        // What does not fit on top of the logs that lie there goes into the next place.
                        ItemSlot dest = null;
                        while (!slot.Empty && (dest = store.FirstOrDefault(s => !s.Empty && s.CanTakeFrom(slot) &&
                            s.Itemstack.StackSize < s.Itemstack.Collectible.MaxStackSize)
                            ?? store.FirstOrDefault(s => s.Empty && s.CanTakeFrom(slot))) != null && slot.TryPutInto(World, dest, slot.StackSize) > 0) dest.MarkDirty();
                        if (!slot.Empty)
                        {
                            Write("unsettled", "");
                            a.Engine.DestinationFull = true;
                            World.BlockAccessor.GetBlockEntity(b.StorePos).MarkDirty(true);
                            Carrier().storeInv();
                            Decline("Store full. I still have the timber.");
                            return false;
                        }
                        slot.MarkDirty();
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
