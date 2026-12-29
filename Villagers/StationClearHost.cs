using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        const string ClearKey = Key + "clearStations";
        Recovery deferred;

        PendingClear[] LoadPendingClears() => StationClear.Load(Attributes.GetString(ClearKey));

        void SavePendingClears(PendingClear[] items)
        {
            string json = StationClear.Save(items);
            if (json == null) Attributes.RemoveAttribute(ClearKey);
            else Attributes.SetString(ClearKey, json);
        }

        void AddPendingClear(PendingClear work)
        {
            var list = LoadPendingClears().Where(p => p.At != work.At || p.Kind != work.Kind).Append(work).ToArray();
            SavePendingClears(list);
        }

        void RemovePendingClear(PendingClear work)
        {
            var list = LoadPendingClears().Where(p => p.At != work.At || p.Kind != work.Kind).ToArray();
            SavePendingClears(list);
        }

        static bool HasOpenedAny(IWorldAccessor world, IInventory inv) =>
            inv != null && world.AllOnlinePlayers.Any(inv.HasOpened);

        StationState InspectStation(PendingClear work, IPlayer owner)
        {
            var at = Block(work.At);
            var map = World.BlockAccessor;
            if (work.Kind == "drops")
            {
                if (owner == null || work.DropIds is not { Length: > 0 }) return StationState.Empty;
                var loaded = ((ICoreServerAPI)Api).World.LoadedEntities;
                bool anyAlive = work.DropIds.Any(id => loaded.TryGetValue(id, out var ent) && ent is EntityItem ei && ei.Alive && !ei.Slot.Empty);
                if (anyAlive)
                {
                    if (map.GetChunkAtBlockPos(at) != null &&
                        (!MayHandle(World, at, owner) || World.Claims.TestAccess(owner, at, EnumBlockAccessFlags.Use) != EnumWorldAccessResponse.Granted))
                        return StationState.Foreign;
                    return StationState.Ready;
                }
                return map.GetChunkAtBlockPos(at) == null ? StationState.Hot : StationState.Empty;
            }
            if (owner == null || map.GetChunkAtBlockPos(at) == null || !MayHandle(World, at, owner) ||
                World.Claims.TestAccess(owner, at, EnumBlockAccessFlags.Use) != EnumWorldAccessResponse.Granted)
                return StationState.Foreign;

            var be = map.GetBlockEntity(at);
            switch (work.Kind)
            {
                case "firepit":
                    if (be is not BlockEntityFirepit pit || pit.Inventory.All(s => s.Empty)) return StationState.Empty;
                    if (HasOpenedAny(World, pit.Inventory)) return StationState.Foreign;
                    return pit.IsBurning || pit.IsSmoldering ? StationState.Hot : StationState.Ready;

                case "mold":
                    if (be is not BlockEntityIngotMold mold || (mold.FillLevelLeft == 0 && mold.ContentsLeft == null))
                        return StationState.Empty;
                    return mold.IsHardenedLeft ? StationState.Ready : StationState.Hot;

                case "forge":
                    if (be is not BlockEntityForge forge || forge.Inventory.All(s => s.Empty)) return StationState.Empty;
                    if (HasOpenedAny(World, forge.Inventory)) return StationState.Foreign;
                    return forge.IsBurning ? StationState.Hot : StationState.Ready;

                case "anvil":
                    if (be is not BlockEntityAnvil anvil || anvil.WorkItemStack == null) return StationState.Empty;
                    return anvil.WorkItemStack.Collectible.Code.Path.Contains("copper", StringComparison.Ordinal)
                        ? StationState.Ready : StationState.Foreign;

                case "oven":
                    if (be is not BlockEntityOven oven || (!oven.HasFuel && !oven.HasBakeables && oven.Inventory.All(s => s.Empty)))
                        return StationState.Empty;
                    return oven.IsBurning ? StationState.Hot : StationState.Ready;

                case "clayform":
                    if (be is BlockEntityClayForm cf)
                        return (Pottery.Known(work.Vessel)
                            ? cf.SelectedRecipe?.Output?.ResolvedItemstack?.Collectible?.Code?.ToString() == "game:" + Pottery.Raw(work.Vessel)
                            : cf.SelectedRecipe?.RecipeId == work.RecipeId)
                            ? StationState.Ready : StationState.Foreign;
                    if (be is BlockEntityGroundStorage gsClay)
                    {
                        if (gsClay.Inventory.All(s => s.Empty)) return StationState.Empty;
                        var code = gsClay.Inventory[0].Itemstack?.Collectible?.Code;
                        return code?.Domain == "game" && Pottery.FromRaw(code.Path) != null ? StationState.Ready : StationState.Foreign;
                    }
                    return StationState.Empty;

                case "pitkiln":
                    if (be is BlockEntityPitKiln pk)
                    {
                        if (pk.Lit || pk.GetBehavior<BEBehaviorBurning>()?.IsBurning == true) return StationState.Hot;
                        return pk.Inventory.All(s => s.Empty) ? StationState.Empty : StationState.Ready;
                    }
                    if (be is BlockEntityGroundStorage gsKiln)
                    {
                        if (gsKiln.Inventory.All(s => s.Empty)) return StationState.Empty;
                        var code = gsKiln.Inventory[0].Itemstack?.Collectible?.Code;
                        return code?.Domain == "game" && (Pottery.FromRaw(code.Path) != null || Pottery.FromFired(code.Path) != null ||
                            code.Path is Firebricks.RawBrick or Firebricks.BurnedBrick)
                            ? StationState.Ready : StationState.Foreign;
                    }
                    return StationState.Empty;

                case "bloomery":
                    if (be is not BlockEntityBloomery bloom) return StationState.Empty;
                    if (bloom.IsBurning) return StationState.Hot;
                    if (BloomeryInvField?.GetValue(bloom) is not IInventory bloomInv || bloomInv.All(s => s.Empty))
                        return StationState.Empty;
                    return HasOpenedAny(World, bloomInv) ? StationState.Foreign : StationState.Ready;

                default:
                    return StationState.Empty;
            }
        }

        // Moves recovered stack into pack, preferring non-smith-tool slots first when possible.
        bool StoreInPack(IInventory pack, string duty, ItemStack stack)
        {
            if (stack == null || stack.StackSize <= 0) return true;
            var temp = new DummySlot(stack);
            int[] order = duty == "smith" && pack.Count >= 6
                ? new[] { 0, 1, 2, 3, 4, 5 }.Concat(Enumerable.Range(6, Math.Max(0, pack.Count - 6))).ToArray()
                : Enumerable.Range(0, pack.Count).ToArray();
            foreach (int i in order)
            {
                if (pack[i].Empty || !pack[i].CanTakeFrom(temp)) continue;
                int space = pack[i].GetRemainingSlotSpace(stack);
                if (space <= 0) continue;
                int moved = temp.TryPutInto(World, pack[i], Math.Min(space, temp.StackSize));
                if (moved > 0) pack[i].MarkDirty();
                if (temp.Empty) return true;
            }
            foreach (int i in order)
            {
                if (!pack[i].Empty || !pack[i].CanTakeFrom(temp)) continue;
                int moved = temp.TryPutInto(World, pack[i], temp.StackSize);
                if (moved > 0) pack[i].MarkDirty();
                if (temp.Empty) return true;
            }
            return false;
        }

        bool MoveSlotToPack(IInventory pack, string duty, ItemSlot source)
        {
            if (source.Empty) return true;
            var order = duty == "smith" && pack.Count >= 6
                ? new[] { 0, 1, 2, 3, 4, 5 }.Concat(Enumerable.Range(6, Math.Max(0, pack.Count - 6))).ToArray()
                : Enumerable.Range(0, pack.Count).ToArray();
            foreach (int i in order)
            {
                if (source.Empty) return true;
                if (pack[i].Empty || !pack[i].CanTakeFrom(source)) continue;
                int moved = source.TryPutInto(World, pack[i], source.StackSize);
                if (moved > 0) { source.MarkDirty(); pack[i].MarkDirty(); }
            }
            foreach (int i in order)
            {
                if (source.Empty) return true;
                if (!pack[i].Empty || !pack[i].CanTakeFrom(source)) continue;
                int moved = source.TryPutInto(World, pack[i], source.StackSize);
                if (moved > 0) { source.MarkDirty(); pack[i].MarkDirty(); }
            }
            return source.Empty;
        }

        bool TakeCopperCharge(IInventory pack, string duty, out bool took)
        {
            took = false;
            var bits = World.GetItem(new AssetLocation("game", Bits));
            if (bits == null) return false;
            var stack = new ItemStack(bits, 20);
            int free = Enumerable.Range(0, pack.Count).Count(i => pack[i].Empty);
            if (free < 1 && !pack.Any(s => !s.Empty && SmithCode(s) == "game:" + Bits && s.GetRemainingSlotSpace(stack) >= 20))
                return false;
            took = StoreInPack(pack, duty, stack);
            return took;
        }

        bool TakeFromStation(PendingClear work, IPlayer owner, IInventory pack)
        {
            var at = Block(work.At);
            var map = World.BlockAccessor;
            var be = map.GetBlockEntity(at);
            bool emptied = true;

            switch (work.Kind)
            {
                case "firepit":
                    if (be is BlockEntityFirepit pit)
                    {
                        // Clear cooking slots (3..6) before inputSlot (1) so removing the pot never discards ingredients.
                        for (int i = pit.Inventory.Count - 1; i >= 0; i--)
                        {
                            var slot = pit.Inventory[i];
                            if (slot.Empty) continue;
                            if (slot.Itemstack.Block is BlockSmeltedContainer smelted)
                            {
                                var contents = smelted.GetContents(World, slot.Itemstack);
                                var emptyBlockCode = smelted.Attributes?["emptiedBlockCode"]?.AsString();
                                var emptyBlock = emptyBlockCode == null ? null : World.GetBlock(AssetLocation.Create(emptyBlockCode, smelted.Code.Domain));
                                if (contents.Value > 0 && emptyBlock != null &&
                                    Enumerable.Range(0, pack.Count).Count(i => pack[i].Empty) >= 2 &&
                                    StoreInPack(pack, work.Duty, new ItemStack(emptyBlock)) &&
                                    TakeCopperCharge(pack, work.Duty, out _))
                                {
                                    slot.Itemstack = null;
                                    slot.MarkDirty();
                                    continue;
                                }
                            }
                            if (!MoveSlotToPack(pack, work.Duty, slot)) emptied = false;
                        }
                        pit.MarkDirty(true);
                    }
                    break;

                case "mold":
                    if (be is BlockEntityIngotMold mold && (mold.FillLevelLeft > 0 || mold.ContentsLeft != null))
                    {
                        if (!mold.IsHardenedLeft) { emptied = false; break; }
                        var ingot = mold.GetStateAwareContentsLeft();
                        bool ok = work.Duty == "smith" ? TakeCopperCharge(pack, work.Duty, out _) : StoreInPack(pack, work.Duty, ingot);
                        if (ok)
                        {
                            mold.ContentsLeft = null;
                            mold.FillLevelLeft = 0;
                            mold.MarkDirty(true);
                        }
                        else emptied = false;
                    }
                    break;

                case "forge":
                    if (be is BlockEntityForge forge)
                    {
                        if (!MoveSlotToPack(pack, work.Duty, forge.FuelSlot)) emptied = false;
                        if (!forge.WorkItemSlot.Empty)
                        {
                            bool ok = forge.WorkItemSlot.Itemstack.Collectible.Code.Path == "ingot-copper"
                                ? TakeCopperCharge(pack, work.Duty, out _)
                                : MoveSlotToPack(pack, work.Duty, forge.WorkItemSlot);
                            if (ok)
                            {
                                forge.WorkItemSlot.Itemstack = null;
                                forge.WorkItemSlot.MarkDirty();
                            }
                            else emptied = false;
                        }
                        forge.MarkDirty(true);
                    }
                    break;

                case "anvil":
                    if (be is BlockEntityAnvil anvil && anvil.WorkItemStack != null)
                    {
                        if (TakeCopperCharge(pack, work.Duty, out _))
                        {
                            AnvilClear.Invoke(anvil, null);
                            anvil.MarkDirty(true);
                        }
                        else emptied = false;
                    }
                    break;

                case "oven":
                    if (be is BlockEntityOven oven)
                    {
                        var data = OvenBakingData?.GetValue(oven) as OvenItemData[];
                        for (int i = 0; i < oven.Inventory.Count; i++)
                        {
                            if (oven.Inventory[i].Empty) continue;
                            if (MoveSlotToPack(pack, work.Duty, oven.Inventory[i]))
                            {
                                if (data != null && i < data.Length && data[i] != null) data[i].CurHeightMul = 1f;
                            }
                            else emptied = false;
                        }
                        oven.MarkDirty(true);
                    }
                    break;

                case "clayform":
                    if (be is BlockEntityClayForm)
                    {
                        int held = pack.Where(s => !s.Empty && s.Itemstack.Collectible.Code.Path == "clay-blue").Sum(s => s.StackSize);
                        int refund = StationClear.ClayRefund(work.ClayCount, held);
                        var clayItem = refund > 0 ? World.GetItem(new AssetLocation("game", "clay-blue")) : null;
                        if (refund == 0 || (clayItem != null && StoreInPack(pack, work.Duty, new ItemStack(clayItem, refund))))
                            map.SetBlock(0, at);
                        else
                            emptied = false;
                    }
                    else if (be is BlockEntityGroundStorage gsClay)
                    {
                        foreach (var slot in gsClay.Inventory)
                            if (!MoveSlotToPack(pack, work.Duty, slot)) emptied = false;
                        if (gsClay.Inventory.All(s => s.Empty)) map.SetBlock(0, at);
                        else { emptied = false; gsClay.MarkDirty(true); }
                    }
                    break;

                case "pitkiln":
                    if (be is BlockEntityPitKiln pk)
                    {
                        foreach (var slot in pk.Inventory)
                            if (!MoveSlotToPack(pack, work.Duty, slot)) emptied = false;
                        if (pk.Inventory.All(s => s.Empty)) map.SetBlock(0, at);
                        else { emptied = false; pk.MarkDirty(true); }
                    }
                    else if (be is BlockEntityGroundStorage gsKiln)
                    {
                        foreach (var slot in gsKiln.Inventory)
                            if (!MoveSlotToPack(pack, work.Duty, slot)) emptied = false;
                        if (gsKiln.Inventory.All(s => s.Empty)) map.SetBlock(0, at);
                        else { emptied = false; gsKiln.MarkDirty(true); }
                    }
                    break;

                case "bloomery":
                    if (be is BlockEntityBloomery bloom && BloomeryInvField?.GetValue(bloom) is IInventory bloomInv)
                    {
                        foreach (var slot in bloomInv)
                            if (!MoveSlotToPack(pack, work.Duty, slot)) emptied = false;
                        bloom.MarkDirty(true);
                    }
                    break;

                case "drops":
                    if (work.DropIds is { Length: > 0 })
                    {
                        var loaded = ((ICoreServerAPI)Api).World.LoadedEntities;
                        foreach (long id in work.DropIds)
                        {
                            if (!loaded.TryGetValue(id, out var ent) || ent is not EntityItem ei || !ei.Alive || ei.Slot.Empty)
                                continue;
                            if (MoveSlotToPack(pack, work.Duty, ei.Slot))
                                ei.Die(EnumDespawnReason.PickedUp);
                            else
                            {
                                emptied = false;
                                break;
                            }
                        }
                    }
                    break;
            }

            Carrier().storeInv();
            return emptied;
        }

        // Clears deferred stations (long-burning kilns/bloomeries or ended agreements) once safe and cool (#157).
        bool ClearDeferredStations(float dt, Membership authority)
        {
            if (OpenOrder != null || !Alive || !InVillageWorld() || Carrier() == null)
            {
                if (deferred != null) { ReleaseExecution(); deferred = null; }
                return false;
            }
            var items = LoadPendingClears();
            if (items.Length == 0)
            {
                if (deferred != null) { ReleaseExecution(); deferred = null; }
                return false;
            }
            var owner = Founder.Beside(this, Attributes.GetString(Key + "owner")) ?? authority?.ResolveOwner();
            if (owner == null) return false;
            var pack = Carrier().Inventory;

            // Put away anything already recovered before picking up more.
            int carried = Enumerable.Range(0, pack.Count).FirstOrDefault(i => !pack[i].Empty &&
                !(Read("trade") == "Smith" && i >= 3 && Trade.Stays("smith", i, SmithCode(pack[i]))), -1);
            var r = deferred ??= new Recovery();
            if (carried >= 0)
            {
                var goods = pack[carried];
                if (r.Chest == null || r.Carried != carried || action == null || Shelf(null, r.Chest, owner, carried, goods) == null)
                {
                    ReleaseExecution();
                    r.Carried = carried;
                    r.Chest = ChestFor(r, null, owner, carried, goods);
                    if (r.Chest == null)
                    {
                        deferred = null;
                        return false;
                    }
                    BeginExecution("clear", "station", owner.PlayerUID);
                    action.Site = r.Chest;
                }
                var a = action;
                a.Time += dt;
                void Skip(string _)
                {
                    Halt();
                    r.Skipped.Add(r.Chest);
                    r.Chest = null;
                }
                if (!Adjacent(r.Chest) || !Footing(Pos.AsBlockPos))
                {
                    if (a.Time > 120 || a.Replans >= BlockFacing.HORIZONTALS.Length) { Skip("No route"); return true; }
                    if (!PassageStep(a, owner, dt, "clear", Skip, ((ICoreServerAPI)Api).World.LoadedEntities.Values.OfType<Resident>()) && r.Chest != null)
                        Approach(r.Chest, dt);
                    Write("activity", "Putting cleared goods back");
                    return true;
                }
                Halt();
                Pos.Yaw = (float)Math.Atan2(r.Chest.X + .5 - Pos.X, r.Chest.Z + .5 - Pos.Z);
                if ((r.Rest += dt) < .5f) return true;
                r.Rest = 0;
                var shelf = Shelf(null, r.Chest, owner, carried, goods);
                int count = goods.StackSize;
                if (goods.TryPutInto(World, shelf, count) <= 0 && goods.StackSize == count) { Skip("Not accepted"); return true; }
                goods.MarkDirty();
                shelf.MarkDirty();
                Carrier().storeInv();
                World.BlockAccessor.GetBlockEntity(r.Chest).MarkDirty(true);
                return true;
            }

            PendingClear target = null;
            foreach (var item in items)
            {
                var st = InspectStation(item, owner);
                if (st is StationState.Empty or StationState.Foreign)
                {
                    RemovePendingClear(item);
                    continue;
                }
                if (st == StationState.Ready) { target = item; break; }
            }
            if (target == null)
            {
                if (deferred != null) { ReleaseExecution(); deferred = null; }
                return false;
            }

            var site = Block(target.At);
            if (action == null || !site.Equals(action.Site))
            {
                ReleaseExecution();
                BeginExecution("clear", "station", owner.PlayerUID);
                action.Site = site;
                r.Rest = 0;
            }
            var act = action;
            act.Time += dt;
            void Abandon(string _)
            {
                Halt();
                ReleaseExecution();
                RemovePendingClear(target);
                deferred = null;
            }
            if (!Adjacent(site) || !Footing(Pos.AsBlockPos))
            {
                if (act.Time > 120 || act.Replans >= BlockFacing.HORIZONTALS.Length) { Abandon("No route"); return false; }
                if (!PassageStep(act, owner, dt, "clear", Abandon, ((ICoreServerAPI)Api).World.LoadedEntities.Values.OfType<Resident>()) && action != null)
                    Approach(site, dt);
                Write("activity", target.Kind == "drops" ? "Picking up dropped goods" : "Clearing the " + target.Kind);
                return true;
            }
            Halt();
            Pos.Yaw = (float)Math.Atan2(site.X + .5 - Pos.X, site.Z + .5 - Pos.Z);
            if ((r.Rest += dt) < .5f) return true;
            r.Rest = 0;
            if (TakeFromStation(target, owner, pack)) RemovePendingClear(target);
            ReleaseExecution();
            return true;
        }
    }
}
