using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    public partial class Resident
    {
        sealed record Timber(IInventory Slots, ItemSlot Tool, ItemSlot Wood, ItemStack Saw, int Life, ItemStack Log);
        Timber lumber;

        bool ValidTimber(Timber t)
        {
            var slots = t.Slots;
            return t.Saw != null && t.Log != null && t.Saw.StackSize==1 && t.Log.StackSize==1 &&
                (t.Tool is not DummySlot || FreeProduction) &&
                ReferenceEquals(t.Tool.Itemstack,t.Saw) && ReferenceEquals(t.Wood.Itemstack,t.Log) &&
                t.Saw.Collectible.Code.ToString()=="game:saw-copper" &&
                t.Log.Block?.Code.ToString()=="game:log-placed-oak-ud" &&
                t.Life>1 && t.Life<=t.Saw.Collectible.Durability &&
                t.Saw.Collectible.GetRemainingDurability(t.Saw)==t.Life && slots[4].Empty;
        }

        internal string Boards(IPlayer owner, BlockPos chest, IInventory slots)
        {
            if (!InVillageWorld() || !Alive || Assigned || HasDelivery || Settling || Read("trade")!="Carpenter" ||
                slots == null || slots.Count<5 || !ReferenceEquals(Storehouse(World,chest,owner),slots))
                throw new InvalidOperationException("Carpenter or chest unavailable.");
            bool creative=FreeProduction;
            var tool=creative ? new DummySlot(Ingredient("saw-copper",1)) : slots[0];
            var wood=creative ? new DummySlot(Ingredient("log-placed-oak-ud",1)) : slots[3];
            var saw=tool.Itemstack;
            var t = new Timber(slots,tool,wood,saw,saw?.Collectible.GetRemainingDurability(saw) ?? 0,wood.Itemstack);
            if (!ValidTimber(t)) throw new InvalidOperationException("Need a copper saw, an oak log and free output.");
            AssignDuty(chest,owner,"carpentry");
            lumber=t;
            Write("activity","Checking timber");
            return "Oak boards requested.";
        }

        void SawTick(Execution a, IPlayer owner, bool near, float dt)
        {
            var t = lumber;
            if (!ReferenceEquals(a.StationSlots,t.Slots) || !ValidTimber(t))
            {
                Decline("Timber or saw changed");
                return;
            }
            if (!ReadyAtChest(a,owner,near,dt,"saw",new Effect("order",100),"Sawing oak boards")) return;
            // Ask the installed recipe to apply tool wear to a copy. Never consume
            // a second time or calculate and charge wear separately on the live saw.
            ItemSlot[] grid = { new DummySlot(t.Saw.Clone()), new DummySlot(t.Log.Clone()) };
            var recipes = World.GridRecipes.Where(r => r.Enabled && r.Width==2 && r.Height==1 && r.Shapeless &&
                r.RequiresTrait==null && r.Output?.Code?.ToString()=="game:plank-oak" && r.Output.Quantity==12 &&
                r.ResolvedIngredients?.Length==2 && r.ResolvedIngredients.All(i=>i!=null && i.Quantity==1 && i.ReturnedStack==null) &&
                r.ResolvedIngredients.Count(i=>i.IsTool && i.ToolDurabilityCost==1)==1 &&
                r.Matches(owner,World,grid,2)).Take(2).ToArray();
            if (recipes.Length!=1) { Decline($"Expected one oak board recipe, found {recipes.Length}"); return; }
            var output = recipes[0].Output.ResolvedItemStack?.Clone();
            if (output?.StackSize!=12 || output.Collectible.Code.ToString()!="game:plank-oak" ||
                !t.Slots[4].CanHold(new DummySlot(output)) || !recipes[0].ConsumeInput(owner,grid,2) ||
                !grid[1].Empty || grid[0].StackSize!=1 || grid[0].Itemstack.Collectible!=t.Saw.Collectible ||
                t.Saw.Collectible.GetRemainingDurability(grid[0].Itemstack)!=t.Life-1 || !ValidTimber(t))
            {
                Decline("Oak board recipe, wear or output changed");
                return;
            }
            Write("unsettled",a.Intent.Token);
            try
            {
                if (t.Wood.TakeOut(1)?.StackSize!=1) { StopForReview("Log changed"); return; }
                t.Tool.Itemstack=grid[0].Itemstack;
                t.Slots[4].Itemstack=output;
                t.Tool.MarkDirty();
                t.Wood.MarkDirty();
                t.Slots[4].MarkDirty();
                World.BlockAccessor.GetBlockEntity(a.Site).MarkDirty(true);
                if (!t.Wood.Empty || t.Slots[4].StackSize!=12 || !ReferenceEquals(t.Slots[4].Itemstack,output) ||
                    t.Saw.Collectible.GetRemainingDurability(t.Tool.Itemstack)!=t.Life-1)
                {
                    StopForReview("Inspect saw and boards");
                    return;
                }
            }
            catch (Exception ex) { StopForReview("Carpentry interrupted: "+ex.GetType().Name); return; }
            lumber=null;
            Write("job","done");
            Write("activity","Stored twelve oak boards");
            Stat("orders",Stat("orders")+1);
            Write("memory","I sawed one oak log into twelve boards at "+Membership.DisplayLocation(World,a.Site)+".");
            Write("work-"+Stat("orders"),Read("memory"));
            RememberWork("carpentry","oak-boards",a.Site);
            Acknowledge(true,true);
        }
    }
}
