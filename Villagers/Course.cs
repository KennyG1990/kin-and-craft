using System;

namespace VillageSample
{
    // #632. Where a step leads, seen from a point on the way.
    internal static class Course
    {
        internal static double Gap((double X,double Z) a,(double X,double Z) b) => Math.Sqrt((a.X-b.X)*(a.X-b.X)+(a.Z-b.Z)*(a.Z-b.Z));

        // Whether somebody who went from one place to the next came by a point as closely as that, and leaves it behind.
        internal static bool Passed((double X,double Z) from,(double X,double Z) to,(double X,double Z) point,double reach)
        {
            double x=to.X-from.X, z=to.Z-from.Z, step=x*x+z*z;
            if (step<1e-8) return false;
            double part=((point.X-from.X)*x+(point.Z-from.Z)*z)/step;
            return part<1 && Gap((from.X+Math.Max(0,part)*x,from.Z+Math.Max(0,part)*z),point)<=reach;
        }

        // #705. Open pit detection: majority of rim heights sit well above the candidate floor.
        internal static bool IsOpenPit(int spotY, System.Collections.Generic.IReadOnlyList<int> rimHeights, int drop = 4) =>
            rimHeights != null && rimHeights.Count > 0 &&
            System.Linq.Enumerable.Count(rimHeights, h => h >= spotY + drop) >= (rimHeights.Count + 1) / 2;

        // #705. Avoid fleeing more than maxDrop below both the starting point and the village center.
        internal static bool IsLowRefuge(int spotY, int startY, int? villageY, int maxDrop = 5) =>
            spotY < Math.Min(startY, villageY ?? startY) - maxDrop;

        // #705. One and two blocks ahead along the active horizontal travel direction.
        internal static (int X, int Z)[] ForwardCells((double X, double Z) here, (double X, double Z) target)
        {
            double dx = target.X - here.X, dz = target.Z - here.Z;
            double gap = Math.Sqrt(dx * dx + dz * dz);
            if (gap < 1e-4) return Array.Empty<(int X, int Z)>();
            double ux = dx / gap, uz = dz / gap;
            var a = ((int)Math.Floor(here.X + ux), (int)Math.Floor(here.Z + uz));
            var b = ((int)Math.Floor(here.X + ux * 2), (int)Math.Floor(here.Z + uz * 2));
            return a == b ? new[] { a } : new[] { a, b };
        }

        internal static float HazardSpeed(float normalSpeed, bool hazardous) =>
            hazardous ? normalSpeed * 0.45f : normalSpeed;

        // #705. Pick safe refuge over deeper hollows/pits: 1 = better safe spot, 2 = better low fallback, 0 = ignore.
        internal static int BetterRefuge(double off, bool isLow, double mostSafe, double mostLow) =>
            !isLow ? (off > mostSafe ? 1 : 0) : (off > mostLow ? 2 : 0);
    }
}
