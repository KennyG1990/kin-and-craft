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
        static void VerifyCook(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        sealed class CookBatch
        {
            internal string Ticket, Stage = "gather";
            internal BlockPos SupplyPos, FirepitPos, StorePos;
            internal IInventory Supply, Store, Pack;
            internal int StartFirestarter;
            internal float Last;
        }
        CookBatch cookBatch;

        internal static bool ValidFirepit(IWorldAccessor world, BlockPos pos, IPlayer owner)
        {
            var map = world.BlockAccessor;
            if (pos == null || owner == null || pos.dimension != 0 || map.GetChunkAtBlockPos(pos) == null ||
                !MayHandle(world, pos, owner) ||
                world.Claims.TestAccess(owner, pos, EnumBlockAccessFlags.Use) != EnumWorldAccessResponse.Granted)
                return false;
            if (map.GetBlock(pos)?.Code?.ToString() != "game:firepit-cold" ||
                map.GetBlockEntity(pos) is not BlockEntityFirepit pit || pit.Inventory is not InventorySmelting ||
                pit.IsBurning || pit.IsSmoldering || pit.Inventory.PutLocked || pit.Inventory.TakeLocked ||
                world.AllOnlinePlayers.Any(pit.Inventory.HasOpened) || !pit.Inventory.All(s => s.Empty))
                return false;
            return BlockFacing.HORIZONTALS.Any(f => FootingCell(world, pos.AddCopy(f)));
        }

        static bool IsEmptyBowl(ItemStack stack) =>
            stack?.Block is BlockLiquidContainerBase liquid && liquid.IsEmpty(stack) &&
            liquid.GetContent(stack) == null && stack.Attributes["contents"] == null &&
            stack.Attributes["ucontents"] == null;

        static void RequireCookStack(ItemSlot slot, string code, int minCount, string reason)
        {
            VerifyCook(!slot.Empty && slot.StackSize >= minCount &&
                slot.Itemstack.Collectible.Code.ToString() == "game:" + code, reason);
        }

        static void TransferCook(IWorldAccessor world, ItemSlot from, ItemSlot to, int count, string expectedCode, string reason)
        {
            VerifyCook(!from.Empty && from.StackSize >= count && to.Empty &&
                from.TryPutInto(world, to, count) == count &&
                !to.Empty && to.StackSize == count &&
                to.Itemstack.Collectible.Code.ToString() == "game:" + expectedCode, reason);
            from.MarkDirty();
            to.MarkDirty();
        }

        internal string StartCook(IPlayer owner, BlockPos supplyPos, IInventory supply, BlockPos firepitPos, BlockPos storePos, IInventory store)
        {
            VerifyCook(InTestWorld() && Read("trade") == "Cook" && !Assigned && !Settling && !HasDelivery &&
                (Read("cookOrder") == "" || (Read("job") == "done" && Read("result") == "deposit completed")) &&
                Society.Installed && supplyPos != null && firepitPos != null && storePos != null &&
                !supplyPos.Equals(storePos), "Cook unavailable");
            VerifyCook(ReferenceEquals(Storehouse(World, supplyPos, owner), supply) && supply.Count >= 5 &&
                ReferenceEquals(Storehouse(World, storePos, owner), store) && !ReservedMill(firepitPos),
                "Check supply and store chests");
            var existingPack = GetBehavior<EntityBehaviorVillagerInv>()?.Inventory;
            VerifyCook(existingPack == null || (existingPack.Count == 6 && existingPack.All(s => s.Empty)),
                "Need six free pack slots");

            RequireCookStack(supply[0], "claypot-blue-fired", 1, "Need a fired clay pot in slot 1 of supply chest");
            VerifyCook(supply[0].Itemstack.Block is BlockCookingContainer, "Slot 1 must be a cooking pot");
            RequireCookStack(supply[1], "bowl-blue-fired", 1, "Need a fired bowl in slot 2 of supply chest");
            VerifyCook(supply[1].Itemstack.Block?.Attributes?["mealBlockCode"].AsString() == "bowl-blue-meal",
                "Slot 2 must be a serving bowl");
            VerifyCook(IsEmptyBowl(supply[1].Itemstack), "Slot 2 must hold an empty serving bowl");
            RequireCookStack(supply[2], "grain-spelt", 4, "Need at least 4 spelt grain in slot 3 of supply chest");
            RequireCookStack(supply[3], "firewood", 3, "Need at least 3 firewood in slot 4 of supply chest");
            var fuelCombust = supply[3].Itemstack.Collectible.GetCombustibleProperties(World, supply[3].Itemstack, null);
            VerifyCook(fuelCombust != null && fuelCombust.BurnTemperature >= 600 && fuelCombust.BurnDuration >= 20f,
                "Invalid firepit fuel specification");
            RequireCookStack(supply[4], "firestarter", 1, "Place one firestarter in slot 5 of supply chest");
            var starter = supply[4].Itemstack;
            int starterDur = starter.Collectible.GetRemainingDurability(starter);
            VerifyCook(supply[4].StackSize == 1 && starterDur > 1, "Replace worn firestarter");

            VerifyCook(ValidFirepit(World, firepitPos, owner),
                "Choose an empty, cold firepit with standing room");
            VerifyCook(store.Count(s => s.Empty) >= 2 && !store.PutLocked,
                "Store needs at least two free slots for cooked meal vessels");

            var pack = Carrier().Inventory;
            var batch = new CookBatch
            {
                Ticket = Guid.NewGuid().ToString("N"),
                SupplyPos = supplyPos.Copy(),
                FirepitPos = firepitPos.Copy(),
                StorePos = storePos.Copy(),
                Supply = supply,
                Store = store,
                Pack = pack,
                StartFirestarter = starterDur
            };
            AssignDuty(firepitPos, owner, "cook");
            cookBatch = batch;
            Write("cookOrder", batch.Ticket);
            Write("result", "");
            Write("cookProblem", "");
            action = new Execution
            {
                Identity = Read("identity"),
                Owner = owner.PlayerUID,
                WorldId = World.SavegameIdentifier,
                Engine = new Society.Actions(World.SavegameIdentifier, Read("identity"), "cook-" + batch.Ticket)
            };
            Api.Event.OnEntityDespawn += EndExecution;
            return "Cooking ordered. " + batch.Ticket;
        }

        BlockPos CookSite(CookBatch b, string target) => target switch
        {
            "supply" => b.SupplyPos,
            "firepit" => b.FirepitPos,
            "store" => b.StorePos,
            _ => throw new InvalidOperationException("Unexpected cook target " + target)
        };

        bool AtCookSite(CookBatch b, string target) => Footing(Pos.AsBlockPos) && Adjacent(CookSite(b, target));

        void CookTick(float dt)
        {
            try
            {
                var a = action;
                var b = cookBatch;
                VerifyCook(InTestWorld() && a != null && b != null && b.Ticket == Read("cookOrder") &&
                    a.Identity == Read("identity") && a.WorldId == World.SavegameIdentifier && Pos.Dimension == 0 &&
                    ReferenceEquals(World.GetEntityById(EntityId), this) && ReferenceEquals(b.Pack, Carrier().Inventory),
                    "Inspect interrupted cook order");
                var owner = World.PlayerByUid(a.Owner);
                VerifyCook(HasPermit(Membership.For((ICoreServerAPI)Api)?.Permit(this, a.Owner, "cook")),
                    "Cooking agreement ended");
                if (a.Intent == null)
                {
                    if (a.Choice == null)
                    {
                        VerifyCook(ReferenceEquals(Storehouse(World, b.SupplyPos, owner), b.Supply) &&
                            ReferenceEquals(Storehouse(World, b.StorePos, owner), b.Store), "Chests changed");
                        SurveyTrade(a,owner,Society.Actions.CookSitesForOrder(),name => CookSite(b, name));
                        a.Choice = Task.Run(() => a.Engine.NextCook(b.Ticket, b.Stage));
                        return;
                    }
                    if (!AcceptChoice(a)) return;
                    a.Site = a.Intent.Target=="bed" ? AssignedBed(a) : CookSite(b, a.Intent.Target);
                    a.Gate = null;
                    a.Surveyed = false;
                    a.Crossings = 0;
                    b.Last = 0;
                }
                a.Time += dt;
                if (BedStep(a,owner,dt)) return;
                VerifyCook(a.Time < 300 && MayHandle(World, a.Site, owner), "Check " + a.Intent.Target);
                string verb = a.Intent.Offer.Verb;
                if (verb == "walk")
                {
                    Write("activity", "Walking to " + a.Intent.Target);
                    if (PassageStep(a, owner, dt)) return;
                    if (AtCookSite(b, a.Intent.Target))
                    {
                        Halt();
                        if (b.Last == 0) b.Last = a.Time;
                        if (a.Time - b.Last >= .25f &&
                            Math.Abs(ServerPos.Motion.X) < 0.001 && Math.Abs(ServerPos.Motion.Z) < 0.001)
                            Acknowledge(true, false);
                    }
                    else
                    {
                        b.Last = 0;
                        Approach(a.Site, dt);
                        if (!Assigned) Acknowledge(false, true);
                    }
                    return;
                }
                VerifyCook(verb == b.Stage && AtCookSite(b, a.Intent.Target),
                    "Check standing position at " + a.Intent.Target);
                Pos.Yaw = (float)Math.Atan2(a.Site.X + .5 - Pos.X, a.Site.Z + .5 - Pos.Z);
                if (a.Time - b.Last < .3f) return;
                b.Last = a.Time;
                if (!WorkCook(a, b, owner)) return;
                bool done = verb == "deposit";
                b.Stage = Society.Actions.CookOutput(verb);
                a.Ticks = Math.Max(1, (int)(a.Time * 4));
                if (done)
                {
                    cookBatch = null;
                    int prior = Stat("orders");
                    if (prior > 0 && Read("work-" + prior) == "") Write("work-" + prior, Read("memory"));
                    Stat("orders", prior + 1);
                    Write("job", "done");
                    Write("activity", "Delivered cooked porridge");
                    Write("memory", $"I cooked spelt porridge at {Membership.DisplayLocation(World, b.FirepitPos)} and delivered it to {Membership.DisplayLocation(World, b.StorePos)}.");
                    Write("work-" + (prior + 1), Read("memory"));
                    RememberWork("cook","spelt-porridge",a.Site,b.Ticket);
                }
                Acknowledge(true, done);
            }
            catch (Exception ex)
            {
                World.Logger.Warning("Cook work stopped: {0}", ex.ToString());
                StopForReview(ex.Message);
                Write("cookProblem", ex.Message);
            }
        }

        bool WorkCook(Execution a, CookBatch b, IPlayer owner)
        {
            var pack = b.Pack;
            var map = World.BlockAccessor;
            switch (b.Stage)
            {
                case "gather":
                    Write("activity", "Gathering clay pot, bowl, grain and fuel");
                    if (a.Time < 1f) return false;
                    var supply = Storehouse(World, b.SupplyPos, owner);
                    VerifyCook(ReferenceEquals(supply, b.Supply) && pack.All(s => s.Empty), "Check supply chest and pack");
                    RequireCookStack(supply[0], "claypot-blue-fired", 1, "Missing clay pot");
                    RequireCookStack(supply[1], "bowl-blue-fired", 1, "Missing bowl");
                    VerifyCook(IsEmptyBowl(supply[1].Itemstack), "Bowl in slot 2 is not empty");
                    RequireCookStack(supply[2], "grain-spelt", 4, "Missing spelt grain");
                    RequireCookStack(supply[3], "firewood", 3, "Missing firewood");
                    RequireCookStack(supply[4], "firestarter", 1, "Missing firestarter");
                    VerifyCook(supply[4].StackSize == 1 &&
                        supply[4].Itemstack.Collectible.GetRemainingDurability(supply[4].Itemstack) == b.StartFirestarter,
                        "Firestarter changed before gather");
                    Write("unsettled", a.Intent.Token);
                    TransferCook(World, supply[0], pack[0], 1, "claypot-blue-fired", "Cannot take clay pot");
                    TransferCook(World, supply[1], pack[1], 1, "bowl-blue-fired", "Cannot take bowl");
                    TransferCook(World, supply[2], pack[2], 4, "grain-spelt", "Cannot take spelt grain");
                    TransferCook(World, supply[3], pack[3], 3, "firewood", "Cannot take firewood");
                    TransferCook(World, supply[4], pack[4], 1, "firestarter", "Cannot take firestarter");
                    VerifyCook(!pack[4].Empty && pack[4].StackSize == 1 &&
                        pack[4].Itemstack.Collectible.GetRemainingDurability(pack[4].Itemstack) == b.StartFirestarter &&
                        supply[4].Empty, "Cannot verify gathered firestarter");
                    Carrier().storeInv();
                    map.GetBlockEntity(b.SupplyPos).MarkDirty(true);
                    return true;

                case "load":
                    Write("activity", "Preparing porridge pot and lighting firepit");
                    if (a.Time < 4f) return false;
                    VerifyCook(ValidFirepit(World, b.FirepitPos, owner), "Firepit unavailable for loading");
                    RequireCookStack(pack[0], "claypot-blue-fired", 1, "Missing carried clay pot");
                    RequireCookStack(pack[2], "grain-spelt", 4, "Missing carried spelt grain");
                    RequireCookStack(pack[3], "firewood", 3, "Missing carried firewood");
                    RequireCookStack(pack[4], "firestarter", 1, "Missing carried firestarter");
                    VerifyCook(pack[4].Itemstack.Collectible.GetRemainingDurability(pack[4].Itemstack) == b.StartFirestarter,
                        "Unexpected firestarter wear before ignition");

                    var pit = map.GetBlockEntity(b.FirepitPos) as BlockEntityFirepit
                        ?? throw new InvalidOperationException("Missing firepit block entity");
                    VerifyCook(pit.Inventory.All(s => s.Empty), "Firepit not empty");
                    Write("unsettled", a.Intent.Token);
                    TransferCook(World, pack[0], pit.inputSlot, 1, "claypot-blue-fired", "Cannot place clay pot in firepit");
                    TransferCook(World, pack[2], pit.Inventory[3], 2, "grain-spelt", "Cannot load spelt portion 1");
                    TransferCook(World, pack[2], pit.Inventory[4], 2, "grain-spelt", "Cannot load spelt portion 2");
                    TransferCook(World, pack[3], pit.fuelSlot, 3, "firewood", "Cannot load firewood in firepit");

                    var potBlock = pit.inputSlot.Itemstack?.Block as BlockCookingContainer
                        ?? throw new InvalidOperationException("Missing cooking pot block");
                    var recipe = potBlock.GetMatchingCookingRecipe(World,
                        potBlock.GetCookingStacks((ISlotProvider)pit.Inventory, false), out int servings);
                    VerifyCook(recipe?.Code == "porridge" && servings == 2 && pit.canSmeltInput(),
                        "Firepit did not match 2-serving porridge recipe");
                    VerifyCook(pit.GetIgnitableState(a.Time) == EnumIgniteState.IgniteNow, "Firepit cannot ignite");

                    pack[4].Itemstack.Collectible.DamageItem(World, this, pack[4], 1);
                    VerifyCook(!pack[4].Empty && pack[4].StackSize == 1 &&
                        pack[4].Itemstack.Collectible.GetRemainingDurability(pack[4].Itemstack) == b.StartFirestarter - 1,
                        "Expected exact firestarter wear");
                    pack[4].MarkDirty();

                    pit.canIgniteFuel = true;
                    pit.igniteFuel();
                    VerifyCook(pit.IsBurning, "Firepit failed to ignite");
                    pit.MarkDirty(true);
                    Carrier().storeInv();
                    return true;

                case "cook":
                    var cookPit = map.GetBlockEntity(b.FirepitPos) as BlockEntityFirepit
                        ?? throw new InvalidOperationException("Firepit destroyed before cooking finished");
                    if (cookPit.outputSlot.Empty)
                    {
                        VerifyCook(cookPit.IsBurning || (cookPit.IsSmoldering && !cookPit.inputSlot.Empty && !cookPit.fuelSlot.Empty),
                            "Firepit cooking interrupted before meal finished");
                        Write("activity", $"Cooking spelt porridge Â· {cookPit.furnaceTemperature:0} C");
                        return false;
                    }
                    if (cookPit.outputSlot.Itemstack?.Block is not BlockCookedContainerBase cooked ||
                        cooked.GetRecipeCode(World, cookPit.outputSlot.Itemstack) != "porridge" ||
                        Math.Abs(cooked.GetQuantityServings(World, cookPit.outputSlot.Itemstack) - 2f) >= 0.01f)
                        throw new InvalidOperationException("Unexpected cooked firepit output");
                    RequireCookStack(pack[1], "bowl-blue-fired", 1, "Missing carried bowl for serving");
                    VerifyCook(pack[0].Empty, "Pot carry slot not empty");
                    Write("unsettled", a.Intent.Token);
                    TransferCook(World, cookPit.outputSlot, pack[0], 1, "claypot-blue-cooked", "Cannot take cooked pot");
                    VerifyCook(cooked.ServeIntoStack(pack[1], pack[0], World), "Failed to serve porridge into bowl");
                    pack[0].MarkDirty();
                    pack[1].MarkDirty();
                    VerifyCook(pack[1].Itemstack?.Collectible?.Code?.ToString() == "game:bowl-blue-meal" &&
                        cooked.GetRecipeCode(World, pack[1].Itemstack) == "porridge" &&
                        Math.Abs(cooked.GetQuantityServings(World, pack[1].Itemstack) - 1f) < 0.01f,
                        "Unverified served bowl of porridge");
                    VerifyCook(pack[0].Itemstack?.Collectible?.Code?.ToString() == "game:claypot-blue-cooked" &&
                        cooked.GetRecipeCode(World, pack[0].Itemstack) == "porridge" &&
                        Math.Abs(cooked.GetQuantityServings(World, pack[0].Itemstack) - 1f) < 0.01f,
                        "Unverified remaining pot of porridge");
                    cookPit.MarkDirty(true);
                    Carrier().storeInv();
                    return true;

                case "stow_tool":
                    Write("activity", "Returning firestarter to supply chest");
                    if (a.Time < 1f) return false;
                    var destSupply = Storehouse(World, b.SupplyPos, owner);
                    VerifyCook(ReferenceEquals(destSupply, b.Supply) && destSupply[4].Empty,
                        "Supply firestarter slot occupied");
                    RequireCookStack(pack[4], "firestarter", 1, "Missing carried firestarter");
                    Write("unsettled", a.Intent.Token);
                    TransferCook(World, pack[4], destSupply[4], 1, "firestarter", "Cannot return firestarter");
                    VerifyCook(pack[4].Empty &&
                        destSupply[4].Itemstack.Collectible.GetRemainingDurability(destSupply[4].Itemstack) == b.StartFirestarter - 1,
                        "Unconfirmed firestarter wear on return");
                    Carrier().storeInv();
                    map.GetBlockEntity(b.SupplyPos).MarkDirty(true);
                    return true;

                case "deposit":
                    Write("activity", "Storing cooked porridge bowl and pot");
                    if (a.Time < 1f) return false;
                    var store = Storehouse(World, b.StorePos, owner);
                    VerifyCook(ReferenceEquals(store, b.Store), "Store chest unavailable");
                    VerifyCook(!pack[1].Empty && pack[1].StackSize == 1 &&
                        pack[1].Itemstack.Collectible.Code.ToString() == "game:bowl-blue-meal" &&
                        !pack[0].Empty && pack[0].StackSize == 1 &&
                        pack[0].Itemstack.Collectible.Code.ToString() == "game:claypot-blue-cooked",
                        "Missing carried cooked meal vessels");
                    var freeSlots = store.Where(s => s.Empty && s.CanTakeFrom(pack[1]) && s.CanTakeFrom(pack[0])).Take(2).ToArray();
                    if (freeSlots.Length < 2)
                    {
                        a.Engine.DestinationFull = true;
                        map.GetBlockEntity(b.StorePos).MarkDirty(true);
                        Carrier().storeInv();
                        Decline("Store full. I still have the meal.");
                        return false;
                    }
                    Write("unsettled", a.Intent.Token);
                    TransferCook(World, pack[1], freeSlots[0], 1, "bowl-blue-meal", "Cannot store meal bowl");
                    TransferCook(World, pack[0], freeSlots[1], 1, "claypot-blue-cooked", "Cannot store cooked pot");
                    VerifyCook(pack.All(s => s.Empty), "Pack not emptied after meal delivery");
                    Carrier().storeInv();
                    map.GetBlockEntity(b.StorePos).MarkDirty(true);
                    return true;

                default:
                    throw new InvalidOperationException("Unexpected cook operation " + b.Stage);
            }
        }
    }
}
