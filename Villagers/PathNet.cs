using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #230. Where the paths of a village run. Every front door is joined to the nearest path that is there already. Where
    // neighbours would walk a long way around, a second path is added. It only thinks, and it does not know the game.
    internal sealed class PathNet
    {
        const double Known=.35, Short=.8; // A step on a path that is there already. New paths join it early and follow it. A short cut follows it less.
        const double Around=1.7, Much=10; // A way that is so many times longer than the direct one, and so many steps, is a long way around.
        static readonly (int X,int Z)[] steps={(0,-1),(1,-1),(1,0),(1,1),(0,1),(-1,1),(-1,0),(-1,-1)};

        // Level is the height that somebody stands at, or null where no path can be, such as in a house, a field or water.
        readonly System.Func<int,int,int?> level; readonly System.Func<int,int,bool> paved; readonly (int West,int North,int East,int South) bounds;
        readonly Dictionary<(int,int),int?> heights=new(); readonly Dictionary<(int,int),double> prices=new();
        double onPath=Known;
        // Every cell of the net with the height that somebody stands at.
        internal readonly Dictionary<(int X,int Z),int> Cells=new();
        // Front doors that nobody gets to on foot.
        internal readonly List<Cell> Apart=new();

        PathNet(System.Func<int,int,int?> level,System.Func<int,int,bool> paved,(int,int,int,int) bounds) => (this.level,this.paved,this.bounds)=(level,paved,bounds);

        // The first of the fronts is where the net begins. Paved cells have a path of the player. Old is the net from before:
        // it stays where it is, and only what leads nowhere any more goes away.
        internal static PathNet Plan(IReadOnlyList<Cell> fronts,System.Func<int,int,int?> level,System.Func<int,int,bool> paved,(int West,int North,int East,int South) bounds,
            IEnumerable<(int X,int Z)> old=null)
        {
            var net=new PathNet(level,paved,bounds);
            var ends=fronts.Where(f=>net.At(f.X,f.Z) is { } y && Math.Abs(y-f.Y)<=1).Select(f=>(f.X,f.Z)).Distinct().ToArray();
            net.Apart.AddRange(fronts.Where(f=>!ends.Contains((f.X,f.Z))));
            if (ends.Length==0) return net;
            // What is left of the old net can be in several pieces, when somebody built or dug there.
            var pieces=net.Pieces((old ?? Array.Empty<(int,int)>()).ToHashSet(),ends);
            void Join((int X,int Z) c) { net.Add(c); if (pieces.TryGetValue(c,out var piece)) foreach (var o in piece) net.Add(o); }
            Join(ends[0]);
            var open=ends.Where(e=>!net.Cells.ContainsKey(e)).ToHashSet();
            while (open.Count>0)
            {
                // The net grows to the front door that is closest to it.
                var way=net.Search(net.Cells.Keys,open.Contains,null);
                if (way==null) { net.Apart.AddRange(open.OrderBy(e=>e).Select(e=>new Cell(e.X,net.At(e.X,e.Z).Value,e.Z))); break; }
                foreach (var c in way) Join(c);
                open.ExceptWith(net.Cells.Keys);
            }
            net.onPath=Short; net.prices.Clear();
            net.Shorten(ends.Where(net.Cells.ContainsKey).ToArray());
            net.Trim(ends.ToHashSet());
            return net;
        }

        // Where a path begins that leads to this place. In front of a door there may be a porch with a floor, or a yard with a
        // gate, so somebody walks from there until they stand on ground where a path can be. Null when they do not get out.
        internal static Cell? Outside(Cell from,System.Func<int,int,int?> level,System.Func<Cell,bool> stands,int most=60)
        {
            var seen=new HashSet<Cell> {from}; var next=new Queue<Cell>(seen);
            while (next.TryDequeue(out var c))
            {
                if (level(c.X,c.Z)==c.Y) return c;
                if (seen.Count>=most) continue;
                for (int f=0;f<4;f++)
                    foreach (int up in new[] {0,-1,1})
                        if (View.To(c,f) is var to && (to with {Y=to.Y+up}) is var there && (stands(there) || level(there.X,there.Z)==there.Y)) { if (seen.Add(there)) next.Enqueue(there); break; }
            }
            return null;
        }

        IEnumerable<(int X,int Z)> Beside((int X,int Z) c) => Enumerable.Range(0,4).Where(n=>Step(c,2*n,out _)).Select(n=>(c.X+steps[2*n].X,c.Z+steps[2*n].Z));

        // Every cell of the old net with all cells that belong together with it. Pieces without a front door are left out.
        Dictionary<(int X,int Z),List<(int X,int Z)>> Pieces(HashSet<(int X,int Z)> old,(int X,int Z)[] ends)
        {
            var found=new Dictionary<(int X,int Z),List<(int X,int Z)>>(); var seen=new HashSet<(int,int)>();
            foreach (var first in ends.Where(old.Contains))
            {
                if (!seen.Add(first)) continue;
                var piece=new List<(int X,int Z)> {first};
                for (int n=0;n<piece.Count;n++) piece.AddRange(Beside(piece[n]).Where(c=>old.Contains(c) && seen.Add(c)).ToArray());
                foreach (var c in piece) found[c]=piece;
            }
            return found;
        }

        // Takes away the ends of paths that lead to no front door.
        void Trim(HashSet<(int X,int Z)> ends)
        {
            var next=new Queue<(int X,int Z)>(Cells.Keys);
            while (next.TryDequeue(out var c))
            {
                if (ends.Contains(c) || !Cells.ContainsKey(c)) continue;
                var near=Beside(c).Where(Cells.ContainsKey).ToArray();
                if (near.Length>1) continue;
                Cells.Remove(c);
                foreach (var o in near) next.Enqueue(o);
            }
        }

        int? At(int x,int z)
        {
            if (x<bounds.West || x>bounds.East || z<bounds.North || z>bounds.South) return null;
            return heights.TryGetValue((x,z),out var y) ? y : heights[(x,z)]=level(x,z);
        }
        void Add((int X,int Z) c) => Cells[c]=At(c.X,c.Z).Value;

        // What a step costs. A path keeps away from walls and from the edge of a drop.
        double Price(int x,int z)
        {
            if (Cells.ContainsKey((x,z))) return onPath;
            if (prices.TryGetValue((x,z),out double known)) return known;
            int here=At(x,z).Value;
            return prices[(x,z)]=paved(x,z) ? onPath : 1+.25*steps.Count(s=>At(x+s.X,z+s.Z) is not { } y || Math.Abs(y-here)>1);
        }

        // One step in one of eight directions. A corner is only cut where both sides of it can be walked on.
        bool Step((int X,int Z) c,int way,out (int X,int Z) to)
        {
            var (dx,dz)=steps[way]; to=(c.X+dx,c.Z+dz);
            int here=At(c.X,c.Z).Value;
            bool Near(int x,int z) => At(x,z) is { } y && Math.Abs(y-here)<=1;
            if (!Near(to.X,to.Z)) return false;
            return way%2==0 || At(to.X,to.Z)==here && At(c.X+dx,c.Z)==here && At(c.X,c.Z+dz)==here;
        }

        // The cheapest way from one of these cells to one that is good, or null. A slanting step also takes one of its corners,
        // so that every path can be walked along its sides. Within keeps it on the paths that are there.
        List<(int X,int Z)> Search(IEnumerable<(int X,int Z)> from,System.Func<(int X,int Z),bool> good,Dictionary<(int X,int Z),double> costs,bool within=false)
        {
            var best=costs ?? new(); var back=new Dictionary<(int,int),((int X,int Z) From,int Way)>(); var next=new PriorityQueue<(int X,int Z),(double,int,int)>(); var done=new HashSet<(int,int)>();
            foreach (var c in from) { best[c]=0; next.Enqueue(c,(0,c.X,c.Z)); }
            while (next.TryDequeue(out var c,out var rank))
            {
                if (!done.Add(c)) continue;
                if (good(c))
                {
                    var way=new List<(int X,int Z)> {c};
                    while (back.TryGetValue(way[^1],out var b))
                    {
                        if (b.Way%2==1)
                        {
                            var (a,o)=((way[^1].X,b.From.Z),(b.From.X,way[^1].Z));
                            way.Add(Cells.ContainsKey(o) || !Cells.ContainsKey(a) && Price(o.Item1,o.Item2)<Price(a.Item1,a.Item2) ? o : a);
                        }
                        way.Add(b.From);
                    }
                    way.Reverse();
                    return way;
                }
                int last=back.TryGetValue(c,out var came) ? came.Way : -1;
                for (int n=0;n<8;n++)
                {
                    if (within && n%2==1 || !Step(c,n,out var to) || done.Contains(to) || within && !Cells.ContainsKey(to)) continue;
                    int turn=last<0 ? 0 : Math.Min((n-last+8)%8,(last-n+8)%8);
                    double cost=rank.Item1+(within ? 1 : Price(to.X,to.Z)*(n%2==1 ? 1.45 : 1)+.12*turn)+(At(to.X,to.Z)!=At(c.X,c.Z) ? 1.5 : 0);
                    if (best.TryGetValue(to,out double known) && known<=cost) continue;
                    best[to]=cost; back[to]=(c,n); next.Enqueue(to,(cost,to.X,to.Z));
                }
            }
            return null;
        }

        // Second paths between neighbours, the worst way around first.
        void Shorten((int X,int Z)[] ends)
        {
            for (int more=0;more<ends.Length;more++)
            {
                ((int X,int Z) A,(int X,int Z) B,double Worse) worst=default;
                foreach (var a in ends)
                {
                    var along=new Dictionary<(int X,int Z),double>(); Search(new[] {a},_=>false,along,within:true);
                    foreach (var b in ends.Where(b=>b.CompareTo(a)>0))
                    {
                        // Straight over the ground it is at least so far, along the sides of the blocks.
                        double far=Math.Abs(a.X-b.X)+Math.Abs(a.Z-b.Z), walk=along[b];
                        if (walk>far*Around && walk-far>Much && walk/far>worst.Worse && !tried.Contains((a,b))) worst=(a,b,walk/far);
                    }
                }
                if (worst.Worse==0) return;
                tried.Add((worst.A,worst.B));
                var way=Search(new[] {worst.A},c=>c==worst.B,null);
                double before=Length(worst.A,worst.B), now=0;
                for (int n=1;n<way.Count;n++) now+=1+(At(way[n].X,way[n].Z)!=At(way[n-1].X,way[n-1].Z) ? 1.5 : 0);
                if (now*Around<before || before-now>Much) foreach (var c in way) Add(c);
            }
        }
        readonly HashSet<((int,int),(int,int))> tried=new();

        // How far it is on the paths alone.
        internal double Length((int X,int Z) a,(int X,int Z) b)
        {
            if (!Cells.ContainsKey(a) || !Cells.ContainsKey(b)) return double.PositiveInfinity;
            var along=new Dictionary<(int X,int Z),double>(); Search(new[] {a},c=>c==b,along,within:true);
            return along.TryGetValue(b,out double far) ? far : double.PositiveInfinity;
        }
    }
}
