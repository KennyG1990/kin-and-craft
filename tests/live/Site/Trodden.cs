using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageTestSite
{
    // #230. The paths of the village, on a lawn, and as if somebody had walked on them for some days.
    static class Trodden
    {
        const BindingFlags any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        static object Village(ICoreServerAPI api) =>
            AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => a.GetTypes()).Last(t => t.FullName == "VillageSample.Membership").GetMethod("For", any).Invoke(null, new object[] { api });

        // The world of the trials has bare soil. Grass grows on it around the player, and on it some tall grass.
        internal static TextCommandResult Lawn(IWorldAccessor world, IPlayer player)
        {
            var map = world.GetBlockAccessorBulkUpdate(true, true); var middle = player.Entity.Pos.AsBlockPos; int laid = 0;
            Block Of(string code) => world.GetBlock(new AssetLocation("game", code));
            var (grass, tall) = (Of("soil-medium-normal"), new[] { Of("tallgrass-medium-free"), Of("tallgrass-short-free") });
            for (int x = -48; x <= 48; x++)
                for (int z = -48; z <= 48; z++)
                {
                    var at = new BlockPos(middle.X + x, middle.Y - 1, middle.Z + z, 0);
                    if (world.BlockAccessor.GetBlock(at).FirstCodePart() is not ("soil" or "creativegrass") || world.BlockAccessor.GetBlock(at.UpCopy()).Id != 0) continue;
                    map.SetBlock(grass.Id, at); laid++;
                    if (GameMath.MurmurHash3Mod(at.X, 5, at.Z, 9) < 2) map.SetBlock(tall[(at.X + at.Z) & 1].Id, at.UpCopy());
                }
            map.Commit();
            return TextCommandResult.Success("Lawn of " + laid + ".");
        }

        static IDictionary Paths(object village) => (IDictionary)village.GetType().GetProperty("Paths", any).GetValue(village);

        // Every cell of the paths: x, z, and how often somebody walked there, with the block that is on the ground.
        internal static TextCommandResult Tell(ICoreServerAPI api)
        {
            var village = Village(api); var map = api.World.BlockAccessor;
            var cells = Paths(village).Keys.Cast<(int, int)>().Select(e => { var (x, z) = e; int y = map.GetRainMapHeightAt(x, z); while (y > 1 && map.GetBlock(new BlockPos(x, y, z, 0)).Replaceable >= 6000) y--; return new object[] { x, y + 1, z, Paths(village)[e], map.GetBlock(new BlockPos(x, y, z, 0)).Code.Path }; }).ToArray();
            File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"), "..", "paths.json"), System.Text.Json.JsonSerializer.Serialize(cells));
            return TextCommandResult.Success("Paths " + cells.Length);
        }

        // path:x,z,x,z. A path where no house needs one, so that everybody walks as in a village that has paths.
        internal static TextCommandResult Lay(ICoreServerAPI api, int[] ends)
        {
            var paths = Paths(Village(api)); var side = (Math.Sign(ends[2] - ends[0]), Math.Sign(ends[3] - ends[1]));
            for (var (x, z) = (ends[0], ends[1]); ; x += side.Item1, z += side.Item2)
            {
                paths[(x, z)] = 0;
                if ((x, z) == (ends[2], ends[3]) || paths.Count > 500) return TextCommandResult.Success("Paths " + paths.Count);
            }
        }

        internal static TextCommandResult Walk(ICoreServerAPI api, IPlayer player, int times)
        {
            var village = Village(api); var map = api.World.BlockAccessor; var tread = village.GetType().GetMethod("Tread", any);
            foreach (var (x, z) in Paths(village).Keys.Cast<(int, int)>().ToArray())
            {
                int y = map.GetRainMapHeightAt(x, z); while (y > 1 && map.GetBlock(new BlockPos(x, y, z, 0)).Replaceable >= 6000) y--;
                for (int n = 0; n < times; n++) tread.Invoke(village, new object[] { new BlockPos(x, y + 1, z, 0), player });
            }
            return TextCommandResult.Success("Walked.");
        }
    }
}
