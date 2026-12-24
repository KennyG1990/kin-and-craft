using System;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace VillageTestSite
{
    // #284. Four beds, each turned another way, and in each of them a baby as the village lays it down.
    static class Cradle
    {
        const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        internal static TextCommandResult Lay(IWorldAccessor world, int x, int z)
        {
            for (int n = 0; n < 4; n++)
            {
                var side = BlockFacing.HORIZONTALS[n]; // The block of a bed is called after where the feet point.
                var head = new BlockPos(x + 3 * n, 3, z, 0);
                string wood = n < 2 ? "wood" : "hay";
                foreach (var (part, at) in new[] { ("head", head), ("feet", head.AddCopy(side)) })
                {
                    if (world.GetBlock(new AssetLocation($"bed-{wood}-{part}-{side.Code}")) is not { } block) return TextCommandResult.Error($"No bed-{wood}-{part}-{side.Code}.");
                    world.BlockAccessor.SetBlock(block.Id, at);
                }
                var type = world.GetEntityType(new AssetLocation("villagersample", n % 2 == 0 ? "baby-girl" : "baby-boy"));
                Entity baby = world.ClassRegistry.CreateEntity(type);
                var lie = baby.GetType().GetMethod("Lie", Inside);
                lie.Invoke(baby, new[] { Activator.CreateInstance(lie.GetParameters()[0].ParameterType, head.X, head.Y, head.Z, 0), world });
                world.SpawnEntity(baby);
            }
            return TextCommandResult.Success("Four babies.");
        }
    }
}
