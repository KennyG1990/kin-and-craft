using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    internal static class FirstHomesteadHandles
    {
        // #808. An ordinary forging order puts the workshop hammer back
        // before fitting a handle. The first cast head has no borrowed tool.
        internal static string Tool(string head) => head switch {
            "game:hammerhead-copper" => "game:hammer-copper",
            "game:pickaxehead-copper" => "game:pickaxe-copper",
            _ => null
        };

        // Work at the bench with a cooled casting in hand. Keep the real
        // recipe's output (including attributes from the head). Only the
        // two stacks that were presented at the start of the action may move.
        internal static bool Fit(IWorldAccessor world,IPlayer owner,ItemSlot hand,ItemStack casting,
            ItemSlot sticks,ItemStack wood,ItemSlot bench)
        {
            if (world?.Side!=EnumAppSide.Server || owner==null || hand==null || sticks==null ||
                bench==null || !bench.Empty || casting?.StackSize!=1 || wood?.StackSize is not >0 ||
                !ReferenceEquals(hand.Itemstack,casting) || !ReferenceEquals(sticks.Itemstack,wood) ||
                Tool(casting.Collectible?.Code?.ToString()) is not { } tool ||
                wood.Collectible?.Code?.ToString()!="game:stick" ||
                !hand.CanTake() || !sticks.CanTake()) return false;
            float heat=casting.Collectible.GetTemperature(world,casting);
            if (!float.IsFinite(heat) || heat>=200) return false;
            var single=wood.Clone();
            single.StackSize=1;
            ItemSlot[] grid={new DummySlot(casting.Clone()),new DummySlot(single)};
            var recipes=world.GridRecipes.Where(r=>r.Enabled && !r.Shapeless && r.Width==1 && r.Height==2 &&
                r.RequiresTrait==null && r.Output?.ResolvedItemStack?.Collectible?.Code?.ToString()==tool &&
                r.Output.Quantity==1 && r.Matches(owner,world,grid,1)).Take(2).ToArray();
            // Refuse a changed tool recipe before it can discard the head’s temper.
            if (recipes.Length!=1 || recipes[0].Output.RecipeAttributes?["applyquenchablebuffs"].AsBool(false)!=true)
                return false;
            var result=new DummySlot();
            recipes[0].GenerateOutputStack(grid,result);
            if (result.Itemstack?.StackSize!=1 || result.Itemstack.Collectible?.Code?.ToString()!=tool ||
                !recipes[0].ConsumeInput(owner,grid,1) || grid.Any(s=>!s.Empty) ||
                !bench.Empty || !bench.CanHold(result) || bench.GetRemainingSlotSpace(result.Itemstack)<1 ||
                !ReferenceEquals(hand.Itemstack,casting) || casting.StackSize!=1 ||
                !ReferenceEquals(sticks.Itemstack,wood) || wood.StackSize<1) return false;
            // Settle the three slots before any observer is notified.
            hand.Itemstack=null;
            if (wood.StackSize==1) sticks.Itemstack=null;
            else wood.StackSize--;
            bench.Itemstack=result.Itemstack;
            hand.MarkDirty();
            sticks.MarkDirty();
            bench.MarkDirty();
            return true;
        }
    }
}
