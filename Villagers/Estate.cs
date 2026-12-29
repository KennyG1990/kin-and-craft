using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // The land of a community: squares of 16 by 16 blocks. It begins with those closest to the middle, and grows with its people. Nobody else owns
    // one of them, so where the land of two communities meets there is a clear border.
    internal sealed class Estate
    {
        internal const int Size=16, First=36, Few=4; // So many for up to four people, and one more for each further one.
        const int Before=48; // How far it reached to each side when every community had a square of the same size.
        readonly HashSet<(int X,int Z)> plots; readonly bool[] map; readonly int west,north,wide,deep;
        internal Site Middle { get; }
        internal IReadOnlyCollection<(int X,int Z)> Plots => plots;
        // Its outermost blocks, and how far the farthest of them is from the middle.
        internal (int West,int North,int East,int South) Edge { get; }
        internal int Reach { get; }
        // So far from the middle everything is theirs, to all sides.
        internal int Clear { get; }

        internal static (int X,int Z) Plot(int x,int z) => (x>>4,z>>4);
        internal static int Due(int people,int bought=0) => First+Math.Max(0,people-Few)+bought;

        internal Estate(Site middle,IEnumerable<(int X,int Z)> plots)
        {
            Middle=middle; this.plots=plots.Append(Plot(middle.X,middle.Z)).ToHashSet();
            (west,north)=(this.plots.Min(p=>p.X),this.plots.Min(p=>p.Z)); int east=this.plots.Max(p=>p.X), south=this.plots.Max(p=>p.Z);
            (wide,deep)=(east-west+1,south-north+1); map=new bool[wide*deep];
            foreach (var (x,z) in this.plots) map[(z-north)*wide+x-west]=true;
            Edge=(west*Size,north*Size,east*Size+Size-1,south*Size+Size-1);
            Reach=new[] {middle.X-Edge.West,middle.Z-Edge.North,Edge.East-middle.X,Edge.South-middle.Z}.Max();
            Clear=0; while (Enumerable.Range(-Clear-1,2*Clear+3).All(n=>Has(middle.X+n,middle.Z-Clear-1) && Has(middle.X+n,middle.Z+Clear+1) && Has(middle.X-Clear-1,middle.Z+n) && Has(middle.X+Clear+1,middle.Z+n))) Clear++;
        }

        // As it is kept: x and z of one after the other.
        internal static Estate Read(Site middle,int[] kept) => kept is { Length: >0 } && kept.Length%2==0 ? new(middle,kept.Chunk(2).Select(p=>(p[0],p[1]))) : Old(middle);
        internal int[] Kept => plots.OrderBy(p=>p.Z).ThenBy(p=>p.X).SelectMany(p=>new[] {p.X,p.Z}).ToArray();
        // From before there were plots. They keep all that they had.
        static Estate Old(Site at) => new(at,from x in Enumerable.Range((at.X-Before)>>4,((at.X+Before)>>4)-((at.X-Before)>>4)+1) from z in Enumerable.Range((at.Z-Before)>>4,((at.Z+Before)>>4)-((at.Z-Before)>>4)+1) select (x,z));
        // For one that begins here, or that could.
        internal static Estate New(Site middle,Func<(int X,int Z),bool> taken=null)
        {
            var (x,z)=Plot(middle.X,middle.Z);
            return new(middle,(from a in Enumerable.Range(x-6,13) from b in Enumerable.Range(z-6,13) select (X:a,Z:b)).Where(p=>taken?.Invoke(p)!=true).OrderBy(p=>Off(middle,p)).ThenBy(p=>p).Take(First));
        }
        // From the middle of the community to the middle of a plot, in blocks.
        internal static double Off(Site middle,(int X,int Z) p) => Math.Sqrt(Math.Pow(p.X*Size+Size/2-middle.X-.5,2)+Math.Pow(p.Z*Size+Size/2-middle.Z-.5,2));

        // More: how far outside of it.
        internal bool Has(int x,int z,int more=0)
        {
            int a=((x-more)>>4)-west, b=((z-more)>>4)-north, c=((x+more)>>4)-west, d=((z+more)>>4)-north;
            for (int j=Math.Max(0,b);j<=Math.Min(deep-1,d);j++) for (int i=Math.Max(0,a);i<=Math.Min(wide-1,c);i++) if (map[j*wide+i]) return true;
            return false;
        }

        static readonly (int X,int Z)[] sides={(1,0),(-1,0),(0,1),(0,-1)};
        // Those outside that touch it with one side.
        internal IEnumerable<(int X,int Z)> Beside => plots.SelectMany(p=>sides.Select(s=>(p.X+s.X,p.Z+s.Z))).Where(p=>!plots.Contains(p)).Distinct();
        internal bool Touches((int X,int Z) p) => !plots.Contains(p) && sides.Any(s=>plots.Contains((p.X+s.X,p.Z+s.Z)));
        // The best one to add. Worth says how many blocks further away it could be and still be as good, and nothing for one that they cannot have.
        internal (int X,int Z)? Next(Func<(int X,int Z),double?> worth)
        {
            (int X,int Z)? best=null; double least=double.MaxValue;
            foreach (var p in Beside.OrderBy(p=>Off(Middle,p)).ThenBy(p=>p))
            {
                if (worth(p) is not { } good) continue;
                // One with neighbours on more sides makes no hole and no long arm.
                double cost=Off(Middle,p)-good-6*(sides.Count(s=>plots.Contains((p.X+s.X,p.Z+s.Z)))-1);
                if (cost<least) (best,least)=(p,cost);
            }
            return best;
        }
        internal Estate With((int X,int Z) plot) => new(Middle,plots.Append(plot));
    }
}
