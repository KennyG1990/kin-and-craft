using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #540. Lays the pieces of a kit along a closed line, over hills and through water. It only thinks. Nothing here knows the game.
    // The line is the outer wall, and goes from one column to any of the eight around it. A full wall with a walk on top stands where the line is straight
    // and its whole width is free. Everywhere else the wall is one block wide, and guards walk on the ground behind it.
    internal static class Ramparts
    {
        internal const int Deepest=3; // So many blocks of water, because a builder stands dry and reaches no deeper.
        const int Fill=5, Buried=4; // How far a wall goes down to the ground under its foot, and how deep its foot may lie in a hill.
        const int Jump=4; // From so far somebody jumps onto the wall when the ground is high enough there.
        const int Gates=16; // So many places for the gate are tried.
        const double Dam=120; // What a block of wall costs that stands in the water instead of a grate.
        const int Apart=22; // From one tower to the next.
        const int Over=3; // So much higher than the ground right outside a narrow wall is.
        internal const int Tallest=8; // As many blocks as a narrow wall has at most, from the ground inside.
        const double Thin=2.4, Hut=.6; // What a block of narrow wall costs, and how much more a stub does. A piece of full wall costs one, and its ends three.
        const int Near=12; // Behind a turn, two stretches with so many narrow columns between them could still be in each other's way.
        const int Shut=3; // A piece that shuts guards out from behind a narrow wall is not farther away from there.
        const int Row=8; // So many columns of a narrow wall are one piece of work.

        // One piece at its place, or some columns of narrow wall, and then there is no piece. Walk is how high feet are at the lower one of its ends. Parts are the blocks that it adds, with what
        // carries it down to the ground. A block that two of them share belongs to the one that is built first. Feet says for every column how high somebody stood there before, and Water how much water is above that.
        internal sealed record Section(Kit.Piece Piece,int Quarters,bool Flip,Cell At,int Walk,Put[] Parts,IReadOnlyDictionary<(int X,int Z),(int Stand,int Water)> Feet)
        {
            internal bool Narrow => Piece==null;
            internal string Name => Piece?.M.Name ?? "narrow";
            internal string Kind => Piece?.Kind ?? "narrow";
            internal Module M => Piece.M.Turned(Quarters,Flip);
            internal string Way => Narrow ? "" : $"{Quarters}{(Flip ? "~" : "")}"; // As Module.In reads it.
            internal Placed Placed => new(M,At.X,At.Y,At.Z);
            internal (int X,int Z)[] Line {get;init;} // Its columns of the line, in order.
            internal Cell[] Guard {get;init;} // Where a guard goes: along the walk, or on the ground behind a narrow wall.
            internal bool Down {get;init;} // Whether somebody gets from there to the ground.
            internal int Turn {get;init;} // What has a lower number comes first. Behind a brook, nobody gets to the wall before there is a walk over the water.
            internal Cell? Foot {get;init;} // Where the steps begin. Whoever builds it goes there first, and is not shut in behind it.
            internal bool Up {get;init;} // Whether somebody gets from the ground to this piece when its turn comes.
            // What has to come first for somebody who builds it: the ledge above the water, then what stands in the water or fills a hollow, from the inside
            // to the outside, and then everything else from the bottom up. Where the ground inside is too low to
            // get up onto the inner rows, all of them grow together. A short piece goes up row by row from the outer face, or nobody gets to that face.
            internal int Rank(Cell c,string role) => Narrow ? 0 : role=="ledge" ? -99 : c.Y<At.Y ? -40-(Level ? 0 : Math.Clamp(Across(c),-9,30)) : Piece.Ahead<=3 && Piece.Back==0 && (!Piece.Closes || Piece.Kind=="stub") && !Upper(c) ? Piece.Kind=="stub" && c.Y>=Walk ? 900 : 20+Across(c)*20+c.Y-At.Y : Piece.Kind is "end" or "stub" && Across(c)<0 ? -20+c.Y-At.Y : 0;
            // Whether somebody builds it from the walk, and not from the ground inside. Where the wall is full below, and in
            // every tower, the floor of the walk comes from the walk of the neighbour too. Stairs are the first thing that people build, and have no neighbour yet.
            internal bool Full {get;init;}
            internal bool Level {get;init;} // Whether what fills the hollow below it goes up level by level, and not row by row.
            internal bool Climbs {get;init;} // Whether it has its own steps from the bottom up.
            bool Alone => Piece.Closes && (Climbs || Piece.Kind!="end"); // Then somebody builds all of it from the ground.
            internal bool Upper(Cell c) => !Narrow && !Alone && c.Y>=(Full ? -1 : 0)+(Piece.Rise==0 ? Walk : At.Y+Levels[Math.Clamp(Off(c.X,c.Z).Along,0,Levels.Length-1)]);
            internal int[] Levels {get;init;} // How high the walk is over the foot, block by block along the line.
            int Across(Cell c) => Off(c.X,c.Z).Across;
            // How far this column is along the line from the start of the piece, and how far inside of the line.
            internal (int Along,int Across) Off(int x,int z)
            {
                var from=To(Piece,Quarters,Flip,0,0);
                var (dx,dz)=(x-At.X-from.X,z-At.Z-from.Z); var (a,b)=(Step[Quarters],Step[(Quarters+1)&3]);
                return (dx*a.X+dz*a.Z,dx*b.X+dz*b.Z);
            }
        }
        // The whole wall. The gate comes first, and then one piece after the other with the village on the right hand.
        internal sealed record Ring(Kit Kit,Section[] Sections,(int X,int Z)[] Line,HashSet<(int X,int Z)> Inside)
        {
            internal int First {get;init;}
            // Below a cliff no wall helps against somebody who leaps down over it. These are the columns where that can happen.
            internal (int X,int Z)[] Cliffs {get;init;}=Array.Empty<(int,int)>();
            internal IEnumerable<(int X,int Z)> Narrow => Sections.Where(s=>s.Narrow).SelectMany(s=>s.Line);
            // The order to build in: first the way up beside the gate, and then around the village. Every full stretch begins with its own way up, because the upper half of a piece comes from the walk of the one beside it.
            internal IEnumerable<Section> Order => Around.OrderBy(s=>s.Turn);
            IEnumerable<Section> Around { get
            {
                int many=Sections.Length; Section At(int n) => Sections[((n%many)+many)%many];
                bool Joined(int n) => !At(n).Narrow && !At(n+1).Narrow && At(n).Line[^1]==At(n+1).Line[0];
                int from=First; while (from>First-many && Joined(from-1)) from--;
                if (from==First-many)
                {
                    // A full wall all around. The last gap is a straight piece, because nobody gets to every block of a corner between two walls.
                    int gap=1; while (gap<many && At(First-gap).Kind!="straight") gap++;
                    if (gap==many) gap=1;
                    for (int k=First;k<First+many-gap;k++) yield return At(k);
                    for (int k=First-1;k>=First-gap;k--) yield return At(k);
                    yield break;
                }
                for (int n=from;n<from+many;)
                {
                    int to=n; while (to+1<from+many && Joined(to)) to++;
                    int up=n<=First && First<=to ? First : Enumerable.Range(n,to-n+1).Where(k=>At(k).Up).DefaultIfEmpty(n).First();
                    for (int k=up;k<=to;k++) yield return At(k);
                    for (int k=up-1;k>=n;k--) yield return At(k);
                    n=to+1;
                }
            } }
        }

        static readonly (int X,int Z)[] Step={(1,0),(0,1),(-1,0),(0,-1)};
        static readonly (int X,int Z)[] Eight={(1,0),(1,1),(0,1),(-1,1),(-1,0),(-1,-1),(0,-1),(1,-1)};
        // Where the column of a piece is that lies so far along the line and so far inside of it, in the turned module.
        static Cell To(Kit.Piece p,int quarters,bool flip,int along,int across) => p.M.To(new(flip ? p.M.Wide-1-along : along,0,p.Row+across),quarters,flip);

        // What one column of a piece asks of the ground. Most is as high as the ground may be there, over the foot of the wall.
        readonly record struct Spot(int Along,int Across,string Foot,int Most,bool Level);
        // How high somebody stands on the lowest part of a gate that is outside of the line or on it.
        static int Eaves(Kit.Piece p) => p.M.Parts.Where(q=>q.At.Z<=p.Row).GroupBy(q=>(q.At.X,q.At.Z)).Min(g=>g.Max(q=>q.At.Y)+1);
        sealed record Option(Kit.Piece Piece,bool Flip,Spot[] Spots,(int Along,int Across,int Most)[] Around,(int Along,int Across)[] Before,(int Along,int Across,int Feet)[] Steps,int[] Levels,bool Full,int First,int Shelf)
        {
            internal int Rise => Flip ? -Piece.Rise : Piece.Rise;
            // Shelf: as high somebody stands on the sloping foot outside of it, and gets from there onto a narrow wall beside it.
            internal bool Begins => Piece.Kind=="end" && Flip; // The walk begins there, and does not end.
            internal int Long => Piece.Ahead+Piece.Back;
            internal int Id {get;init;} // Its place in the list of all of them.
            // Each of them is only there once, so nobody has to compare what is in it.
            public bool Equals(Option other) => ReferenceEquals(this,other);
            public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Kit,Option[]> known=new();
        static readonly HashSet<string> stands=new() {"palisade","stone","wall","post","cobble","earth","logs","boards","grate","stairs","chimney","rock"};

        static Option Measure(Kit.Piece p,bool flip,Shared shared)
        {
            var m=p.M; var parts=m.Parts.SelectMany(q=>q.Takes(shared.Roles[q.Role]).Select(c=>(c,q))).ToDictionary(t=>t.c,t=>t.q); bool bare=p.Kind=="narrow-gate";
            Fill In(Cell c) => !m.Ground.Contains((c.X,c.Z)) ? new(false,float.NaN) : parts.TryGetValue(c,out var q) ? shared.Roles[q.Role].In : new(true,float.NaN);
            // Where somebody gets to who stands on the walk.
            var treads=bare ? new() : OnFoot.Walk(In,Array.Empty<(Cell,string)>(),p.On,(0,0,m.Wide-1,m.Deep-1)).Everywhere().Keys.GroupBy(c=>(c.X,c.Z)).ToDictionary(g=>g.Key,g=>g.Min(c=>c.Y));
            bool Wall(int x,int z) => p.Outside(x,z) || p.Kind=="corner-in" && (x==p.Ahead && z<=p.Row || z==p.Row && x<=p.Ahead) || p.Kind!="corner-in" && (z==p.Row || p.Turns && x==p.Ahead);
            // How high the walk is there. Somebody can climb onto the wall beside it, or stand under it, and that does not count.
            int low=bare ? m.High-1 : p.On.Y, high=low+p.Rise;
            var walks=treads.Where(t=>!Wall(t.Key.X,t.Key.Z) && t.Value>=low && t.Value<=high).ToArray();
            // The lowest place of the walk that somebody gets to who jumps from there. The parapet is one block higher at least.
            int Low(int x,int z) => walks.Where(t=>Math.Abs(t.Key.X-x)+Math.Abs(t.Key.Z-z)<=Jump+1).Select(t=>t.Value).DefaultIfEmpty(Walk(x,z)).Min();
            int Walk(int x,int z) => walks.Length==0 ? low : walks.OrderBy(t=>Math.Abs(t.Key.X-x)+Math.Abs(t.Key.Z-z)).ThenBy(t=>t.Value).First().Value;
            (int,int) At(int x,int z) => (flip ? m.Wide-1-x : x,z-p.Row);
            var spots=new List<Spot>();
            foreach (var (x,z) in m.Ground.OrderBy(g=>g.X).ThenBy(g=>g.Z))
            {
                string foot=parts.TryGetValue(new(x,0,z),out var part) && stands.Contains(part.Role) ? part.Role : null;
                int most=bare ? 0 : p.Outside(x,z) ? Low(x,z)-2 : Wall(x,z) ? Low(x,z)-1 : treads.TryGetValue((x,z),out int t) ? t : Walk(x,z);
                var (along,across)=At(x,z);
                spots.Add(new(along,across,foot,most,m.Needs.GetValueOrDefault((x,z))=='l'));
            }
            // Nobody gets onto the wall from a knoll in front of it. From right beside it somebody also gets up two blocks, with something to stand on.
            var around=(from x in Enumerable.Range(-Jump,m.Wide+2*Jump) from z in Enumerable.Range(-Jump,m.Deep+2*Jump) where !m.Ground.Contains((x,z))
                let off=(from dx in Enumerable.Range(-Jump,2*Jump+1) from dz in Enumerable.Range(-Jump,2*Jump+1) where Math.Abs(dx)+Math.Abs(dz)<=Jump && m.Ground.Contains((x+dx,z+dz)) select Math.Max(Math.Abs(dx),Math.Abs(dz))).DefaultIfEmpty(99).Min()
                where off<99 let a=At(x,z) select (a.Item1,a.Item2,Low(x,z)-(off==1 ? 2 : 1))).ToArray();
            var before=m.Needs.Where(n=>n.Value=='l' && !m.Ground.Contains(n.Key)).Select(n=>At(n.Key.X,n.Key.Z)).ToArray();
            // Where somebody steps from the ground onto the stairs.
            var steps=treads.SelectMany(t=>new[] {(t.Key.X+1,t.Key.Z),(t.Key.X-1,t.Key.Z),(t.Key.X,t.Key.Z+1)}.Where(n=>(!m.Ground.Contains(n) || !treads.ContainsKey(n)) && !p.Outside(n.Item1,n.Item2) && n.Item2>p.Row &&
                (p.Kind=="end" ? n.Item1>=0 : n.Item1>=0 && n.Item1<m.Wide) && !Enumerable.Range(t.Value-1,3).Append(0).Any(y=>parts.ContainsKey(new(n.Item1,y,n.Item2)))).Select(n=>(At(n.Item1,n.Item2).Item1,At(n.Item1,n.Item2).Item2,t.Value))).ToArray();
            if (p.Kind is not ("stairs" or "end" or "stub") && !steps.Any(s=>s.Item3<=1)) steps=Array.Empty<(int,int,int)>(); // A bank of earth is a way up everywhere.
            bool full=!steps.Any(s=>s.Item3<=1) && (p.Kind is "tower" or "corner-tower" or "lookout" or "gate" || p.Kind!="stairs" && !p.Closes && walks.Where(t=>t.Key.Z>p.Row && t.Key.Z<=p.Row+2).All(t=>parts.ContainsKey(new(t.Key.X,t.Value-2,t.Key.Z))));
            int shelf=m.Ground.Where(g=>p.Outside(g.X,g.Z)).Select(g=>Enumerable.Range(0,low).FirstOrDefault(y=>!parts.ContainsKey(new(g.X,y,g.Z)),0)).DefaultIfEmpty(0).Max();
            return new(p,flip,spots.ToArray(),around,before,steps,Enumerable.Range(0,p.Ahead+1).Select(n=>Walk(flip ? m.Wide-1-n : n,p.Row)).ToArray(),full,bare ? 0 : flip && !p.Closes ? high : low,shelf);
        }

        // Where something goes that a wall needs now and then. It can move a little along the line, or stay away for a price.
        sealed record Wish(int At,int From,int Until,string[] Kinds,double Without);
        // Walk is None while the wall is narrow. Down says whether somebody gets down from this stretch of the walk.
        const int None=int.MinValue;
        readonly record struct Key(int Walk,int K,bool Down);
        readonly record struct Node(double Cost,int T,Key From,Option By,bool Thin,int Walk=None); // Walk: how high it is where that piece begins.

        // The line is what Ringwork found, column by column, or only its corners, with runs along x, along z or slanting between them. It goes around the village in either direction.
        // Ground says where somebody stands in a column, on the bed where there is water, and how many blocks of water are above that. Null is for a place where nothing can be built. Tight is
        // for one that only takes a narrow wall, such as below the crown of a tree or over a mine. Gate is where people want to go in and out. The same seed gives the same wall.
        internal static Ring Lay(Kit kit,Shared shared,IReadOnlyList<(int X,int Z)> corners,Func<int,int,(int Stand,int Water)?> ground,(int X,int Z) gate,int seed,out string why,Func<int,int,bool> tight=null)
        {
            var line=Columns(corners,out why);
            if (line==null) return null;
            Option[] all; lock (known) all=known.GetValue(kit,k=>k.Pieces.SelectMany(p=>p.Turns ? new[] {Measure(p,false,shared)} : new[] {Measure(p,false,shared),Measure(p,true,shared)}).Select((o,n)=>o with {Id=n}).ToArray());
            var land=new Dictionary<(int,int),(int Stand,int Water)?>(); var close=new Dictionary<(int,int),bool>();
            (int Stand,int Water)? Ground(int x,int z) => land.TryGetValue((x,z),out var g) ? g : land[(x,z)]=ground(x,z);
            bool Tight(int x,int z) => tight!=null && (close.TryGetValue((x,z),out bool c) ? c : close[(x,z)]=tight(x,z));
            int many=line.Length; var inside=Within(line.ToHashSet());
            // The gate can be anywhere on a straight run, as close as possible to where people want it. A narrow one only comes where no gatehouse is close.
            var away=Away(line,inside,Ground);
            string last="there is no level place for a gate"; int tries=0, far=0; var tried=new List<int>();
            double Off(int n) => Math.Abs(line[n].X-gate.X)+Math.Abs(line[n].Z-gate.Z);
            foreach (var (start,small) in Enumerable.Range(0,many).SelectMany(n=>new[] {(n,false),(n,true)}).OrderBy(s=>Off(s.n)+(s.Item2 ? Beside : 0)).ThenBy(s=>s.n))
                foreach (var g in small ? all.Where(o=>o.Piece.Kind=="narrow-gate" && !o.Flip).OrderByDescending(o=>o.Piece.M.Deep) : Shuffled(all.Where(o=>o.Piece.Kind=="gate" && !o.Flip),seed+start).AsEnumerable())
                {
                    if (tries>=Gates) { why=last; return null; }
                    if (tried.Any(o=>Math.Abs(o-start) is var off && Math.Min(off,many-off)<4)) continue; // What fails here fails right beside it too.
                    int begin=(start-g.Long/2+many)%many;
                    if (Ground(line[start].X,line[start].Z) is not { } at || at.Water>0) continue;
                    var lay=new Laying(kit,all,inside,line,begin,Ground,Tight,seed);
                    if (lay.Straight(0)<g.Long+(small ? 0 : 1)) continue;
                    if (away.Count>0 && !g.Before.Concat(g.Spots.Where(p=>p.Level).Select(p=>(p.Along,p.Across))).Any(b=>b.Item2<0 && away.Contains(lay.Column(0,b.Item1,b.Item2)))) { last="nobody gets away from there"; continue; }
                    foreach (int up in small ? new[] {0} : new[] {0,-1,1})
                    {
                        int walk=at.Stand+up+g.First;
                        if (double.IsNaN(lay.Fits(g,0,walk,out string no))) { last=tries==0 ? $"there is no level place for a gate: {no}" : last; continue; }
                        tries++;
                        // Two pieces that need the same ground, such as in a sharp turn, or one that cuts off the way of a guard: one of them stays away, and it begins again.
                        bool built=false;
                        for (int again=0;again<12 && !built && !lay.Hopeless;again++)
                        {
                            if (lay.Find(g,walk) is not { } found) { if (lay.Reached>far) { far=lay.Reached; last=lay.Stopped; } break; }
                            if (lay.Clash(found)) continue;
                            if (Wrong(new(kit,Put(kit,shared,found,lay,Ground),line,inside) {Cliffs=found.Where(f=>f.O==null && lay.Below(f.T)).Select(f=>lay.Line(f.T)).ToArray()},Ground,out string wrong) is { } ring) { why=null; return ring; }
                            (far,last,built)=(many+1,wrong,true);
                        }
                        if (lay.Hopeless) last=lay.Stopped;
                        tried.Add(start);
                        break;
                    }
                }
            why=last;
            return null;
        }
        // The pieces with steps that do not lead from the walk to the ground.
        internal static IEnumerable<string> Stuck(Kit kit,Shared shared) => kit.Pieces.Where(p=>p.Kind is "stairs" or "stub").Select(p=>Measure(p,false,shared)).Where(o=>!o.Steps.Any(s=>s.Feet<=1)).Select(o=>$"nobody gets down from {o.Piece.M.Name}")
            .Concat(kit.Of("end").Any(p=>Measure(p,false,shared).Steps.Any(s=>s.Feet<=1)) ? Array.Empty<string>() : new[] {"no end has steps to the ground"});

        // Where somebody outside gets to on foot who comes from far away.
        static HashSet<(int X,int Z)> Away((int X,int Z)[] line,HashSet<(int X,int Z)> inside,Func<int,int,(int Stand,int Water)?> ground)
        {
            int west=line.Min(c=>c.X)-Jump-2, east=line.Max(c=>c.X)+Jump+2, north=line.Min(c=>c.Z)-Jump-2, south=line.Max(c=>c.Z)+Jump+2;
            var wall=line.ToHashSet(); var seen=new HashSet<(int X,int Z)>(); var todo=new Queue<(int X,int Z)>();
            void Go(int x,int z) { if (x>=west && x<=east && z>=north && z<=south && !wall.Contains((x,z)) && !inside.Contains((x,z)) && ground(x,z) is {Water: 0} && seen.Add((x,z))) todo.Enqueue((x,z)); }
            for (int x=west;x<=east;x++) { Go(x,north); Go(x,south); }
            for (int z=north;z<=south;z++) { Go(west,z); Go(east,z); }
            while (todo.TryDequeue(out var c)) foreach (var (dx,dz) in Step) if (ground(c.X+dx,c.Z+dz) is { } g && Math.Abs(g.Stand-ground(c.X,c.Z).Value.Stand)<=1) Go(c.X+dx,c.Z+dz);
            return seen;
        }
        const int Beside=12; // So much farther away a gatehouse may be than a narrow gate.

        // A wall that dams a brook is no good, and one that nobody gets onto from the side of the gate neither. Null for such a wall.
        static Ring Wrong(Ring ring,Func<int,int,(int Stand,int Water)?> ground,out string why)
        {
            why=null;
            var line=ring.Line; int many=line.Length, gate=Array.IndexOf(line,Along(ring.Sections[0]));
            bool Wet(int n) => ground(line[(n+many)%many].X,line[(n+many)%many].Z) is {Water: >0};
            var open=ring.Sections.SelectMany(s=>s.Parts).Where(p=>p.Role=="grate").Select(p=>(p.At.X,p.At.Z)).ToHashSet();
            for (int n=0;n<many;n++)
            {
                if (!Wet(n) || Wet(n-1)) continue;
                int wide=0, free=0; for (int k=n;Wet(k) && wide<many;k++,wide++) if (open.Contains(line[k%many])) free++;
                if (free*2<wide) { why=$"the wall would dam the water at {line[n].X},{line[n].Z}"; return null; }
            }
            // Work begins at the closest way up that somebody gets to with dry feet. A wall that is narrow everywhere has none, and needs none.
            int on=0, back=0; while (on<many && !Wet(gate+on)) on++; while (back<many && !Wet(gate-back)) back++;
            int far=int.MaxValue, first=0;
            for (int n=0;n<ring.Sections.Length;n++)
                if (ring.Sections[n].Down && (Array.IndexOf(line,ring.Sections[n].Line[0])-gate+many)%many is var off && (off<on || many-off<back) && Math.Min(off,many-off)<far) (far,first)=(Math.Min(off,many-off),n);
            if (far==int.MaxValue && !ring.Sections[0].Narrow && ring.Sections[0].Kind=="gate") { why="there is no place for stairs on the side of the water where the gate is"; return null; }
            return Shared(ring with {First=first},ground);
        }
        // Two pieces of full wall share the column where they meet. It belongs to the one that is built first, or something would hang in the air there.
        static Ring Shared(Ring ring,Func<int,int,(int Stand,int Water)?> ground)
        {
            var taken=new HashSet<Cell>(); var own=new Dictionary<Section,Put[]>(ReferenceEqualityComparer.Instance);
            foreach (var s in ring.Order) { own[s]=s.Parts.Where(p=>!taken.Contains(p.At)).ToArray(); foreach (var p in s.Parts) taken.Add(p.At); }
            var whose=new Dictionary<Cell,Section>(); foreach (var (s,parts) in own) foreach (var p in parts) whose[p.At]=s;
            // Nobody gets up onto a row that is two blocks higher than the ground beside it. So that row must not come before the ones behind it.
            bool Low(Section s)
            {
                if (s.Narrow || s.Piece.Water) return false;
                var fill=own[s].Where(p=>p.At.Y<s.At.Y).Select(p=>(p.At.X,p.At.Z)).ToHashSet(); var front=fill.Where(c=>s.Off(c.X,c.Z).Across==0).ToHashSet(); var todo=new Queue<(int X,int Z)>(front);
                if (front.Count==0 || fill.Any(c=>s.Feet[c].Water>0)) return false;
                while (todo.TryDequeue(out var c)) foreach (var (dx,dz) in Step)
                {
                    var o=(X:c.X+dx,Z:c.Z+dz);
                    if (fill.Contains(o)) { if (front.Add(o)) todo.Enqueue(o); }
                    else if (ring.Inside.Contains(o) && ground(o.X,o.Z) is {Water: 0} g && Math.Abs(g.Stand-s.At.Y)<=1 && !Enumerable.Range(g.Stand,2).Any(y=>whose.TryGetValue(new(o.X,y,o.Z),out var other) && !ReferenceEquals(other,s))) return false;
                }
                return true;
            }
            return ring with {Sections=ring.Sections.Select(s=>s with {Parts=own[s],Level=Low(s)}).ToArray()};
        }
        // Where a piece begins on the line.
        static (int X,int Z) Along(Section s) { var from=To(s.Piece,s.Quarters,s.Flip,0,0); return (s.At.X+from.X,s.At.Z+from.Z); }

        static T[] Shuffled<T>(IEnumerable<T> some,int seed) { var all=some.ToArray(); var dice=new Random(seed); for (int n=all.Length-1;n>0;n--) { int k=dice.Next(n+1); (all[n],all[k])=(all[k],all[n]); } return all; }

        // All columns of the line, clockwise, so that the village is on the right hand.
        static (int X,int Z)[] Columns(IReadOnlyList<(int X,int Z)> given,out string why)
        {
            why=null;
            var all=new List<(int X,int Z)>(); var cells=new HashSet<(int,int)>(); long area=0;
            for (int n=0;n<given.Count;n++)
            {
                var (a,b)=(given[n],given[(n+1)%given.Count]); int dx=b.X-a.X, dz=b.Z-a.Z;
                area+=(long)a.X*b.Z-(long)b.X*a.Z;
                if (dx!=0 && dz!=0 && Math.Abs(dx)!=Math.Abs(dz)) { why=$"the line goes askew from {a.X},{a.Z} to {b.X},{b.Z}"; return null; }
                for (var c=a;c!=b;c=(c.X+Math.Sign(dx),c.Z+Math.Sign(dz))) { if (!cells.Add(c)) { why=$"the line meets itself at {c.X},{c.Z}"; return null; } all.Add(c); }
            }
            if (all.Count<12 || area==0) { why="the line goes around nothing"; return null; }
            if (area<0) all.Reverse(); // With z to the south, clockwise is more than nothing.
            return all.ToArray();
        }

        // All columns that the line goes around, without its own.
        static HashSet<(int X,int Z)> Within(HashSet<(int X,int Z)> line)
        {
            int west=line.Min(c=>c.X)-1, east=line.Max(c=>c.X)+1, north=line.Min(c=>c.Z)-1, south=line.Max(c=>c.Z)+1;
            var seen=new HashSet<(int X,int Z)> {(west,north)}; var todo=new Queue<(int X,int Z)>(seen);
            while (todo.TryDequeue(out var c)) foreach (var (x,z) in Step) if ((X:c.X+x,Z:c.Z+z) is var n && n.X>=west && n.X<=east && n.Z>=north && n.Z<=south && !line.Contains(n) && seen.Add(n)) todo.Enqueue(n);
            return (from x in Enumerable.Range(west,east-west+1) from z in Enumerable.Range(north,south-north+1) where !seen.Contains((x,z)) && !line.Contains((x,z)) select (x,z)).ToHashSet();
        }

        // Finds the cheapest row of pieces from the gate all around and back to it. At every column of the line the wall is either narrow, or full with its walk at some height.
        sealed class Laying
        {
            readonly Kit kit; readonly Option[] all; readonly HashSet<(int X,int Z)> inside,on; readonly (int X,int Z)[] line; readonly Func<int,int,(int Stand,int Water)?> ground; readonly Func<int,int,bool> tight;
            readonly int start,many,seed; readonly int[] ways,straight; // Counted from the start: which of the eight ways the line goes on, and for how many steps.
            readonly Dictionary<(int,int,int),double> known=new(); readonly HashSet<(Option,int)> banned=new();
            internal int Reached; internal string Stopped=""; internal bool Hopeless;
            internal Laying(Kit kit,Option[] all,HashSet<(int X,int Z)> inside,(int X,int Z)[] line,int start,Func<int,int,(int Stand,int Water)?> ground,Func<int,int,bool> tight,int seed)
            {
                this.kit=kit; this.all=all; this.inside=inside; this.line=line; this.start=start; this.ground=ground; this.tight=tight; this.seed=seed; many=line.Length; on=line.ToHashSet(); limits=new Limit?[all.Length*many];
                (west,north)=(line.Min(c=>c.X)-Margin,line.Min(c=>c.Z)-Margin); wide=line.Max(c=>c.X)+Margin-west+1; places=new Place[wide*(line.Max(c=>c.Z)+Margin-north+1)];
                ways=Enumerable.Range(0,many).Select(t=>Array.IndexOf(Eight,(Line(t+1).X-Line(t).X,Line(t+1).Z-Line(t).Z))).ToArray();
                straight=Enumerable.Range(0,many).Select(t=>{ int k=1; while (k<many && ways[(t+k)%many]==ways[t]) k++; return k; }).ToArray();
            }
            internal (int X,int Z) Line(int t) => line[((start+t)%many+many)%many];
            internal int At(int t) => (t%many+many)%many;
            internal int Stand(int t) => ground(Line(t).X,Line(t).Z) is { } g ? g.Stand : 0;
            internal int Heads(int t) => ways[(t%many+many)%many]; // In eighths of a turn.
            internal int Way(int t) => Heads(t)/2; // In quarters. Only a wall one block wide goes askew.
            // How many steps the line goes straight on from there, along x or z.
            internal int Straight(int t) => (Heads(t)&1)!=0 ? 0 : straight[t%many];
            internal (int X,int Z) Column(int t,int along,int across) { var c=Line(t); var (a,b)=(Step[Way(t)],Step[(Way(t)+1)&3]); return (c.X+a.X*along+b.X*across,c.Z+a.Z*along+b.Z*across); }

            // What is known about a column of the land. It is asked for only once.
            struct Place { internal bool Known,Any,Tight,In,On; internal int Stand,Water; }
            const int Margin=24;
            readonly Place[] places; readonly int west,north,wide;
            ref Place Look(int x,int z)
            {
                ref var p=ref places[(x-west)+wide*(z-north)];
                if (!p.Known)
                {
                    var g=ground(x,z); p.Known=true; p.Any=g!=null; (p.Stand,p.Water)=g ?? default; p.Tight=tight(x,z); p.In=inside.Contains((x,z)); p.On=on.Contains((x,z));
                }
                return ref p;
            }

            // How high the foot of this piece can be when it begins here, and why not lower or higher. When there is no such height at all, Low is more than High.
            readonly record struct Limit(int Low,int High,string Below,string Above);
            readonly Limit?[] limits;
            Limit Limits(Option o,int t)
            {
                int low=int.MinValue/2, high=int.MaxValue/2; string below=null, above=null;
                void Low(int foot,string why) { if (foot>low) (low,below)=(foot,why); }
                void High(int foot,string why) { if (foot<high) (high,above)=(foot,why); }
                Limit Never(string why) => new(1,0,why,why);
                var at=Line(t); var (a,b)=(Step[Way(t)],Step[(Way(t)+1)&3]); bool bare=o.Piece.Kind=="narrow-gate";
                foreach (var s in o.Spots)
                {
                    int x=at.X+a.X*s.Along+b.X*s.Across, z=at.Z+a.Z*s.Along+b.Z*s.Across; ref var g=ref Look(x,z);
                    if (!g.Any || g.Tight && !(bare && s.Across==0)) return Never($"nothing can be built at {x},{z}");
                    // The rest of the piece lies on its own side of the line, and not on another part of the line.
                    if (!o.Piece.Turns && (s.Across>0 ? !g.In : s.Across<0 && (g.On || g.In))) return Never($"the line comes back at {x},{z}");
                    if (g.Stand-s.Most>low) Low(g.Stand-s.Most,$"the hill is too high at {x},{z}");
                    if (s.Level)
                    {
                        if (g.Water>0) return Never($"there is water in the way at {x},{z}");
                        Low(g.Stand,$"the ground is not level at {x},{z}"); High(g.Stand+1,$"the ground is not level at {x},{z}");
                    }
                    if (g.Water>0)
                    {
                        Low(g.Stand+g.Water,$"the water is too high at {x},{z}");
                        if (s.Foot!=null) High(g.Stand+Deepest,$"the water is too deep at {x},{z}");
                        if (o.Piece.Water) High(g.Stand+g.Water,$"the water is too low at {x},{z}");
                    }
                    if (s.Foot!=null && g.Stand+Fill<high) High(g.Stand+Fill,$"the ground is too low at {x},{z}");
                }
                foreach (var (along,across,most) in o.Around)
                {
                    int x=at.X+a.X*along+b.X*across, z=at.Z+a.Z*along+b.Z*across; ref var g=ref Look(x,z);
                    if (g.Any && !g.In && !g.On && g.Stand+g.Water-most>low) Low(g.Stand+g.Water-most,$"somebody gets onto the wall from {x},{z}");
                }
                foreach (var (along,across) in o.Before)
                {
                    var c=Column(t,along,across); string no=$"nobody gets to the gate over {c.X},{c.Z}";
                    if (ground(c.X,c.Z) is not {Water: 0} g || o.Before.Contains((along,across-Math.Sign(across))) && Column(t,along,across-Math.Sign(across)) is var e && ground(e.X,e.Z) is { } h && Math.Abs(h.Stand-g.Stand)>1) return Never(no);
                    // Right in front of doors that are all that the gate has, it cannot go up: whoever stands there has the beam over the head.
                    Low(g.Stand-(o.Piece.M.Deep==1 && Math.Abs(across)==1 ? 0 : 1),no); High(g.Stand+1,no);
                }
                // Where the wall is narrow again and turns at once, nobody would get behind it any more.
                if (o.Piece.Closes)
                {
                    HashSet<(int,int)> own=null;
                    foreach (int u in Enumerable.Range(2,Near-1).SelectMany(k=>new[] {t-k,t+o.Long+k}).Where(u=>o.Piece.Kind!="end" || (o.Begins ? u<t : u>t)))
                        if (Line(u) is var c && (own??=o.Spots.Where(s=>s.Across>0).SelectMany(s=>Column(t,s.Along,s.Across) is var e ? Eight.Select(d=>(e.X+d.X,e.Z+d.Z)).Append(e) : null).ToHashSet()).Contains(c)) return Never($"nobody would get behind the wall at {c.X},{c.Z}");
                }
                return new(low,high,below,above);
            }

            // What this piece costs when it begins here with its walk at this height. Not a number when it cannot be there.
            internal double Fits(Option o,int t,int walk,out string why)
            {
                int foot=walk-o.First; var limit=limits[o.Id*many+t%many]??=Limits(o,t);
                why=foot<limit.Low ? limit.Below : foot>limit.High ? limit.Above : null;
                if (why!=null) return double.NaN;
                if (!known.TryGetValue((o.Id,t,walk),out double cost)) known[(o.Id,t,walk)]=cost=Count(o,t,walk);
                if (double.IsNaN(cost)) why=o.Piece.Water ? "there is no water" : "nobody gets onto the stairs";
                return cost;
            }
            double Count(Option o,int t,int walk)
            {
                int foot=walk-o.First, wet=0; double cost=0; var at=Line(t); var (a,b)=(Step[Way(t)],Step[(Way(t)+1)&3]);
                foreach (var s in o.Spots)
                {
                    if (s.Foot==null) continue;
                    ref var g=ref Look(at.X+a.X*s.Along+b.X*s.Across,at.Z+a.Z*s.Along+b.Z*s.Across); int up=g.Stand-foot;
                    if (g.Water>0) { if (s.Foot=="grate") wet++; else cost+=o.Piece.Water ? .5 : Dam; } // Nobody dams a brook with a wall, but its bank is never quite straight.
                    if (up>Buried) cost+=(up-Buried)*2;
                    cost+=up<0 ? -up*.12 : up*.07;
                }
                return o.Piece.Water && wet==0 || o.Piece.Kind is "stairs" or "stub" && !Down(o,t,walk) ? double.NaN : cost;
            }
            // Where somebody stands on the ground right behind this column of the line.
            internal IEnumerable<Cell> Behind((int X,int Z) c) => Step.Select(s=>(X:c.X+s.X,Z:c.Z+s.Z)).Where(o=>inside.Contains(o) && ground(o.X,o.Z) is {Water: 0}).Select(o=>new Cell(o.X,ground(o.X,o.Z).Value.Stand,o.Z));
            // Whether somebody gets from the walk of this piece to the ground inside.
            internal bool Down(Option o,int t,int walk) => o.Steps.Length>0 && Landings(o,t,walk).Any();
            IEnumerable<(int X,int Z)> Landings(Option o,int t,int walk) => o.Steps.Where(s=>Column(t,s.Along,s.Across) is var c && inside.Contains(c) && ground(c.X,c.Z) is {Water: 0} g && Math.Abs(g.Stand-(walk-o.First)-s.Feet)<=1).Select(s=>Column(t,s.Along,s.Across));

            // How many blocks a narrow wall has in this column: three more than the ground right outside, and at least two more than where somebody jumps from. More than nothing at all when it cannot stand there.
            readonly Dictionary<int,(int Tall,string Why)> thin=new(); readonly HashSet<int> below=new();
            internal bool Below(int t) => below.Contains(At(t));
            internal int Tall(int t,out string why)
            {
                if (!thin.TryGetValue(t%many,out var k)) thin[t%many]=k=Count(t);
                why=k.Why;
                return k.Tall;
            }
            (int,string) Count(int t)
            {
                var c=Line(t);
                if (ground(c.X,c.Z) is not {Water: 0} g) return (0,$"nothing can be built at {c.X},{c.Z}");
                bool Out((int X,int Z) o) => !inside.Contains(o) && !on.Contains(o);
                int top=g.Stand+Over; var from=c;
                for (int a=-Jump+1;a<Jump;a++) for (int b=-Jump+1;b<Jump;b++)
                {
                    var o=(X:c.X+a,Z:c.Z+b);
                    if (Math.Abs(a)+Math.Abs(b)>=Jump || !Out(o) || ground(o.X,o.Z) is not { } h) continue;
                    bool beside=Math.Abs(a)<=1 && Math.Abs(b)<=1 && (a==0 || b==0 || Out((o.X,c.Z)) || Out((c.X,o.Z)));
                    int need=h.Stand+h.Water+(beside ? Over : 2);
                    if (!beside && need-g.Stand>Tallest) below.Add(At(t)); // A cliff.
                    else if (need>top) (top,from)=(need,o);
                }
                return top-g.Stand>Tallest ? (0,$"somebody gets over a narrow wall at {c.X},{c.Z} from {from.X},{from.Z}, which is {ground(from.X,from.Z).Value.Stand-g.Stand} higher") : (top-g.Stand,null);
            }

            // Towers every so many blocks, stairs on both sides of the gate and then now and then, one lookout at least, and a small door far from the gate.
            Wish[] Wishes(int from)
            {
                var wishes=new List<Wish>(); var dice=new Random(seed);
                var runs=new List<(int From,int To)>(); for (int t=from;t<many;) { int k=Math.Max(1,Straight(t)); if (Straight(t)>0) runs.Add((t,Math.Min(many,t+k))); t+=k; }
                var towers=new List<int>();
                foreach (var (a,b) in runs)
                {
                    int parts=(int)Math.Round((b-a)/(double)Apart);
                    for (int n=1;n<parts;n++) towers.Add(a+(b-a)*n/parts);
                }
                // A short ring has a lookout too, on the longest run that is not the one of the gate.
                if (towers.Count==0 && runs.Skip(1).SkipLast(1).OrderByDescending(r=>r.To-r.From).FirstOrDefault() is var longest && longest.To-longest.From>=16) towers.Add((longest.From+longest.To)/2);
                // A side between two slants has no towers on its corners. So it gets one in the middle.
                foreach (var (a,b) in runs) if (b-a>=16 && a>from && b<many && ((Heads(a-1)|Heads(b))&1)!=0 && !towers.Any(t=>t>=a && t<=b)) towers.Add((a+b)/2);
                int look=towers.Count==0 ? -1 : towers.OrderBy(t=>Math.Abs(t-many/2)).First();
                foreach (int t in towers) wishes.Add(new(t,t-6,t+6,t==look || dice.Next(3)==0 ? new[] {"lookout","tower"} : new[] {"tower","lookout"},t==look ? 30 : 15));
                int each=Math.Max(24,many/Math.Max(2,(int)Math.Round(many/34.0)));
                // Whoever comes in through the gate gets up there without going through water.
                int dry=from, home=many; while (dry<many && ground(Line(dry).X,Line(dry).Z) is {Water: 0}) dry++; while (home>dry && ground(Line(home-1).X,Line(home-1).Z) is {Water: 0}) home--;
                var stairs=all.Where(o=>o.Piece.Kind=="stairs").Min(o=>o.Long);
                // Where the wall is narrow for long, a stub shows that there are guards.
                int slim=0; for (int t=from;t<many;t++) { slim=Fair(t) ? 0 : slim+1; if (slim>=Apart*2/3) { wishes.Add(new(t,t-Apart/3,t+Apart/3,new[] {"stub"},Hut+14)); slim=0; } }
                wishes.Add(new(from+3,from,Math.Min(from+26,dry-stairs),new[] {"stairs"},90));
                for (int t=from+each;t<many-10;t+=each) wishes.Add(new(t,t-10,t+10,new[] {"stairs"},25));
                wishes.Add(new(many-6,Math.Max(home,many-24),many,new[] {"stairs"},dry-stairs<from ? 90 : 25));
                int small=many/2+dice.Next(-many/8,many/8+1);
                wishes.Add(new(small,small-16,small+16,new[] {"postern"},12));
                return wishes.OrderBy(w=>w.At).ToArray();
            }

            double Dice(int t,int n) => new Random(unchecked(seed*31+t*7919+n*104729)).NextDouble()*.4;

            // Whether a full wall could go on there: the line is straight, and its whole width is free.
            bool Fair(int t) => Straight(t)>0 && Enumerable.Range(-1,kit.Lane+3).All(a=>Column(t,0,a) is var c && ground(c.X,c.Z)!=null && !tight(c.X,c.Z));

            // The pieces from the gate on, each with where it begins and how high its walk is there. No piece stands for a column of narrow wall.
            internal List<(int T,int Walk,Option O)> Find(Option gate,int walk)
            {
                Reached=0; bool small=gate.Piece.Kind=="narrow-gate";
                int from=gate.Long+(small ? 1 : 0); var wishes=Wishes(from); var gateway=new Key(small ? None : walk,0,false);
                var fillers=all.Where(o=>o.Piece.Kind is "up1" or "up2" or "brook" or "river").Concat(all.Where(o=>o.Piece.Kind=="straight" && !o.Flip).GroupBy(o=>o.Piece.Ahead).Select(g=>g.First())).ToArray();
                var corners=all.Select((o,n)=>(o,n)).Where(o=>o.o.Piece.Turns).ToArray(); var ends=all.Where(o=>o.Piece.Kind=="end").ToArray(); var stubs=all.Where(o=>o.Piece.Kind=="stub").ToArray();
                var best=new Dictionary<Key,Node>[many+1];
                void Reach(int t,Key key,Node node)
                {
                    var at=best[t]??=new();
                    if (!at.TryGetValue(key,out var old) || node.Cost<old.Cost-1e-9) at[key]=node;
                }
                // Whether a stretch that begins here stands on the ground of the one before it, such as behind a sharp turn.
                bool Meets(Node n,int t,Option o)
                {
                    while (n.T>=0 && n.By==null) n=best[n.T][n.From];
                    var (a,b)=n.T<0 ? (gate,0) : (n.By,n.T);
                    return t-b-a.Long<=Near && a.Spots.SelectMany(s=>Column(b,s.Along,s.Across) is var c ? Eight.Select(d=>(c.X+d.X,c.Z+d.Z)).Append(c) : null).ToHashSet() is var other && o.Spots.Any(s=>other.Contains(Column(t,s.Along,s.Across))); // Between them, somebody still has to get to the wall.
                }
                Reach(from,gateway,new(0,-1,default,null,false));
                for (int t=from;t<many;t++)
                {
                    if (best[t]==null) continue;
                    if (t>Reached) (Reached,Stopped)=(t,"");
                    int on=Straight(t), way=Heads(t);
                    for (int k=0;k<=wishes.Length;k++)
                        foreach (var (key,node) in best[t].Where(n=>n.Key.K==k).OrderBy(n=>n.Key.Walk).ThenBy(n=>n.Key.Down).ToArray())
                        {
                            int w=key.Walk, w0=w; bool wish=k<wishes.Length && t>=wishes[k].From && t<=wishes[k].Until;
                            // Without this one.
                            if (k<wishes.Length && t>=wishes[k].From) Reach(t,key with {K=k+1},new(node.Cost+wishes[k].Without,t,key,null,false));
                            void Try(Option o,int w,int next,double price)
                            {
                                bool closes=o.Piece.Closes, begins=o.Begins; int end=t+o.Long+(closes && !begins ? 1 : 0);
                                if (end>many || on<o.Piece.Ahead+(closes && !begins || o.Piece.Turns ? 0 : 1) || banned.Contains((o,t))) return;
                                if (o.Piece.Turns)
                                {
                                    int bend=t+o.Piece.Ahead, turn=(Heads(bend)-way+8)&7;
                                    if (on!=o.Piece.Ahead || turn!=(o.Piece.Kind=="corner-in" ? 6 : 2) || Straight(bend)<=o.Piece.Back) return;
                                }
                                double cost=Fits(o,t,w,out string why);
                                if (double.IsNaN(cost)) { if (t==Reached && Stopped=="" && o.Piece.Kind is not ("brook" or "river")) Stopped=why; return; }
                                if (closes && w0==None && Meets(node,t,o)) return;
                                bool down=key.Down || o.Steps.Length>0 && Down(o,t,w);
                                if (o.Piece.Kind=="end" && !begins && !down) return; // Nobody would get down from there.
                                // An end with steps is as good as stairs.
                                if (next==k && wish && wishes[k].Kinds[0]=="stairs" && o.Piece.Kind=="end" && Down(o,t,w)) next=k+1;
                                Reach(end,closes && !begins ? new(None,next,false) : new(w+o.Rise,next,down),new(node.Cost+cost+price+1+Math.Abs(o.Rise)*1.5+(o.Long==1 ? 2 : 0),t,key,o,false,w));
                            }
                            if (w==None)
                            {
                                if (Tall(t,out string no) is > 0 and var tall) Reach(t+1,key,new(node.Cost+Thin+(tall-Over)*.4,t,key,null,true));
                                else if (t==Reached && Stopped=="") Stopped=no;
                                if (on<2 || ground(Line(t).X,Line(t).Z) is not { } here) continue;
                                // The walk begins at any height that suits the ground.
                                for (int up=-2;up<=2;up++)
                                {
                                    foreach (var o in ends) if (o.Begins) Try(o,here.Stand+up+o.First,k,2);
                                    foreach (var o in stubs) Try(o,here.Stand+up+o.First,wish && wishes[k].Kinds[0] is "stub" or "tower" or "lookout" ? k+1 : k,Hut+(o.Long+1)*Thin+3*Dice(t,o.Long+(o.Flip ? 7 : 0))-.2*o.Long);
                                }
                                continue;
                            }
                            foreach (var o in fillers) Try(o,w,k,0);
                            foreach (var o in ends) if (!o.Begins) Try(o,w,k,2);
                            foreach (var (o,n) in corners) Try(o,w,k,(o.Piece.Kind=="corner-out" ? 8 : 0)+Dice(t,n));
                            if (wish)
                                foreach (var (o,n) in all.Select((o,n)=>(o,n)).Where(o=>!o.o.Piece.Closes && wishes[k].Kinds.Contains(o.o.Piece.Kind)))
                                    Try(o,w,k+1,Math.Abs(t+o.Long/2-wishes[k].At)*.15+Array.IndexOf(wishes[k].Kinds,o.Piece.Kind)*6+Dice(t,n));
                        }
                }
                if (best[many]==null) { Stopped=$"the wall does not get on at {Line(Reached).X},{Line(Reached).Z}{(string.IsNullOrEmpty(Stopped) ? "" : ": "+Stopped)}"; return null; }
                // Back at the gate, and at its height.
                for (int k=0;k<wishes.Length;k++)
                    foreach (var (key,node) in best[many].Where(n=>n.Key.K==k).ToArray()) Reach(many,key with {K=k+1},new(node.Cost+wishes[k].Without,many,key,null,false));
                var home=best[many].Where(n=>n.Key.Walk==gateway.Walk && n.Key.K==wishes.Length).OrderBy(n=>n.Value.Cost).ThenBy(n=>n.Key.Down).ToArray();
                if (home.Length==0) { Stopped="the wall comes back to its gate at another height"; Reached=many; return null; }
                var found=new List<(int T,int Walk,Option O)>();
                for (var n=home[0].Value;n.T>=0;n=best[n.T][n.From]) if (n.By!=null || n.Thin) found.Add((n.T,n.Walk,n.By));
                found.Add((0,walk,gate)); found.Reverse();
                Vary(found);
                return found;
            }

            // When each column or piece can be built, and which pieces have a way up by then.
            readonly Dictionary<int,int> turns=new(); readonly Dictionary<int,(int X,int Z)> ups=new();
            internal int Turn(int t) => turns.GetValueOrDefault(t);
            internal (int X,int Z)? Up(int t) => ups.TryGetValue(t,out var c) ? c : null;
            // Whether the walk goes on from the one to the other.
            static bool Joined(Option a,Option b) => a!=null && b!=null && (!a.Piece.Closes || a.Begins) && (!b.Piece.Closes || b.Piece.Kind=="end" && !b.Begins);
            // Two pieces cannot stand on the same ground, except where the walk goes on from the one to the other. And guards have to get everywhere. The piece that is easier to do without stays away from there.
            internal bool Clash(List<(int T,int Walk,Option O)> found)
            {
                var taken=new Dictionary<(int X,int Z),int>();
                for (int n=0;n<found.Count;n++)
                {
                    var (t,_,o)=found[n];
                    if (o==null) continue;
                    foreach (var s in o.Spots)
                    {
                        var c=Column(t,s.Along,s.Across);
                        if (taken.TryGetValue(c,out int other) && other!=n && !(other==n-1 && Joined(found[other].O,o) || n==found.Count-1 && other==0 && Joined(o,found[0].O))) { var (a,b)=(found[other],found[n]); if (other==0 || Need(b.O)<=Need(a.O)) Ban(b,a); else Ban(a,b); return true; }
                        taken[c]=n;
                    }
                }
                // Beside a sloping foot the narrow wall has to be higher, and where it cannot be, that piece stays away.
                var slim=found.Where(f=>f.O==null).Select(f=>At(f.T)).ToHashSet();
                bool small=found[0].O.Piece.Kind=="narrow-gate"; int lintel=found[0].Walk-found[0].O.First+Eaves(found[0].O.Piece); // So high somebody stands on the lowest part of the roof of a narrow gate.
                foreach (var (t,walk,o) in found.Where(f=>f.O?.Shelf>0)) for (int a=-Jump;a<=o.Long+Jump;a++)
                    if (At(t+a) is var u && walk-o.First+o.Shelf+2 is var need && (slim.Contains(u) && need-Stand(u)>Tallest || small && u<=found[0].O.Long && need>lintel)) { if (t==0) { Hopeless=true; Stopped=$"somebody gets onto the narrow wall beside the gate from its sloping foot"; } banned.Add((o,t)); return true; }
                // Over the ground, from behind the gate, and over the walk of every stretch that has a way up. A brook only has a way over it on the wall.
                var home=new Dictionary<(int X,int Z),int>(); turns.Clear(); ups.Clear(); int turn=0; var todo=new Queue<(int X,int Z)>();
                // Nobody builds over a mine, but people walk there. So a place without ground is as high as the one before it.
                var guess=new Dictionary<(int X,int Z),int>();
                bool Dry((int X,int Z) c,int stand) => inside.Contains(c) && (ground(c.X,c.Z) is { } g ? g.Water==0 && Math.Abs(g.Stand-stand)<=1 : guess.TryAdd(c,stand) || guess[c]==stand);
                void Flood((int X,int Z) from)
                {
                    if (!taken.ContainsKey(from) && home.TryAdd(from,turn)) todo.Enqueue(from);
                    while (todo.TryDequeue(out var c)) foreach (var (dx,dz) in Step) if ((X:c.X+dx,Z:c.Z+dz) is var o && Dry(o,ground(c.X,c.Z)?.Stand ?? guess.GetValueOrDefault(c)) && !taken.ContainsKey(o) && home.TryAdd(o,turn)) todo.Enqueue(o);
                }
                // The last step can also be on the ground of the piece itself, or right beside it.
                (int X,int Z)[] Around((int X,int Z) c) => ground(c.X,c.Z) is {Water: 0} g ? Step.Select(d=>(X:c.X+d.X,Z:c.Z+d.Z)).Where(o=>Dry(o,g.Stand)).Append(c).ToArray() : Array.Empty<(int,int)>();
                var gate=found[0].O;
                foreach (var c in gate.Before.Concat(gate.Spots.Where(p=>p.Level).Select(p=>(p.Along,p.Across))).Where(p=>p.Item2>0).Select(p=>Column(0,p.Item1,p.Item2)).SelectMany(Around)) Flood(c);
                var walks=new List<List<(int T,int Walk,Option O)>>();
                for (int n=0;n<found.Count;n++)
                    if (found[n].O==null || found[n].O.Piece.Kind=="narrow-gate") continue;
                    else if (n>0 && Joined(found[n-1].O,found[n].O)) walks[^1].Add(found[n]);
                    else walks.Add(new() {found[n]});
                if (walks.Count>1 && Joined(found[^1].O,found[0].O)) { walks[0].AddRange(walks[^1]); walks.RemoveAt(walks.Count-1); } // At the gate.
                for (bool more=true;more;)
                {
                    more=false;
                    foreach (var w in walks.ToArray())
                    {
                        var ends=w.Where(f=>f.O.Steps.Length>0).Select(f=>(f.T,Ends: Landings(f.O,f.T,f.Walk).ToArray())).ToArray(); var there=ends.Where(e=>e.Ends.Any(c=>Around(c).Any(home.ContainsKey))).ToArray();
                        if (there.Length==0) continue;
                        turn++;
                        foreach (var e in there) ups[e.T]=e.Ends.First(c=>Around(c).Any(home.ContainsKey));
                        foreach (var f in w) turns[f.T]=2*turn;
                        foreach (var c in ends.SelectMany(e=>e.Ends).SelectMany(Around)) Flood(c);
                        walks.Remove(w); more=true;
                    }
                }
                foreach (var w in walks)
                {
                    if (w.Any(f=>f.T==0)) { Hopeless=true; Stopped="nobody gets up onto the wall from the ground behind the gate"; return true; }
                    if (w.Where(f=>!banned.Contains((f.O,f.T))).OrderBy(f=>f.O.Begins ? -1 : Need(f.O)).ThenBy(f=>f.T).FirstOrDefault() is {O: not null} one) { Ban(one); return true; }
                }
                // Behind a narrow wall they walk on the ground, or on the piece beside it.
                foreach (var (t,_,_) in found.Where(f=>f.O==null))
                {
                    var c=Line(t); var near=Eight.Select(d=>(X:c.X+d.X,Z:c.Z+d.Z)).Where(inside.Contains).Select(o=>home.TryGetValue(o,out int k) ? 2*k+1 : taken.TryGetValue(o,out int n) ? turns.GetValueOrDefault(found[n].T)+1 : int.MaxValue).DefaultIfEmpty(int.MaxValue).Min();
                    if (near==int.MaxValue)
                    {
                        // Something full stands in the way, or nothing helps.
                        var way=Enumerable.Range(-Shut,2*Shut+1).SelectMany(a=>Enumerable.Range(-Shut,2*Shut+1).Select(b=>(c.X+a,c.Z+b))).Where(taken.ContainsKey).Select(o=>found[taken[o]]).Where(f=>f.T>0 && !banned.Contains((f.O,f.T))).OrderBy(f=>Need(f.O)).ThenBy(f=>f.T).FirstOrDefault();
                        if (way.O!=null) { Ban(way); return true; }
                        thin[At(t)]=(0,$"no guard gets behind {c.X},{c.Z}"); return true;
                    }
                    turns[t]=near;
                }
                return false;
                // The same goes for whatever is like it, and for all of that where it would stand on the ground of the other one.
                void Ban((int T,int Walk,Option O) f,(int T,int Walk,Option O) stays=default)
                {
                    foreach (var o in all) if (Need(o)==Need(f.O) && o.Begins==f.O.Begins) banned.Add((o,f.T));
                    if (stays.O==null) return;
                    var there=stays.O.Spots.Select(s=>Column(stays.T,s.Along,s.Across)).ToHashSet();
                    for (int t=Math.Max(1,f.T-Near);t<=f.T+Near;t++) foreach (var o in all)
                        if (Need(o)==Need(f.O) && o.Begins==f.O.Begins && (t+o.Long<stays.T || t>stays.T+stays.O.Long) && Straight(t)>0 && o.Spots.Any(s=>there.Contains(Column(t,s.Along,s.Across)))) banned.Add((o,t));
                }
                static int Need(Option o) => o.Piece.Kind switch {"gate" or "narrow-gate"=>9,"stub"=>0,"tower" or "lookout"=>1,"end"=>2,"corner-tower"=>3,"stairs"=>4,_=>5};
            }

            // Pieces of one length take turns, so that no two of them side by side are the same.
            void Vary(List<(int T,int Walk,Option O)> found)
            {
                var dice=new Random(seed^540);
                for (int n=0;n<found.Count;n++)
                {
                    var (t,walk,o)=found[n];
                    if (o==null || o.Piece.Kind!="straight") continue;
                    var others=Shuffled(all.Where(a=>a.Piece.Kind=="straight" && a.Piece.Ahead==o.Piece.Ahead && !double.IsNaN(Fits(a,t,walk,out _))),dice.Next());
                    Module before=n>0 ? found[n-1].O?.Piece.M : null, after=n+1<found.Count && found[n+1].O is { } next && next.Piece.Kind!="straight" ? next.Piece.M : null;
                    found[n]=(t,walk,others.FirstOrDefault(a=>a.Piece.M!=before && a.Piece.M!=after) ?? others.FirstOrDefault(a=>n==0 || a!=found[n-1].O) ?? o);
                }
            }
        }

        // From the pieces to their blocks.
        static Section[] Put(Kit kit,Shared shared,List<(int T,int Walk,Option O)> found,Laying lay,Func<int,int,(int Stand,int Water)?> ground)
        {
            var sections=new List<Section>();
            var rows=kit.Of("brook","river").SelectMany(p=>p.M.Below.Where(q=>q.Role=="ledge").Select(q=>q.At.Z-p.Row)).Distinct().OrderBy(r=>r).ToArray();
            // Beside a sloping foot the narrow wall has to be higher.
            var shelves=new Dictionary<int,int>();
            foreach (var (t,walk,o) in found.Where(f=>f.O?.Shelf>0)) for (int a=-Jump;a<=o.Long+Jump;a++) shelves[lay.At(t+a)]=Math.Max(shelves.GetValueOrDefault(lay.At(t+a)),walk-o.First+o.Shelf+2);
            for (int n=0;n<found.Count;n++)
            {
                var (t,walk,o)=found[n];
                if (o==null)
                {
                    // As many columns as somebody builds in one go, and about as many in every piece of this stretch.
                    int all=1; while (n+all<found.Count && found[n+all].O==null) all++;
                    int some=(int)Math.Ceiling(all/Math.Ceiling(all/(double)Row));
                    sections.Add(Slim(kit,lay,ground,t,some,c=>Math.Min(Tallest+lay.Stand(c),shelves.GetValueOrDefault(c))));
                    n+=some-1;
                    continue;
                }
                var p=o.Piece; int way=lay.Way(t), foot=walk-o.First; var m=p.M.Turned(way,o.Flip); var parts=new List<Put>(); var feet=new Dictionary<(int X,int Z),(int Stand,int Water)>(); var taken=new HashSet<Cell>();
                var from=To(p,way,o.Flip,0,0); var here=lay.Line(t); var at=new Cell(here.X-from.X,foot,here.Z-from.Z);
                foreach (var g in m.Ground) if (ground(g.X+at.X,g.Z+at.Z) is { } l) feet[(g.X+at.X,g.Z+at.Z)]=l;
                void Add(Put q) { if (q.Takes(shared.Roles[q.Role]).All(c=>!taken.Contains(c))) { parts.Add(q); foreach (var c in q.Takes(shared.Roles[q.Role])) taken.Add(c); } }
                var base_=m.Parts.Where(q=>q.At.Y==0 && stands.Contains(q.Role)).ToDictionary(q=>(q.At.X+at.X,q.At.Z+at.Z),q=>q);
                // Down to the ground, or to the bed.
                foreach (var ((x,z),q) in base_)
                    for (int y=feet[(x,z)].Stand;y<foot;y++)
                        Add(new(new(x,y,z),q.Role switch {"grate" or "post" or "palisade" or "earth" or "stone"=>q.Role,"logs"=>kit.Foot=="palisade" ? "post" : kit.Foot,_=>kit.Foot},"",q.Role=="stone" ? q.Look : ""));
                foreach (var q in m.Below) if (new Cell(q.At.X+at.X,q.At.Y+at.Y,q.At.Z+at.Z) is var c && (q.Role!="ledge" || c.Y>=feet[(c.X,c.Z)].Stand)) Add(q with {At=c});
                // Where the water is wider than its grate, the ledge goes on behind the next piece until it comes to the bank.
                if (!p.Water && p.Back==0)
                    foreach (int row in rows) for (int a=0;a<=p.Ahead;a++)
                        if (lay.Column(t,a,row) is var c && !base_.ContainsKey(c) && ground(c.X,c.Z) is {Water: >0} l && new Cell(c.X,l.Stand+l.Water-1,c.Z) is var top && !taken.Contains(top)) { feet[c]=l; Add(new(top,"ledge")); }
                // A hollow in the way through a gate gets a sill, on which somebody can stand while they build.
                foreach (var g in m.Needs.Where(g=>g.Value=='l' && m.Ground.Contains(g.Key)).Select(g=>(X:g.Key.X+at.X,Z:g.Key.Z+at.Z))) if (feet[g].Stand==foot-1) Add(kit.Foot=="palisade" ? new(new(g.X,foot-1,g.Z),"logs",Dir.All[(way+1)%4]) : new(new(g.X,foot-1,g.Z),kit.Foot,"","base"));
                // What would lie in the hill stays away.
                foreach (var q in m.Parts.OrderBy(q=>q.At.Y)) if (new Cell(q.At.X+at.X,q.At.Y+at.Y,q.At.Z+at.Z) is var c && c.Y>=feet[(c.X,c.Z)].Stand) Add(q with {At=c});
                var line=Enumerable.Range(t,o.Long+1).Select(lay.Line).ToArray();
                sections.Add(new(p,way,o.Flip,at,Math.Min(walk,walk+o.Rise),parts.ToArray(),feet) {Levels=o.Levels,Full=o.Full,Climbs=o.Steps.Any(s=>s.Feet<=1),Line=line,Down=lay.Down(o,t,walk),Up=lay.Up(t)!=null,Foot=o.Steps.Any(s=>s.Feet<=1) && lay.Up(t) is { } up ? new Cell(up.X,ground(up.X,up.Z).Value.Stand,up.Z) : null,Turn=lay.Turn(t),
                    Guard=p.Kind=="narrow-gate" ? line.SelectMany(c=>lay.Behind(c)).Distinct().ToArray() : m.Ports.SelectMany(q=>q.Cells).DefaultIfEmpty(p.M.To(p.On,way,o.Flip)).Select(c=>new Cell(c.X+at.X,c.Y+at.Y,c.Z+at.Z)).ToArray()});
            }
            return sections.ToArray();
        }
        // Some columns of narrow wall, one after the other.
        static Section Slim(Kit kit,Laying lay,Func<int,int,(int Stand,int Water)?> ground,int t,int many,Func<int,int> least)
        {
            var parts=new List<Put>(); var feet=new Dictionary<(int X,int Z),(int Stand,int Water)>(); var line=Enumerable.Range(t,many).Select(lay.Line).ToArray();
            for (int n=t;n<t+many;n++)
            {
                var c=lay.Line(n); int heads=lay.Heads(n), y=ground(c.X,c.Z).Value.Stand, tall=Math.Max(lay.Tall(n,out _),least(lay.At(n))-y); bool bend=heads!=lay.Heads(n-1);
                string row=bend ? kit.Bend : (heads&1)!=0 ? kit.Slant : kit.Straight; var column=kit.Columns[row[n%row.Length]];
                feet[c]=(y,0);
                // The block with the star comes as often as it has to. Where the wall is too low for all of them, the ones at the bottom stay away.
                var up=column.Up.Take(column.Star).Concat(Enumerable.Repeat(column.Up[column.Star],Math.Max(0,tall-column.Up.Length+1))).Concat(column.Up.Skip(column.Star+1)).ToArray();
                foreach (var (q,k) in up.Skip(Math.Max(0,up.Length-tall)).Concat(tall<Tallest ? column.Crown : Array.Empty<Put>()).Select((q,k)=>(q,k))) parts.Add(q with {At=new(c.X,y+k,c.Z),Side=q.Side=="" ? "" : Dir.Turn(q.Side,heads/2)});
            }
            var first=line[0];
            return new(null,0,false,new(first.X,feet[first].Stand,first.Z),feet.Values.Min(f=>f.Stand),parts.ToArray(),feet) {Line=line,Turn=Enumerable.Range(t,many).Max(lay.Turn),Guard=line.SelectMany(c=>lay.Behind(c)).Distinct().ToArray()};
        }
    }
}
