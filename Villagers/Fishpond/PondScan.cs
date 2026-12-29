using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #698. What is in one block of space, as far as a fishpond cares. Leak: how easily the sea comes through it, from 0 to 1. Hold: how much of a storm it takes.
    internal readonly record struct Matter(char Kind,float Leak=0,float Hold=0)
    {
        internal const char Sea='~', Fresh='f', Air='.', Solid='#', Gate='G';
        internal bool Wet => Kind is Sea or Fresh;
    }

    // One way through the wall, from the pond out to the sea.
    internal sealed record WallRun((int X,int Y,int Z) First,(int X,int Y,int Z) Last,float Leak,float Hold);

    // #698. The pond that a gate closes off, or what is wrong with it and where.
    internal sealed class Basin
    {
        internal string Problem=""; internal (int X,int Y,int Z)[] Where=Array.Empty<(int,int,int)>();
        internal int DX, DZ; // From the gate into the pond.
        internal HashSet<(int X,int Y,int Z)> Water=new(), Gates=new(); // Gates: every piece of a gate that touches the pond.
        internal WallRun[] Wall=Array.Empty<WallRun>();
        internal int Floor, Deepest; internal float Mean, Seep;
        internal int Volume => Water.Count;
        internal bool Sound => Problem=="";
    }

    // Follows the water from both sides of a gate. No block changes and nothing flows here, it only looks.
    internal static class PondScan
    {
        internal const int Across=32, Deep=8, Least=40, Widest=24, Thick=6; // The largest pond, the smallest one, the largest opening that gets named, and the thickest wall.
        static readonly (int X,int Y,int Z)[] Around={(1,0,0),(-1,0,0),(0,0,1),(0,0,-1),(0,-1,0),(0,1,0)};

        internal static Basin Look(IReadOnlyCollection<(int X,int Y,int Z)> gate,bool along,Func<int,int,int,Matter> at)
        {
            var seen=new Dictionary<(int,int,int),Matter>();
            Matter At((int X,int Y,int Z) p) => seen.TryGetValue(p,out var m) ? m : seen[p]=at(p.X,p.Y,p.Z);
            int top=gate.Max(g=>g.Y);
            var problem=new Basin();
            Basin Wrong(string what,params (int,int,int)[] where) { problem.Problem=what; problem.Where=where; return problem; }

            if (gate.Where(g=>g.Y==top).FirstOrDefault(g=>At((g.X,g.Y+1,g.Z)).Wet) is { } drowned && At((drowned.X,drowned.Y+1,drowned.Z)).Wet) return Wrong("under",(drowned.X,drowned.Y+1,drowned.Z));
            var sides=new[] {1,-1}.Select(s=>(DX: along ? 0 : s,DZ: along ? s : 0)).Select(s=>(s.DX,s.DZ,From: gate.Select(g=>(X:g.X+s.DX,g.Y,Z:g.Z+s.DZ)).Where(p=>At(p).Wet).ToArray())).ToArray();
            if (sides.Any(s=>s.From.Length==0)) return Wrong("dry",sides.Where(s=>s.From.Length==0).Select(s=>{ var g=gate.First(); return (g.X+s.DX,g.Y,g.Z+s.DZ); }).ToArray());

            var fills=sides.Select(s=>(Side:s,Fill:Fill(s.From,top,At))).ToArray();
            var shut=fills.Where(f=>f.Fill.Shut).OrderBy(f=>f.Fill.Water.Count).ToArray();
            if (shut.Length==0)
            {
                // Both sides are the open sea. Where the fewest blocks would close one of them off, there is the opening.
                var cuts=fills.Select(f=>(f.Side,Cut:Opening(f.Side.From,sides.First(s=>s!=f.Side).From,top,At))).Where(c=>c.Cut!=null).OrderBy(c=>c.Cut.Length).ToArray();
                if (cuts.Length==0) return Wrong("wide");
                (problem.DX,problem.DZ)=(cuts[0].Side.DX,cuts[0].Side.DZ);
                return Wrong("open",cuts[0].Cut);
            }

            var (side,fill)=shut[0];
            var pond=new Basin {DX=side.DX,DZ=side.DZ,Water=fill.Water};
            var columns=fill.Water.GroupBy(p=>(p.X,p.Z)).Select(c=>(Deepest:top-c.Min(p=>p.Y)+1,Count:c.Count())).ToArray();
            (pond.Floor,pond.Deepest,pond.Mean)=(columns.Length,columns.Max(c=>c.Deepest),(float)columns.Average(c=>c.Count));
            foreach (var p in fill.Water) foreach (var (x,y,z) in Around) if (At((p.X+x,p.Y+y,p.Z+z)).Kind==Matter.Gate) pond.Gates.Add((p.X+x,p.Y+y,p.Z+z));
            pond.Wall=Walls(fill.Water,At).ToArray();
            pond.Seep=pond.Wall.Sum(w=>w.Leak);
            void Bad(string what,params (int,int,int)[] where) { if (pond.Problem=="") (pond.Problem,pond.Where)=(what,where); }
            if (fill.Water.Count(p=>At(p).Kind==Matter.Fresh)*2>fill.Water.Count) Bad("fresh");
            if (shut.Length>1) Bad("nosea"); // Closed off on both sides, so nothing can come in.
            if (fill.Below is { } hole) Bad("deep",hole);
            if (fill.Water.Count<Least) Bad("small");
            if (pond.Deepest<2) Bad("shallow");
            return pond;
        }

        // All water that hangs together with these places, up to the surface. Shut: it ends before it is too large for a pond. Below: where it goes on deeper than a pond may be.
        static (HashSet<(int X,int Y,int Z)> Water,bool Shut,(int,int,int)? Below) Fill((int X,int Y,int Z)[] from,int top,Func<(int X,int Y,int Z),Matter> at)
        {
            var water=new HashSet<(int X,int Y,int Z)>(from); var next=new Queue<(int X,int Y,int Z)>(from);
            int west=from.Min(p=>p.X), east=from.Max(p=>p.X), north=from.Min(p=>p.Z), south=from.Max(p=>p.Z); (int,int,int)? below=null;
            while (next.TryDequeue(out var p))
                foreach (var (x,y,z) in Around)
                {
                    var n=(X:p.X+x,Y:p.Y+y,Z:p.Z+z);
                    if (n.Y>top || water.Contains(n) || !at(n).Wet) continue;
                    if (n.Y<=top-Deep) { below??=n; continue; }
                    water.Add(n); next.Enqueue(n);
                    (west,east,north,south)=(Math.Min(west,n.X),Math.Max(east,n.X),Math.Min(north,n.Z),Math.Max(south,n.Z));
                    if (east-west>=Across || south-north>=Across) return (water,false,below);
                }
            return (water,true,below);
        }

        // From the pond through everything solid to the sea behind it. What ends in the shore is no wall.
        static IEnumerable<WallRun> Walls(HashSet<(int X,int Y,int Z)> water,Func<(int X,int Y,int Z),Matter> at)
        {
            foreach (var p in water) foreach (var (x,_,z) in Around.Take(4))
            {
                float against=0, hold=0; (int X,int Y,int Z) here=(p.X+x,p.Y,p.Z+z), first=here;
                for (int thick=0;thick<=Thick;thick++, here=(here.X+x,here.Y,here.Z+z))
                {
                    var m=at(here);
                    if (m.Kind==Matter.Solid) { against+=1/Math.Max(m.Leak,.001f); hold+=m.Hold; continue; }
                    if (thick>0 && m.Kind==Matter.Sea && !water.Contains(here)) yield return new(first,(here.X-x,here.Y,here.Z-z),1/against,hold);
                    break;
                }
            }
        }

        // The fewest blocks that would close the water off here, or null when there is no narrow place. As much as can flow from the gate out to sea, so much it takes to stop it.
        // Every block costs the same, and a little more the farther it is from one shore to the other there. So the hole in a wall is cheaper than the water in front of it.
        static (int X,int Y,int Z)[] Opening((int X,int Y,int Z)[] from,(int X,int Y,int Z)[] other,int top,Func<(int X,int Y,int Z),Matter> at)
        {
            const int Whole=1000, Far=14; // As far as it looks for a shore on each side. All that for a whole opening is less than one more block.
            var gate=from[0];
            bool Wet((int X,int Y,int Z) p) => p.Y<=top && p.Y>top-Deep && at(p).Wet;
            // Every block of water from here to where the open sea begins, with its neighbours.
            var number=new Dictionary<(int X,int Y,int Z),int>(); var all=new List<(int X,int Y,int Z)>(); var beside=new List<int>(); const int None=-1, Outside=-2;
            int Of((int X,int Y,int Z) p) { if (number.TryGetValue(p,out int n)) return n; number[p]=n=all.Count; all.Add(p); return n; }
            foreach (var p in from) Of(p);
            for (int i=0;i<all.Count;i++)
            {
                for (int d=0;d<6;d++)
                {
                    var n=(X:all[i].X+Around[d].X,Y:all[i].Y+Around[d].Y,Z:all[i].Z+Around[d].Z);
                    bool wet=Wet(n);
                    beside.Add(!wet ? None : Math.Abs(n.X-gate.X)>Across || Math.Abs(n.Z-gate.Z)>Across ? Outside : Of(n));
                }
            }
            int Wide(int i,int d) { int n=0; while (n<Far && beside[i*6+d] is >=0 and var next) { i=next; n++; } return beside[i*6+d]==Outside ? Far : n; }
            var cost=Enumerable.Range(0,all.Count).Select(i=>Whole+Math.Min(Wide(i,0)+Wide(i,1),Wide(i,2)+Wide(i,3))).ToArray();
            int[] Steps((int X,int Y,int Z)[] of)
            {
                var far=Enumerable.Repeat(int.MaxValue,all.Count).ToArray(); var next=new Queue<int>();
                foreach (var p in of) if (number.TryGetValue(p,out int n)) { far[n]=0; next.Enqueue(n); }
                while (next.TryDequeue(out int i)) for (int d=0;d<6;d++) if (beside[i*6+d] is >=0 and var n && far[n]==int.MaxValue) { far[n]=far[i]+1; next.Enqueue(n); }
                return far;
            }
            // Close to the gate only few blocks touch each other. So it begins with more and more of the pond, until that encloses enough water.
            // What is as close to the other side of the gate belongs to the sea, or to the opening itself.
            int[] ours=Steps(from), theirs=Steps(other);
            var near=Enumerable.Range(0,all.Count).Where(i=>ours[i]==0 || ours[i]!=int.MaxValue && (theirs[i]==int.MaxValue || ours[i]+2<theirs[i])).OrderBy(i=>ours[i]).Take(Least*3).ToArray();
            (int X,int Y,int Z)[] best=null; int cheapest=(Widest+1)*Whole;
            foreach (int many in new[] {from.Length,from.Length+10,Least,Least*3}.Select(m=>Math.Min(m,near.Length)).Distinct())
            {
                var start=new bool[all.Count]; foreach (int i in near.Take(many)) start[i]=true;
                int[] through=new int[all.Count], along=new int[all.Count*6]; int flow=0;
                // An even place is where water comes into a block, the odd one after it where it leaves the block.
                var came=new int[all.Count*2]; var next=new Queue<int>();
                while (flow<cheapest)
                {
                    Array.Fill(came,None); next.Clear(); int end=None;
                    foreach (int i in near.Take(many)) { came[i*2+1]=i*2+1; next.Enqueue(i*2+1); }
                    while (end==None && next.TryDequeue(out int s))
                    {
                        int i=s>>1;
                        if ((s&1)==0)
                        {
                            if (through[i]<cost[i] && came[s+1]==None) { came[s+1]=s; next.Enqueue(s+1); }
                            for (int d=0;d<6;d++) if (beside[i*6+d] is >=0 and var n && along[n*6+(d<4 ? d^1 : 9-d)]>0 && came[n*2+1]==None) { came[n*2+1]=s; next.Enqueue(n*2+1); }
                            continue;
                        }
                        if (!start[i] && through[i]>0 && came[s-1]==None) { came[s-1]=s; next.Enqueue(s-1); }
                        for (int d=0;d<6;d++)
                        {
                            int n=beside[i*6+d];
                            if (n==Outside) { end=s; break; }
                            if (n>=0 && !start[n] && came[n*2]==None) { came[n*2]=s; next.Enqueue(n*2); }
                        }
                    }
                    if (end==None)
                    {
                        // Where several places are as good, the one that leaves the largest pond: back from the open sea, as far as anything could still flow there.
                        var sea=new bool[all.Count*2]; next.Clear();
                        for (int i=0;i<all.Count;i++) for (int d=0;d<6;d++) if (beside[i*6+d]==Outside) { sea[i*2+1]=true; next.Enqueue(i*2+1); break; }
                        void Back(int s) { if (!sea[s]) { sea[s]=true; next.Enqueue(s); } }
                        while (next.TryDequeue(out int s))
                        {
                            int i=s>>1;
                            if ((s&1)==1 && through[i]<cost[i] && !start[i]) Back(s-1);
                            if ((s&1)==0 && through[i]>0) Back(s+1);
                            for (int d=0;d<6;d++) if (beside[i*6+d] is >=0 and var n)
                                if ((s&1)==0) Back(n*2+1); else if (along[i*6+d]>0) Back(n*2);
                        }
                        int[] inside=Enumerable.Range(0,all.Count).Where(i=>!sea[i*2+1]).ToArray(), kept=Enumerable.Range(0,all.Count).Where(i=>came[i*2+1]!=None).ToArray();
                        // #844. At the far end of a long channel it would leave more than a pond may be. Then as close to the gate as possible.
                        bool close=inside.Length>=Least && kept.Length>=Least && new[] {inside.Select(i=>all[i].X),inside.Select(i=>all[i].Z)}.Any(a=>a.Max()-a.Min()>=Across);
                        if (inside.Length>=Least) (best,cheapest)=(Enumerable.Range(0,all.Count).Where(i=>close ? came[i*2]!=None && came[i*2+1]==None : sea[i*2+1] && !sea[i*2]).Select(i=>all[i]).ToArray(),flow);
                        break;
                    }
                    int Way(int a,int b) { for (int d=0;d<6;d++) if (beside[a*6+d]==b) return a*6+d; throw new InvalidOperationException("Not beside each other."); }
                    int much=int.MaxValue;
                    for (int s=end;came[s]!=s;s=came[s])
                    {
                        int of=came[s], a=of>>1, b=s>>1;
                        much=Math.Min(much,a==b ? (of&1)==0 ? cost[a]-through[a] : through[a] : (of&1)==0 ? along[Way(b,a)] : int.MaxValue);
                    }
                    if (much==int.MaxValue) break; // The start itself lies at the open sea.
                    for (int s=end;came[s]!=s;s=came[s])
                    {
                        int of=came[s], a=of>>1, b=s>>1;
                        if (a==b) through[a]+=(of&1)==0 ? much : -much; else if ((of&1)==0) along[Way(b,a)]-=much; else along[Way(a,b)]+=much;
                    }
                    flow+=much;
                }
            }
            return best is { Length: >0 } ? best : null;
        }
    }
}
