using System;
using System.Collections.Generic;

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

        // #705. Whether somebody who has run to that place can run on from there without coming closer to what is after them. At the end of a yard,
        // a gorge or a cellar they could not. Ways: how far everything is that they can walk to, in steps.
        internal const int Further=6, Wide=20;
        internal static bool LeadsOn(IReadOnlyDictionary<Cell,int> ways,Cell spot,(double X,double Z) threat)
        {
            if (!ways.TryGetValue(spot,out int way)) return false;
            double off=Gap((spot.X+.5,spot.Z+.5),threat);
            var seen=new HashSet<Cell> {spot}; var queue=new Queue<Cell>(seen);
            while (queue.TryDequeue(out var here))
                foreach (var (x,z) in new[] {(1,0),(-1,0),(0,1),(0,-1)})
                    for (int y=-1;y<=1;y++)
                    {
                        var next=new Cell(here.X+x,here.Y+y,here.Z+z);
                        if (!ways.TryGetValue(next,out int there)) continue;
                        if (there>=way-2 && Gap((next.X,next.Z),(spot.X,spot.Z))<=Further && Gap((next.X+.5,next.Z+.5),threat)>=off-1 && seen.Add(next))
                        {
                            if (seen.Count>Wide) return true;
                            queue.Enqueue(next);
                        }
                        break;
                    }
            return false;
        }

        // #933. Whether the straight way to a place brings somebody closer to something that hits them from so far away.
        internal static bool Nears((double X, double Z) me, (double X, double Z) to, (double X, double Z) foe, double reach)
        {
            double x = to.X - me.X, z = to.Z - me.Z, all = x * x + z * z;
            double at = all == 0 ? 0 : Math.Clamp(((foe.X - me.X) * x + (foe.Z - me.Z) * z) / all, 0, 1);
            double Far(double part) => Math.Sqrt(Math.Pow(me.X + x * part - foe.X, 2) + Math.Pow(me.Z + z * part - foe.Z, 2));
            return Far(at) < Math.Min(reach, Far(0)) - 1;
        }

        // #705. Pick safe refuge over deeper hollows/pits: 1 = better safe spot, 2 = better low fallback, 0 = ignore.
        // #705. What a place to run to is worth. Off: how far it is from what they run from. Home: how far it is from the closest house, from somebody else, or from the middle of the village.
        // Far away from all of them nobody hears a call for help. Beyond Lost it makes no difference any more.
        const double Near = .5, Lost = 60;
        internal static double Worth(double off, double home) => off - Near * Math.Min(home, Lost);
        internal static int BetterRefuge(double off, bool isLow, double mostSafe, double mostLow) =>
            !isLow ? (off > mostSafe ? 1 : 0) : (off > mostLow ? 2 : 0);
    }
}
