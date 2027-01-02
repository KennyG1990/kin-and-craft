using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #524. The first wall of a village: a ditch, the earth of it as a bank behind the ditch, and a palisade on the outer edge of the bank. It takes
    // little wood, follows the land, and guards walk on the bank. This only thinks of it. Nothing here knows the game.
    internal sealed class Ringwork
    {
        internal const string WallPiece="wall", WallGate="wall gate"; // The names of its pieces among the buildings.
        internal const int Outskirts=16; // It may stand so far outside of the border. Everything else stays inside.
        internal static bool OfWall(string plan) => plan is WallPiece or WallGate;
        internal static int Outward(string plan) => OfWall(plan) ? Outskirts : 0;

        internal const int Room=6, High=2, Pales=1, Walk=2, Deep=2, Deepest=4, Wide=3; // From the last house to the line, the bank, the palisade on it, the way behind the palisade, and the ditch.
        internal const int Heaviest=5; // As high as they pile up earth in one place.
        const int Steep=3, Gap=2, Posts=1;
        const int Cliff=8; // As far up or down a palisade goes from one trunk to the next.
        internal const int Tallest=5; // As many logs somebody sets on top of each other from the ground.

        internal enum Kind { Pale, Walk, Ramp, Ditch, Gate, Post }
        // Ground is where somebody stands there before, and Level afterwards. On a pale nobody stands. Tall is how many logs stand there on top of each other.
        internal readonly record struct Cell2(Kind Kind,int Ground,int Level,int Tall=Pales);
        internal (int X,int Z)[] Line { get; private init; } // All around, in order. The first one comes after the last one.
        internal Dictionary<(int X,int Z),Cell2> Cells { get; private init; }
        internal (int X,int Z)[] Gate { get; private init; } // The columns of the gap.
        internal (int X,int Z) Out { get; private init; } // From the gate, away from the village.
        internal HashSet<(int X,int Z)> Inside { get; private init; } // Within the line.
        internal HashSet<(int X,int Z)> Narrow { get; private init; } // Where the line has no bank and no ditch.
        internal int Earth => Cells.Values.Sum(c=>c.Kind==Kind.Gate ? 0 : c.Level-c.Ground); // More than they dig out of the ditch.
        internal int Wood => Sections().Sum(s=>s.Pieces.Count(p=>p.Role=="palisade"));

        static readonly (int X,int Z)[] Ways={(1,0),(1,1),(0,1),(-1,1),(-1,0),(-1,-1),(0,-1),(1,-1)};
        static readonly (int X,int Z)[] Four={(1,0),(0,1),(-1,0),(0,-1)};
        static IEnumerable<(int X,int Z)> Eight((int X,int Z) c) => Ways.Select(w=>(c.X+w.X,c.Z+w.Z));

        // Keep is all that has to be inside. Level is where somebody stands in a column, or null where they can build nothing. Soft says how many blocks from the top they can dig out there. Paths leads the gate to where people walk.
        // #539. So much land somebody takes who comes later: their part of a house with its yard, of a workshop, of the gardens and the pens, and of the ways between them.
        internal const int Each=130, Roomiest=Room+12;
        // The same line further out, so that those who are still to come find room behind it. Where the land does not allow that it comes closer.
        internal static Ringwork Roomy((int X,int Z) middle,IReadOnlyCollection<(int X,int Z)> keep,Func<int,int,int?> level,Func<int,int,int> soft,int reach,IReadOnlyCollection<(int X,int Z)> paths,int people,out string why,Func<int,int,bool> tight=null,Func<int,int,bool> wild=null,Func<int,int,int> wish=null)
        {
            for (int room=Spare(middle,keep,reach,people);;room=room-Room>2 ? (room+Room)/2 : Room)
                if (Find(middle,keep,level,soft,reach,paths,out why,tight,wild,room,wish) is { } found) return found;
                else if (room==Room) break;
            string first=why;
            if (Find(middle,keep,level,soft,reach,paths,out why,tight,wild,Room,wish,true) is { } close) return close;
            // What stands right at the water or at the land of somebody else stays outside. The others have their wall.
            var dry=Dry(middle,keep,c=>level(c.X,c.Z),reach);
            if (dry.Count>0 && dry.Count<keep.Count && Find(middle,dry,level,soft,reach,paths,out why,tight,wild,Room,wish,true) is { } most) return most;
            why=first; return null;
        }
        // How far the line is from the last house when so many more people have their land behind the bank. What stands there already takes half as much again for its ways.
        internal static int Spare((int X,int Z) middle,IReadOnlyCollection<(int X,int Z)> keep,int reach,int people)
        {
            if (people<=0) return Room;
            var hull=Hull(keep.Append(middle)); var far=new int[Roomiest+1];
            for (int x=middle.X-reach;x<=middle.X+reach;x++) for (int z=middle.Z-reach;z<=middle.Z+reach;z++) if (Off(hull,(x,z)) is var d && d<=Roomiest) far[Math.Max(0,(int)Math.Ceiling(d))]++;
            const int bank=Walk+1;
            int within=far.Take(Room-bank+1).Sum(), wants=keep.Count*3/2+people*Each, room=Room;
            while (room<Roomiest && within<wants) within+=far[++room-bank];
            return room;
        }

        internal static Ringwork Find((int X,int Z) middle,IReadOnlyCollection<(int X,int Z)> keep,Func<int,int,int?> level,Func<int,int,int> soft,int reach,IReadOnlyCollection<(int X,int Z)> paths,out string why,Func<int,int,bool> tight=null,Func<int,int,bool> wild=null,int room=Room,Func<int,int,int> wish=null,bool close=false)
        {
            why=null;
            var land=new Dictionary<(int,int),int?>();
            int? At((int X,int Z) c) => land.TryGetValue(c,out var h) ? h : land[c]=Math.Abs(c.X-middle.X)>reach+Wide+1 || Math.Abs(c.Z-middle.Z)>reach+Wide+1 ? null : level(c.X,c.Z);
            var hull=Hull(keep.Append(middle));
            bool Near((int X,int Z) c) => Off(hull,c)<=room;
            var near=new HashSet<(int X,int Z)>();
            if (!close) { for (int x=middle.X-reach;x<=middle.X+reach;x++) for (int z=middle.Z-reach;z<=middle.Z+reach;z++) if (Near((x,z))) near.Add((x,z)); }
            else
            {
                // #873. Their land can have any shape, with a lake or somebody else's land in a bay of it. Then the line follows the houses: a few steps from each of them, better a few more, and around the ways between them.
                var ours=Reaching(middle,keep,At,reach); if (ours==null) { why="water or somebody else's land lies between their houses"; return null; }
                near=ours; var by=Wider(keep,room); var other=wish; wish=(x,z)=>(other?.Invoke(x,z) ?? 0)+(by.Contains((x,z)) ? 4 : 0);
            }
            if (near.Any(c=>Math.Abs(c.X-middle.X)>=reach || Math.Abs(c.Z-middle.Z)>=reach)) { why="the village is too large for a wall"; return null; }
            foreach (double turn in new[] {1.0,3.0}) // Straighter when there is no place for a gate.
            {
                if (Around(middle,reach,near,At,c=>tight?.Invoke(c.X,c.Z)==true,c=>wild?.Invoke(c.X,c.Z)==true,turn,wish) is not { } way) { why="nothing fits all the way around it"; return null; }
                if (Build(way.Line,way.Narrow,middle,reach,At,soft,paths,c=>tight?.Invoke(c.X,c.Z)==true) is { } wall && wall.Sections()!=null) return wall;
            }
            why="there is no level place for a gate";
            return null;
        }

        const int Closest=2; // So much stays free between a house and the line where there is no more land.
        static HashSet<(int X,int Z)> Wider(IEnumerable<(int X,int Z)> of,int most)
        {
            var around=(from x in Enumerable.Range(-most,2*most+1) from z in Enumerable.Range(-most,2*most+1) where x*x+z*z<=most*most select (x,z)).ToArray();
            var all=new HashSet<(int X,int Z)>(); foreach (var c in of) foreach (var (x,z) in around) all.Add((c.X+x,c.Z+z));
            return all;
        }
        // The houses with enough land around them for the line, to which a way over land leads.
        static List<(int X,int Z)> Dry((int X,int Z) middle,IReadOnlyCollection<(int X,int Z)> keep,Func<(int X,int Z),int?> at,int reach)
        {
            var known=new Dictionary<(int X,int Z),bool>(); bool Land((int X,int Z) c) => known.TryGetValue(c,out bool l) ? l : known[c]=Math.Max(Math.Abs(c.X-middle.X),Math.Abs(c.Z-middle.Z))<=reach && at(c)!=null;
            var all=keep.ToHashSet(); var ways=Flood(new[] {middle},Land); var good=new List<(int X,int Z)>();
            while (all.Count>0)
            {
                var house=Flood(new[] {all.First()},all.Contains); all.ExceptWith(house);
                if (ways.Overlaps(house) && Wider(house,Closest+1).All(Land)) good.AddRange(house);
            }
            return good;
        }
        // What has to be inside, in one piece: every house, and the shortest ways over their land that hold them together. Null when there is none to one of them.
        static HashSet<(int X,int Z)> Reaching((int X,int Z) middle,IReadOnlyCollection<(int X,int Z)> keep,Func<(int X,int Z),int?> at,int reach)
        {
            var all=Wider(keep.Append(middle),Closest); var joined=Flood(new[] {middle},all.Contains); bool edges=false;
            while (joined.Count<all.Count)
            {
                var from=joined.ToDictionary(c=>c,c=>c); var todo=new Queue<(int X,int Z)>(joined); (int X,int Z)? there=null;
                bool Room((int X,int Z) c) => at(c)!=null && (edges || Ways.All(w=>at((c.X+3*w.X,c.Z+3*w.Z))!=null)); // The line has to get past this way too.
                while (there==null && todo.TryDequeue(out var c)) foreach (var (dx,dz) in Four)
                {
                    var o=(X:c.X+dx,Z:c.Z+dz);
                    if (Math.Max(Math.Abs(o.X-middle.X),Math.Abs(o.Z-middle.Z))>=reach-Closest || from.ContainsKey(o)) continue;
                    bool found=all.Contains(o); if (!found && !Room(o)) continue;
                    from[o]=c; if (found) { there=o; break; }
                    todo.Enqueue(o);
                }
                if (there is not { } p) { if (edges) return null; edges=true; continue; }
                var way=new List<(int X,int Z)>(); while (!joined.Contains(p)) { way.Add(p); p=from[p]; }
                all.UnionWith(Wider(way,1)); joined=Flood(new[] {middle},all.Contains);
            }
            return all;
        }

        // The shortest way around everything, with few turns and few steps. Whoever crosses the line from the middle to the north has been around once.
        // Where a bank and a ditch have no room it is a palisade alone. That takes more logs, so it is only for the places that need it. Outside of it there may be
        // water, a tree, or a drop as deep as it wants. Only from higher ground somebody gets over. Inside somebody has to stand there to build it.
        static ((int X,int Z)[] Line,HashSet<(int X,int Z)> Narrow)? Around((int X,int Z) middle,int reach,HashSet<(int X,int Z)> near,Func<(int X,int Z),int?> at,Func<(int X,int Z),bool> tight,Func<(int X,int Z),bool> wild,double turning,Func<int,int,int> wish)
        {
            int size=2*reach+1, all=size*size*16;
            var cost=new double[size*size]; // What a column adds, or infinity.
            var high=new int[size*size]; var narrow=new HashSet<(int X,int Z)>();
            for (int n=0;n<cost.Length;n++)
            {
                var c=(X:n%size-reach+middle.X,Z:n/size-reach+middle.Z);
                if (near.Contains(c) || at(c) is not { } h) { cost[n]=double.PositiveInfinity; continue; }
                high[n]=h;
                int steep=0; bool open=true;
                foreach (var e in Eight(c)) if (at(e) is { } o) steep=Math.Max(steep,Math.Abs(o-h));
                // The bank needs its whole width, whichever side is the inner one, and somebody has to get along behind it.
                for (int a=-Walk-2;open && a<=Walk+2;a++) for (int b=-Walk-2;open && b<=Walk+2;b++) open=a*a+b*b>(Walk+2.3)*(Walk+2.3) || at((c.X+a,c.Z+b))!=null && !tight((c.X+a,c.Z+b));
                // #587. Whoever stands more than four blocks higher close by leaps down over any wall. So it keeps away from such a slope where it can.
                int over=0;
                for (int a=-3;a<=3;a++) for (int b=-3;b<=3;b++) if (at((c.X+a,c.Z+b)) is { } o) over=Math.Max(over,o-h-4);
                double shuns=(over>0 ? 6+2*Math.Min(over,6) : 0)+(wish?.Invoke(c.X,c.Z) ?? 0);
                if (steep<=Steep && open) { cost[n]=Math.Max(0,steep-1)*2+shuns; continue; }
                narrow.Add(c);
                cost[n]=1.5+shuns;
            }
            // Where water or a border comes up to what has to be inside there is no way around it, and nothing to search for.
            var shut=new HashSet<int>(); var spread=new Queue<int>(near.Where(c=>Math.Abs(c.X-middle.X)<=reach && Math.Abs(c.Z-middle.Z)<=reach).Select(c=>c.X-middle.X+reach+(c.Z-middle.Z+reach)*size)); foreach (int n in spread) shut.Add(n);
            while (spread.TryDequeue(out int n))
            {
                int x=n%size, z=n/size; if (x==0 || z==0 || x==size-1 || z==size-1) return null;
                foreach (int o in new[] {n-1,n+1,n-size,n+size}) if (double.IsInfinity(cost[o]) && shut.Add(o)) spread.Enqueue(o);
            }
            var fits=new sbyte[size*size*40];
            // A palisade there, for somebody who comes in one direction and goes on in the other. The village is on the right hand.
            bool Fits(int n,int came,int goes)
            {
                int key=n*40+came*5+((goes-came+10)&7);
                if (fits[key]!=0) return fits[key]>0;
                var c=(X:n%size-reach+middle.X,Z:n/size-reach+middle.Z);
                bool good=true;
                if (narrow.Contains(c))
                {
                    int back=(came+4)&7; bool within=false; // From the last trunk around the outside to the next one, and back along the inside.
                    for (int k=1;good && k<8;k++)
                    {
                        int w=(back+k)&7; var o=(c.X+Ways[w].X,c.Z+Ways[w].Z);
                        if (w==goes) { within=true; continue; }
                        bool straight=(w&1)==0;
                        if (within) good=!straight || at(o) is { } y && Math.Abs(y-high[n])<=Steep;
                        // Nobody gets over a corner between two trunks.
                        else if (straight || k>1 && ((w+1)&7)!=goes) good=at(o) is { } z ? z-high[n]<=Tallest-High-Pales : wild(o);
                    }
                }
                fits[key]=(sbyte)(good ? 1 : -1);
                return good;
            }
            var far=new double[all]; var from=new int[all]; var next=new PriorityQueue<int,double>();
            double best=double.PositiveInfinity; (int X,int Z)[] line=null;
            for (int z=reach-1;z>=0;z--)
            {
                int start=reach+z*size;
                if (double.IsInfinity(cost[start])) continue;
                Array.Fill(far,double.PositiveInfinity); next.Clear();
                for (int d=0;d<8;d++) if (Ways[d].X>0) { far[(start*8+d)*2]=0; from[(start*8+d)*2]=-1; next.Enqueue((start*8+d)*2,0); }
                while (next.TryDequeue(out int s,out double f) && f<best)
                {
                    if (f>far[s]) continue;
                    int round=s&1, d=(s>>1)&7, c=s>>4, x=c%size, y=c/size;
                    if (round==1 && c==start)
                    {
                        best=f; var back=new List<(int X,int Z)>();
                        for (int b=from[s];b>=0;b=from[b]) back.Add(((b>>4)%size-reach+middle.X,(b>>4)/size-reach+middle.Z));
                        back.Reverse(); line=back.ToArray();
                        break;
                    }
                    for (int t=-2;t<=2;t++)
                    {
                        int e=(d+t)&7, u=x+Ways[e].X, v=y+Ways[e].Z;
                        if (u<0 || v<0 || u>=size || v>=size) continue;
                        int n=u+v*size;
                        if (double.IsInfinity(cost[n])) continue;
                        int step=Math.Abs(high[n]-high[c]);
                        if (step>Steep && (step>Cliff || !(narrow.Contains((x-reach+middle.X,y-reach+middle.Z)) && narrow.Contains((u-reach+middle.X,v-reach+middle.Z)))) || !Fits(c,d,e)) continue;
                        int r=round;
                        if (y<reach && v<reach)
                        {
                            if (x==reach-1 && u==reach) r++; else if (x==reach && u==reach-1) r--;
                            if (r is <0 or >1) continue;
                        }
                        double g=f+(Ways[e].X!=0 && Ways[e].Z!=0 ? 1.41 : 1)+cost[n]+step*step*.7+turning*(t is 0 ? 0 : t is 1 or -1 ? 1.5 : 5);
                        int k=(n*8+e)*2+r;
                        if (g<far[k]) { far[k]=g; from[k]=s; next.Enqueue(k,g); }
                    }
                }
            }
            return line!=null && line.Distinct().Count()==line.Length ? (line,line.Where(narrow.Contains).ToHashSet()) : null;
        }

        static Ringwork Build((int X,int Z)[] line,HashSet<(int X,int Z)> narrow,(int X,int Z) middle,int reach,Func<(int X,int Z),int?> at,Func<int,int,int> soft,IReadOnlyCollection<(int X,int Z)> paths,Func<(int X,int Z),bool> tight)
        {
            var on=line.ToHashSet();
            var inside=Flood(new[] {middle},c=>!on.Contains(c) && Math.Max(Math.Abs(c.X-middle.X),Math.Abs(c.Z-middle.Z))<=reach);
            if (inside.Any(c=>Math.Max(Math.Abs(c.X-middle.X),Math.Abs(c.Z-middle.Z))==reach)) return null; // Not closed.
            // Who comes from far away on foot.
            var come=new HashSet<(int X,int Z)>(); var todo=new Queue<(int X,int Z)>();
            for (int n=-reach;n<=reach;n++) foreach (var c in new[] {(middle.X+n,middle.Z-reach),(middle.X+n,middle.Z+reach),(middle.X-reach,middle.Z+n),(middle.X+reach,middle.Z+n)}) if (at(c)!=null && !inside.Contains(c) && come.Add(c)) todo.Enqueue(c);
            while (todo.TryDequeue(out var c)) foreach (var (dx,dz) in Four)
            {
                var o=(X:c.X+dx,Z:c.Z+dz);
                if (Math.Max(Math.Abs(o.X-middle.X),Math.Abs(o.Z-middle.Z))<=reach && !inside.Contains(o) && !on.Contains(o) && at(o) is { } h && Math.Abs(h-at(c).Value)<=1 && come.Add(o)) todo.Enqueue(o);
            }
            // The gate: a straight and level part of the line, with level ground on both sides of it.
            const int half=Posts+1;
            (int N,(int X,int Z) Out)? gate=null; double least=double.MaxValue; int many=line.Length;
            for (int n=0;n<many;n++)
            {
                (int X,int Z) Of(int k) => line[((n+k)%many+many)%many];
                var way=(X:Of(1).X-Of(0).X,Z:Of(1).Z-Of(0).Z);
                if (way.X!=0 && way.Z!=0 || at(Of(0)) is not { } h) continue;
                if (Enumerable.Range(-half,Gap+2*half-1).Any(k=>(Of(k+1).X-Of(k).X,Of(k+1).Z-Of(k).Z)!=way)) continue;
                var off=(X:way.Z,Z:-way.X); // The way around has the village on its right hand.
                if (inside.Contains((Of(0).X+off.X,Of(0).Z+off.Z))) off=(-off.X,-off.Z);
                bool level=true, small=Enumerable.Range(-Posts,Gap+2*Posts).All(k=>narrow.Contains(Of(k)));
                int back=small ? 2 : Walk+2, front=small ? 3 : Wide+2;
                for (int k=-Posts;level && k<Gap+Posts;k++) for (int q=-back;level && q<=front;q++) level=at((Of(k).X+off.X*q,Of(k).Z+off.Z*q))==h;
                if (!level || !come.Contains((Of(0).X+off.X*front,Of(0).Z+off.Z*front))) continue;
                double way1=paths?.Count>0 ? paths.Min(p=>Math.Sqrt(Math.Pow(p.X-Of(0).X,2)+Math.Pow(p.Z-Of(0).Z,2))) : Math.Sqrt(Math.Pow(middle.X-Of(0).X,2)+Math.Pow(middle.Z-Of(0).Z,2));
                if (small) way1+=6;
                if (way1<least) (least,gate)=(way1,(n,off));
            }
            if (gate is not { } g) return null;
            var gap=Enumerable.Range(0,Gap).Select(k=>line[(g.N+k)%many]).ToArray();
            // How far each column is from the line, on both sides of it.
            var near=new Dictionary<(int X,int Z),double>(); var thin=new HashSet<(int X,int Z)>();
            foreach (var c in line.OrderBy(narrow.Contains)) for (int a=-Wide-1;a<=Wide+1;a++) for (int b=-Wide-1;b<=Wide+1;b++) if (Math.Sqrt(a*a+b*b) is var d && (X:c.X+a,Z:c.Z+b) is var e && d<=near.GetValueOrDefault(e,99)) { near[e]=d; if (narrow.Contains(c)) thin.Add(e); else thin.Remove(e); }
            // Through the gate and over the ditch in front of it the ground stays as it is.
            bool Through((int X,int Z) c) => gap.Any(p=>((c.X-p.X)*g.Out.Z,(c.Z-p.Z)*g.Out.X)==(0,0) && (c.X-p.X)*g.Out.X+(c.Z-p.Z)*g.Out.Z is >=-Walk-2 and <=Wide+1);
            var cells=new Dictionary<(int X,int Z),Cell2>();
            var bank=near.Where(p=>(on.Contains(p.Key) || inside.Contains(p.Key) && p.Value<=Walk+.3) && !thin.Contains(p.Key) && !Through(p.Key)).Select(p=>p.Key).ToArray();
            if (bank.Any(c=>at(c)==null)) return null; // Both kinds side by side, and the narrow one is beside something.
            // As high as it has to be against whoever stands outside, and then never more than one step up or down along the way.
            var top=bank.ToDictionary(c=>c,c=>High+Math.Max(at(c).Value,on.Contains(c) ? Eight(c).Where(o=>!inside.Contains(o)).Max(o=>at(o) ?? at(c).Value) : at(c).Value-1));
            var rise=new PriorityQueue<(int X,int Z),int>(top.Select(t=>(t.Key,-t.Value)));
            while (rise.TryDequeue(out var c,out int minus)) if (top[c]==-minus) foreach (var (dx,dz) in Four) if (top.TryGetValue((c.X+dx,c.Z+dz),out int o) && o<-minus-1) { top[(c.X+dx,c.Z+dz)]=-minus-1; rise.Enqueue((c.X+dx,c.Z+dz),minus+1); }
            // #524. Down to the ground where the narrow part begins. The trunks are longer there, and as high above whoever stands outside.
            var fall=new PriorityQueue<(int X,int Z),int>(); var most=new Dictionary<(int X,int Z),int>();
            foreach (var c in near.Where(p=>thin.Contains(p.Key) && (on.Contains(p.Key) || inside.Contains(p.Key) && p.Value<=Walk+.3)).Select(p=>p.Key)) if (at(c) is { } low) { most[c]=low; fall.Enqueue(c,low); }
            while (fall.TryDequeue(out var c,out int low)) if (most[c]==low) foreach (var (dx,dz) in Four) if ((X:c.X+dx,Z:c.Z+dz) is var o && top.ContainsKey(o) && most.GetValueOrDefault(o,int.MaxValue)>low+1) { most[o]=low+1; fall.Enqueue(o,low+1); }
            foreach (var c in bank) if (most.TryGetValue(c,out int m) && m<top[c]) top[c]=Math.Max(at(c).Value,m);
            if (bank.Any(c=>top[c]-at(c)>Heaviest)) return null;
            bool Free((int X,int Z) o) => !inside.Contains(o) && !on.Contains(o);
            int Above((int X,int Z) c) => High+Pales+Math.Max(at(c).Value,Eight(c).Where(o=>!inside.Contains(o)).Max(o=>at(o) ?? at(c).Value));
            foreach (var c in bank) cells[c]=on.Contains(c) ? new(Kind.Pale,at(c).Value,top[c],Math.Max(Pales,Above(c)-top[c])) : new(Kind.Walk,at(c).Value,top[c]);
            foreach (var c in line.Where(narrow.Contains)) cells[c]=new(Kind.Pale,at(c).Value,at(c).Value,High+Pales+Eight(c).Where(o=>Free(o) && (o.X==c.X || o.Z==c.Z || Free((o.X,c.Z)) && Free((c.X,o.Z)))).Select(o=>at(o) ?? at(c).Value).Append(at(c).Value).Max()-at(c).Value);
            if (cells.Values.Any(c=>c.Kind==Kind.Pale && c.Tall>Tallest)) return null;
            foreach (var c in gap) cells[c]=new(Kind.Gate,at(c).Value,at(c).Value);
            foreach (int k in new[] {-1,Gap}) { var c=line[((g.N+k)%many+many)%many]; cells[c]=cells[c] with {Kind=Kind.Post}; }
            // The ditch, not where the land falls away anyway or where something stands.
            foreach (var (c,d) in near) if (!thin.Contains(c) && !tight(c) && !on.Contains(c) && !inside.Contains(c) && d<=Wide+.3 && !Through(c) && !Eight(c).Any(Through) && at(c) is { } h && Eight(c).All(o=>at(o)!=null) && Math.Min(soft(c.X,c.Z),d>Wide-.5 ? 1 : Deep) is > 0 and var deep) cells[c]=new(Kind.Ditch,h,h-deep);
            Ramps(cells,inside,at,line,g.N);
            return new() {ground=at,soft=soft,Narrow=narrow,Line=line,Cells=cells,Gate=gap,Out=g.Out,Inside=inside};
        }

        // Where they go up: on both sides of the gate, and then every twenty blocks. A ramp has one step for each block of height.
        static void Ramps(Dictionary<(int X,int Z),Cell2> cells,HashSet<(int X,int Z)> inside,Func<(int X,int Z),int?> at,(int X,int Z)[] line,int gate)
        {
            const int each=20;
            int last=-each;
            for (int n=Gap+3;n<line.Length-3;n++)
            {
                if (n-last<each && n!=line.Length-4) continue;
                var c=line[(gate+n)%line.Length];
                foreach (var (dx,dz) in Four)
                {
                    // From the inner edge of the bank straight down to the ground.
                    int k=1; while (cells.TryGetValue((c.X+dx*k,c.Z+dz*k),out var w) && w.Kind==Kind.Walk) k++;
                    if (k==1 || !inside.Contains((c.X+dx*k,c.Z+dz*k))) continue;
                    int y=cells[(c.X+dx*(k-1),c.Z+dz*(k-1))].Level; var steps=new List<((int X,int Z) C,int Ground,int Level)>(); bool good=false;
                    for (int q=k;q<k+Heaviest+1;q++)
                    {
                        var s=(c.X+dx*q,c.Z+dz*q);
                        if (!inside.Contains(s) || cells.ContainsKey(s) || at(s) is not { } h) break;
                        if (h>=y-1) { good=h<=y+1; break; }
                        steps.Add((s,h,--y));
                    }
                    if (!good) continue;
                    foreach (var s in steps) cells[s.C]=new(Kind.Ramp,s.Ground,s.Level);
                    last=n;
                    break;
                }
            }
        }

        // One piece of work: what stands there, what has to be dug out and filled up, and where the builder stands before.
        internal sealed record Section(Piece[] Pieces,Cell[] Digs,Cell[] Fills,Cell Exit,string Way,bool Gate,Cell[] Walk)
        {
            // Its levels count from the ground where the builder stands before, or from the lowest trunk when that is lower.
            internal string Drawing => VillageSample.Plan.Draw(Gate ? WallGate : WallPiece,Pieces.Select(p=>p with {At=To(p.At)}).ToArray(),new[] {To(Exit)},To(Exit),way:Way);
            Cell Corner => new(Math.Min(Pieces.Min(p=>p.At.X),Exit.X),Math.Min(Pieces.Min(p=>p.At.Y),Exit.Y),Math.Min(Pieces.Min(p=>p.At.Z),Exit.Z));
            Cell To(Cell c) => new(c.X-Corner.X,c.Y-Corner.Y,c.Z-Corner.Z);
            internal (Plan Plan,int[] Ground) Draw()
            {
                var plan=VillageSample.Plan.Read(Drawing).Moved(Corner);
                return (plan,Digs.Select(c=>-Footholds.Number(plan,c)).Concat(Fills.Select(c=>Footholds.Number(plan,c))).ToArray());
            }
        }
        // First the ditch, then the bank row by row from there inwards, with the trunks on it as soon as their row is there. In any other order they shut themselves out of some of it.
        internal const int Ditch=-200; const int Early=-100, Corners=8;
        internal static readonly Func<Plan,Func<Piece,int>>[] Orders={p=>Rows(p,true),p=>Rows(p,false)};
        static Func<Piece,int> Rows(Plan plan,bool exact)
        {
            var ditch=plan.Pieces.Where(p=>p.Digs).Select(p=>(p.At.X,p.At.Z)).Distinct().ToArray();
            if (ditch.Length==0) return p=>p.Stage;
            var row=plan.Pieces.Select(p=>(p.At.X,p.At.Z)).Distinct().ToDictionary(c=>c,c=>ditch.Min(d=>Math.Sqrt((d.X-c.X)*(d.X-c.X)+(d.Z-c.Z)*(d.Z-c.Z))));
            // #861. Where the wall runs aslant, the earth under the trunks comes before what lies right behind it. Else nobody sees that place any more from down there.
            // For a few pieces that is wrong and whole rows are right, so they try both.
            // A block that they stand on for a moment lies in no row.
            return p=>p.Digs ? Ditch : !row.ContainsKey((p.At.X,p.At.Z)) ? 0 : p.Role=="earth" && exact ? (int)Math.Round(row[(p.At.X,p.At.Z)]*20) : p.Role=="earth" ? (int)Math.Round(row[(p.At.X,p.At.Z)])*20 : (int)Math.Round(row[(p.At.X,p.At.Z)])*20+10;
        }
        // How many blocks of earth it takes more than its ditch gives.
        internal static int Lacks(int[] ground) => ground.Count(n=>n<0)-ground.Count(n=>n>0);
        // The same with so much less earth. The trunks stay as high as they are. The way behind them is lower then, first at its inner edge.
        internal static int[] Lower(Plan bare,int[] ground,int less)
        {
            if (less<=0) return ground;
            var trunks=bare.Pieces.Select(p=>(p.At.X,p.At.Z)).ToHashSet();
            var ditch=ground.Where(n=>n>0).Select(n=>Footholds.Place(bare,-n)).Select(c=>(c.X,c.Z)).Distinct().DefaultIfEmpty((bare.Corner.X,bare.Corner.Z)).ToArray();
            var gone=ground.Where(n=>n<0).Select(n=>(N:n,At:Footholds.Place(bare,n))).Where(f=>!trunks.Contains((f.At.X,f.At.Z)))
                .OrderByDescending(f=>f.At.Y).ThenByDescending(f=>ditch.Min(d=>Math.Pow(d.X-f.At.X,2)+Math.Pow(d.Item2-f.At.Z,2))).ThenBy(f=>f.At.X).ThenBy(f=>f.At.Z).Take(less).Select(f=>f.N).ToHashSet();
            return ground.Where(n=>!gone.Contains(n)).ToArray();
        }
        // The order of work in which somebody can do all of it, or null. What nobody gets to at the bottom of the ditch stays: the bank is what keeps others out.
        // Rows: what comes first, in each way that they try. When none of them works, the place where they got stuck comes first, because the one beside it hid it. (#861)
        internal static (int[] Ground,int[] Order)? Rehearse(Plan bare,int[] ground,Func<Plan,Func<Piece,int>>[] rows,Func<Plan,Func<Piece,int>,(int[] Order,Piece Stuck)> build)
        {
            int digs=ground.Count(n=>n>0), way=0; // More than nothing means digging, as in Plan.Levelled.
            var early=new HashSet<Cell>();
            while (true)
            {
                var plan=bare.Levelled(ground);
                var rank=rows[way<rows.Length ? way : 0](plan);
                var (order,stuck)=build(plan,early.Count==0 ? rank : p=>!p.Digs && early.Contains(p.At) ? Early : rank(p));
                if (stuck==null) return (ground,order);
                bool Under(Cell c) => (c.X,c.Z)==(stuck.At.X,stuck.At.Z) && c.Y<=stuck.At.Y;
                if (!stuck.Digs)
                {
                    if (++way<rows.Length) continue;
                    if (way>=rows.Length+Corners || !early.Add(stuck.At)) return null;
                    early.UnionWith(plan.Pieces.Where(p=>!p.Digs && Under(p.At)).Select(p=>p.At));
                    continue;
                }
                int before=ground.Length;
                ground=ground.Where(n=>n<0 || !Under(Footholds.Place(bare,-n))).ToArray();
                if (ground.Length==before || ground.Count(n=>n>0)*4<digs*3) return null;
            }
        }
        const int Long=8;
        // The gate comes first, and then one piece after the other all around. Null when nobody can get to one of them.
        internal List<Section> Sections()
        {
            int many=Line.Length, gate=Array.IndexOf(Line,Gate[0]);
            (int X,int Z) Of(int n) => Line[(gate+n)%many];
            // With its posts, and the rest in pieces of about the same length.
            int first=-Posts, from=Gap+Posts, rest=many-Gap-2*Posts, parts=Math.Max(1,(int)Math.Round(rest/(double)Long));
            int Part(int n) => n>=many+first || n<from ? 0 : 1+(n-from)*parts/rest;
            var near=new Dictionary<(int X,int Z),(double Off,int N)>();
            for (int n=0;n<many;n++)
                for (int a=-Wide-2;a<=Wide+2;a++) for (int b=-Wide-2;b<=Wide+2;b++)
                    if ((Of(n).X+a,Of(n).Z+b) is var c && Cells.ContainsKey(c) && Math.Sqrt(a*a+b*b) is var d && (!near.TryGetValue(c,out var known) || d<known.Off-1e-6)) near[c]=(d,n);
            foreach (var c in Cells.Keys.Where(c=>!near.ContainsKey(c)).ToArray()) near[c]=near.Where(k=>k.Value.N>=0).OrderBy(k=>Math.Pow(k.Key.X-c.X,2)+Math.Pow(k.Key.Z-c.Z,2)).First().Value; // The foot of a long ramp.
            var piece=Cells.Keys.ToDictionary(c=>c,c=>Part(near[c].N));
            // The ramps beside the gate take earth, and in front of it there is no ditch. So the closest of the ditch belongs to it.
            int lacks=Cells.Where(c=>piece[c.Key]==0).Sum(c=>c.Value.Level-c.Value.Ground);
            foreach (var c in Cells.Where(c=>c.Value.Kind==Kind.Ditch && piece[c.Key]!=0).OrderBy(c=>Gate.Min(g=>Math.Pow(g.X-c.Key.X,2)+Math.Pow(g.Z-c.Key.Z,2))).ThenBy(c=>c.Key).Select(c=>c.Key))
            {
                if (lacks<=0) break;
                piece[c]=0;
                lacks-=Cells[c].Ground-Cells[c].Level;
            }
            // Behind a palisade without a bank they walk on the ground.
            IEnumerable<KeyValuePair<(int X,int Z),Cell2>> Beside(IEnumerable<(int X,int Z)> these) => these.Where(Narrow.Contains)
                .SelectMany(c=>Eight(c)).Distinct().Where(c=>Inside.Contains(c) && !Cells.ContainsKey(c) && ground(c)!=null).Select(c=>KeyValuePair.Create(c,new Cell2(Kind.Walk,ground(c).Value,ground(c).Value)));
            (double Off,int N) Place((int X,int Z) c) => near.TryGetValue(c,out var known) ? known : Eight(c).Where(near.ContainsKey).Select(e=>(Off:1.0,near[e].N)).First();
            var sections=new List<Section>();
            foreach (var part in Cells.GroupBy(c=>piece[c.Key]).OrderBy(g=>g.Key))
            {
                var pieces=new List<Piece>(); var digs=new List<Cell>(); var fills=new List<Cell>();
                foreach (var (c,w) in part.OrderBy(c=>near[c.Key].N).ThenBy(c=>c.Key))
                {
                    for (int y=w.Ground-1;y>=w.Level;y--) digs.Add(new(c.X,y,c.Z));
                    for (int y=w.Ground;y<w.Level;y++) fills.Add(new(c.X,y,c.Z));
                    if (w.Kind==Kind.Pale) for (int y=0;y<w.Tall+(w.Tall<Tallest ? near[c].N&1 : 0);y++) pieces.Add(new(new(c.X,w.Level+y,c.Z),"palisade"));
                    if (w.Kind==Kind.Post) for (int y=0;y<Math.Min(Tallest,w.Tall+1);y++) pieces.Add(new(new(c.X,w.Level+y,c.Z),"palisade"));
                    if (w.Kind==Kind.Gate) pieces.Add(new(new(c.X,w.Level,c.Z),"gate",Out.X!=0 ? "east" : "north"));
                }
                // Nobody has earth to spare. What the bank takes more than the ditch gives comes from its far side, and then out of its middle.
                for (int deep=Deep;deep<=Deepest;deep++)
                    foreach (var (c,w) in part.Where(c=>c.Value.Kind==Kind.Ditch).OrderBy(c=>near[c.Key].Off==2 ? 0 : 1).ThenBy(c=>near[c.Key].N).ThenBy(c=>c.Key))
                    {
                        if (digs.Count>=fills.Count) break;
                        if (w.Ground-w.Level<deep && deep<=soft(c.X,c.Z)) digs.Add(new(c.X,w.Ground-deep,c.Z));
                    }
                // Where even the trunks need more than that, some of them stand deeper and are longer instead.
                var stems=pieces.Where(p=>p.Role=="palisade").Select(p=>(p.At.X,p.At.Z)).ToHashSet();
                foreach (var c in fills.Where(c=>stems.Contains((c.X,c.Z)) && !fills.Contains(c with {Y=c.Y+1})).OrderByDescending(c=>c.Y).ToArray())
                {
                    if (fills.Count(f=>stems.Contains((f.X,f.Z)))<=digs.Count) break;
                    fills.Remove(c); pieces.Add(new(c,"palisade"));
                }
                // From the ground inside, as close as there is some.
                var middle=Of(part.Key==0 ? 0 : from+(int)((part.Key-.5)*rest/parts));
                int foot=pieces.Min(p=>p.At.Y);
                bool Level((int X,int Z) c,(int X,int Z) f) => new[] {(c.X+f.X,c.Z+f.Z),(c.X+2*f.X,c.Z+2*f.Z)}.All(o=>Inside.Contains(o) && !Cells.ContainsKey(o) && ground(o)==ground(c)); // As Plan.Front has it.
                // Not from above, unless all of the ground inside is higher there.
                (int X,int Z)[] From(int above) => Inside.Where(c=>!Cells.ContainsKey(c) && !Eight(c).Any(Cells.ContainsKey) && ground(c) is { } h && h<=foot+above && Four.Any(f=>Level(c,f)))
                    .OrderBy(c=>Math.Pow(c.X-middle.X,2)+Math.Pow(c.Z-middle.Z,2)).ThenBy(c=>c).Take(1).ToArray();
                if ((From(0) is { Length: >0 } low ? low : From(Tallest)) is not { Length: >0 } best) return null;
                var at=best[0];
                var off=Four.OrderBy(f=>-((at.X-middle.X)*f.X+(at.Z-middle.Z)*f.Z)).First(f=>Level(at,f));
                sections.Add(new(pieces.ToArray(),digs.ToArray(),fills.ToArray(),new(at.X,ground(at).Value,at.Z),off.X>0 ? "east" : off.X<0 ? "west" : off.Z>0 ? "south" : "north",part.Key==0,
                    // Where a guard goes along, right behind the trunks.
                    part.Where(c=>c.Value.Kind is Kind.Walk or Kind.Gate).Concat(Beside(part.Select(c=>c.Key))).GroupBy(c=>Place(c.Key).N).OrderBy(g=>g.Key).Select(g=>g.OrderBy(c=>Place(c.Key).Off).ThenBy(c=>c.Key).First()).Select(c=>new Cell(c.Key.X,c.Value.Level,c.Key.Z)).ToArray()));
            }
            return sections;
        }
        Func<(int X,int Z),int?> ground; Func<int,int,int> soft;

        internal ((int X,int Z) From,int Height,(int X,int Z) To,int There)? Hole; // Where the last check got in.
        // Whether somebody who climbs up so much at once gets from far away to a place inside. With the gate open everybody does.
        internal bool Keeps((int X,int Z) middle,int reach,Func<int,int,int?> level,bool open,int climbs=1)
        {
            int? High((int X,int Z) c) => Cells.TryGetValue(c,out var w) ? w.Kind switch { Kind.Pale or Kind.Post=>w.Level+w.Tall, Kind.Gate=>open ? w.Level : w.Level+Ringwork.High+Pales, // Nobody jumps over a fence gate.
                _=>w.Level } : level(c.X,c.Z);
            var seen=new HashSet<(int X,int Z)>(); var todo=new Queue<(int X,int Z)>();
            for (int n=-reach;n<=reach;n++) foreach (var c in new[] {(middle.X+n,middle.Z-reach),(middle.X+n,middle.Z+reach),(middle.X-reach,middle.Z+n),(middle.X+reach,middle.Z+n)}) if (High(c)!=null && seen.Add(c)) todo.Enqueue(c);
            while (todo.TryDequeue(out var c)) foreach (var o in Eight(c))
            {
                if (Math.Max(Math.Abs(o.X-middle.X),Math.Abs(o.Z-middle.Z))>reach || seen.Contains(o) || High(o) is not { } h || h-High(c)>climbs) continue;
                if (o.X!=c.X && o.Z!=c.Z && !(High((o.X,c.Z)) is { } a && a-High(c)<=climbs && High((c.X,o.Z)) is { } b && b-High(c)<=climbs)) continue; // Nobody gets through between two corners.
                if (Inside.Contains(o)) { Hole=(c,High(c).Value,o,h); return false; }
                seen.Add(o); todo.Enqueue(o);
            }
            return true;
        }

        // All columns that somebody can get to from the middle without crossing these. Null when the line is open somewhere.
        internal static HashSet<(int X,int Z)> Within(IReadOnlySet<(int X,int Z)> line,(int X,int Z) middle,int reach)
        {
            if (line.Count==0 || line.Contains(middle)) return null;
            var all=Flood(new[] {middle},c=>!line.Contains(c) && Math.Abs(c.X-middle.X)<=reach && Math.Abs(c.Z-middle.Z)<=reach);
            return all.Any(c=>Math.Abs(c.X-middle.X)==reach || Math.Abs(c.Z-middle.Z)==reach) ? null : all;
        }

        static HashSet<(int X,int Z)> Flood(IEnumerable<(int X,int Z)> from,Func<(int X,int Z),bool> may)
        {
            var seen=from.ToHashSet(); var todo=new Queue<(int X,int Z)>(seen);
            while (todo.TryDequeue(out var c)) foreach (var (dx,dz) in Four) if (may((c.X+dx,c.Z+dz)) && seen.Add((c.X+dx,c.Z+dz))) todo.Enqueue((c.X+dx,c.Z+dz));
            return seen;
        }
        static (int X,int Z)[] Hull(IEnumerable<(int X,int Z)> points)
        {
            var all=points.Distinct().OrderBy(p=>p.X).ThenBy(p=>p.Z).ToArray();
            if (all.Length<3) return all;
            static long Side((int X,int Z) a,(int X,int Z) b,(int X,int Z) c) => (long)(b.X-a.X)*(c.Z-a.Z)-(long)(b.Z-a.Z)*(c.X-a.X);
            List<(int X,int Z)> Half(IEnumerable<(int X,int Z)> way) { var h=new List<(int X,int Z)>(); foreach (var p in way) { while (h.Count>1 && Side(h[^2],h[^1],p)<=0) h.RemoveAt(h.Count-1); h.Add(p); } h.RemoveAt(h.Count-1); return h; }
            return Half(all).Concat(Half(all.Reverse())).ToArray();
        }
        // How far it is to this shape, and nothing within it.
        static double Off((int X,int Z)[] hull,(int X,int Z) c)
        {
            double best=double.MaxValue; bool within=hull.Length>2;
            for (int n=0;n<hull.Length;n++)
            {
                var (a,b)=(hull[n],hull[(n+1)%hull.Length]);
                double dx=b.X-a.X, dz=b.Z-a.Z, long2=dx*dx+dz*dz, t=long2==0 ? 0 : Math.Clamp(((c.X-a.X)*dx+(c.Z-a.Z)*dz)/long2,0,1);
                best=Math.Min(best,Math.Sqrt(Math.Pow(c.X-a.X-t*dx,2)+Math.Pow(c.Z-a.Z-t*dz,2)));
                if (dx*(c.Z-a.Z)-dz*(c.X-a.X)<0) within=false;
            }
            return within ? 0 : best;
        }
    }
}
