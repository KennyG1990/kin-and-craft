using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #485. Prevents NaN target heights or unreserved distant actors from interacting with a door from afar.
    internal static class DoorReach
    {
        internal const double ArrivalTolSq = 0.0256;
        internal const double MaxDoorReachSq = 4.0; // At most 2 blocks horizontally from the doorway span.

        internal static bool PointValid(double level) => double.IsFinite(level);

        internal static bool Arrived(bool inside, double actorX, double actorY, double actorZ, double pointX, double pointY, double pointZ)
        {
            if (inside) return true;
            if (!double.IsFinite(pointX) || !double.IsFinite(pointY) || !double.IsFinite(pointZ)) return false;
            double dx = actorX - pointX, dy = actorY - pointY, dz = actorZ - pointZ;
            return dx * dx + dy * dy + dz * dz <= ArrivalTolSq;
        }

        internal static bool WithinDoorReach(double actorX, double actorY, double actorZ, IEnumerable<Cell> doorSpan, int verticalAllowance = 2) =>
            doorSpan.Any(c =>
                Math.Abs(actorY - c.Y) <= verticalAllowance &&
                (actorX - (c.X + 0.5)) * (actorX - (c.X + 0.5)) + (actorZ - (c.Z + 0.5)) * (actorZ - (c.Z + 0.5)) <= MaxDoorReachSq);
    }
}
