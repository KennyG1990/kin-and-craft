using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #197. Where a house can stand. Villagers look for level ground near the others, with room to walk around it.
    internal static class Plots
    {
        internal readonly record struct Plot(Cell Corner,int Turn,double Cost);
        const int Around=2, Clear=3; // To walk around a house, and to the next one.

        // Level is the height that somebody stands at there, or null where nobody can build. Taken are the places of other
        // buildings. The best places come first, and never two that are nearly the same. Where there are paths, a house stands
        // beside one of them.
        internal static List<Plot> Find(Plan plan,(int X,int Z) middle,int reach,System.Func<int,int,int?> level,IEnumerable<(int X,int Z)> taken,int most=12,IReadOnlyCollection<(int X,int Z)> paths=null)
        {
            var away=new Dictionary<(int,int),double>(); // How far it is to the nearest path.
            double Way(int x,int z) => away.TryGetValue((x,z),out double far) ? far : away[(x,z)]=Math.Sqrt(paths.Min(p=>(double)(p.X-x)*(p.X-x)+(double)(p.Z-z)*(p.Z-z)));
            var known=new Dictionary<(int,int),int?>();
            int? At(int x,int z) => known.TryGetValue((x,z),out var y) ? y : known[(x,z)]=level(x,z);
            var near=new HashSet<(int,int)>();
            foreach (var (x,z) in taken) for (int a=-Clear;a<=Clear;a++) for (int b=-Clear;b<=Clear;b++) near.Add((x+a,z+b));
            var found=new List<Plot>();
            for (int turn=0;turn<4;turn++)
            {
                var house=plan.Turned(turn);
                var firm=house.Floor.Concat(house.Front).Select(c=>(c.X,c.Z)).Distinct().ToArray();
                var all=house.Space.Select(c=>(c.X,c.Z)).ToHashSet();
                var rim=all.SelectMany(c=>from a in Enumerable.Range(-Around,2*Around+1) from b in Enumerable.Range(-Around,2*Around+1) select (c.X+a,c.Z+b)).Distinct().Where(c=>!firm.Contains(c)).ToArray();
                var (mx,mz)=(house.Wide/2,house.Deep/2);
                for (int x=middle.X-reach;x<=middle.X+reach;x++)
                    for (int z=middle.Z-reach;z<=middle.Z+reach;z++)
                    {
                        if (At(x+firm[0].X,z+firm[0].Z) is not { } y) continue;
                        if (firm.Any(c=>At(x+c.X,z+c.Z)!=y) || all.Any(c=>near.Contains((x+c.X,z+c.Z)))) continue;
                        if (rim.Any(c=>At(x+c.Item1,z+c.Item2) is not { } r || r>y || r<y-1)) continue;
                        double Off(double a,double b) => Math.Sqrt((a-middle.X)*(a-middle.X)+(b-middle.Z)*(b-middle.Z));
                        // The door looks to the path or to the middle of the village, rather than away from it.
                        var door=house.Front[1];
                        found.Add(new(new(x,y,z),turn,paths?.Count>0 ? Off(x+mx,z+mz)/2+Way(x+door.X,z+door.Z)+2*(Way(x+door.X,z+door.Z)-Way(x+mx,z+mz)) :
                            Off(x+mx,z+mz)+2*(Off(x+door.X,z+door.Z)-Off(x+mx,z+mz))));
                    }
            }
            var best=new List<Plot>();
            foreach (var p in found.OrderBy(p=>p.Cost).ThenBy(p=>p.Corner.X).ThenBy(p=>p.Corner.Z).ThenBy(p=>p.Turn))
            {
                if (best.Any(b=>Math.Abs(b.Corner.X-p.Corner.X)<3 && Math.Abs(b.Corner.Z-p.Corner.Z)<3)) continue;
                best.Add(p);
                if (best.Count==most) break;
            }
            return best;
        }
    }
}
