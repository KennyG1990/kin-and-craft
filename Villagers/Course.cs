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
    }
}
