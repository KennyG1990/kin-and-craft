using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageTestSite
{
    public sealed partial class Site : ModSystem
    {
        static readonly BlockPos b23Yard = new(512075, 3, 512013, 0), b23Bench = new(512077, 3, 512021, 0);

        static TextCommandResult Batch23Bits(IWorldAccessor world)
        {
            if (world.BlockAccessor.GetBlockEntity(b23Yard) is not IBlockEntityContainer box)
                return TextCommandResult.Error("No yard chest at " + b23Yard);
            var bits = world.GetItem(new AssetLocation("game", "metalbit-copper"));
            if (bits == null || bits.Id == 0) return TextCommandResult.Error("Unknown item metalbit-copper");
            box.Inventory[15].Itemstack = new ItemStack(bits, 20);
            box.Inventory[15].MarkDirty();
            world.BlockAccessor.GetBlockEntity(b23Yard).MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch23Fallback(IWorldAccessor world)
        {
            if (world.BlockAccessor.GetBlockEntity(b23Yard) is not IBlockEntityContainer yard)
                return TextCommandResult.Error("No yard chest at " + b23Yard);
            if (world.BlockAccessor.GetBlockEntity(b23Bench) is not IBlockEntityContainer bench)
                return TextCommandResult.Error("No bench chest at " + b23Bench);
            var firepit = new BlockPos(512074, 3, 512019, 0);
            var forge = new BlockPos(512074, 3, 512021, 0);
            world.BlockAccessor.SetBlock(0, firepit);
            world.BlockAccessor.SetBlock(0, forge);
            if (Place(world, new() { (firepit, "firepit-cold"), (forge, "forge") }, false) is { Status: EnumCommandStatus.Error } pErr)
                return pErr;
            foreach (var slot in yard.Inventory) { slot.Itemstack = null; slot.MarkDirty(); }
            if (Stock(world, b23Yard, "firewood:1 charcoal:10 nugget-nativecopper:20") is { Status: EnumCommandStatus.Error } err)
                return err;
            var bits = world.GetItem(new AssetLocation("game", "metalbit-copper"));
            if (bits == null || bits.Id == 0) return TextCommandResult.Error("Unknown item metalbit-copper");
            yard.Inventory[15].Itemstack = new ItemStack(bits, 19);
            yard.Inventory[15].MarkDirty();
            world.BlockAccessor.GetBlockEntity(b23Yard).MarkDirty(true);

            // Preserve hammer-copper in bench; ensure at least one stick is present for the next order.
            bool hasStick = bench.Inventory.Any(s => !s.Empty && s.Itemstack.Collectible.Code.Path == "stick");
            if (!hasStick)
            {
                var stick = world.GetItem(new AssetLocation("game", "stick"));
                if (stick == null || stick.Id == 0) return TextCommandResult.Error("Unknown item stick");
                var empty = bench.Inventory.FirstOrDefault(s => s.Empty);
                if (empty == null) return TextCommandResult.Error("No empty slot in bench chest");
                empty.Itemstack = new ItemStack(stick, 1);
                empty.MarkDirty();
                world.BlockAccessor.GetBlockEntity(b23Bench).MarkDirty(true);
            }
            return TextCommandResult.Success("Site ready.");
        }
    }
}
