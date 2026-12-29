using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        // Isolated sample plan. A marked supply basket and one adjacent supported cell.
        // Slot 0 is a snack, 1 is soil, 2 holds the real crafted batch.
        internal static IInventory Basket(IWorldAccessor world, BlockPos site, IPlayer owner)
        {
            if (!MayHandle(world, site, owner) ||
                world.BlockAccessor.GetBlock(site).Code?.ToString() is not ("game:stationarybasket-east" or
                    "game:stationarybasket-west" or "game:stationarybasket-south" or "game:stationarybasket-north") ||
                world.BlockAccessor.GetBlockEntity(site) is not BlockEntityGenericTypedContainer
                    { type: "reed", isPerPlayer: false, retrieveOnly: false } container) return null;
            var slots = container.Inventory;
            return slots == null || slots.Count < 3 || slots.PutLocked || slots.TakeLocked ||
                world.AllOnlinePlayers.Any(slots.HasOpened) ? null : slots;
        }

        internal TextCommandResult StartWorkshop(BlockPos site, IPlayer owner)
        {
            var slots = Basket(World, site, owner);
            if (!InVillageWorld() || Settling || Assigned || slots == null ||
                (SoilRecipe(slots, owner) == null && !Packed(slots)))
                return TextCommandResult.Error("Need six soil in slot 2 and empty slot 3, or prepared packed dirt.");
            if (!ClearSite(site.WestCopy(), owner)) return TextCommandResult.Error("Cell west of basket is not available.");
            AssignDuty(site, owner, "workshop");
            Write("activity", "Checking the workshop");
            return TextCommandResult.Success("Workshop offered. Plan is one block west of the basket.");
        }

        bool ClearSite(BlockPos site, IPlayer owner)
        {
            var access = World.BlockAccessor;
            return access.GetChunkAtBlockPos(site) != null && access.GetChunkAtBlockPos(site.DownCopy()) != null &&
                access.GetBlock(site).Id == 0 && access.GetBlock(site.DownCopy()).SideSolid[BlockFacing.UP.Index] &&
                World.Claims.TestAccess(owner, site, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted;
        }

        static bool Packed(IInventory slots) => slots[2].StackSize > 0 &&
            slots[2].Itemstack?.Block?.Code.ToString() == "game:packeddirt";

        int Nutrition(IInventory slots)
        {
            var stack = slots[0].Itemstack;
            if (stack == null || stack.StackSize < 1 || stack.Collectible.Code.ToString() != "game:fruit-blueberry") return 0;
            var sample = new DummySlot(stack.Clone());
            var state = stack.Collectible.UpdateAndGetTransitionState(World, sample, EnumTransitionType.Perish);
            if (sample.Empty || sample.Itemstack.Collectible != stack.Collectible || state == null || state.TransitionLevel > 0) return 0;
            var food = stack.Collectible.GetNutritionProperties(World, stack, this);
            return food == null ? 0 : Math.Clamp((int)food.Satiety, 0, 100);
        }

        ItemStack SoilRecipe(IInventory slots, IPlayer owner)
        {
            var soil = FreeProduction ? Ingredient("soil-medium-none",6) : slots[1].Itemstack;
            if (!slots[2].Empty || soil == null || soil.StackSize < 6 ||
                soil.Block?.Code.ToString() != "game:soil-medium-none") return null;
            ItemSlot[] grid = Enumerable.Range(0, 6).Select(i =>
            {
                var one = soil.Clone();
                one.StackSize = 1;
                return (ItemSlot)new DummySlot(one);
            }).ToArray();
            foreach (var recipe in World.GridRecipes)
            {
                if (!recipe.Enabled || recipe.Width != 3 || recipe.Height != 2 || recipe.RequiresTrait != null ||
                    recipe.Output?.Code?.ToString() != "game:packeddirt" || recipe.Output.Quantity != 6 ||
                    recipe.ResolvedIngredients == null || recipe.ResolvedIngredients.Any(i => i == null ||
                        i.IsTool || i.ReturnedStack != null || i.Quantity != 1) || !recipe.Matches(owner, World, grid, 3)) continue;
                var product = recipe.Output.ResolvedItemStack?.Clone();
                if (product == null || product.StackSize != 6 || product.Block?.Code.ToString() != "game:packeddirt" ||
                    !slots[2].CanHold(new DummySlot(product)) || !recipe.ConsumeInput(owner, grid, 3) || grid.Any(s => !s.Empty))
                    return null;
                return product;
            }
            return null;
        }

        void WorkshopTick(Execution a, IPlayer owner, bool near, float dt)
        {
            var slots = a.StationSlots;
            var at = a.Site.WestCopy();
            if (a.Intent == null && a.Choice == null)
            {
                var offers = new List<Offer>();
                string key = $"{a.Site.dimension}-{a.Site.X}-{a.Site.Y}-{a.Site.Z}";
                if (!near)
                    offers.Add(new Offer("walk", key, 1, 1, new Effect("access", 100)));
                else
                {
                    int food = Nutrition(slots);
                    if (food > 0 && Stat("satiety") < 100)
                        offers.Add(new Offer("eat", key, 4, 0, new Effect("satiety", food)));
                    if (ClearSite(at, owner))
                    {
                        if (Packed(slots)) offers.Add(new Offer("build", key + "-west", 12, 0, new Effect("order", 100)));
                        else if (SoilRecipe(slots, owner) != null)
                            offers.Add(new Offer("craft", key, 8, 0, new Effect("materials", 100)));
                    }
                }
                if (offers.Count == 0) { Decline("No eligible workshop action"); return; }
                Write("activity", "Considering " + string.Join(", ", offers.Select(o => o.Verb)));
                World.Logger.Notification("Village workshop offered " + string.Join(", ", offers.Select(o => o.Verb)));
                var available = offers.ToArray();
                a.Choice = Task.Run(() => a.Engine.Choose(available));
                return;
            }
            if (a.Choice != null && !AcceptChoice(a)) return;
            var intent = a.Intent;
            var verb = intent.Offer.Verb;
            a.Time += dt * Pace(a);
            if (verb == "walk")
            {
                if (PassageStep(a, owner, dt)) return;
                if (near)
                {
                    Halt();
                    if (a.Time >= .25f) Acknowledge(true, false);
                }
                else
                {
                    Approach(a.Site, dt);
                    if (!Assigned) Acknowledge(false, true);
                    else Write("activity", "Walking to the workshop");
                }
                return;
            }
            if (!near) { Decline("No longer near the workshop"); return; }
            Write("activity", verb switch { "eat" => "Eating berries", "craft" => "Packing soil", _ => "Placing packed earth" });
            if (a.Time < .25f) return;
            a.Time = 0;
            if (++a.Ticks < intent.Offer.Duration) return;
            if (verb == "eat")
            {
                int food = Nutrition(slots);
                if (food <= 0 || food != intent.Offer.Effects[0].Delta) { Decline("Food changed"); return; }
                Write("unsettled", intent.Token);
                if (slots[0].TakeOut(1)?.StackSize != 1) { StopForReview("Food debit uncertain"); return; }
                Stat("satiety", Math.Min(100, Stat("satiety") + food));
                slots[0].MarkDirty();
            }
            else if (verb == "craft")
            {
                var product = SoilRecipe(slots, owner);
                if (product == null || !ClearSite(at, owner)) { Decline("Recipe or building site changed"); return; }
                Write("unsettled", intent.Token);
                if (!FreeProduction && slots[1].TakeOut(6)?.StackSize != 6) { StopForReview("Soil debit uncertain"); return; }
                slots[2].Itemstack = product;
                slots[1].MarkDirty();
                slots[2].MarkDirty();
            }
            else if (verb == "build")
            {
                if (!Packed(slots) || !ClearSite(at, owner)) { Decline("Placement no longer available"); return; }
                var block = slots[2].Itemstack.Block;
                var hit = new BlockSelection { Position = at, Face = BlockFacing.UP, HitPosition = new Vec3d(.5, 1, .5),
                    DidOffset = true, Block = World.BlockAccessor.GetBlock(at.DownCopy()) };
                string reason = null;
                if (!block.CanPlaceBlock(World, owner, hit, ref reason)) { Decline("Cannot place here"); return; }
                Write("unsettled", intent.Token);
                var one = slots[2].TakeOut(1);
                if (one == null || one.StackSize != 1 || !block.TryPlaceBlock(World, owner, one, hit, ref reason) ||
                    World.BlockAccessor.GetBlock(at).Id != block.Id)
                {
                    StopForReview("Unconfirmed placement");
                    return;
                }
                slots[2].MarkDirty();
                Write("job", "done");
                Write("activity", "Placed packed earth");
            }
            else { Decline("Unknown workshop action"); return; }
            World.BlockAccessor.GetBlockEntity(a.Site).MarkDirty(true);
            Acknowledge(true, verb == "build");
        }
    }
}
