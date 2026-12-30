using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #565. Goats and deer step up 3 blocks. Any non-sheer roof or climbable surface within their
    // reach needs at least 2 free blocks outside a goat/deer/empty pen.
    internal static class PenClearance
    {
        internal const int ClimbReach = 3;
        internal const int FreeBlocks = 2;
        internal const int ClearDistance = FreeBlocks + 1;

        internal readonly record struct Ledge(int X, int Z, int MinPenY, int MaxPenY);
        internal readonly record struct PenBox(Cell[] Cells, int MinX, int MaxX, int MinY, int MaxY, int MinZ, int MaxZ);

        internal static bool HighStepAnimal(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            int colon = path.IndexOf(':');
            string shortPath = colon >= 0 ? path[(colon + 1)..] : path;
            string kind = Herd.Kind(shortPath);
            return kind.StartsWith("goat", StringComparison.OrdinalIgnoreCase) ||
                kind.StartsWith("deer", StringComparison.OrdinalIgnoreCase);
        }

        // Empty pens can still receive goats or deer; non-empty sheep/pig/chicken-only pens need no extra roof clearance.
        internal static bool NeedsClearance(IEnumerable<string> animalPaths)
        {
            if (animalPaths == null) return true;
            bool any = false;
            foreach (string path in animalPaths)
            {
                any = true;
                if (HighStepAnimal(path)) return true;
            }
            return !any;
        }

        // Climbable building surfaces whose step-up height falls within [pc.Y .. pc.Y + ClimbReach].
        internal static Ledge[] Ledges(Plan plan, IReadOnlyCollection<Cell> existing = null)
        {
            if (plan == null) return Array.Empty<Ledge>();
            var parts = plan.Pieces.Where(p => !p.Ground && !p.Clears && !p.Floor &&
                p.Role is not ("fence" or "gate" or "parapet" or "hurdle") &&
                (Material.Firm(p.Role) || Material.Roof(p.Role) || p.Role is "flatroof" or "stairs" or "coping")).ToArray();
            var solids = parts.SelectMany(p => p.Takes()).ToHashSet();
            var skip = existing as HashSet<Cell> ?? existing?.ToHashSet();
            var ledges = new HashSet<Ledge>();
            foreach (var p in parts)
            {
                bool slopedOrTop = Material.Roof(p.Role) || p.Role is "flatroof" or "stairs" or "coping";
                foreach (var c in p.Takes())
                {
                    if (skip != null && skip.Contains(c)) continue;
                    if (slopedOrTop)
                    {
                        ledges.Add(new(c.X, c.Z, c.Y - ClimbReach, c.Y));
                    }
                    else if (!solids.Contains(c with { Y = c.Y + 1 }))
                    {
                        // Exposed full-block top at c.Y + 1; reachable from pen ground pc.Y iff pc.Y >= c.Y + 1 - ClimbReach.
                        ledges.Add(new(c.X, c.Z, c.Y + 1 - ClimbReach, c.Y));
                    }
                }
            }
            return ledges.ToArray();
        }

        internal static PenBox[] Index(IReadOnlyList<Cell[]> pens)
        {
            if (pens == null || pens.Count == 0) return Array.Empty<PenBox>();
            var boxes = new List<PenBox>(pens.Count);
            foreach (var pen in pens)
            {
                if (pen == null || pen.Length == 0) continue;
                int minX = pen[0].X, maxX = minX, minY = pen[0].Y, maxY = minY, minZ = pen[0].Z, maxZ = minZ;
                for (int i = 1; i < pen.Length; i++)
                {
                    var c = pen[i];
                    if (c.X < minX) minX = c.X; else if (c.X > maxX) maxX = c.X;
                    if (c.Y < minY) minY = c.Y; else if (c.Y > maxY) maxY = c.Y;
                    if (c.Z < minZ) minZ = c.Z; else if (c.Z > maxZ) maxZ = c.Z;
                }
                boxes.Add(new(pen, minX - ClearDistance, maxX + ClearDistance, minY, maxY, minZ - ClearDistance, maxZ + ClearDistance));
            }
            return boxes.ToArray();
        }

        internal static bool TooClose(Ledge[] ledges, Cell offset, IReadOnlyList<PenBox> boxes)
        {
            if (ledges == null || ledges.Length == 0 || boxes == null || boxes.Count == 0) return false;
            for (int b = 0; b < boxes.Count; b++)
            {
                var box = boxes[b];
                for (int i = 0; i < ledges.Length; i++)
                {
                    var l = ledges[i];
                    int x = l.X + offset.X, z = l.Z + offset.Z;
                    if (x < box.MinX || x > box.MaxX || z < box.MinZ || z > box.MaxZ) continue;
                    int loY = l.MinPenY + offset.Y, hiY = l.MaxPenY + offset.Y;
                    if (hiY < box.MinY || loY > box.MaxY) continue;
                    foreach (var pc in box.Cells)
                    {
                        if (pc.Y < loY || pc.Y > hiY) continue;
                        if (Math.Max(Math.Abs(x - pc.X), Math.Abs(z - pc.Z)) <= ClearDistance) return true;
                    }
                }
            }
            return false;
        }

        internal static bool TooClose(Ledge[] ledges, Cell offset, IReadOnlyList<Cell[]> pens) =>
            TooClose(ledges, offset, Index(pens));

        internal static bool TooClose(Plan plan, IReadOnlyList<Cell[]> pens, IReadOnlyCollection<Cell> existing = null) =>
            pens != null && pens.Count > 0 && TooClose(Ledges(plan, existing), default, Index(pens));
    }
}
