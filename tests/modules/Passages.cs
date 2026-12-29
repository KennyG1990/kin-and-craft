using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #569. A maze, a tunnel and a secret room have a way in and a way out, and somebody walks both. A maze turns more than a street does.
    // Nobody sees a secret room from the rooms of everybody. No bed, no workplace and no food lies behind a maze.
    internal sealed class Passages
    {
        readonly Shared shared; readonly Blocks blocks; readonly IReadOnlyDictionary<string,Module> modules; readonly Assembler assembler; readonly Style style;
        internal Passages(Shared shared,Blocks blocks,IReadOnlyDictionary<string,Module> modules,Style style) { (this.shared,this.blocks,this.modules,this.style)=(shared,blocks,modules,style); assembler=new(shared,modules); }

        // Earth without an end, so that one room below ground can be looked at alone.
        static readonly Land deep=new("deep",(_,_)=>8);
        static bool Under(Module m) => m.Storey is "under" or "rock";

        Building Alone(Module m) => assembler.Make(new("test",new[] {$"a={m.Name}"},m.Ports.Where(p=>!Under(m) && p.Kind is "door" or "wide").Where(p=>p.Feet[0].Y==m.Level).Select(p=>$"a.{p.Mark}").ToArray()),style,0,Under(m) ? deep : null,null,false);

        // Everywhere that somebody gets to. Shut: cells that are closed for this walk. Inside: only on the plan of this module.
        Ways Walk(Building b,Cell from,IEnumerable<Cell> shut=null,int inside=-1,bool ladders=false)
        {
            var no=(shut ?? Array.Empty<Cell>()).SelectMany(c=>new[] {c,Dir.Step(c,"up")}).ToHashSet(); var m=inside<0 ? null : b.Modules[inside];
            return OnFoot.Walk(c=>no.Contains(c) || m!=null && !m.Over(c.X,c.Z) ? new(false,float.NaN) : OnFoot.In(b,shared,c),
                b.Parts.Values.Where(p=>p.Role=="door" && !no.Contains(p.At)).Select(p=>(p.At,p.Side)),from,OnFoot.Edge(b,4),!ladders ? null : b.Parts.Values.Where(p=>p.Role is "ladder" or "hatch").Select(p=>p.At).ToHashSet());
        }
        // One step inside of every way into a module.
        (char Mark,Cell At)[] Ends(Building b,Placed m)
        {
            // On a stone path one stands a little lower than on the ground beside it.
            var ground=new Ground(c=>OnFoot.In(b,shared,c)); Cell Foot(Cell c) => float.IsNaN(ground.Feet(c)) && !float.IsNaN(ground.Feet(Dir.Step(c,"down"))) ? Dir.Step(c,"down") : c;
            return m.M.Ports.Where(p=>p.Kind is "door" or "path" or "wide" or "arch" or "portal").Select(p=>(p.Mark,Foot(Dir.Step(m.Port(p).Feet[0],Dir.Back(m.Port(p).Side))))).ToArray();
        }

        // ---- Mazes, tunnels and posts

        internal string[] Through(Building b,int at,bool maze)
        {
            var m=b.Modules[at]; var ends=Ends(b,m); var bad=new List<string>(); if (ends.Length<2) return maze ? new[] {$"{m.M.Name} has only one way in"} : Array.Empty<string>();
            var steps=new List<(int Way,int Line)>();
            for (int i=0;i<ends.Length;i++)
            {
                var there=Walk(b,ends[i].At,null,at);
                foreach (var e in ends.Skip(i+1))
                    if (!there.Everywhere().ContainsKey(e.At)) bad.Add($"there is no way through {m.M.Name} from {ends[i].Mark} to {e.Mark}");
                    else steps.Add((Steps(b,m,ends[i].At,e.At),Math.Abs(ends[i].At.X-e.At.X)+Math.Abs(ends[i].At.Z-e.At.Z)));
            }
            if (!maze || bad.Count>0) return bad.ToArray();
            var free=Free(b,m,ends[0].At); int dead=free.Count(c=>Near(c).Count(free.Contains)==1 && !ends.Any(e=>e.At==c)), forks=free.Count(c=>Near(c).Count(free.Contains)>2);
            if (!steps.Any(s=>s.Way>=s.Line*1.3)) bad.Add($"{m.M.Name} is no maze, one walks straight through it");
            if (forks>0 && dead<2) bad.Add($"{m.M.Name} has no dead ends");
            return bad.ToArray();
        }
        static IEnumerable<Cell> Near(Cell c) => Dir.All.Select(d=>Dir.Step(c,d));
        HashSet<Cell> Free(Building b,Placed m,Cell from) => Walk(b,from,null,b.Modules.IndexOf(m)).Everywhere().Keys.ToHashSet();
        int Steps(Building b,Placed m,Cell a,Cell z)
        {
            var free=Free(b,m,a); var far=new Dictionary<Cell,int> {[a]=0}; var next=new Queue<Cell>(new[] {a});
            while (next.TryDequeue(out var c)) foreach (var n in Near(c).SelectMany(n=>new[] {n,Dir.Step(n,"up"),Dir.Step(n,"down")}).Where(free.Contains)) if (far.TryAdd(n,far[c]+1)) next.Enqueue(n);
            return far.GetValueOrDefault(z,int.MaxValue);
        }

        // No creature appears in a room below ground, whatever it is joined to: the next room may have no lamp near the door.
        string[] Unlit(Building b,Cell from)
        {
            var light=Library.Check.Lit(b,shared,blocks); var there=Walk(b,from).Everywhere().Keys.Where(c=>light.GetValueOrDefault(c)<8 && b.Taken.GetValueOrDefault(Dir.Step(c,"down"))?.Role!="stairs").ToArray();
            return b.Modules.Where(m=>Under(m.M)).Select(m=>(m,c:there.Where(c=>m.Over(c.X,c.Z) && c.Y>=m.Y && c.Y<m.Ceiling).ToArray())).Where(d=>d.c.Length>0).Select(d=>$"{d.c.Length} cells of {d.m.M.Name} are too dark, such as {d.c[0]}").ToArray();
        }

        // Every end below ground joins every other one, and somebody walks from one piece into the other.
        internal void Lego(Action<bool,string,IEnumerable<string>> say,ParallelOptions four)
        {
            var bad=new ConcurrentBag<string>(); int joined=0;
            var under=modules.Values.Where(m=>m.Storey=="under").OrderBy(m=>m.Name,StringComparer.Ordinal).SelectMany(m=>m.Ports.Where(p=>p.Kind=="door").Select(p=>(M:m,P:p))).ToArray();
            // Those that come up to the daylight begin with a door below the ground.
            var up=modules.Values.Where(m=>m.Storey=="ground" && m.Level==4).OrderBy(m=>m.Name,StringComparer.Ordinal).SelectMany(m=>m.Ports.Where(p=>p.Kind=="door" && p.Feet[0].Y<m.Level).Select(p=>(M:m,P:p))).ToArray();
            var pairs=(from i in Enumerable.Range(0,under.Length) from k in Enumerable.Range(0,i+1) from flip in new[] {"","~"} where under[i].M.Apart || under[k].M.Apart select (A:under[i],B:under[k],flip,Land:deep)).Concat(from a in up from b in under from flip in new[] {"","~"} where (a.M.Apart || b.M.Apart) && b.M.Parts.Max(p=>p.At.Y)-b.P.Feet[0].Y<4 select (A:a,B:b,flip,Land:(Land)null)).ToArray();
            // A room with stairs in it needs a house above them, and a second way that has to lead somewhere needs another room.
            static Port Stair(Module m) => m.Ports.FirstOrDefault(p=>p.Kind=="stairs" && p.Must);
            static string[] More(string id,Module m,char used) => m.Ports.Where(p=>p.Must && p.Kind=="door" && p.Mark!=used).Select(p=>$"{id}{p.Mark}=barrel-cellar 1 to {id}.{p.Mark}").ToArray();
            pairs=pairs.Where(p=>Stair(p.A.M)==null || Stair(p.B.M)==null).Select(p=>Stair(p.B.M)==null ? p : (p.B,p.A,p.flip,p.Land)).Where(p=>Stair(p.Item2.M)==null && !(p.Item1.M.Storey=="under" && p.Item2.M.Storey=="ground")).ToArray();
            Parallel.ForEach(pairs,four,job=>
            {
                string what=$"{job.A.M.Name} {job.A.P.Mark} and {job.B.M.Name}{job.flip} {job.B.P.Mark}";
                try
                {
                    var b=assembler.Make(new("test",(Stair(job.A.M) is { } up ? new[] {"h=cellar-way",$"a={job.A.M.Name} {up.Mark} to h.4"} : new[] {$"a={job.A.M.Name}"}).Append($"b={job.B.M.Name}{job.flip} {job.B.P.Mark} to a.{job.A.P.Mark}")
                        .Concat(More("a",job.A.M,job.A.P.Mark)).Concat(More("b",job.B.M,job.B.P.Mark)).ToArray(),Array.Empty<string>()),style,0,Stair(job.A.M)==null ? job.Land : null,null,false);
                    Placed one=b.Modules.First(m=>m.M.Name==job.A.M.Name),two=b.Modules.Last(m=>m.M.Name==job.B.M.Name);
                    var from=Ends(b,one).First(e=>e.Mark==job.A.P.Mark).At; var there=Walk(b,from).Everywhere();
                    var lost=Ends(b,two).Where(e=>!there.ContainsKey(e.At)).ToArray();
                    if (lost.Length>0) bad.Add($"{what}: nobody gets to {lost[0].Mark}"); else if (Unlit(b,from) is { Length: >0 } dark) bad.Add($"{what}: {dark[0]}"); else System.Threading.Interlocked.Increment(ref joined);
                }
                catch (Misfit e) { bad.Add($"{what}: {e.Message}"); }
            });
            say(bad.IsEmpty,$"{joined} pairs of the {under.Length+up.Length} doors of {under.Concat(up).Select(a=>a.M.Name).Distinct().Count()} rooms and tunnels below ground join. Somebody walks from one into the other, and no cell is dark",bad.OrderBy(b=>b));
        }

        // ---- Secret rooms

        // Where everybody is, where the hidden room is, and the places where one gets in. All in the cells of the module as it is drawn.
        internal sealed record Secret(Cell Front,Cell Hidden,Cell[] Ways,bool Ladder=false);
        internal static readonly IReadOnlyDictionary<string,Secret> Secrets=new Dictionary<string,Secret>
        {
            ["book-room"]=new(new(5,0,7),new(3,0,1),new Cell[] {new(7,0,3),new(2,0,0)}), ["hearth-room-behind"]=new(new(5,0,8),new(3,0,2),new Cell[] {new(1,0,4),new(0,0,2)}),
            ["low-floor"]=new(new(6,0,5),new(6,4,2),new Cell[] {new(3,4,1),new(9,4,1)}), ["trapdoor-room"]=new(new(5,4,4),new(4,0,3),new Cell[] {new(1,0,4)},true),
            ["double-wall-house"]=new(new(6,0,7),new(6,0,1),new Cell[] {new(1,0,2),new(12,0,1)}), ["closet-stairs"]=new(new(5,0,7),new(5,4,5),new Cell[] {new(2,0,6),new(8,0,6)}),
            ["barrel-wall"]=new(new(3,0,6),new(3,0,2),new Cell[] {new(7,0,3),new(2,0,0)}), ["hay-room"]=new(new(5,0,7),new(5,0,3),new Cell[] {new(2,0,2),new(8,0,4)}),
            ["vine-room"]=new(new(5,0,6),new(5,0,3),new Cell[] {new(2,0,4),new(8,0,4)})
        };
        static readonly HashSet<string> clear=new() {"window","glass","fence","gate","parapet","hurdle","ladder","chair","table","bed","chest","crate","vessel","planter","firepit","shelf","rack","rug"};
        bool Dark(Building b,Cell c) => b.Taken.TryGetValue(c,out var p) ? p.Role is "vines" or "vinetip" or "door" || !clear.Contains(p.Role) && !shared.Roles[p.Role].In.Open && !shared.Roles[p.Role].Light : b.Natural(c);
        bool Sees(Building b,Cell eye,Cell to)
        {
            double x=eye.X+.5,y=eye.Y+1.6,z=eye.Z+.5,dx=to.X+.5-x,dz=to.Z+.5-z;
            foreach (double h in new[] {.6,1.5})
            {
                double dy=to.Y+h-y; int n=(int)(Math.Sqrt(dx*dx+dy*dy+dz*dz)*12)+1; bool shut=false;
                for (int i=1;i<n && !shut;i++) { var c=new Cell((int)Math.Floor(x+dx*i/n),(int)Math.Floor(y+dy*i/n),(int)Math.Floor(z+dz*i/n)); shut=c!=to && Dark(b,c); }
                if (!shut) return true;
            }
            return false;
        }

        internal string[] Hides(Building b,Secret s)
        {
            var bad=new List<string>(); var m=b.Modules[0]; string name=m.M.Name; Cell front=m.To(s.Front),hidden=m.To(s.Hidden); var ways=s.Ways.Select(w=>m.To(w)).ToArray(); bool alone=b.Land==deep;
            // With every way shut nobody gets in. With one of them open somebody does.
            var open=Walk(b,front,ways).Everywhere(); if (open.ContainsKey(hidden)) return new[] {$"{name} has another way into its hidden room"};
            if (float.IsNaN(new Ground(c=>OnFoot.In(b,shared,c)).Feet(front))) return new[] {$"nobody can stand in the front of {name}"};
            var room=Walk(b,hidden,ways).Everywhere();
            for (int i=0;i<ways.Length;i++)
            {
                var others=ways.Where((_,k)=>k!=i).ToArray(); var out_=Walk(b,hidden,others).Everywhere();
                // The end of a tunnel: here it is enough to get as far as the door.
                if (!out_.ContainsKey(front) && !(alone && Dir.All.Any(d=>room.ContainsKey(Dir.Step(ways[i],d))) && m.M.Ports.Any(p=>m.Port(p).Feet.Contains(ways[i])))) bad.Add($"nobody leaves the hidden room of {name} through way {i+1}");
            }
            if (s.Ladder) { if (!Walk(b,hidden,ways,-1,true).Everywhere().ContainsKey(front)) bad.Add($"the ladder of {name} does not lead out"); } else if (ways.Length<2) bad.Add($"the hidden room of {name} has only one way");
            // From further than two steps nobody sees into it.
            var inside=room.Keys.Where(c=>m.Over(c.X,c.Z) && !m.M.Ports.Any(p=>m.Port(p).Feet.Contains(c))).ToArray();
            foreach (var eye in open.Keys.Where(c=>ways.All(w=>Math.Abs(w.X-c.X)+Math.Abs(w.Z-c.Z)+Math.Abs(w.Y-c.Y)>2)).OrderBy(c=>c.Y).ThenBy(c=>c.X).ThenBy(c=>c.Z))
                if (inside.FirstOrDefault(c=>Sees(b,eye,c),new(0,-99,0)) is { Y: > -99 } seen) { bad.Add($"somebody at {eye.X},{eye.Y},{eye.Z} sees the hidden room of {name} at {seen.X},{seen.Y},{seen.Z}"); break; }
            return bad.ToArray();
        }
        Building House(string name) => name=="barrel-wall" ? assembler.Make(new("test",new[] {"a=barrel-wall","b=barrel-cellar 1 to a.2"},Array.Empty<string>()),style,0,deep,null,false) : name=="trapdoor-room" ? assembler.Make(new("test",new[] {"a=trapdoor-room","t=propped-tunnel 1 to a.2","x=thicket-exit 1 to t.2"},Array.Empty<string>()),style) : Alone(modules[name]);

        // ---- Two flights around one cage

        // Between the lowest floor and the highest one, nobody gets from one flight to the other. The last step needs the room above it, so it is left out.
        string[] Flights(Building b)
        {
            var m=b.Modules[0]; var ends=Ends(b,m); Cell one=ends.First(e=>e.Mark=='5').At,two=ends.First(e=>e.Mark=='6').At; int top=m.M.Ports.Max(p=>p.Feet[0].Y); var bad=new List<string>();
            Dictionary<Cell,int> From(Cell c) => OnFoot.Walk(k=>k.Y<1 || k.Y>=top || !m.Over(k.X,k.Z) ? new(false,k.Y<1 ? 1 : float.NaN) : OnFoot.In(b,shared,k),Array.Empty<(Cell,string)>(),c,OnFoot.Edge(b,4)).Everywhere().Keys.ToDictionary(k=>k,_=>1);
            var (a,z)=(From(one),From(two)); if (a.Keys.Any(z.ContainsKey)) bad.Add($"the two flights of {m.M.Name} meet");
            foreach (var f in new[] {a,z}) if (!f.Keys.Any(k=>k.Y==1) || !f.Keys.Any(k=>k.Y==top-2)) bad.Add($"a flight of {m.M.Name} does not go all the way");
            return bad.ToArray();
        }

        // ---- What lies behind a maze

        static readonly HashSet<string> needed=new() {"bed","anvil","forge","firepit","oven","bloomery","mold","quern","press","churn","barrel","vessel","crate","chest","shelf"};
        internal string[] Behind(Building b)
        {
            var mazes=b.Modules.Where(m=>m.M.Category=="maze").ToArray(); if (mazes.Length==0) return Array.Empty<string>();
            bool In(Cell c) => mazes.Any(m=>m.Over(c.X,c.Z) && c.Y>=m.Y && c.Y<=m.Ceiling && !b.Modules.Any(o=>o.M.Category!="maze" && o.Over(c.X,c.Z) && c.Y>=o.Y && c.Y<=o.Ceiling));
            var edge=OnFoot.Edge(b,4); var start=new Cell(edge.West,0,edge.North);
            var there=OnFoot.Walk(c=>In(c) ? new(false,float.NaN) : OnFoot.In(b,shared,c),b.Parts.Values.Where(p=>p.Role=="door").Select(p=>(p.At,p.Side)),start,edge).Everywhere();
            return b.Parts.Values.Where(p=>needed.Contains(p.Role)).Where(p=>In(p.At) || !Dir.All.Append("up").Any(d=>there.ContainsKey(Dir.Step(p.At,d)) || there.ContainsKey(Dir.Step(Dir.Step(p.At,d),"down")))).Select(p=>$"the {p.Role} at {p.At.X},{p.At.Y},{p.At.Z} lies behind a maze").ToArray();
        }

        internal void Check(IEnumerable<Recipe> recipes,Style[] styles,Func<Recipe,Style,bool> fits,Action<bool,string,IEnumerable<string>> say,ParallelOptions four)
        {
            var bad=new List<string>(); int ends=0; var all=modules.Values.Where(m=>m.Category is "maze" or "tunnel" or "outpost" && m.Needs.Count==0 && m.Ports.Count(p=>p.Kind is "door" or "path")>1).OrderBy(m=>m.Name,StringComparer.Ordinal).ToArray();
            var told=new List<string>();
            foreach (var m in all)
                try { var b=Alone(m); ends+=m.Ports.Length; bad.AddRange(Through(b,0,m.Category=="maze")); if (m.Category=="maze") { var e=Ends(b,b.Modules[0]); var free=Free(b,b.Modules[0],e[0].At); told.Add($"{m.Name} {string.Join('/',e.Skip(1).Select(x=>Steps(b,b.Modules[0],e[0].At,x.At)))} steps, {free.Count(c=>Near(c).Count(free.Contains)==1 && !e.Any(x=>x.At==c))} dead ends"); } }
                catch (Misfit e) { bad.Add($"{m.Name}: {e.Message}"); }
            foreach (var m in modules.Values.Where(m=>m.Category=="maze" && !all.Contains(m))) bad.Add($"{m.Name} has only one way in");
            say(bad.Count==0,$"somebody walks through {all.Count(m=>m.Category=="maze")} mazes and {all.Count(m=>m.Category!="maze")} tunnels and posts from each of their {ends} ways to every other one",bad);
            Console.WriteLine($"NOTE {string.Join("; ",told)}");
            Lego(say,four);
            bad.Clear(); foreach (var m in modules.Values.Where(m=>m.Category=="secret").OrderBy(m=>m.Name,StringComparer.Ordinal)) if (!Secrets.TryGetValue(m.Name,out var s)) bad.Add($"nobody has said where the hidden room of {m.Name} is"); else try { bad.AddRange(Hides(House(m.Name),s)); } catch (Misfit e) { bad.Add($"{m.Name}: {e.Message}"); }
            say(bad.Count==0,$"{Secrets.Count} secret rooms have two ways, somebody leaves by each of them while the other is shut, and nobody sees into them from more than two steps away",bad);
            bad.Clear(); if (modules.ContainsKey("double-spiral")) bad.AddRange(Flights(Alone(modules["double-spiral"])));
            say(bad.Count==0,"the two flights around one cage never meet, and both go all the way up",bad);
            var behind=new ConcurrentBag<string>(); int houses=0;
            Parallel.ForEach(recipes.Where(r=>r.Land==null && r.Parts.Any(p=>modules.TryGetValue(p.Split(' ')[0].Split('=')[1].TrimEnd('~'),out var m) && m.Category=="maze")),four,r=>
            {
                try { foreach (string w in Behind(assembler.Make(r,styles.First(s=>fits(r,s))))) behind.Add($"{r.Name}: {w}"); System.Threading.Interlocked.Increment(ref houses); } catch (Misfit e) { behind.Add($"{r.Name}: {e.Message}"); }
            });
            say(behind.IsEmpty,$"in {houses} buildings with a maze no bed, no workplace and no food lies in it or behind it",behind.OrderBy(b=>b));
        }

        internal void Broken(Action<bool,string,IEnumerable<string>> say)
        {
            var bad=new List<string>(); int count=0;
            void Refused(string what,string why,Func<Building> make,Func<Building,string[]> test,Action<Building> damage)
            {
                count++; string[] said;
                try { var b=make(); if (test(b) is { Length: >0 } early) { bad.Add($"{what}: the good one is refused, {early[0]}"); return; } damage(b); said=test(b); } catch (Misfit e) { said=new[] {e.Message}; }
                if (said.Length==0) bad.Add($"{what} is not refused"); else if (!said.Any(s=>s.Contains(why))) bad.Add($"{what} is refused, but not because \"{why}\": {said[0]}");
            }
            static void Take(Building b,Cell c) { if (b.Taken.Remove(c,out var p)) b.Parts.Remove(p.At); }
            static void Set(Building b,Cell c,string role,string side="") { Take(b,c); b.Parts[c]=b.Taken[c]=new(c,role,side); }
            void Wall(Building b,Cell c) { Set(b,c,"stone"); Set(b,Dir.Step(c,"up"),"stone"); }
            Building Maze(string n) => Alone(modules[n]);
            // The first place on the way through a maze that nobody can walk around.
            void Close(Building b) { var m=b.Modules[0]; var e=Ends(b,m); foreach (var c in Free(b,m,e[0].At).Where(c=>c!=e[0].At && c!=e[1].At).OrderBy(c=>c.X).ThenBy(c=>c.Z).ToArray()) if (!Walk(b,e[0].At,new[] {c},0).Everywhere().ContainsKey(e[1].At)) { Wall(b,c); return; } throw new Misfit("no such place"); }
            foreach (string n in new[] {"hedge-maze","stone-maze","dark-maze","turning-path"}) Refused($"{n} without a way through","no way through",()=>Maze(n),b=>Through(b,0,true),Close);
            Refused("a maze with a street through it","is no maze",()=>Maze("hedge-maze"),b=>Through(b,0,true),b=>{ var m=b.Modules[0]; foreach (var g in m.M.Ground.Where(g=>!m.M.Rim.Contains(g))) foreach (int y in new[] {0,1}) Take(b,m.To(new(g.X,y,g.Z))); });
            Refused("a tunnel that has fallen in","no way through",()=>Maze("propped-tunnel"),b=>Through(b,0,false),b=>{ var m=b.Modules[0]; for (int x=1;x<4;x++) Wall(b,m.To(new(x,0,4))); });
            Refused("a tunnel without its lamps","too dark",()=>Maze("vaulted-tunnel"),b=>Unlit(b,Ends(b,b.Modules[0])[0].At),b=>{ foreach (var p in b.Parts.Values.Where(p=>p.Role is "lamp" or "lantern" or "sconce").ToArray()) Take(b,p.At); });
            Refused("a secret room with its second way walled up","nobody leaves",()=>House("vine-room"),b=>Hides(b,Secrets["vine-room"]),b=>Wall(b,b.Modules[0].To(new(8,0,4))));
            Refused("a secret room without its vines","sees the hidden room",()=>House("vine-room"),b=>Hides(b,Secrets["vine-room"]),b=>{ foreach (var p in b.Parts.Values.Where(p=>p.Role is "vines" or "vinetip").ToArray()) Take(b,p.At); });
            Refused("a secret room with a window to the library","sees the hidden room",()=>House("book-room"),b=>Hides(b,Secrets["book-room"]),b=>{ foreach (var p in b.Parts.Values.Where(p=>p.Role=="books" && p.At.Y==1).ToArray()) Set(b,p.At,"window"); });
            Refused("a secret room with a hole in its wall","another way",()=>House("book-room"),b=>Hides(b,Secrets["book-room"]),b=>{ foreach (int y in new[] {0,1}) Take(b,b.Modules[0].To(new(3,y,3))); });
            Refused("a room below a trapdoor without its ladder","ladder",()=>House("trapdoor-room"),b=>Hides(b,Secrets["trapdoor-room"]),b=>{ foreach (var p in b.Parts.Values.Where(p=>p.Role=="ladder").ToArray()) Take(b,p.At); });
            Building Far(string room) => assembler.Make(new("test",new[] {"a=cellar-way","b=cold-cellar 1 to a.4","m=dark-maze 1 to b.2",room},new[] {"a.3"}),style,0,null,null,false);
            Refused("beds behind a maze","lies behind a maze",()=>Far("t=vaulted-tunnel 1 to m.2"),Behind,b=>{ var m=b.Modules[3]; Set(b,m.To(new(1,0,5)),"stone"); Set(b,m.To(new(3,0,5)),"bed","north"); });
            Refused("a barrel in a maze","lies behind a maze",()=>Far("t=vaulted-tunnel 1 to m.2"),Behind,b=>Set(b,Ends(b,b.Modules[2])[0].At,"barrel"));
            Refused("two flights with a bridge between them","meet",()=>Maze("double-spiral"),Flights,b=>{ var m=b.Modules[0]; for (int z=2;z<5;z++) { Set(b,m.To(new(3,3,z)),"floor"); Take(b,m.To(new(3,4,z))); Take(b,m.To(new(3,5,z))); } });
            Refused("a flight with a step missing","all the way",()=>Maze("double-spiral"),Flights,b=>{ foreach (var p in b.Parts.Values.Where(p=>p.Role is "stairs" or "stonesteps" && p.At.Y==5).ToArray()) Take(b,p.At); });
            say(bad.Count==0,$"{count} broken mazes, tunnels, secret rooms and stairs are refused, each for its own reason",bad);
        }
    }
}
