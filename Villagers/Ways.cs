using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    internal readonly record struct Cell(int X,int Y,int Z);

    // #156. The shortest ways from one cell. It knows nothing about blocks. The links of a cell say where someone
    // can go from there, and every way can be walked in both directions. Valid for as long as nothing changes.
    internal sealed class Ways
    {
        // Rough makes a step longer for the choice of the way, in tenths, but not for how far it is.
        internal readonly record struct Link(Cell To,int Cost=1,Cell? Door=null,int Rough=0);
        // A cell on the way, how far it is from the start, and the door just before it.
        internal readonly record struct Stop(Cell At,int Cost,Cell? Door);

        readonly Cell start;
        readonly System.Func<Cell,IEnumerable<Link>> links;
        readonly int limit;
        readonly Dictionary<Cell,Link[]> known=new();
        HashSet<Cell> all; // Everything that can be reached, once a search has been everywhere.

        internal Ways(Cell start,System.Func<Cell,IEnumerable<Link>> links,int limit)
        {
            this.start=start;
            this.links=links;
            this.limit=limit;
        }

        static readonly (int X,int Z)[] sides={(0,-1),(1,0),(0,1),(-1,0)};
        internal static IEnumerable<Cell> Sides(Cell c) => sides.Select(s=>new Cell(c.X+s.X,c.Y,c.Z+s.Z));

        Link[] From(Cell c) => known.TryGetValue(c,out var there) ? there : known[c]=links(c).ToArray();

        // From the start up to and including the nearest of these cells, or null.
        internal IReadOnlyList<Stop> To(params Cell[] goals)
        {
            if (goals.Length==0 || all!=null && !goals.Any(all.Contains)) return null;
            int Left(Cell c) => goals.Min(g=>Math.Abs(g.X-c.X)+Math.Abs(g.Z-c.Z));
            var best=new Dictionary<Cell,(int Cost,Cell From,Cell? Door,int Whole)> { [start]=(0,start,null,0) };
            var done=new HashSet<Cell>();
            // Of equal ways it follows the one that is furthest along, or it would try them all.
            var queue=new PriorityQueue<Cell,(int Whole,int Left)>();
            queue.Enqueue(start,(10*Left(start),Left(start)));
            while (queue.TryDequeue(out var cell,out _))
            {
                if (!done.Add(cell)) continue;
                if (goals.Contains(cell))
                {
                    var way=new List<Stop>();
                    for (var at=cell;;at=best[at].From)
                    {
                        way.Add(new(at,best[at].Cost,best[at].Door));
                        if (at==start) break;
                    }
                    way.Reverse();
                    return way;
                }
                if (done.Count>=limit) return null;
                foreach (var link in From(cell))
                {
                    int whole=best[cell].Whole+10*link.Cost+link.Rough;
                    if (best.TryGetValue(link.To,out var old) && old.Whole<=whole) continue;
                    best[link.To]=(best[cell].Cost+link.Cost,cell,link.Door,whole);
                    queue.Enqueue(link.To,(whole+10*Left(link.To),Left(link.To)));
                }
            }
            all=done;
            return null;
        }

        // How far every cell is that can be reached.
        internal Dictionary<Cell,int> Everywhere()
        {
            var best=new Dictionary<Cell,int> { [start]=0 };
            var done=new HashSet<Cell>();
            var queue=new PriorityQueue<Cell,int>();
            queue.Enqueue(start,0);
            while (done.Count<limit && queue.TryDequeue(out var cell,out _))
            {
                if (!done.Add(cell)) continue;
                foreach (var link in From(cell))
                {
                    int cost=best[cell]+link.Cost;
                    if (best.TryGetValue(link.To,out int old) && old<=cost) continue;
                    best[link.To]=cost;
                    queue.Enqueue(link.To,cost);
                }
            }
            if (queue.Count==0) all=done;
            return best;
        }

        const int Straight=12; // On a longer straight they drift against a wall.

        // The points where someone who walks this way has to turn or step up or down, up to the first door. It
        // begins in the middle of their own cell. Height gives the level of the feet in a cell.
        internal static List<Cell> Corners(IReadOnlyList<Stop> way,System.Func<Cell,float> height)
        {
            var cells=way.TakeWhile((stop,n)=>n==0 || stop.Door==null).Select(stop=>stop.At).ToList();
            var points=cells.Take(1).ToList();
            for (int n=1,last=0;n<cells.Count;n++)
            {
                var (a,b)=(cells[n-1],cells[n]);
                bool straight=n+1<cells.Count && cells[n+1] is var c && c.X-b.X==b.X-a.X && c.Z-b.Z==b.Z-a.Z &&
                    height(a)==height(b) && height(b)==height(c);
                if (straight && n-last<Straight) continue;
                points.Add(b);
                last=n;
            }
            return points;
        }
    }

    // What a cell holds. Open means that there is nothing to bump into. Top is how high in the cell someone
    // stands on it: 1 on a full block, 0.5 on a slab, and NaN where nobody can stand.
    internal readonly record struct Fill(bool Open,float Top);

    // Where someone can stand, and what they can step onto. The game's own search also climbs fences and chests.
    // This one doesn't, so a way that it finds can really be walked.
    internal sealed class Ground
    {
        const float Body=1.83f; // Two cells are enough for someone who stands up to .17 above a floor.
        readonly System.Func<Cell,Fill> fill;
        readonly Dictionary<Cell,Fill> cells=new();

        internal Ground(System.Func<Cell,Fill> fill) => this.fill=fill;

        Fill In(int x,int y,int z)
        {
            var c=new Cell(x,y,z);
            return cells.TryGetValue(c,out var here) ? here : cells[c]=fill(c);
        }

        // The level of the feet of someone who stands in this cell, or NaN.
        internal float Feet(Cell c)
        {
            var here=In(c.X,c.Y,c.Z);
            float rise=!here.Open ? here.Top : In(c.X,c.Y-1,c.Z).Top==1 ? 0 : float.NaN;
            return rise<1 && In(c.X,c.Y+1,c.Z).Open && (rise+Body<=2 || In(c.X,c.Y+2,c.Z).Open) ? c.Y+rise : float.NaN;
        }

        // The level of a door above this cell's floor, whatever is in the cell itself, or NaN.
        internal float Sill(Cell c) => c.Y-1+In(c.X,c.Y-1,c.Z).Top;

        // The cell that someone at this level gets to on one side, up to one block higher or lower.
        internal Cell? Step(Cell c,float level,int x,int z)
        {
            for (int n=0;n<3;n++)
            {
                var next=new Cell(c.X+x,c.Y+(n==2 ? -1 : n),c.Z+z);
                float rise=Feet(next)-level;
                if (!(Math.Abs(rise)<=1)) continue;
                var low=rise>0 ? c : next; // There they need room to come up.
                float head=Math.Max(level,level+rise)+Body-low.Y;
                return head<=2 || In(low.X,low.Y+2,low.Z).Open && (head<=3 || In(low.X,low.Y+3,low.Z).Open) ? next : null;
            }
            return null;
        }
    }
}
