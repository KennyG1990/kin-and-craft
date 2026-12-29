using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #540. Lays every kit of walls around many places that chance thinks up, and looks only at the blocks that come out: whether somebody gets in who
    // walks, climbs, jumps, swims or dives, whether people get in through the open gate, whether a guard gets around on top, whether the water
    // still runs, and whether a builder can put it up piece by piece.
    internal sealed class Rings
    {
        // Land, a line on it, and where the gate should be.
        internal sealed record Site(string Kind,int Number,Land Land,(int X,int Z)[] Line,(int X,int Z) Gate)
        {
            internal Func<int,int,(int Stand,int Water)?> Asked {get;init;} // Where the land of a real place says what can be built on.
            internal Func<int,int,bool> Tight {get;init;}
            internal Land Shown {get;init;} // For pictures, with the trunks of trees that stand there.
            internal Func<int,int,bool> Trunk {get;init;}
            internal (int Stand,int Water)? Ground(int x,int z) => Asked!=null ? Asked(x,z) : Land.Look(x,z) is var a ? (a.Top+1,Math.Max(0,a.Water-a.Top)) : null;
            internal string Told => $"{Kind} {Number}";
        }
        internal static readonly string[] Kinds={"flat","hills","brook","river","brook in hills","slants","slants in hills","slants between trees"};

        readonly Shared shared; readonly Style style; readonly Kit kit;
        internal Rings(Shared shared,Style style,Kit kit) { this.shared=shared; this.style=style; this.kit=kit; }

        // ---- Places

        internal static Site Think(string kind,int number)
        {
            var dice=new Random(540+number*7919+kind.Length*31);
            for (int again=0;;again++)
            {
                (double X,double Z,double High,double Wide)[] hills=!kind.Contains("hills") ? Array.Empty<(double,double,double,double)>() : Enumerable.Range(0,7).Select(_=>((double)dice.Next(-60,60),(double)dice.Next(-60,60),(double)dice.Next(3,10),(double)dice.Next(20,36))).ToArray();
                bool wet=kind.Contains("brook") || kind=="river"; double half=kind=="river" ? 3+dice.NextDouble()*2.5 : 1+dice.NextDouble()*.9; int deep=dice.Next(1,4); bool along=dice.Next(2)==0;
                double off=dice.Next(-12,13), swing=dice.Next(0,5), long_=14+dice.Next(12), turn=dice.NextDouble()*6;
                double Far(int x,int z) { double u=along ? x : z, v=along ? z : x; return Math.Abs(v-off-swing*Math.Sin(u/long_+turn)); } // From the middle of the water.
                int Hill(int x,int z) => hills.Length==0 ? 0 : (int)Math.Max(0,hills.Max(h=>h.High*(1.2-Math.Sqrt((x-h.X)*(x-h.X)+(z-h.Z)*(z-h.Z))/h.Wide)));
                // On the bank people walk at 0. The water comes up to one below that.
                int Top(int x,int z)
                {
                    if (!wet) return Hill(x,z)-1;
                    double far=Far(x,z);
                    return far<=half ? -2-Math.Min(deep,1+(int)((half-far)*1.6)) : (int)Math.Min(Hill(x,z),Math.Max(0,(far-half-3)*.34))-1;
                }
                var land=new Land(kind,Top,(_,_)=>4,(x,z)=>wet && Far(x,z)<=half ? -2 : -999);
                // Rooms of a grid that lie side by side, and the line around them.
                int[] Marks() { var m=new List<int> {-46+dice.Next(18)}; while (m[^1]<46) m.Add(m[^1]+(kind=="river" ? dice.Next(26,40) : dice.Next(14,27))); return m.ToArray(); }
                var (xs,zs)=(Marks(),Marks());
                var rooms=new HashSet<(int,int)> {(xs.Length/2-1,zs.Length/2-1)}; int many=dice.Next(1,7);
                for (int tries=0;rooms.Count<many && tries<60;tries++)
                {
                    var (a,b)=rooms.ElementAt(dice.Next(rooms.Count)); var (dx,dz)=new[] {(1,0),(-1,0),(0,1),(0,-1)}[dice.Next(4)];
                    if (a+dx>=0 && a+dx<xs.Length-1 && b+dz>=0 && b+dz<zs.Length-1) rooms.Add((a+dx,b+dz));
                }
                if (Outline(rooms) is not { } outline) continue;
                var line=outline.Select(c=>(X: xs[c.X],Z: zs[c.Z])).ToArray();
                // Like the lines of real communities, this one cuts its corners. Between trees a wall has no room for a walk below a crown, and nobody builds where the trunk is.
                if (kind.Contains("slants")) line=line.SelectMany((c,n)=>
                {
                    var (a,b)=(line[(n+line.Length-1)%line.Length],line[(n+1)%line.Length]); int most=Math.Min(Math.Abs(a.X-c.X)+Math.Abs(a.Z-c.Z),Math.Abs(b.X-c.X)+Math.Abs(b.Z-c.Z))/2-1, cut=dice.Next(1,Math.Min(10,most));
                    return new[] {(c.X+Math.Sign(a.X-c.X)*cut,c.Z+Math.Sign(a.Z-c.Z)*cut),(c.X+Math.Sign(b.X-c.X)*cut,c.Z+Math.Sign(b.Z-c.Z)*cut)};
                }).ToArray();
                if (kind.Contains("trees"))
                {
                    var on=Walked(line).ToHashSet(); var trees=Enumerable.Range(0,45).Select(_=>(X: dice.Next(-50,51),Z: dice.Next(-50,51),Wide: dice.Next(1,4))).Where(t=>!on.Contains((t.X,t.Z))).ToArray();
                    bool Trunk(int x,int z) => trees.Any(t=>t.X==x && t.Z==z);
                    var there=on.ToArray();
                    return new(kind,number,new(kind,(x,z)=>Trunk(x,z) ? 40 : Top(x,z),(_,_)=>4,(_,_)=>-999),line,there[dice.Next(there.Length)])
                        {Asked=(x,z)=>Trunk(x,z) ? null : (Top(x,z)+1,0),Tight=(x,z)=>trees.Any(t=>Math.Abs(t.X-x)+Math.Abs(t.Z-z)<=t.Wide),Shown=new(kind,Top,(_,_)=>4,(_,_)=>-999),Trunk=Trunk};
                }
                // Nobody would lead a wall around a corner in the water, or along it.
                if (wet && line.Any(c=>Far(c.Item1,c.Item2)<half+9)) { if (again<400) continue; return null; }
                if (wet && !Walked(line).Any(c=>Far(c.X,c.Z)<=half)) { if (again<400) continue; return null; }
                if (wet && Runs(line).Any(r=>Walked2(r).Count(c=>Far(c.X,c.Z)<=half+1)>half*2+9)) { if (again<400) continue; return null; }
                var dry=Walked(line).Where(c=>!wet || Far(c.X,c.Z)>half+4).ToArray();
                return new(kind,number,land,line,dry[dice.Next(dry.Length)]);
            }
        }
        static IEnumerable<((int X,int Z) A,(int X,int Z) B)> Runs((int X,int Z)[] line) => line.Select((c,n)=>(c,line[(n+1)%line.Length]));
        static IEnumerable<(int X,int Z)> Walked2(((int X,int Z) A,(int X,int Z) B) r) { for (var a=r.A;a!=r.B;a=(a.X+Math.Sign(r.B.X-a.X),a.Z+Math.Sign(r.B.Z-a.Z))) yield return a; }
        static IEnumerable<(int X,int Z)> Walked((int X,int Z)[] line) => Runs(line).SelectMany(Walked2);
        static (int X,int Z)[] Outline(HashSet<(int X,int Z)> rooms)
        {
            var next=new Dictionary<(int,int),(int,int)>();
            foreach (var (x,z) in rooms)
                foreach (var (dx,dz,a,b) in new[] {(0,-1,(x,z),(x+1,z)),(1,0,(x+1,z),(x+1,z+1)),(0,1,(x+1,z+1),(x,z+1)),(-1,0,(x,z+1),(x,z))})
                    if (!rooms.Contains((x+dx,z+dz)) && !next.TryAdd(a,b)) return null;
            var all=new List<(int X,int Z)>(); var first=next.Keys.First(); var at=first;
            do { all.Add(at); at=next[at]; } while (at!=first);
            return all.Count==next.Count ? all.ToArray() : null; // Otherwise there is a hole.
        }

        // ---- What stands there

        internal sealed class World
        {
            internal readonly Site Site; internal readonly Ramparts.Ring Ring; internal readonly Dictionary<Cell,Put> Taken=new(); readonly Shared shared;
            internal readonly int West,North,East,South,Low,High;
            internal World(Site site,Ramparts.Ring ring,Shared shared)
            {
                Site=site; Ring=ring; this.shared=shared;
                foreach (var p in ring.Sections.SelectMany(s=>s.Parts)) foreach (var c in p.Takes(shared.Roles[p.Role])) Taken[c]=p;
                (West,East,North,South)=(ring.Line.Min(c=>c.X)-ring.Kit.Out-8,ring.Line.Max(c=>c.X)+ring.Kit.Out+8,ring.Line.Min(c=>c.Z)-ring.Kit.Out-8,ring.Line.Max(c=>c.Z)+ring.Kit.Out+8);
                Low=Taken.Keys.Min(c=>c.Y); High=Taken.Keys.Max(c=>c.Y)+2;
                for (int x=West;x<=East;x++) for (int z=North;z<=South;z++) { var a=site.Land.Look(x,z); Low=Math.Min(Low,a.Top); High=Math.Max(High,a.Top+4); }
            }
            internal void Take(Cell c) { if (Taken.Remove(c,out var p)) foreach (var o in p.Takes(shared.Roles[p.Role])) Taken.Remove(o); }
            internal Fill Fill(Cell c) => Taken.TryGetValue(c,out var p) ? shared.Roles[p.Role].In : Site.Land.Solid(c) ? new(false,1) : Site.Land.Wet(c) ? Water : new(true,float.NaN);
            internal IEnumerable<(Cell,string)> Doors => Taken.Values.Where(p=>Kit.Opens(p.Role)).Distinct().Select(p=>(p.At,p.Side));
        }
        // Somebody sees through water and can put something into it. But nobody stands there.
        static readonly Fill Water=new(false,float.NegativeInfinity);

        enum Block : byte { Air, Water, Full, Fence, ShutNorth, ShutEast }
        // Whether somebody gets in, and how: the last cells of the way. They are as small as a crawling drifter (.6 wide and .6 high), climb one block, jump over a gap
        // of three, swim and dive. A fence is 1.31 high, so nobody jumps onto it from the ground beside it. A closed door or gate only closes the way through it.
        internal static string Break(World w,bool open=false)
        {
            int wide=w.East-w.West+1, deep=w.South-w.North+1, high=w.High-w.Low+1;
            var block=new Block[wide*deep*high]; int N(int x,int y,int z) => (x-w.West)+wide*((z-w.North)+deep*(y-w.Low));
            for (int x=w.West;x<=w.East;x++) for (int z=w.North;z<=w.South;z++)
            {
                var a=w.Site.Land.Look(x,z);
                for (int y=w.Low;y<=w.High;y++) block[N(x,y,z)]=y<=a.Top ? Block.Full : y<=a.Water ? Block.Water : Block.Air;
            }
            foreach (var (c,p) in w.Taken)
                block[N(c.X,c.Y,c.Z)]=p.Role switch {"door" or "gate" or "bars"=>open ? Block.Air : p.Side is "north" or "south" ? Block.ShutNorth : Block.ShutEast,"fence" or "parapet" or "grate"=>Block.Fence,"sconce"=>block[N(c.X,c.Y,c.Z)],_=>Block.Full};
            // #627. The bars of a draw gate hang above the way when it is open.
            if (open) foreach (var column in w.Taken.Values.Where(p=>p.Role=="bars").GroupBy(p=>(p.At.X,p.At.Z)))
                foreach (var p in column) block[N(p.At.X,p.At.Y+column.Count(),p.At.Z)]=p.Side is "north" or "south" ? Block.ShutNorth : Block.ShutEast;
            var within=w.Ring.Inside.Except(w.Ring.Sections.SelectMany(s=>s.Feet.Keys)).ToHashSet();
            var walk=w.Ring.Sections.Where(s=>!s.Narrow && s.Kind!="narrow-gate").SelectMany(s=>s.Guard).ToHashSet();
            var cliffs=w.Ring.Cliffs.ToHashSet(); // The ring says itself that somebody leaps over it there.
            bool In(Cell c) => c.X>=w.West && c.X<=w.East && c.Z>=w.North && c.Z<=w.South && c.Y>=w.Low && c.Y<=w.High;
            Block B(Cell c) => In(c) ? block[N(c.X,c.Y,c.Z)] : Block.Full;
            bool Pass(Cell c,int axis) => B(c) switch {Block.Air or Block.Water=>true,Block.ShutNorth=>axis!=2,Block.ShutEast=>axis!=0,_=>false};
            bool Held(Cell c) => B(c)==Block.Water || B(c with {Y=c.Y-1}) is Block.Full or Block.Fence or Block.ShutNorth or Block.ShutEast;
            // Air: how far they still fly. Low: they jumped, and are only 1.25 above where they stood.
            var seen=new HashSet<(Cell C,int Air,bool Low)>(); var todo=new Queue<(Cell C,int Air,bool Low)>(); var from=new Dictionary<(Cell,int,bool),(Cell,int,bool)>();
            void Go((Cell C,int Air,bool Low) to,(Cell,int,bool) by) { if (In(to.C) && seen.Add(to)) { from[to]=by; todo.Enqueue(to); } }
            for (int x=w.West;x<=w.East;x++) for (int z=w.North;z<=w.South;z++)
                if (x==w.West || x==w.East || z==w.North || z==w.South) { var a=w.Site.Land.Look(x,z); for (int y=a.Top+1;y<=Math.Max(a.Top+1,a.Water);y++) { var s=(new Cell(x,y,z),0,false); if (seen.Add(s)) todo.Enqueue(s); } }
            while (todo.TryDequeue(out var s))
            {
                var c=s.C;
                if (within.Contains((c.X,c.Z)) || walk.Contains(c))
                {
                    var way=new List<string>(); for (var b=s;way.Count<9 && from.TryGetValue(b,out var e);b=e) way.Add($"{b.C.X},{b.C.Y},{b.C.Z}");
                    way.Reverse(); var past=w.Ring.Sections.Where(q=>way.Any(v=>v.Split(',') is var a && q.Feet.ContainsKey((int.Parse(a[0]),int.Parse(a[2]))))).Select(q=>$"{q.Name} {q.Way} at {q.At.X},{q.At.Y},{q.At.Z}");
                    return $"somebody gets in at {c.X},{c.Y},{c.Z}, over {string.Join(" ",way)}, past {string.Join(" and ",past)}";
                }
                bool held=s.Air==0;
                var up=c with {Y=c.Y+1}; var down=c with {Y=c.Y-1};
                if (B(c)==Block.Water && B(up)==Block.Water) Go((up,0,false),s);
                if (Pass(down,1)) Go((down,Held(down) ? 0 : Math.Max(1,s.Air),false),s);
                foreach (var (dx,dz) in new[] {(1,0),(-1,0),(0,1),(0,-1)})
                {
                    int axis=dx!=0 ? 0 : 2; var n=new Cell(c.X+dx,c.Y,c.Z+dz); var over=n with {Y=c.Y+1};
                    if (!Pass(c,axis)) continue;
                    if (held)
                    {
                        if (Pass(n,axis)) Go((n,Held(n) ? 0 : 3,false),s);
                        if (Pass(up,1) && Pass(over,axis) && B(n)!=Block.Fence) Go((over,Held(over) ? 0 : 3,true),s);
                        // On firm ground somebody can put something down to stand on, and gets up two blocks right beside it.
                        if (w.Site.Land.Solid(down) && c with {Y=c.Y+2} is var two && n with {Y=c.Y+2} is var top && Pass(up,1) && Pass(two,1) && Pass(top,axis) && Held(top) && B(over)!=Block.Fence) Go((top,0,false),s);
                    }
                    else if (s.Air>1 && Pass(n,axis) && !cliffs.Contains((n.X,n.Z)) && !(s.Low && B(n with {Y=n.Y-1})==Block.Fence)) Go((n,Held(n) ? 0 : s.Air-1,s.Low),s);
                }
            }
            return null;
        }

        // Everything that is wrong with this ring.
        internal IEnumerable<string> Wrong(World w)
        {
            var ring=w.Ring; var edge=(w.West,w.North,w.East,w.South);
            if (Break(w) is { } why) yield return why;
            // From behind the gate, through it, and away.
            var gate=ring.Sections[0]; var start=Behind(w,gate);
            if (start is not { } from) { yield return "nobody gets to the gate from inside"; yield break; }
            var ways=OnFoot.Walk(w.Fill,w.Doors,from,edge).Everywhere();
            if (!ways.Keys.Any(k=>k.X==w.West || k.X==w.East || k.Z==w.North || k.Z==w.South)) yield return "nobody gets in with the gates open";
            var home=OnFoot.Walk(w.Fill,Array.Empty<(Cell,string)>(),from,edge).Everywhere();
            var lost=ring.Sections.Where(s=>!s.Narrow && s.Kind!="narrow-gate").SelectMany(s=>s.Guard.Select(c=>(s,c))).Where(t=>!home.ContainsKey(t.c)).ToArray();
            if (lost.Length>0) yield return $"a guard does not get to {lost[0].c.X},{lost[0].c.Y},{lost[0].c.Z} in {lost[0].s.Name}, and to {lost.Length} cells of the walk";
            // Behind a narrow wall they walk on the ground.
            var alone=ring.Sections.Where(s=>s.Narrow).SelectMany(s=>s.Line).Where(c=>!Near(c,1).Any(home.ContainsKey) && !(ring.Sections.Any(s=>!s.Narrow && s.Feet.Keys.Any(k=>Math.Abs(k.X-c.X)<=1 && Math.Abs(k.Z-c.Z)<=1)) && Near(c,2).Any(home.ContainsKey))).ToArray(); // Or they look at it over the rail of the walk beside it.
            if (alone.Length>0) yield return $"a guard does not get to the ground behind {alone[0].X},{alone[0].Z}, and behind {alone.Length} columns of the narrow wall";
            IEnumerable<Cell> Near((int X,int Z) c,int far) => from a in Enumerable.Range(-far,2*far+1) from b in Enumerable.Range(-far,2*far+1) let o=(c.X+a,c.Z+b) where ring.Inside.Contains(o) && w.Site.Ground(o.Item1,o.Item2) is {Water: 0} from up in Enumerable.Range(0,4) select new Cell(o.Item1,w.Site.Ground(o.Item1,o.Item2).Value.Stand+up,o.Item2);
            // A full wall stays away from where only a narrow one has room.
            if (w.Site.Tight!=null)
                foreach (var s in ring.Sections.Where(s=>!s.Narrow))
                    if (s.Feet.Keys.Where(c=>w.Site.Tight(c.X,c.Z) && !(s.Kind=="narrow-gate" && s.Line.Contains(c))).Take(1).ToArray() is {Length: 1} tight) { yield return $"{s.Name} stands at {tight[0].X},{tight[0].Z}, where only a narrow wall has room"; break; }
            // Only on the walk, from every piece to the next.
            foreach (var s in ring.Sections.Where(s=>!s.Narrow && s.M.Ports.Length==2))
            {
                var own=s.Feet.Keys.ToHashSet(); var (a,b)=(s.Placed.To(s.M['1'].Cells[0]),s.Placed.To(s.M['2'].Cells[0]));
                if (OnFoot.Walk(c=>own.Contains((c.X,c.Z)) ? w.Fill(c) : new(false,float.NaN),Array.Empty<(Cell,string)>(),a,edge).To(b)==null) yield return $"nobody gets along on {s.Name} at {a.X},{a.Y},{a.Z}";
            }
            foreach (string f in Flow(w)) yield return f;
            for (int n=0;n<ring.Sections.Length;n++)
            {
                var (a,b)=(ring.Sections[n],ring.Sections[(n+1)%ring.Sections.Length]);
                if (a.Kind=="straight" && !b.Narrow && b.Piece.M==a.Piece.M && kit.Of("straight").Count(p=>p.Ahead==a.Piece.Ahead)>1) yield return $"two of {a.Name} stand side by side";
            }
            var walks=ring.Sections.Sum(s=>s.Parts.Length);
            if (walks!=ring.Sections.SelectMany(s=>s.Parts).SelectMany(p=>new[] {p.At}).Distinct().Count()) yield return "two pieces have a block in one place";
        }

        // The closest place on the ground inside, from which a piece is built.
        static Cell? Behind(World w,Ramparts.Section s)
        {
            double mx=s.Feet.Keys.Average(c=>c.X), mz=s.Feet.Keys.Average(c=>c.Z);
            return w.Ring.Inside.Where(c=>!w.Ring.Sections.Any(o=>o.Feet.ContainsKey(c))).Where(c=>w.Site.Ground(c.X,c.Z) is {Water: 0}).Select(c=>new Cell(c.X,w.Site.Ground(c.X,c.Z).Value.Stand,c.Z)).OrderBy(c=>(c.X-mx)*(c.X-mx)+(c.Z-mz)*(c.Z-mz)).Cast<Cell?>().FirstOrDefault();
        }

        // Water that ran through the line still does, through at least half of its width.
        IEnumerable<string> Flow(World w)
        {
            var line=w.Ring.Line; int many=line.Length;
            bool Wet((int X,int Z) c) => w.Site.Land.Look(c.X,c.Z) is var a && a.Water>a.Top;
            bool Runs(Cell c) => w.Site.Land.Wet(c) && !(w.Taken.TryGetValue(c,out var p) && shared.Roles[p.Role].Fill is not ("fence" or "ledge"));
            var seen=new HashSet<(int,int)>();
            for (int n=0;n<many;n++)
            {
                if (!Wet(line[n]) || Wet(line[(n+many-1)%many])) continue;
                var cells=new List<(int X,int Z)>(); for (int k=n;Wet(line[k%many]) && cells.Count<many;k++) cells.Add(line[k%many]);
                int free=cells.Count(c=>{ var a=w.Site.Land.Look(c.X,c.Z); return Runs(new(c.X,a.Water,c.Z)); });
                if (free*2<cells.Count) yield return $"the wall dams the water at {line[n].X},{line[n].Z}: {free} of {cells.Count} blocks are open";
                // From one side of the wall to the other, through all of its rows.
                var from=cells.Select(c=>new Cell(c.X,w.Site.Land.Look(c.X,c.Z).Water,c.Z)).Where(Runs).ToArray(); var all=from.ToHashSet(); var todo=new Queue<Cell>(from); bool here=false,there=false;
                while (todo.TryDequeue(out var c) && !(here && there))
                {
                    if (!w.Ring.Sections.Any(s=>s.Feet.ContainsKey((c.X,c.Z)))) { if (w.Ring.Inside.Contains((c.X,c.Z))) here=true; else there=true; continue; }
                    foreach (var d in new[] {"north","east","south","west","up","down"}) if (Dir.Step(c,d) is var o && Runs(o) && all.Add(o)) todo.Enqueue(o);
                }
                if (!(here && there)) yield return $"no water runs through the wall at {line[n].X},{line[n].Z}";
            }
        }

        // The builder puts up one piece after the other, with the mod's own Rehearsal. The first one with stairs comes first, and then they go on around the
        // village. What lies below the walk comes from the ground inside, and what is above it from the walk. Null when all of them can be built.
        static readonly ConcurrentDictionary<string,string> built=new();
        internal string Build(World w,out int count)
        {
            count=0;
            var stands=new Dictionary<Cell,Put>(); string lost=null; var done=new HashSet<Ramparts.Section>(ReferenceEqualityComparer.Instance);
            Fill Bare(Cell c) => w.Site.Land.Solid(c) ? new(false,1) : w.Site.Land.Wet(c) ? Water : new(true,float.NaN);
            Fill Now(Cell c) => stands.TryGetValue(c,out var p) ? Construction.Put(new(p.At,p.Role,p.Side,p.Look)) : Bare(c);
            foreach (var job in WallJobs.Of(w.Ring,shared,Bare,w.Site.Ground,(w.West,w.North,w.East,w.South),stands,why=>lost=why))
            {
                if (Rehearse(w,job,Now,stands) is {Length: >0} stuck) return $"nobody can build {(job.Upper ? "the upper" : "the lower")} half: "+stuck;
                done.Add(job.S);
            }
            count=done.Count;
            return lost;
        }
        internal static string InTheWay(VillageSample.Plan plan,Func<Cell,Fill> now)
        {
            var works=plan.Pieces.Where(p=>p.Digs || p.Role=="earth").Select(p=>p.At).ToHashSet();
            foreach (var c in plan.Space) if (!works.Contains(c) && !now(c).Open) return $"{c.X},{c.Y},{c.Z}";
            return null;
        }
        string Rehearse(World w,WallJobs.Job job,Func<Cell,Fill> now,Dictionary<Cell,Put> stands)
        {
            var (s,plan,from,corner)=(job.S,job.Plan,job.From,job.Plan.Corner); var pieces=job.Parts;
            Cell To(Cell c) => new(c.X-corner.X,c.Y-corner.Y,c.Z-corner.Z);
            var edge=(West: corner.X-7,North: corner.Z-7,East: corner.X+plan.Wide+6,South: corner.Z+plan.Deep+6);
            // The same piece on the same ground beside the same neighbours can be built again.
            string key=string.Join(";",from x in Enumerable.Range(edge.West,edge.East-edge.West+1) from z in Enumerable.Range(edge.North,edge.South-edge.North+1) let a=w.Site.Land.Look(x,z) select $"{a.Top-s.At.Y},{(a.Water>a.Top ? a.Water-s.At.Y : -99)}")+s.Way+s.Name+To(from)+
                string.Join(";",stands.Where(t=>t.Key.X>=edge.West && t.Key.X<=edge.East && t.Key.Z>=edge.North && t.Key.Z<=edge.South).OrderBy(t=>t.Key.X).ThenBy(t=>t.Key.Y).ThenBy(t=>t.Key.Z).Select(t=>To(t.Key)+t.Value.Role))+string.Join(";",pieces.Select(p=>To(p.At)+p.Role));
            return built.GetOrAdd(key,_=>
            {
                // Whoever is stuck looks at it from the other sides too, like the builders of the mod. (#227)
                var mind=new Rehearsal(now,(one,f,d,c)=>OnFoot.Walk(f,d.Where(p=>p.Opens).Select(p=>(p.At,p.Side)),c,(one.Corner.X-7,one.Corner.Z-7,one.Corner.X+one.Wide+6,one.Corner.Z+one.Deep+6)),Environment.GetEnvironmentVariable("NO_STEPS")=="1" ? _=>false : null) {Rank=job.Rank};
                var what=mind.Build(plan,from,out int left);
                return what==null ? "" : $"{left} of {plan.Pieces.Length} parts are left, such as {what.Kind} {what.Side} at {what.At.X-s.At.X},{what.At.Y-s.At.Y},{what.At.Z-s.At.Z} of {s.Name} {s.Way} at {s.At.X},{s.At.Y},{s.At.Z}, from {from.X-s.At.X},{from.Y-s.At.Y},{from.Z-s.At.Z}";
            });
        }

        // ---- All of it

        internal static Building Picture(World w,Style style,string name)
        {
            var b=new Building {Name=name,Style=style,Group="walls",Land=w.Site.Shown ?? w.Site.Land};
            foreach (var p in w.Taken.Values.Distinct()) b.Parts[p.At]=p;
            foreach (var (c,p) in w.Taken) b.Taken[c]=p;
            if (w.Site.Trunk!=null) for (int x=w.West+5;x<=w.East-5;x++) for (int z=w.North+5;z<=w.South-5;z++)
                if (w.Site.Trunk(x,z)) for (int y=b.Land.Look(x,z).Top+1;y<=b.Land.Look(x,z).Top+7;y++) if (new Cell(x,y,z) is var c && !b.Taken.ContainsKey(c)) b.Parts[c]=b.Taken[c]=new(c,"post");
            b.Modules.AddRange(w.Ring.Sections.Where(s=>!s.Narrow).Select(s=>s.Placed)); b.On=b.Modules.Select(_=>"ground").ToArray();
            return b;
        }
        // One piece by itself, on level ground, with what is under it.
        internal static Building Alone(Kit.Piece p,Style style)
        {
            var b=new Building {Name=p.M.Title,Style=style,Group=p.Kind};
            foreach (var q in p.M.Parts.Concat(p.M.Below)) b.Parts[q.At]=b.Taken[q.At]=q;
            b.Modules.Add(new(p.M,0,0,0)); b.On=new[] {"ground"};
            return b;
        }

        // One ring as text, to see what is wrong: the pieces, and slices of the wall from the outside to the inside around a place.
        internal static void Tell(Kit kit,Shared shared,Site site,string where)
        {
            var ring=Ramparts.Lay(kit,shared,site.Line,site.Ground,site.Gate,site.Number,out string why,site.Tight);
            Console.WriteLine($"{kit.Name} {site.Told}: {why} line {string.Join(" ",site.Line)} gate {site.Gate}");
            if (ring==null) return;
            foreach (var s in ring.Order) Console.WriteLine($"  {s.Turn}{(s.Up ? " up" : "")} {s.Name} {s.Way} at {s.At.X},{s.At.Y},{s.At.Z} walk {s.Walk}{(s.Down ? ", a way down" : "")}{(s.Narrow ? $", {s.Line.Length} columns" : "")}");
            var w=new World(site,ring,shared); foreach (string wrong in new Rings(shared,null,kit).Wrong(w)) Console.WriteLine("  WRONG "+wrong);
            if (where==null) return;
            var at=where.Split(',').Select(int.Parse).ToArray(); var signs=new Dictionary<string,char>();
            char Sign(Cell c) { if (!w.Taken.TryGetValue(c,out var p)) return site.Land.Solid(c) ? '#' : site.Land.Wet(c) ? '~' : '.'; string what=p.Role+" "+p.Side; if (!signs.TryGetValue(what,out char k)) signs[what]=k=(char)('A'+signs.Count); return k; }
            for (int y=at[1]+5;y>=at[1]-5;y--) Console.WriteLine($"{y,4} "+string.Join("  ",Enumerable.Range(at[2]-3,7).Select(z=>new string(Enumerable.Range(at[0]-6,13).Select(x=>Sign(new(x,y,z))).ToArray()))));
            Console.WriteLine($"x {at[0]-6} to {at[0]+6}, z {at[2]-3} to {at[2]+3}. "+string.Join(", ",signs.Select(k=>$"{k.Value} {k.Key}")));
        }

        internal static Site Real(RealLand l) => new(l.Name,l.Name.Length,l.Land,l.Line.Line,l.Line.Gate[0]) {Asked=l.Ground,Tight=l.Tight,Shown=l.Shown,Trunk=l.Trunk};
        // #540, #599. As a community of the mod does it: the pieces that it writes down, one after the other with its own rehearsal, and the ditch that the earth for the bank comes from.
        internal static void Fine(Action<bool,string,IEnumerable<string>> say,Kit[] kits,Style[] styles,Shared shared,ParallelOptions four,RealLand[] lands)
        {
            foreach (var (kit,style) in kits.Select(k=>(k,styles.First(s=>s.Name==k.Style))).Where(k=>FineWalls.Made(k.Item1,k.Item2.Lying,"granite")==null))
                Console.WriteLine($"     {kit.Title}: nobody can make {string.Join(" and ",FineWalls.Kinds(kit).Where(k=>Handwork.For(k,null,style.Lying,"oak",rock:"granite")==null))} by hand");
            foreach (var (kit,style,made) in FineWalls.Liked(kits.Select(k=>(k,styles.First(s=>s.Name==k.Style))).ToArray(),0,"granite",99))
            {
                var bad=new ConcurrentBag<string>(); var told=new ConcurrentBag<string>(); int built=0;
                Parallel.ForEach(lands.Where(l=>l.Line!=null),four,l=>
                {
                    Fill Bare(Cell c) => l.Land.Solid(c) ? new(false,1) : l.Land.Wet(c) ? Water : new(true,float.NaN);
                    if (FineWalls.Lay(kit,style,made,shared,l.Line.Line,l.Line.Gate[0],l.Name.Length,0,int.MaxValue/100,Bare,l.Level,l.Tight,l.Loam,(_,_)=>false,out string why,new Dictionary<string,int> {["stone-granite"]=900,["clay-blue"]=99}) is not { } wall) { bad.Add($"{l.Name}: no wall: {why}"); return; }
                    var now=new Dictionary<Cell,Fill>(); int dug=0, earth=0, left=0;
                    foreach (var part in wall.Parts)
                    {
                        var bare=VillageSample.Building.Drawn(part.Drawing).Moved(new(part.At.X,part.At.Y,part.At.Z));
                        var way=Ringwork.Rehearse(bare,part.Ground,new Func<Plan,Func<Piece,int>>[] {_=>part.Rows()},(plan,rank)=>
                        {
                            var mind=new Rehearsal(c=>now.TryGetValue(c,out var f) ? f : Bare(c),(p,f,more,from)=>Construction.Around(p,f,more,from)) {Rank=rank};
                            var stuck=mind.Build(plan,plan.Front[1],out _); return (mind.Order,stuck);
                        });
                        if (way is not { } done) { bad.Add($"{l.Name}: nobody can build piece {part.N+1} of {wall.Parts.Length}, a {part.Name} at {part.At.X},{part.At.Y},{part.At.Z}, with {part.Ground.Length} blocks to dig out"); return; }
                        // #626. As the mod looks at the place before it begins: only what the piece digs away may be there.
                        if (InTheWay(bare.Levelled(done.Ground),c=>now.TryGetValue(c,out var f) ? f : Bare(c)) is { } lies) { bad.Add($"{l.Name}: {lies} is in the way of piece {part.N+1} of {wall.Parts.Length}, a {part.Name} at {part.At.X},{part.At.Y},{part.At.Z}"); return; }
                        var all=bare.Levelled(done.Ground).Pieces; var put=done.Order.Where(o=>o>=0).Select(o=>all[o].Role).ToArray(); int reel=Array.IndexOf(put,"winch");
                        if (reel>=0 && put.Skip(reel).Contains("bars")) { bad.Add($"{l.Name}: the winch of piece {part.N+1} stands before all bars hang"); return; }
                        left+=part.Ground.Length-done.Ground.Length; dug+=done.Ground.Length;
                        foreach (var p in bare.Levelled(done.Ground).Pieces) if (p.Digs) now[p.At]=new(true,float.NaN); else foreach (var c in p.Takes()) now[c]=Construction.Put(p);
                        earth+=bare.Pieces.Count(p=>Handwork.For(p.Kind,null,bare.Style,"oak")==Handwork.Packed);
                        System.Threading.Interlocked.Increment(ref built);
                    }
                    if (earth>dug) bad.Add($"{l.Name}: the bank takes {earth} blocks of earth and the ditch gives {dug}");
                    told.Add($"     {l.Name}: {wall.Parts.Length} pieces, {earth} blocks of earth in the bank and {dug} out of the ditch, {left} that nobody gets to. {wall.Parts.Sum(p=>p.Drawing.Length)/1024} KB");
                });
                foreach (string t in told.OrderBy(t=>t)) Console.WriteLine(t);
                say(bad.IsEmpty && built>0,$"{kit.Title}{(kit.Of("gate").Any(g=>Kit.Ropes(g.M)>0) ? " with a draw gate" : "")}: {built} pieces of real communities were built one after the other, as the mod does it",bad.OrderBy(b=>b));
            }
        }
        // Every kit along the line of every real community that has one.
        internal static void OnLand(Action<bool,string,IEnumerable<string>> say,Kit[] kits,Style[] styles,Shared shared,Blocks blocks,ParallelOptions four,RealLand[] lands,bool rehearse,string pictures)
        {
            foreach (var l in lands.Where(l=>l.Line==null)) Console.WriteLine($"NOTE {l.Name} gets no line today: {l.Why}");
            var drawn=new ConcurrentBag<(string,Building)>();
            foreach (var kit in kits)
            {
                var bad=new ConcurrentBag<string>(); var told=new ConcurrentBag<string>(); int laid=0, pieces=0, built=0; var watch=Stopwatch.StartNew(); var style=styles.First(s=>s.Name==kit.Style); var all=lands.Where(l=>l.Line!=null).ToArray();
                Parallel.ForEach(all,four,l=>
                {
                    var site=Real(l); var time=Stopwatch.StartNew();
                    var ring=Ramparts.Lay(kit,shared,site.Line,site.Ground,site.Gate,site.Number,out string why,site.Tight); double took=time.Elapsed.TotalSeconds;
                    if (ring==null) { bad.Add($"{l.Name}: no wall: {why}"); return; }
                    var w=new World(site,ring,shared); var mine=new Rings(shared,style,kit);
                    System.Threading.Interlocked.Increment(ref laid); System.Threading.Interlocked.Add(ref pieces,ring.Sections.Length);
                    foreach (string wrong in mine.Wrong(w)) bad.Add($"{l.Name}: {wrong}");
                    if (rehearse) { if (mine.Build(w,out int count) is { } stuck) bad.Add($"{l.Name}: {stuck}"); System.Threading.Interlocked.Add(ref built,count); }
                    int thin=ring.Narrow.Count(); var gate=ring.Sections[0];
                    told.Add($"     {l.Name}: {site.Line.Length-thin} of {site.Line.Length} columns full and {thin} narrow ({l.Line.Narrow.Count} have no room for a bank), {(ring.Cliffs.Length>0 ? $"{ring.Cliffs.Length} below a cliff, " : "")}up to {ring.Sections.Where(s=>s.Narrow).SelectMany(s=>s.Parts.GroupBy(p=>(p.At.X,p.At.Z)).Select(g=>g.Count())).DefaultIfEmpty(0).Max()} high, {gate.Name} at {gate.Line[0].X},{gate.Line[0].Z} for {site.Gate.X},{site.Gate.Z}, {took:0.0} s: {Told(ring)}");
                    if (Environment.GetEnvironmentVariable("SHOW_PRICE")=="1") told.Add($"     {l.Name} takes "+string.Join(", ",ring.Sections.SelectMany(s=>s.Parts).GroupBy(p=>style.Choices(shared.Roles[p.Role],p.Side=="" ? "north" : p.Side,p.Look)[0].Split('-') is var c ? string.Join("-",c.Take(c.Length>2 ? 2 : 1)) : "").OrderByDescending(g=>g.Count()).Select(g=>$"{g.Count()} {g.Key}"))
                        +(FineWalls.Made(kit,style.Lying,"granite") is { } made ? ". Out of the land: "+string.Join(", ",FineWalls.Price(ring,made).Select(r=>$"{r.Value} {r.Key}")) : ". Nobody can make all of it by hand"));
                    if (pictures!=null) drawn.Add(($"{kit.Name}-{l.Name}",Picture(w,style,$"{kit.Name} around {l.Name}")));
                });
                foreach (string t in told.OrderBy(t=>t)) Console.WriteLine(t);
                say(bad.IsEmpty && laid>0,$"{kit.Title}: {laid} of {all.Length} real communities have a closed wall that lets people in, guards around and up. {built} of {pieces} pieces were built one after the other. {watch.Elapsed.TotalSeconds:0} s",bad.OrderBy(b=>b));
            }
            if (pictures!=null) Export.Pictures(pictures,shared,blocks,styles,new Dictionary<string,Module>(),null,drawn.OrderBy(d=>d.Item1).Select(d=>(d.Item2,(Check)null)).ToArray());
        }
        // The stretches of a ring one after the other: narrow ones with a line below, and full ones with what stands in them.
        static string Told(Ramparts.Ring ring)
        {
            var words=new List<string>(); int thin=0;
            foreach (var s in ring.Sections)
            {
                if (s.Narrow) { thin+=s.Line.Length; continue; }
                if (thin>0) { words.Add($"_{thin}_"); thin=0; }
                words.Add(s.Kind=="straight" ? $"{s.Piece.Ahead}" : s.Kind);
            }
            if (thin>0) words.Add($"_{thin}_");
            return string.Join(" ",words);
        }

        internal static void Try(Action<bool,string,IEnumerable<string>> say,Kit[] kits,Style[] styles,Shared shared,Blocks blocks,ParallelOptions four,int each,int rehearsed,string pictures)
        {
            var drawn=new ConcurrentBag<(string,Building)>();
            foreach (var kit in kits)
            {
                var shut=Ramparts.Stuck(kit,shared).ToArray(); say(shut.Length==0,$"{kit.Title}: all steps lead from the walk to the ground",shut);
                var style=styles.First(s=>s.Name==kit.Style); var bad=new ConcurrentBag<string>(); var none=new ConcurrentBag<(string Kind,string Why)>(); int laid=0,pieces=0,built=0,long_=0,thin=0; double slowest=0; var used=new ConcurrentDictionary<string,int>(); var takes=new ConcurrentDictionary<string,int>(); var watch=Stopwatch.StartNew();
                Parallel.ForEach(from kind in Kinds from n in Enumerable.Range(0,each) select (kind,n),four,job=>
                {
                    if (Think(job.kind,job.n) is not { } site) { none.Add((job.kind,"chance finds no fair place")); return; }
                    var time=Stopwatch.StartNew();
                    var ring=Ramparts.Lay(kit,shared,site.Line,site.Ground,site.Gate,job.n,out string why,site.Tight);
                    lock (kit) slowest=Math.Max(slowest,time.Elapsed.TotalMilliseconds); if (time.Elapsed.TotalSeconds>4) Console.WriteLine($"NOTE {kit.Name}, {site.Told}: {time.Elapsed.TotalSeconds:0} s{(ring==null ? " and no wall" : "")}");
                    if (ring==null) { none.Add((job.kind,$"{site.Told}: {why}")); return; }
                    var w=new World(site,ring,shared); var mine=new Rings(shared,style,kit);
                    System.Threading.Interlocked.Increment(ref laid); System.Threading.Interlocked.Add(ref pieces,ring.Sections.Length); System.Threading.Interlocked.Add(ref long_,ring.Line.Length); System.Threading.Interlocked.Add(ref thin,ring.Narrow.Count());
                    foreach (var s in ring.Sections) used.AddOrUpdate(s.Name,1,(_,k)=>k+1);
                    foreach (var p in ring.Sections.SelectMany(s=>s.Parts)) takes.AddOrUpdate(Export.Code(style,shared.Roles[p.Role],p,blocks),1,(_,k)=>k+1);
                    foreach (string wrong in mine.Wrong(w)) bad.Add($"{site.Told}: {wrong}");
                    if (job.n<rehearsed) { if (mine.Build(w,out int count) is { } stuck) bad.Add($"{site.Told}: {stuck}"); System.Threading.Interlocked.Add(ref built,count); }
                    if (pictures!=null && job.n<2) drawn.Add(($"{kit.Name}-ring-{job.kind.Replace(' ','-')}-{job.n}",Picture(w,style,$"{kit.Name} ring {job.kind} {job.n}")));
                });
                say(bad.IsEmpty,$"{kit.Title}: {laid} rings of {pieces} pieces and {long_} blocks are closed, let people in through open gates, let guards around and water through. {thin} columns are narrow. {built} pieces were built one after the other",bad.OrderBy(b=>b));
                foreach (string kind in Kinds) if (none.Where(o=>o.Kind==kind).ToArray() is {Length: >0} no) Console.WriteLine($"NOTE {kit.Name}, {kind}: {no.Length} of {each} lines get no wall. {string.Join("; ",no.Select(o=>o.Why).OrderBy(o=>o,StringComparer.Ordinal).Take(4))}");
                say(none.Count(o=>!o.Kind.Contains("hills"))*10<=each*Kinds.Count(k=>!k.Contains("hills")) && none.Count*5<=each*Kinds.Length,$"{kit.Title}: nine of ten lines on level land get a wall, and four of five in all. The slowest took {slowest:0} ms",none.Select(o=>o.Why));
                var idle=kit.Pieces.Select(p=>p.M.Name).Where(n=>!used.ContainsKey(n)).ToArray();
                say(idle.Length==0,$"{kit.Title}: every one of its {kit.Pieces.Length} pieces is in some ring",idle);
                if (pictures!=null) foreach (var p in kit.Pieces) drawn.Add(($"{kit.Name}-0",Alone(p,style)));
                // What it takes: blocks of one kind whichever way they face, for every ten blocks of the line. One long plain piece shows what a wall is without its towers.
                string Tally(IEnumerable<KeyValuePair<string,double>> codes) => string.Join(", ",codes.GroupBy(c=>string.Join("-",c.Key.Split('-').Where(w=>w is not ("north" or "east" or "south" or "west" or "ns" or "we" or "ew" or "ud" or "free" or "empty" or "n" or "s" or "e" or "w" or "closed" or "left" or "up" or "down")))).Select(g=>(g.Key,Many: g.Sum(c=>c.Value))).Where(g=>g.Many>=.05).OrderByDescending(g=>g.Many).Select(g=>$"{g.Many:0.#} {g.Key}"));
                var plain=kit.Of("straight").OrderByDescending(p=>p.Ahead).ThenBy(p=>p.M.Name,StringComparer.Ordinal).First();
                Console.WriteLine($"COST {kit.Name}, whole rings: {Tally(takes.Select(t=>new KeyValuePair<string,double>(t.Key,t.Value*10.0/Math.Max(1,long_))))}");
                Console.WriteLine($"COST {kit.Name}, only {plain.M.Name}: {Tally(plain.M.Parts.Where(p=>p.At.X>0).Select(p=>new KeyValuePair<string,double>(Export.Code(style,shared.Roles[p.Role],p,blocks),10.0/plain.Ahead)))}");
                Console.WriteLine($"     {watch.Elapsed.TotalSeconds:0} s");
            }
            if (pictures!=null) Export.Pictures(pictures,shared,blocks,styles,new Dictionary<string,Module>(),null,drawn.OrderBy(d=>d.Item1).ThenBy(d=>Array.IndexOf(Kit.Kinds,d.Item2.Group)).ThenBy(d=>d.Item2.Name).Select(d=>(d.Item2,(Check)null)).ToArray());
        }
    }
}
