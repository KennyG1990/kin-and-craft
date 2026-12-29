using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #180. A bed may be enclosed at its head and sides and only reachable beside its foot.
    internal static class BedAccess
    {
        static readonly (int X, int Z)[] Cardinals = { (0, -1), (1, 0), (0, 1), (-1, 0) };

        internal static Cell[] Sides(Cell head, Cell? foot, System.Func<Cell, bool> clear)
        {
            var seen = new HashSet<Cell>();
            var sides = new List<Cell>(6);
            void AddAround(Cell cell)
            {
                foreach (var (dx, dz) in Cardinals)
                {
                    var next = new Cell(cell.X + dx, cell.Y, cell.Z + dz);
                    if (next == head || (foot is { } f && next == f) || !seen.Add(next)) continue;
                    if (clear(next)) sides.Add(next);
                }
            }
            AddAround(head);
            if (foot is { } f) AddAround(f);
            return sides.ToArray();
        }

        internal static bool Beside(Cell at, Cell head, Cell? foot)
        {
            if (at == head || (foot is { } f0 && at == f0)) return false;
            return (at.Y == head.Y && Math.Abs(at.X - head.X) + Math.Abs(at.Z - head.Z) == 1) ||
                   (foot is { } f && at.Y == f.Y && Math.Abs(at.X - f.X) + Math.Abs(at.Z - f.Z) == 1);
        }

        internal static Cell? WakeSpot(Cell at, Cell head, Cell? foot, System.Func<Cell, bool> clear)
        {
            if (clear(at) && Beside(at, head, foot)) return at;
            Cell[] sides = Sides(head, foot, clear);
            if (sides.Length == 0) return null;
            return sides
                .OrderBy(c => (c.X - at.X) * (c.X - at.X) + (c.Z - at.Z) * (c.Z - at.Z))
                .ThenBy(c => Math.Abs(c.Y - at.Y))
                .ThenBy(c => c.X)
                .ThenBy(c => c.Z)
                .First();
        }
    }
}
