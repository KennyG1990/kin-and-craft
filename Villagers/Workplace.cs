using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #262. Read-only survey of one level anchored by a verified station. No rights
    // derive from this observation. Ambiguous or open floors stay unclassified.
    internal static class Workplace
    {
        internal static string Survey(IBlockAccessor map, BlockPos station)
        {
            var floor = new HashSet<BlockPos>();
            var doors = new HashSet<BlockPos>();
            var seen = new HashSet<BlockPos> { station };
            var queue = new Queue<BlockPos>();
            queue.Enqueue(station);
            bool unknown = false;
            bool Solid(BlockPos p)
            {
                if (map.GetChunkAtBlockPos(p) == null) { unknown = true; return true; }
                var block = map.GetBlock(p);
                return block.Id != 0 && block.GetCollisionBoxes(map, p)?.Length > 0;
            }
            bool Clear(BlockPos p) => !Solid(p) && !Solid(p.UpCopy());
            while (queue.Count != 0)
            {
                var current = queue.Dequeue();
                foreach (var face in BlockFacing.HORIZONTALS)
                {
                    var p = current.AddCopy(face);
                    if (!seen.Add(p) || !Clear(p)) continue;
                    if (Math.Abs(p.X - station.X) > 12 || Math.Abs(p.Z - station.Z) > 12 ||
                        !Solid(p.DownCopy()) || !map.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index])
                        return "Unbounded floor";
                    // A clear opening with solid jambs and head lintel divides two spaces.
                    if (Solid(p.UpCopy(2)) &&
                        ((Solid(p.WestCopy()) && Solid(p.EastCopy()) && Clear(p.NorthCopy()) && Clear(p.SouthCopy())) ||
                         (Solid(p.NorthCopy()) && Solid(p.SouthCopy()) && Clear(p.WestCopy()) && Clear(p.EastCopy()))))
                    {
                        doors.Add(p);
                        continue;
                    }
                    if (!Enumerable.Range(2, 7).Any(d => Solid(p.UpCopy(d)))) return "Open work area";
                    floor.Add(p);
                    if (floor.Count > 160) return "Unbounded floor";
                    queue.Enqueue(p);
                }
            }
            if (unknown || floor.Count == 0) return "Room unconfirmed";
            var entries = doors.OrderBy(p => p.X).ThenBy(p => p.Z).Select(p => $"{p.X},{p.Y},{p.Z}");
            return $"Mill candidate at {station.X},{station.Y},{station.Z}, dimension {station.dimension}. " +
                $"{floor.Count} clear floor cells, {doors.Count} {(doors.Count == 1 ? "opening" : "openings")} [{string.Join(" / ", entries)}]";
        }
    }
}
