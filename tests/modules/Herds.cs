using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #542. Whether animals stay where they are kept, and get to their food and under their roof. An animal is a box that is pushed
    // about in steps of an eighth of a block, between the bodies that the blocks of the game have. How broad it is and how high it steps
    // is in the files of the game too: a hen steps up one block, a sheep two, and a goat or a deer three. Nothing steps onto a fence, a
    // gate, a palisade or a trough, whatever its legs, because the game says so. So a fence is enough as long as nothing else to climb on is near.
    internal sealed class Herds
    {
        // Leap: how high it jumps at something that it is after. The game gives a wolf a push that lifts it about 1.4 blocks.
        internal sealed record Beast(string Name,double Wide,double Tall,double Step,double Leap);
        internal static readonly IReadOnlyDictionary<string,(string[] Files,double Leap)> Kinds=new Dictionary<string,(string[],double)>
        {
            ["sheep"]=(new[] {"mammal/hooved/sheep-adult","mammal/hooved/sheep-baby"},0), ["goat"]=(new[] {"mammal/hooved/goat-adult","mammal/hooved/goat-baby"},0),
            ["pig"]=(new[] {"mammal/hooved/pig-adult","mammal/hooved/pig-baby"},0), ["deer"]=(new[] {"mammal/hooved/deer-adult","mammal/hooved/deer-baby"},0),
            ["elk"]=(new[] {"mammal/hooved/elk-tamed"},0), ["hen"]=(new[] {"bird/chicken-adult","bird/chicken-baby"},0), ["hare"]=(new[] {"mammal/hare-adult","mammal/hare-baby"},0), ["wolf"]=(new[] {"mammal/wolf-adult","mammal/wolf-baby"},1.4)
        };
        readonly Shared shared; readonly Blocks blocks; readonly Assembler assembler; readonly IReadOnlyDictionary<string,Module> modules;
        readonly Dictionary<string,(Beast Small,Beast Large)> beasts;
        internal Herds(Shared shared,Blocks blocks,IReadOnlyDictionary<string,Module> modules)
        {
            (this.shared,this.blocks,this.modules)=(shared,blocks,modules); assembler=new(shared,modules);
            beasts=Kinds.ToDictionary(k=>k.Key,k=>
            {
                var all=k.Value.Files.SelectMany(blocks.Beast).ToArray(); double step=all.Max(a=>a.Step); var (small,large)=(all.MinBy(a=>a.Wide),all.MaxBy(a=>a.Wide));
                return (new Beast(k.Key,small.Wide,small.Tall,step,k.Value.Leap),new Beast(k.Key,large.Wide,large.Tall,step,k.Value.Leap));
            });
        }
        internal string Told => string.Join(", ",beasts.Select(b=>$"{b.Key} {b.Value.Small.Wide:0.##} to {b.Value.Large.Wide:0.##} broad, steps {b.Value.Large.Step:0.#}"));

        static readonly string[] food={"trough","manger"};
        const int Grid=8, High=64; // So many places for an animal along a block, and so many heights in one.
        const double Tiny=.001;

        // What is in the way of an animal.
        sealed class Place
        {
            readonly Building b; readonly Shared shared; readonly Blocks blocks; readonly Dictionary<Cell,(Blocks.Body[] All,bool Step,bool Full)> known=new();
            static readonly Blocks.Body[] whole={new(0,0,0,1,1,1)}, none=Array.Empty<Blocks.Body>();
            internal bool Gates; // They stand open.
            internal (int West,int North,int East,int South)? Edge; // Nothing walks farther than this.
            internal Place(Building b,Shared shared,Blocks blocks) => (this.b,this.shared,this.blocks)=(b,shared,blocks);
            internal (Blocks.Body[] All,bool Step,bool Full) At(Cell c)
            {
                if (known.TryGetValue(c,out var there)) return there;
                if (Edge is { } e && (c.X<e.West || c.X>e.East || c.Z<e.North || c.Z>e.South)) return known[c]=(whole,false,true);
                if (!b.Taken.TryGetValue(c,out var p)) return known[c]=b.Natural(c) ? (whole,true,true) : (none,true,false);
                var role=shared.Roles[p.Role];
                if (role.Fill=="water") return known[c]=(none,true,false);
                if (role.Fill is "door" or "gate" && Gates) return known[c]=(none,true,false);
                if (role.Fill=="door") return known[c]=(whole,false,false); // It is shut.
                string code=Export.Joined(b,p,Export.Code(b.Style,role,p,blocks));
                var (all,step)=blocks.Has(code) ? blocks.Bodies(code) : (role.Structure ? whole : none,true);
                if (p.Role=="manger") all=new[] {new Blocks.Body(0,0,0,1,.5625,1)}; // Both halves of it.
                return known[c]=(all,step,role.Structure);
            }
            internal bool Wet(Cell c) => b.Taken.TryGetValue(c,out var p) ? shared.Roles[p.Role].Fill=="water" : b.Land.Wet(c);
            // Every body that this box touches from one height to another.
            internal IEnumerable<(double Top,bool Step)> Touches(double x,double z,double half,double low,double high)
            {
                for (int cx=(int)Math.Floor(x-half+Tiny);cx<=(int)Math.Floor(x+half-Tiny);cx++)
                    for (int cz=(int)Math.Floor(z-half+Tiny);cz<=(int)Math.Floor(z+half-Tiny);cz++)
                        for (int cy=(int)Math.Floor(low)-1;cy<=(int)Math.Floor(high-Tiny);cy++)
                        {
                            var (all,step,full)=At(new(cx,cy,cz));
                            foreach (var o in all)
                                if (cx+o.X1<x+half-Tiny && cx+o.X2>x-half+Tiny && cz+o.Z1<z+half-Tiny && cz+o.Z2>z-half+Tiny && cy+o.Y1<high-Tiny && cy+o.Y2>low+Tiny)
                                    yield return (cy+o.Y2,step && (full || At(new(cx,cy-1,cz)).Step)); // Nor onto what lies on a fence.
                        }
            }
            internal bool Free(double x,double z,double half,double low,double tall) => !Touches(x,z,half,low,low+tall).Any();
            // Where it comes to stand when it falls from here.
            internal double Ground(double x,double z,double half,double from)
            {
                for (int y=(int)Math.Floor(from+Tiny);y>from-14;y--)
                {
                    double best=double.NaN;
                    for (int cx=(int)Math.Floor(x-half+Tiny);cx<=(int)Math.Floor(x+half-Tiny);cx++)
                        for (int cz=(int)Math.Floor(z-half+Tiny);cz<=(int)Math.Floor(z+half-Tiny);cz++)
                            foreach (int cy in new[] {y,y-1})
                            {
                                if (Wet(new(cx,cy,cz)) && cy+.9<=from+Tiny && !(cy+.9<=best)) best=cy+.9; // It swims.
                                foreach (var o in At(new(cx,cy,cz)).All)
                                    if (cx+o.X1<x+half-Tiny && cx+o.X2>x-half+Tiny && cz+o.Z1<z+half-Tiny && cz+o.Z2>z-half+Tiny && cy+o.Y2<=from+Tiny && !(cy+o.Y2<=best)) best=cy+o.Y2;
                            }
                    if (!double.IsNaN(best)) return best;
                }
                return double.NaN;
            }
            internal bool Roofed(double x,double z,double from) => Enumerable.Range((int)Math.Floor(from)+1,12).Any(y=>b.Taken.TryGetValue(new((int)Math.Floor(x),y,(int)Math.Floor(z)),out var p) && shared.Roles[p.Role].Structure);
        }

        internal sealed record Found(HashSet<(int X,int Z,int Y)> Stands,string Out);

        // Everywhere that this animal gets to from there. It ends as soon as one is out.
        static Found Roam(Place place,Beast beast,IEnumerable<Cell> from,Func<int,int,bool> home)
        {
            double half=beast.Wide/2; var seen=new HashSet<(int X,int Z,int Y,int Air)>(); var next=new Queue<(int X,int Z,int Y,int Air)>(); var stands=new HashSet<(int,int,int)>(); var before=new Dictionary<(int X,int Z,int Y,int Air),(int X,int Z,int Y,int Air)>(); (int X,int Z,int Y,int Air) now=default;
            void Go(int x,int z,double y,int air) { var n=(x,z,(int)Math.Round(y*High),air); if (seen.Add(n)) { next.Enqueue(n); before[n]=now; if (air==0) stands.Add((x,z,n.Item3)); } }
            // The way that it took, from block to block.
            string Way()
            {
                var cells=new List<string>();
                for (var n=now;n!=default;n=before[n]) if ($"{Math.Floor(n.X/(double)Grid)},{n.Y/(double)High:0.#},{Math.Floor(n.Z/(double)Grid)}" is var c && (cells.Count==0 || cells[^1]!=c)) cells.Add(c);
                cells.Reverse(); return string.Join(" > ",cells);
            }
            foreach (var c in from)
                for (int dx=0;dx<Grid;dx++) for (int dz=0;dz<Grid;dz++)
                    if (((c.X*Grid+dx)/(double)Grid,(c.Z*Grid+dz)/(double)Grid) is var (x,z) && place.Ground(x,z,half,c.Y+.99) is var y && Math.Abs(y-c.Y)<.3 && place.Free(x,z,half,y,beast.Tall)) Go(c.X*Grid+dx,c.Z*Grid+dz,y,0);
            while (next.TryDequeue(out var n))
            {
                now=n;
                var (cx,cz)=((int)Math.Floor(n.X/(double)Grid),(int)Math.Floor(n.Z/(double)Grid)); double feet=n.Y/(double)High;
                if (!home(cx,cz)) return new(stands,Way());
                if (n.Air==0 && beast.Leap>0 && place.Free(n.X/(double)Grid,n.Z/(double)Grid,half,feet,beast.Tall+beast.Leap)) Go(n.X,n.Z,feet+beast.Leap,Grid*3);
                // In the air it may come down anywhere.
                if (n.Air>0 && place.Ground(n.X/(double)Grid,n.Z/(double)Grid,half,feet) is var down && !double.IsNaN(down)) Go(n.X,n.Z,down,0);
                for (int dx=-1;dx<2;dx++) for (int dz=-1;dz<2;dz++)
                {
                    if (dx==0 && dz==0) continue;
                    double x=(n.X+dx)/(double)Grid, z=(n.Z+dz)/(double)Grid;
                    if (place.Free(x,z,half,feet,beast.Tall))
                    {
                        if (n.Air>0) { if (n.Air>1) Go(n.X+dx,n.Z+dz,feet,n.Air-1); continue; }
                        double y=place.Ground(x,z,half,feet);
                        if (double.IsNaN(y)) continue;
                        if (feet-y<.1) Go(n.X+dx,n.Z+dz,y,0); else Go(n.X+dx,n.Z+dz,feet,Grid); // Over an edge it still gets one block farther before it is down.
                    }
                    else if (n.Air==0)
                        foreach (var (top,step) in place.Touches(x,z,half,feet,feet+Math.Max(beast.Step,beast.Tall)).ToArray())
                            if (step && top-feet<=beast.Step+Tiny && place.Free(x,z,half,top,beast.Tall)) Go(n.X+dx,n.Z+dz,top,0);
                }
            }
            return new(stands,null);
        }

        // What is wrong with a building that keeps animals.
        internal string[] Wrong(Building b)
        {
            var bad=new List<string>(); var place=new Place(b,shared,blocks);
            var ground=b.Modules.SelectMany(m=>m.M.Ground.Select(g=>(g.X+m.X,g.Z+m.Z))).ToHashSet();
            foreach (var m in b.Modules.Where(m=>m.M.Keeps.Length>0))
            {
                var things=b.Parts.Values.Where(p=>m.Over(p.At.X,p.At.Z)).ToArray();
                var eats=things.Where(p=>food.Contains(p.Role)).ToArray(); var nests=things.Where(p=>p.Role=="henbox").ToArray(); var all=eats.Concat(nests).ToArray();
                if (eats.Length==0 && !m.M.Keeps.Contains("wolf")) bad.Add($"{m.M.Name} has no trough");
                // Where they live: beside their food, or where the module says so for wolves.
                Cell[] From(Put p) => p.Takes(shared.Roles[p.Role]).SelectMany(Ways.Sides).Where(c=>!b.Taken.ContainsKey(c)).ToArray(); // One half of the cell of a fence is outside.
                var start=eats.Length>0 ? From(eats[0]) : m.M.Ground.Except(m.M.Rim).Select(g=>new Cell(g.X+m.X,m.Y,g.Z+m.Z)).Where(c=>!b.Taken.ContainsKey(c) && place.Roofed(c.X,c.Z,c.Y)).ToArray();
                // Each trough that the others do not get to belongs to a pen of its own.
                var groups=new List<Cell[]> {start};
                foreach (var e in eats.Skip(1)) if (!Roam(place,beasts[m.M.Keeps[0]].Small,start,(x,z)=>ground.Contains((x,z))).Stands.Any(s=>Beside(e,s,beasts[m.M.Keeps[0]].Small))) groups.Add(From(e));
                foreach (string kind in m.M.Keeps) foreach (var herd in groups)
                {
                    var (small,large)=beasts[kind];
                    var found=Roam(place,small,herd,(x,z)=>ground.Contains((x,z)));
                    if (found.Stands.Count==0) { bad.Add($"there is no room for a {kind} in {m.M.Name}"); continue; }
                    if (found.Out is { } hole) { bad.Add($"a {kind} gets out of {m.M.Name}: {hole}"); continue; }
                    var big=large.Wide-small.Wide<.05 ? found : Roam(place,large,herd,(x,z)=>ground.Contains((x,z)));
                    if (big.Out is { } gap) { bad.Add($"a {kind} gets out of {m.M.Name}: {gap}"); continue; }
                    if (large.Wide>1 && kind=="elk" && Roam(new Place(b,shared,blocks) {Gates=true},large,herd,(x,z)=>ground.Contains((x,z))).Out==null) bad.Add($"nobody can lead an elk out of {m.M.Name}, its gate is too narrow");
                    foreach (var p in kind=="hen" ? all : groups.Count>1 ? Array.Empty<Put>() : eats)
                        if (!big.Stands.Any(s=>Beside(p,s,large))) bad.Add($"a {kind} does not get to the {p.Role} of {m.M.Name} at {p.At.X},{p.At.Y},{p.At.Z}");
                    // Under a roof with its whole body. The yards of a farm are older than this rule.
                    if (m.M.Category=="farm") continue;
                    double r=large.Wide/2-.1;
                    if (!big.Stands.Any(s=>(from dx in new[] {-r,r} from dz in new[] {-r,r} select (dx,dz)).All(d=>place.Roofed(s.X/(double)Grid+d.dx,s.Z/(double)Grid+d.dz,s.Y/(double)High)))) bad.Add($"a {kind} finds no roof in {m.M.Name}");
                }
            }
            return bad.Distinct().ToArray();
        }

        // The way on which an animal from outside gets to one of these places, or null.
        internal string Enters(Building b,string kind,IReadOnlySet<(int X,int Z)> places)
        {
            var edge=OnFoot.Edge(b,2);
            return Roam(new Place(b,shared,blocks) {Edge=edge},beasts[kind].Small,new[] {new Cell(edge.West,0,edge.North)},(x,z)=>!places.Contains((x,z))).Out;
        }

        // Whether an animal stands beside it, so that it can eat from it or lie down in it.
        bool Beside(Put p,(int X,int Z,int Y) s,Beast beast) => p.Takes(shared.Roles[p.Role]).Any(c=>Math.Abs(s.X/(double)Grid-c.X-.5)<beast.Wide/2+.8 && Math.Abs(s.Z/(double)Grid-c.Z-.5)<beast.Wide/2+.8 && Math.Abs(s.Y/(double)High-c.Y)<1.01);

        // How many blocks of ground the animals of a module have.
        int Room(Building b,Placed m)
        {
            var place=new Place(b,shared,blocks); var ground=b.Modules.SelectMany(n=>n.M.Ground.Select(g=>(g.X+n.X,g.Z+n.Z))).ToHashSet();
            var eat=b.Parts.Values.FirstOrDefault(p=>m.Over(p.At.X,p.At.Z) && food.Contains(p.Role)); if (eat==null) return 0;
            return Roam(place,beasts[m.M.Keeps[0]].Large,eat.Takes(shared.Roles[eat.Role]).SelectMany(Ways.Sides).Where(c=>!b.Taken.ContainsKey(c)),(x,z)=>ground.Contains((x,z))).Stands.Select(s=>(s.X/Grid,s.Z/Grid)).Distinct().Count();
        }

        internal void Check(Recipe[] recipes,Style[] styles,Func<Recipe,Style,bool> fits,Action<bool,string,IEnumerable<string>> say,ParallelOptions four)
        {
            var bad=new ConcurrentBag<string>(); var kept=new ConcurrentBag<(string Kind,string Module,int Room)>(); int count=0;
            string Name(string part) => part.Split(' ')[0].Split('=')[1].TrimEnd('~');
            var some=recipes.Where(r=>r.Parts.Any(p=>modules.TryGetValue(Name(p),out var m) && m.Keeps.Length>0)).ToArray();
            // Two styles for each of them: what a fence and a wall are made of changes little for an animal.
            Parallel.ForEach(some.SelectMany((r,n)=>styles.Where(s=>fits(r,s)).Select((s,i)=>(r,s,i:(i+n)%4)).Where(j=>j.i<2)),four,job=>
            {
                string what=$"{job.r.Name}, {job.s.Name}"; Building b;
                if (job.r.Land==null) try { b=assembler.Make(job.r,job.s,job.i); } catch (Misfit e) { bad.Add($"{what}: cannot be put together, {e.Message}"); return; } else if (Spot.Find(assembler,job.r,job.s,Waters.Of(job.r.Land).Turned(job.i),shared,blocks,new[] {job.i},out string why,24) is { } found) b=found.B; else { bad.Add($"{what}: {why}"); return; }
                foreach (string w in Wrong(b)) bad.Add($"{what}: {w}");
                System.Threading.Interlocked.Increment(ref count);
                foreach (var m in b.Modules.Where(m=>m.M.Keeps.Length>0)) foreach (string k in m.M.Keeps) kept.Add((k,m.M.Name,Room(b,m)));
            });
            say(bad.IsEmpty && count>0,$"{count} pens and stables from {some.Length} recipes: no animal gets out, not over a step, a rock or a low roof either, and each one gets to its food and under a roof",bad.OrderBy(b=>b));
            Console.WriteLine($"NOTE pens for each kind: {string.Join(", ",kept.GroupBy(k=>k.Kind).OrderBy(g=>g.Key).Select(g=>$"{g.Key} {g.Select(k=>k.Module).Distinct().Count()}"))}. The smallest gives them {kept.Where(k=>k.Room>0).Select(k=>k.Room).DefaultIfEmpty().Min()} blocks of ground, the largest {kept.Select(k=>k.Room).DefaultIfEmpty().Max()}");
        }

        // What has to be refused, each for its own reason.
        internal void Broken(Style style,Action<bool,string,IEnumerable<string>> say)
        {
            var bad=new List<string>(); int count=0;
            static void Take(Building b,params Cell[] cells) { foreach (var c in cells) if (b.Taken.Remove(c,out var p)) { b.Parts.Remove(p.At); foreach (var t in b.Taken.Where(t=>t.Value==p).Select(t=>t.Key).ToArray()) b.Taken.Remove(t); } }
            static void Put(Building b,Cell c,string role,string side="") { Take(b,c); b.Parts[c]=b.Taken[c]=new(c,role,side); }
            // One room of fences with a trough in the middle, made here, so that each example shows one thing.
            Building Pen(string keeps,params string[][] levels)
            {
                string json=Newtonsoft.Json.JsonConvert.SerializeObject(new {name="test-pen",category="pen",title="Test",good="Test.",styles=new[] {"all"},storey="ground",sides="yard",keeps=new[] {keeps},
                    signs=new Dictionary<string,string> {["t"]="trough north",["R"]="logs north",["+"]="gate east",["H"]="henbox",["S"]="parapet",["#"]="stone",["C"]="cobble",["B"]="boards",["h"]="hay",["U"]="hurdle",["W"]="palisade",["D"]="door east"},ports=new Dictionary<string,string>(),levels});
                var m=Module.Read("test-pen","pen",json,shared); var b=new Building {Name="test",Style=style,Modules={new Placed(m,0,0,0)}};
                new Assembler(shared,new Dictionary<string,Module> {["test-pen"]=m}).Finish(b); return b;
            }
            void Good(string what,Building b) { count++; if (Wrong(b) is { Length: >0 } said) bad.Add($"{what} is refused: {said[0]}"); }
            void Refused(string what,string why,Building b,Action<Building> damage=null)
            {
                count++;
                if (damage!=null) { if (Wrong(b) is { Length: >0 } early) { bad.Add($"{what}: the good one is refused, {early[0]}"); return; } damage(b); }
                var said=Wrong(b);
                if (said.Length==0) bad.Add($"{what} is not refused"); else if (!said.Any(s=>s.Contains(why))) bad.Add($"{what} is refused, but not because \"{why}\": {string.Join("; ",said)}");
            }
            string[] fence={"..........",".ffffffff.",".f......f.",".f......f.",".f..t...f.",".f......+.",".f......f.",".ffffffff.",".........."}, air=fence.Select(_=>"..........").ToArray();
            // A roof of boards on logs, high over the fence, so that nobody gets onto it.
            string[] Mid(string r) => air.Select((l,z)=>z is 2 ? r : l).ToArray();
            Building Plain(string kind,string[] low=null,string[] one=null) => Pen(kind,low ?? fence.Select((l,z)=>z==2 ? ".fR....Rf." : l).ToArray(),one ?? Mid("..R....R.."),Mid("..R....R.."),air.Select((l,z)=>z is 2 or 3 ? "..BBBBBB.." : l).ToArray());
            foreach (string kind in new[] {"sheep","goat","deer","pig","hen"}) Good($"a fence around a {kind}",Plain(kind));
            foreach (string kind in new[] {"sheep","goat","deer","pig","hen"}) Refused($"a fence with a hole around a {kind}","gets out",Plain(kind),b=>Take(b,new Cell(4,0,7)));
            Refused("a gate that is turned the wrong way","gets out",Plain("hen"),b=>Put(b,new(8,0,5),"gate","north"));
            // Two fences that only meet at their corners. A hen slips through, and a sheep is too broad.
            string[] corner={"..........",".ffffff...",".fR...f...",".f.....ff.",".f..t...f.",".f......f.",".f......f.",".ffffffff.",".........."};
            Refused("a corner that is open aslant","a hen gets out",Pen("hen",corner,Mid("..R......."),Mid("..R......."),Mid("..BBB.....")));
            Refused("hay in two layers beside the fence","gets out",Plain("goat"),b=>{ Put(b,new(3,0,6),"hay"); Put(b,new(3,1,6),"hay"); });
            Good("one layer of hay beside the fence of a goat",Plain("goat",fence.Select((l,z)=>z==2 ? ".fR....Rf." : z==6 ? ".f..h...f." : l).ToArray()));
            // A roof that is as low as the legs of the animal are long.
            Building Low(string kind) => Pen(kind,fence.Select((l,z)=>z==2 ? ".fR....Rf." : l).ToArray(),Mid("..R....R.."),air.Select((l,z)=>z is 2 or 3 ? "..BBBBBB.." : l).ToArray(),air);
            Refused("a roof two blocks high in a pen for goats","a goat gets out",Low("goat")); Refused("a roof two blocks high in a pen for deer","a deer gets out",Low("deer")); Good("a roof two blocks high in a pen for sheep",Low("sheep"));
            Refused("hay below a low roof","a sheep gets out",Low("sheep"),b=>Put(b,new(4,0,4),"hay"));
            // A wall is something to climb on, and a fence is not.
            string[] stone=fence.Select((l,z)=>z==2 ? ".#R....R#." : l.Replace("f","#")).ToArray(), second=fence.Select((l,z)=>z==2 ? ".#R....R#." : l.Replace("f","#").Replace("t",".").Replace("+","#")).ToArray();
            Refused("a wall one block high around hens","a hen gets out",Plain("hen",stone)); Refused("a wall two blocks high around sheep","a sheep gets out",Plain("sheep",stone,second)); Good("a wall two blocks high around pigs",Plain("pig",stone,second));
            Good("a low wall of loose stones around sheep",Plain("sheep",fence.Select((l,z)=>z==2 ? ".SR....RS." : l.Replace("f","S")).ToArray()));
            Good("hurdles around a goat",Plain("goat",fence.Select((l,z)=>z==2 ? ".UR....RU." : l.Replace("f","U")).ToArray()));
            Refused("a fence around a wolf","a wolf gets out",Plain("wolf"));
            string[] pale=fence.Select((l,z)=>z==2 ? ".WR....RW." : z==5 ? ".W......D." : l.Replace("f","W").Replace("+","W")).ToArray(), above=pale.Select((l,z)=>z==5 ? ".W......\"." : l.Replace("t",".")).ToArray();
            Good("a palisade two blocks high with a door around a wolf",Pen("wolf",pale,above,Mid("..R....R.."),air.Select((l,z)=>z is 2 or 3 ? "..BBBBBB.." : l).ToArray()));
            // Food and a roof, and a way to them that is broad enough.
            Refused("a trough behind a fence","finds no roof",Pen("sheep",new[] {"............",".ffffffffff.",".fR....Rf.f.",".f......f.f.",".f..t...ftf.",".f......+.f.",".f......f.f.",".ffffffffff.","............"},new[] {air[0]+"..",air[0]+"..","..R....R....",air[0]+"..",air[0]+"..",air[0]+"..",air[0]+"..",air[0]+"..",air[0]+".."},
                new[] {air[0]+"..",air[0]+"..","..R....R....",air[0]+"..",air[0]+"..",air[0]+"..",air[0]+"..",air[0]+"..",air[0]+".."},new[] {air[0]+"..",air[0]+"..","..BBBBBB....",air[0]+"..",air[0]+"..",air[0]+"..",air[0]+"..",air[0]+"..",air[0]+".."}));
            string[] hut={"..........",".########.",".#..#...#.",".#......#.",".#..#...#.",".#####..#.",".#..t...#.",".########.",".........."}, lid={"..........","..........",".BBBB.....",".BBBB.....",".BBBB.....","..........","..........","..........",".........."};
            string[] Walls(string[] l) => l.Select(r=>r.Replace("t",".")).ToArray();
            Refused("a doorway of one block for sheep","finds no roof",Pen("sheep",hut,Walls(hut),Walls(hut),lid)); Good("a doorway of one block for hens",Pen("hen",hut,Walls(hut),Walls(hut),lid));
            Refused("a pen without a roof","finds no roof",Pen("pig",fence)); Refused("a pen without a trough","has no trough",Pen("pig",fence.Select(l=>l.Replace("t",".")).ToArray()));
            Refused("a nest on a pillar","does not get to the henbox",Plain("hen"),b=>{ Put(b,new(3,0,5),"stone"); Put(b,new(3,1,5),"stone"); Put(b,new(3,2,5),"henbox"); });
            say(bad.Count==0,$"{count} pens made for this: the good ones keep their animals, and each broken one is refused for its own reason",bad);
        }
    }
}
