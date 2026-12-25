using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace VillageSample
{
    internal readonly record struct Cell(int X,int Y,int Z)
    {
        // A search asks for thousands of them.
        public bool Equals(Cell c) => X==c.X && Z==c.Z && Y==c.Y;
        public override int GetHashCode() => X*73856093 ^ Z*19349663 ^ Y*83492791;
    }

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
        ICollection<Cell> all; // Everything that can be reached, once a search has been everywhere.

        internal Ways(Cell start,System.Func<Cell,IEnumerable<Link>> links,int limit)
        {
            this.start=start;
            this.links=links;
            this.limit=limit;
        }

        static readonly (int X,int Z)[] sides={(0,-1),(1,0),(0,1),(-1,0)};
        internal static IEnumerable<Cell> Sides(Cell c) => sides.Select(s=>new Cell(c.X+s.X,c.Y,c.Z+s.Z));

        Link[] From(Cell c) => known.TryGetValue(c,out var there) ? there : known[c]=links(c).ToArray();

        struct Mark { internal int Cost,Whole; internal Cell From; internal Cell? Door; internal bool Done; }

        // From the start up to and including the nearest of these cells, or null.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        internal IReadOnlyList<Stop> To(params Cell[] goals)
        {
            if (goals.Length==0 || all!=null && !goals.Any(all.Contains)) return null;
            var best=new Dictionary<Cell,Mark> { [start]=new() {From=start} };
            int done=0;
            // Of equal ways it follows the one that is furthest along, or it would try them all.
            var queue=new PriorityQueue<Cell,long>();
            long Rank(Cell c,int whole)
            {
                int left=int.MaxValue;
                foreach (var g in goals) left=Math.Min(left,Math.Abs(g.X-c.X)+Math.Abs(g.Z-c.Z));
                return (whole+10L*left)<<32 | (uint)left;
            }
            queue.Enqueue(start,Rank(start,0));
            while (queue.TryDequeue(out var cell,out _))
            {
                ref var here=ref CollectionsMarshal.GetValueRefOrNullRef(best,cell);
                if (here.Done) continue;
                here.Done=true;
                var (cost,whole)=(here.Cost,here.Whole);
                if (Array.IndexOf(goals,cell)>=0)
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
                if (++done>=limit) return null;
                foreach (var link in From(cell))
                {
                    int next=whole+10*link.Cost+link.Rough;
                    ref var old=ref CollectionsMarshal.GetValueRefOrAddDefault(best,link.To,out bool seen);
                    if (seen && old.Whole<=next) continue;
                    old=new() {Cost=cost+link.Cost,Whole=next,From=cell,Door=link.Door};
                    queue.Enqueue(link.To,Rank(link.To,next));
                }
            }
            all=best.Keys;
            return null;
        }

        // How far every cell is that can be reached.
        internal Dictionary<Cell,int> Everywhere()
        {
            var search=new Rounds(this);
            while (search.Next()!=null) { }
            return search.Best;
        }

        // The cells that can be reached, the nearest first, and of equal ones always in the same order. It looks no further than asked.
        internal IEnumerable<Cell> Nearest()
        {
            var search=new Rounds(this);
            while (search.Next() is { } round)
                foreach (var cell in round.OrderBy(c=>c.X).ThenBy(c=>c.Z)) yield return cell;
        }

        // #262. Step by step outwards. Every cell gets into the round of its distance, so nothing has to be sorted.
        sealed class Rounds
        {
            readonly Ways ways;
            readonly List<List<Cell>> rounds;
            internal readonly Dictionary<Cell,int> Best;
            int far, done;

            internal Rounds(Ways ways)
            {
                this.ways=ways;
                Best=new() { [ways.start]=0 };
                rounds=new() {new() {ways.start}};
            }

            // All cells that are one step further than the last ones, or null.
            [MethodImpl(MethodImplOptions.AggressiveOptimization)]
            internal List<Cell> Next()
            {
                if (done>=ways.limit) return null;
                if (far>=rounds.Count) { ways.all=Best.Keys; return null; }
                var round=rounds[far];
                round.RemoveAll(c=>Best[c]<far); // There was a shorter way.
                foreach (var cell in round)
                {
                    if (done++>=ways.limit) break;
                    foreach (var link in ways.known.TryGetValue(cell,out var there) ? there : ways.links(cell))
                    {
                        int cost=far+link.Cost;
                        ref int old=ref CollectionsMarshal.GetValueRefOrAddDefault(Best,link.To,out bool seen);
                        if (seen && old<=cost) continue;
                        old=cost;
                        while (rounds.Count<=cost) rounds.Add(new());
                        rounds[cost].Add(link.To);
                    }
                }
                rounds[far++]=null;
                return round;
            }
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
    // Hangs: a torch or something else that nobody bumps into. It is only in the way of somebody who would stand in it.
    internal readonly record struct Fill(bool Open,float Top,bool Hangs=false)
    {
        internal bool Over => Open || Hangs; // Room for a head on the way up or down.
        internal bool Free => Open || Top<=.25f; // #265. Nothing there, or only some snow.
    }

    // Where someone can stand, and what they can step onto. The game's own search also climbs fences and chests.
    // This one doesn't, so a way that it finds can really be walked.
    internal sealed class Ground
    {
        const float Body=1.83f; // Two cells are enough for someone who stands up to .17 above a floor.
        // #262. What was seen so far, in cubes of 8 x 8 x 8 cells. The last ones are at hand.
        sealed record Cube(int X,int Y,int Z) { internal readonly Fill[] Cells=new Fill[512]; }
        readonly System.Func<Cell,Fill> fill;
        readonly Cube[] near=new Cube[32];
        Dictionary<Cell,Cube> far;

        internal Ground(System.Func<Cell,Fill> fill) => this.fill=fill;

        [MethodImpl(MethodImplOptions.AggressiveOptimization)] // The first search of a day must not be the slowest one.
        Fill In(int x,int y,int z)
        {
            int slot=x>>3&3 | (z>>3&3)<<2 | (y>>3&1)<<4, cell=x&7 | (z&7)<<3 | (y&7)<<6;
            var cube=near[slot];
            if (cube==null || cube.X!=x>>3 || cube.Z!=z>>3 || cube.Y!=y>>3) cube=Fetch(slot,x>>3,y>>3,z>>3);
            var here=cube.Cells[cell];
            return here.Open || here.Top!=0 ? here : cube.Cells[cell]=fill(new(x,y,z)); // Nothing is both closed and 0 high.
        }

        Cube Fetch(int slot,int x,int y,int z)
        {
            if (near[slot] is { } old) (far??=new())[new(old.X,old.Y,old.Z)]=old;
            return near[slot]=far!=null && far.TryGetValue(new(x,y,z),out var cube) ? cube : new(x,y,z);
        }

        // The level of the feet of someone who stands in this cell, or NaN.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        internal float Feet(Cell c)
        {
            var here=In(c.X,c.Y,c.Z);
            float rise=!here.Open ? here.Top : In(c.X,c.Y-1,c.Z).Top==1 ? 0 : float.NaN;
            return rise<1 && In(c.X,c.Y+1,c.Z).Open && (rise+Body<=2 || In(c.X,c.Y+2,c.Z).Over) ? c.Y+rise : float.NaN;
        }

        // #314. Where someone lands who is in the air in this cell, up to three cells down. In a doorway nobody is in the air.
        internal Cell? Landing(Cell c)
        {
            for (int n=1;n<=3;n++)
            {
                var below=new Cell(c.X,c.Y-n,c.Z);
                if (!float.IsNaN(Feet(below))) return below;
                if (!In(below.X,below.Y,below.Z).Open) return null;
            }
            return null;
        }

        // Two empty cells above a whole block, or one with snow. Someone can work there on what stands beside it.
        internal bool Clear(Cell c) => In(c.X,c.Y,c.Z).Free && In(c.X,c.Y+1,c.Z).Open && In(c.X,c.Y-1,c.Z).Top==1;

        // The level of a door above this cell's floor, whatever is in the cell itself, or NaN.
        internal float Sill(Cell c) => c.Y-1+In(c.X,c.Y-1,c.Z).Top;

        // The cell that someone at this level gets to on one side, up to one block higher or lower.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        internal Cell? Step(Cell c,float level,int x,int z)
        {
            for (int n=0;n<3;n++)
            {
                var next=new Cell(c.X+x,c.Y+(n==2 ? -1 : n),c.Z+z);
                float rise=Feet(next)-level;
                if (!(Math.Abs(rise)<=1)) continue;
                var low=rise>0 ? c : next; // There they need room to come up.
                float head=Math.Max(level,level+rise)+Body-low.Y;
                return head<=2 || In(low.X,low.Y+2,low.Z).Over && (head<=3 || In(low.X,low.Y+3,low.Z).Over) ? next : null;
            }
            return null;
        }
    }
}
