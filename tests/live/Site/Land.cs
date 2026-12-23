using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageTestSite
{
    // #165. What the land around the player looks like in a world that the game made.
    static class Land
    {
        const int Reach = 48;

        internal static bool Grown(Block b) => b.Code?.Path.StartsWith("log-grown-", StringComparison.Ordinal) == true;

        // The free cell on top of the ground. Plants and trees do not count as ground.
        internal static BlockPos Top(IBlockAccessor map, int x, int z)
        {
            var at = new BlockPos(x, map.GetRainMapHeightAt(x, z) + 1, z, 0);
            for (; at.Y > 1; at.Down())
            {
                var below = map.GetBlock(at.DownCopy());
                if (below.IsLiquid() || below.SideSolid[BlockFacing.UP.Index] && !Grown(below) && below.BlockMaterial != EnumBlockMaterial.Leaves) break;
            }
            return at;
        }

        // A bed or a workplace: where its blocks go when it stands here, what puts them there, and what else it needs.
        internal sealed record Wanted(string Name, System.Func<BlockPos, List<(BlockPos At, string Code)>> Plan, System.Func<BlockPos, TextCommandResult> Build,
            System.Func<BlockPos, bool> Good = null);

        // A pit needs a wall on every side.
        internal static bool Level(IBlockAccessor map, BlockPos at) => Enumerable.Range(-1, 3).All(x => Enumerable.Range(-1, 3).All(z => Top(map, at.X + x, at.Z + z).Y == at.Y));

        // Nobody would live as a wood cutter where no tree is near.
        internal static System.Func<BlockPos, bool> Wooded(ICoreServerAPI api, IPlayer player)
        {
            var map = api.World.BlockAccessor;
            var here = player.Entity.Pos.AsBlockPos;
            var axe = api.World.GetItem(new AssetLocation("game:axe-felling-copper")) as ItemAxe;
            var trees = Enumerable.Range(-Reach, 2 * Reach + 1).SelectMany(x => Enumerable.Range(-Reach, 2 * Reach + 1).Select(z => Top(map, here.X + x, here.Z + z)))
                .Where(p => Grown(map.GetBlock(p)) && axe.FindTree(api.World, p, out _, out _).Distinct().Count(q => Grown(map.GetBlock(q))) is > 0 and <= 32).ToList();
            return at => trees.Any(t => Math.Abs(t.X - at.X) + Math.Abs(t.Z - at.Z) <= 40 && Math.Abs(t.Y - at.Y) <= 16);
        }

        static bool Free(Block b) => b.Id == 0 || b.Replaceable >= 6000 && !b.IsLiquid();

        // Puts everything on the nearest natural ground where it fits. Nothing is levelled, only plants make room.
        // Says where each thing is, and two places beside it where someone can stand.
        internal static TextCommandResult Settle(ICoreServerAPI api, IPlayer player, IEnumerable<Wanted> wanted)
        {
            var map = api.World.BlockAccessor;
            var centre = player.Entity.Pos.AsBlockPos;
            var taken = new HashSet<(int X, int Z)>();
            var done = new List<string>();
            var spots = Enumerable.Range(-32, 65).SelectMany(x => Enumerable.Range(-32, 65).Select(z => (X: x, Z: z)))
                .OrderBy(p => p.X * p.X + p.Z * p.Z).ToList();
            BlockPos Near(int x, int z) => Top(map, centre.X + x, centre.Z + z);
            foreach (var one in wanted)
            {
                var at = spots.Select(p => Near(p.X, p.Z)).FirstOrDefault(p => Fits(map, one.Plan(p), taken) && one.Good?.Invoke(p) != false);
                if (at == null) return TextCommandResult.Error($"No natural place for the {one.Name} after {string.Join("; ", done)}.");
                var plan = one.Plan(at);
                foreach (var (cell, _) in plan)
                {
                    foreach (var part in new[] { cell, cell.UpCopy() }) if (map.GetBlock(part).Id != 0 && Free(map.GetBlock(part))) map.SetBlock(0, part);
                    for (int x = -1; x <= 1; x++) for (int z = -1; z <= 1; z++) taken.Add((cell.X + x, cell.Z + z));
                }
                if (one.Build(at) is { Status: EnumCommandStatus.Error } problem) return problem;
                var stands = spots.Select(p => Top(map, at.X + p.X, at.Z + p.Z)).Where(p => Math.Abs(p.Y - at.Y) <= 1 && p.DistanceTo(at) is > 1.5f and < 4.5f &&
                    Free(map.GetBlock(p)) && Free(map.GetBlock(p.UpCopy())) && !map.GetBlock(p.DownCopy()).IsLiquid() && plan.All(c => c.At.X != p.X || c.At.Z != p.Z)).Take(2);
                done.Add(one.Name + " " + string.Join(" ", new[] { at }.Concat(stands).Select(p => $"{p.X} {p.Y} {p.Z}")));
            }
            return TextCommandResult.Success("Settled: " + string.Join("; ", done));
        }

        // Every block stands on ground of the same height, and all around it nobody needs to climb more than one block.
        static bool Fits(IBlockAccessor map, List<(BlockPos At, string Code)> plan, HashSet<(int X, int Z)> taken)
        {
            int floor = plan.Min(p => p.At.Y);
            bool Natural(BlockPos top) => map.GetBlock(top.DownCopy()) is var ground && !ground.IsLiquid() && ground.BlockMaterial is
                EnumBlockMaterial.Soil or EnumBlockMaterial.Sand or EnumBlockMaterial.Gravel or EnumBlockMaterial.Stone;
            foreach (var (at, _) in plan)
            {
                if (taken.Contains((at.X, at.Z)) || map.GetChunkAtBlockPos(at) == null || !Free(map.GetBlock(at)) || !Free(map.GetBlock(at.UpCopy()))) return false;
                if (at.Y == floor && Top(map, at.X, at.Z).Y != floor) return false;
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                        if (Top(map, at.X + x, at.Z + z) is var top && (Math.Abs(top.Y - floor) > 1 || !Natural(top))) return false;
            }
            return true;
        }

        internal static TextCommandResult Survey(ICoreServerAPI api, IPlayer player)
        {
            var map = api.World.BlockAccessor;
            var here = player.Entity.Pos.AsBlockPos;
            var tops = new List<BlockPos>();
            for (int x = -Reach; x <= Reach; x++)
                for (int z = -Reach; z <= Reach; z++)
                    if (map.GetChunkAtBlockPos(new BlockPos(here.X + x, here.Y, here.Z + z, 0)) != null)
                        tops.Add(Top(map, here.X + x, here.Z + z));
            var height = tops.ToDictionary(p => (p.X, p.Z), p => p.Y);
            int Steps(int min, int max) => tops.Sum(p => new[] { (p.X + 1, p.Z), (p.X, p.Z + 1) }
                .Count(n => height.TryGetValue(n, out int y) && Math.Abs(y - p.Y) >= min && Math.Abs(y - p.Y) <= max));
            int water = tops.Count(p => map.GetBlock(p.DownCopy()).IsLiquid());
            int plants = tops.Count(p => map.GetBlock(p).BlockMaterial == EnumBlockMaterial.Plant);
            var axe = api.World.GetItem(new AssetLocation("game:axe-felling-copper")) as ItemAxe;
            var trees = tops.Where(p => Grown(map.GetBlock(p))).Select(p =>
            {
                var all = axe.FindTree(api.World, p, out _, out _).Distinct().ToList();
                return (At: p, Kind: map.GetBlock(p).Code.Path, Logs: all.Count(q => Grown(map.GetBlock(q))), All: all.Count);
            }).ToList();
            string Sizes(System.Func<(BlockPos At, string Kind, int Logs, int All), int> of) =>
                string.Join(" ", trees.Select(of).OrderBy(n => n).Where((_, n) => n % Math.Max(1, trees.Count / 12) == 0));
            return TextCommandResult.Success($"Seed {api.World.Seed}. Around {here.X - 512000}, {here.Y}, {here.Z - 512000}: {tops.Count} columns, " +
                $"height {tops.Min(p => p.Y)} to {tops.Max(p => p.Y)}, {Steps(1, 1)} steps of one, {Steps(2, 999)} higher, {water} water, {plants} plants, " +
                $"{trees.Count} trunks. Logs {Sizes(t => t.Logs)}. Blocks {Sizes(t => t.All)}. Kinds " +
                string.Join(" ", trees.GroupBy(t => t.Kind).Select(g => g.Key + ":" + g.Count())) + ". On top " +
                string.Join(" ", tops.GroupBy(p => map.GetBlock(p.DownCopy()).Code.Path).OrderByDescending(g => g.Count()).Take(8).Select(g => g.Key + ":" + g.Count())) + ".");
        }
    }
}
