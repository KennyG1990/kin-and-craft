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

        // #387. Where somebody comes along who walks this way in straight lines, block for block, also behind its doors. That can be some
        // blocks away from the cells of the way.
        internal static Cell[] Walked(IReadOnlyList<Stop> way,Ground ground,System.Func<Cell,bool> path=null)
        {
            var all=new List<Cell>();
            for (int from=0,to;from<way.Count;from=to)
            {
                for (to=from+1;to<way.Count && way[to].Door==null;) to++;
                var line=Lines(way.Skip(from).Take(to-from).ToList(),ground,path);
                all.Add(line[0].Of);
                foreach (var (a,b) in line.Zip(line.Skip(1)))
                {
                    int steps=Math.Max(1,(int)Math.Ceiling(Math.Sqrt(Math.Pow(b.X-a.X,2)+Math.Pow(b.Z-a.Z,2))));
                    for (int k=1;k<=steps;k++)
                        all.Add(k==steps ? b.Of : new((int)Math.Floor(a.X+(b.X-a.X)*k/steps),k*2<steps ? a.Of.Y : b.Of.Y,(int)Math.Floor(a.Z+(b.Z-a.Z)*k/steps)));
                }
            }
            return all.ToArray();
        }

        static double Off(Cell c,(double X,double Y,double Z) from) => Math.Sqrt(Math.Pow(c.X+.5-from.X,2)+Math.Pow(c.Y-from.Y,2)+Math.Pow(c.Z+.5-from.Z,2));
        static int Closest(IReadOnlyList<Cell> way,(double,double,double) me) => Enumerable.Range(0,way.Count).MinBy(n=>Off(way[n],me));
        // #380. Whether something gets this near to the rest of their way before they do. The way has to be the one that they really walk (#387).
        internal static bool Cuts(IReadOnlyList<Cell> way,(double X,double Y,double Z) me,(double X,double Y,double Z) foe,double near) =>
            way?.Count>0 && way.Skip(Closest(way,me)+1).Any(c=>Off(c,foe) is var left && left<=near && left+1.5<Off(c,me));
        // #398. Whether something can meet them on the straight way to a place. In a straight line they run a little faster than a wolf does.
        internal static bool Meets((double X,double Z) me,(double X,double Z) to,(double X,double Z) foe)
        {
            double Far((double X,double Z) a,(double X,double Z) b) => Math.Sqrt(Math.Pow(a.X-b.X,2)+Math.Pow(a.Z-b.Z,2));
            double all=Far(me,to), reach=Math.Min(3,Far(me,foe)/2);
            for (double at=Math.Min(2,all);;at=Math.Min(all,at+2))
            {
                if (all>0 && Far((me.X+(to.X-me.X)*at/all,me.Z+(to.Z-me.Z)*at/all),foe)-reach<at*.9) return true;
                if (!(at<all)) return false;
            }
        }
        // How many blocks of it are left.
        internal static double Left(IReadOnlyList<Cell> way,(double X,double Y,double Z) me)
        {
            if (way==null || way.Count==0) return double.MaxValue;
            int here=Closest(way,me);
            return Off(way[here],me)+Enumerable.Range(here+1,way.Count-here-1).Sum(n=>Off(way[n],(way[n-1].X+.5,way[n-1].Y,way[n-1].Z+.5)));
        }

        // #363. The same way in straight lines at any angle. From each point they go to the last cell of the way that they can walk to
        // without a turn, so open ground is crossed as people do it. Whoever follows a path stays on it or right beside it. (X,Z) is a
        // place on the ground and Of the cell that it lies in.
        internal static List<(double X,double Z,Cell Of)> Lines(IReadOnlyList<Stop> way,Ground ground,System.Func<Cell,bool> path=null)
        {
            var cells=way.TakeWhile((stop,n)=>n==0 || stop.Door==null).Select(stop=>stop.At).ToList();
            var points=new List<(double X,double Z,Cell Of)> {(cells[0].X+.5,cells[0].Z+.5,cells[0])};
            var on=new int[cells.Count+1]; // How many of the cells before this one lie on a path.
            for (int n=0;n<cells.Count;n++) on[n+1]=on[n]+(path?.Invoke(cells[n])==true ? 1 : 0);
            bool Beside(Cell c) => path(c) || Sides(c).Any(path);
            bool Free(int from,int to) => to<=from+1 || ground.Along(cells[from],cells[from].X+.5,cells[from].Z+.5,cells[to].X+.5,cells[to].Z+.5,1,on[to]>on[from+1] ? Beside : null)==cells[to];
            double Far(int from,int to) => Math.Sqrt(Math.Pow(cells[to].X-cells[from].X,2)+Math.Pow(cells[to].Z-cells[from].Z,2));
            var turns=new List<int> {0};
            for (int n=0;n<cells.Count-1;)
            {
                // Not every cell is tried, because most ways are either free or end at the next corner.
                int far=cells.Count-1, past=far+1;
                while (!Free(n,far)) { past=far; far=Math.Max(n+1,n+(far-n)*4/5); }
                while (past-far>1) { int middle=(far+past)/2; if (Free(n,middle)) far=middle; else past=middle; }
                turns.Add(n=far);
            }
            // The last cell that they see is often a little past the corner.
            for (int k=1;k<turns.Count-1;k++)
                for (int at=turns[k]-1;at>turns[k-1] && Far(turns[k-1],at)+Far(at,turns[k+1])<Far(turns[k-1],turns[k])+Far(turns[k],turns[k+1])-.01 &&
                    Free(turns[k-1],at) && Free(at,turns[k+1]);at--) turns[k]=at;
            foreach (var (n,far) in turns.Zip(turns.Skip(1)))
            {
                double x=cells[far].X-cells[n].X, z=cells[far].Z-cells[n].Z;
                // The game takes them for stuck when they come to two points in a row after the same time. So no two are as far apart.
                double all=Far(n,far); bool odd=true;
                for (double at=Straight;at<all-1;at+=(odd=!odd) ? Straight : Straight*.75)
                    if (ground.Along(cells[n],cells[n].X+.5,cells[n].Z+.5,cells[far].X+.5,cells[far].Z+.5,at/all) is { } there)
                        points.Add((cells[n].X+.5+x*at/all,cells[n].Z+.5+z*at/all,there));
                points.Add((cells[far].X+.5,cells[far].Z+.5,cells[far]));
            }
            return points;
        }
    }

    // What a cell holds. Open means that there is nothing to bump into. Top is how high in the cell someone
    // stands on it: 1 on a full block, 0.5 on a slab, and NaN where nobody can stand.
    // Hangs: a torch or something else that nobody bumps into. It is only in the way of somebody who would stand in it.
    // Water: a liquid cell. Nobody walks into it or stands on it, yet builders see through it and can put parts into it (#560).
    internal readonly record struct Fill(bool Open,float Top,bool Hangs=false,bool Water=false)
    {
        internal bool Over => Open || Hangs; // Room for a head on the way up or down.
        internal bool Free => Open || Top<=.25f; // #265. Nothing there, or only some snow.
        internal bool Clear => Free || Water; // #560. Builders see through water and put parts into it.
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
            return rise is >=0 and <1 && In(c.X,c.Y+1,c.Z).Open && (rise+Body<=2 || In(c.X,c.Y+2,c.Z).Over) ? c.Y+rise : float.NaN;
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

        // #439. Where somebody stands who is meant to be here. A path is a little lower than the ground beside it, so they stand in the cell below.
        internal Cell Stand(Cell c) => float.IsNaN(Feet(c)) && new Cell(c.X,c.Y-1,c.Z) is var low && Feet(low)>c.Y-.25f ? low : c;

        // Two empty cells above a whole block, or one with snow. Someone can work there on what stands beside it.
        internal bool Clear(Cell c) => In(c.X,c.Y,c.Z).Free && In(c.X,c.Y+1,c.Z).Open && In(c.X,c.Y-1,c.Z).Top==1;

        // The level of a door above this cell's floor, whatever is in the cell itself, or NaN.
        internal float Sill(Cell c) => c.Y-1+In(c.X,c.Y-1,c.Z).Top;

        // #363. The cell that somebody gets to who walks straight from one place towards another, or up to this share of the way. Null when
        // something is in the way of a shoulder or of the head, when it goes down more than a block right beside them, or when they
        // would come through a cell where they do not want to go. One shoulder on a step lifts all of them. Climbing a block takes a
        // quarter of a second, and meanwhile they slide along it.
        internal Cell? Along(Cell c,double x,double z,double toX,double toZ,double share=1,System.Func<Cell,bool> may=null)
        {
            const double shoulder=.36, stride=.2, slide=.8; // A villager is .29 wide to each side.
            float level=Feet(c);
            if (float.IsNaN(level)) return null;
            double wide=toX-x, deep=toZ-z;
            int steps=Math.Max(1,(int)Math.Ceiling(Math.Sqrt(wide*wide+deep*deep)*share/stride));
            var seen=(X:int.MinValue,Z:0,East:0,South:0);
            for (int n=0;n<=steps;n++)
            {
                double px=x+wide*share*n/steps, pz=z+deep*share*n/steps;
                int dx=(int)Math.Floor(px)-c.X, dz=(int)Math.Floor(pz)-c.Z;
                if (dx!=0 || dz!=0)
                {
                    Cell? next=dx==0 || dz==0 ? Step(c,level,dx,dz) :
                        Step(c,level,dx,0) is { } a && Step(a,Feet(a),0,dz) is { } b ? b : Step(c,level,0,dz) is { } d ? Step(d,Feet(d),dx,0) : null;
                    if (next is not { } there || may?.Invoke(there)==false) return null;
                    (c,level)=(there,Feet(there));
                }
                int west=(int)Math.Floor(px-shoulder)-c.X, east=(int)Math.Floor(px+shoulder)-c.X, north=(int)Math.Floor(pz-shoulder)-c.Z, south=(int)Math.Floor(pz+shoulder)-c.Z;
                int on=(int)Math.Floor(px+Math.Sign(wide)*slide)-c.X, off=(int)Math.Floor(pz+Math.Sign(deep)*slide)-c.Z;
                var touched=(c.X,c.Z,west+3*east+100*on,north+3*south+100*off);
                if (touched==seen) continue;
                seen=touched;
                float top=level;
                for (int i=west;i<=east;i++) for (int j=north;j<=south;j++)
                    if (i!=0 || j!=0)
                    {
                        if (Step(c,level,i,j) is not { } side) return null;
                        top=Math.Max(top,Feet(side));
                    }
                if (top<=level) continue;
                for (int i=west;i<=east;i++) for (int j=north;j<=south;j++)
                    for (int y=c.Y+2;y<top+Body-.03f;y++) if (!In(c.X+i,y,c.Z+j).Over) return null;
                bool Up(int i,int j) => Step(c,level,i,j) is { } next && Feet(next)>level;
                int aside=west<0 ? -1 : east>0 ? 1 : 0, ahead=north<0 ? -1 : south>0 ? 1 : 0;
                if (aside!=0 && off!=0 && Math.Abs(deep)>.01 && Up(aside,0) && Step(c,level,aside,off)==null) return null;
                if (ahead!=0 && on!=0 && Math.Abs(wide)>.01 && Up(0,ahead) && Step(c,level,on,ahead)==null) return null;
            }
            return c;
        }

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
