using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #299. Pure helpers for double wooden doors and multi-block gates acrossPassage and Ajar.
    internal static class DoorSpan
    {
        internal static bool AllowedDoorPath(string path) =>
            path != null && (
                path.StartsWith("door-solid-", StringComparison.Ordinal) ||
                path.StartsWith("door-sleek-windowed-", StringComparison.Ordinal) ||
                path.StartsWith("door-1x3gate-", StringComparison.Ordinal) ||
                path.StartsWith("door-2x2gate-", StringComparison.Ordinal) ||
                path.StartsWith("door-2x3gate-", StringComparison.Ordinal) ||
                path.StartsWith("door-2x4gate-", StringComparison.Ordinal));

        internal static Site CanonicalAnchor(IEnumerable<Site> roots) =>
            roots.Where(r => r != null)
                .OrderBy(r => r.Dimension)
                .ThenBy(r => r.X)
                .ThenBy(r => r.Y)
                .ThenBy(r => r.Z)
                .FirstOrDefault();

        internal static Cell[] BottomSpan(IEnumerable<Cell> cells, int baseY) =>
            cells.Where(c => c.Y == baseY)
                .Distinct()
                .OrderBy(c => c.X)
                .ThenBy(c => c.Z)
                .ToArray();

        // #670. Pure retreat target calculation for a villager waiting right in front of a single or multi-block doorway.
        // Evaluates proximity against the closest cell of the doorway span and validates the target retreat column's floor
        // and permissions before stepping back (falling back to the centered doorway-front column if a lateral step would
        // enter a wall, cliff, water, or unpermitted claim).
        internal static (double X, double Y, double Z)? StepBackTarget(
            double posX, double posZ, double halfWidth,
            bool alongZ, int way,
            Cell fallbackAt, IReadOnlyList<Cell> span, Cell entry,
            Func<Cell, double?> walkableY)
        {
            if (way is not (-1 or 1) || walkableY == null) return null;
            var cells = span is { Count: > 0 } ? span : new[] { fallbackAt };
            Cell leaf = cells[0];
            double bestDistSq = double.MaxValue;
            foreach (var c in cells)
            {
                double dx = posX - (c.X + 0.5), dz = posZ - (c.Z + 0.5);
                double d2 = dx * dx + dz * dz;
                if (d2 < bestDistSq) { bestDistSq = d2; leaf = c; }
            }
            double before = -way * (alongZ ? posZ - (leaf.Z + 0.5) : posX - (leaf.X + 0.5));
            double beside = Math.Abs(alongZ ? posX - (leaf.X + 0.5) : posZ - (leaf.Z + 0.5));
            if (before > 0.55 + halfWidth || before < 0 || beside > 0.5 + halfWidth) return null;

            double to = (alongZ ? leaf.Z : leaf.X) + 0.5 - way * 1.1;
            int retreatAlong = (int)Math.Floor(to);
            int leafLat = alongZ ? leaf.X : leaf.Z;
            double posLat = alongZ ? posX : posZ;
            int posLatCell = (int)Math.Floor(posLat);

            Cell CellOf(int latCell) => alongZ
                ? new Cell(latCell, entry.Y, retreatAlong)
                : new Cell(retreatAlong, entry.Y, latCell);

            double? straightY = walkableY(CellOf(posLatCell));
            if (straightY is { } sy && double.IsFinite(sy))
                return alongZ ? (posX, sy, to) : (to, sy, posZ);

            if (posLatCell != leafLat)
            {
                double? centerY = walkableY(CellOf(leafLat));
                if (centerY is { } cy && double.IsFinite(cy))
                {
                    double clampedLat = Math.Clamp(posLat, leafLat + 0.25, leafLat + 0.75);
                    return alongZ ? (clampedLat, cy, to) : (to, cy, clampedLat);
                }
            }
            return null;
        }

        // #670. True when a villager approaching or standing in a doorway should yield to a peer that already holds the door.
        // Always yields when outside; when simultaneously inside, yields if the peer is already crossing or if this villager
        // can safely step back out of the doorway (avoiding deadlock when a stuck-inside actor blocks an outside holder).
        internal static bool ShouldYieldToHolder(bool selfInside, bool peerHoldsDoor, bool peerCrossing, bool canStepBack) =>
            peerHoldsDoor && (!selfInside || peerCrossing || canStepBack);
    }
}
