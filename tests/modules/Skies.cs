using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #591. A tower with a platform in the sky: somebody walks from the ground up to it and has room for the head on every step. Its railing
    // is whole, or has one gap of three where a bridge begins, and before that gap is nothing but air.
    internal sealed class Skies
    {
        readonly Shared shared; readonly IReadOnlyDictionary<string,Module> modules; readonly Assembler assembler;
        internal Skies(Shared shared,IReadOnlyDictionary<string,Module> modules) { (this.shared,this.modules)=(shared,modules); assembler=new(shared,modules); }
        internal const int Air=9; // As far out as a bridge and the side of a ship may reach. Our own guess.

        internal (string[] Wrong,int High,int Steps) Look(Building b,bool open)
        {
            var bad=new List<string>(); var m=b.Modules.First(p=>p.M.Ports.Any(q=>q.Kind=="berth")); var berth=m.Port(m.M.Ports.First(q=>q.Kind=="berth")); string name=m.M.Name; int level=berth.Feet[0].Y;
            var ground=new Ground(c=>OnFoot.In(b,shared,c)); var edge=OnFoot.Edge(b,4); var start=new Cell(edge.West,0,edge.North);
            var there=OnFoot.Walk(c=>OnFoot.In(b,shared,c),b.Parts.Values.Where(p=>p.Role=="door").Select(p=>(p.At,p.Side)),start,edge).Everywhere().Keys.ToHashSet();
            var inner=Dir.Step(berth.Cells[1],Dir.Back(berth.Side));
            if (!there.Contains(inner)) return (new[] {$"nobody gets up to the platform of {name}"},level,0);
            // The way up, from cell to cell: two blocks free above the feet, and three where the next step is higher.
            var from=new Dictionary<Cell,Cell> {[start]=start}; var next=new Queue<Cell>(new[] {start}); var doors=b.Parts.Values.Where(p=>p.Role=="door").Select(p=>p.At).ToHashSet();
            while (next.TryDequeue(out var c))
                foreach (string d in Dir.All)
                {
                    var n=Dir.Step(c,d); foreach (int sill in new[] {0,1,-1}) if (doors.Contains(n with {Y=c.Y+sill})) { n=Dir.Step(n with {Y=c.Y+sill},d); break; } // Through a door, which can lie a step higher than the path.
                    foreach (int up in new[] {0,1,-1}) if (n with {Y=n.Y+up} is var to && there.Contains(to) && from.TryAdd(to,c)) next.Enqueue(to);
                }
            if (!from.ContainsKey(inner)) return (new[] {$"the way up to the platform of {name} has a gap"},level,0);
            var way=new List<Cell>(); for (var c=inner;c!=start;c=from[c]) way.Add(c); way.Reverse();
            bool Free(Cell c) => !b.Taken.TryGetValue(c,out var p) || shared.Roles[p.Role].In.Over || p.Role=="door";
            for (int i=0;i<way.Count;i++)
            {
                int need=i+1<way.Count && way[i+1].Y>way[i].Y ? 3 : 2;
                for (int y=1;y<need;y++) if (!Free(way[i] with {Y=way[i].Y+y})) { bad.Add($"the head hits something on the way up {name}, above {way[i].X},{way[i].Y},{way[i].Z}"); i=way.Count; break; }
            }
            // The railing: from no place on the platform can somebody step out into the air, but for the berth.
            var top=there.Where(c=>c.Y==level && m.Over(c.X,c.Z)).ToHashSet(); var gaps=new List<(Cell At,string Side)>();
            foreach (var c in top)
                foreach (string d in Dir.All)
                {
                    var n=Dir.Step(c,d); if (there.Contains(n) || !OnFoot.In(b,shared,n).Open || there.Contains(Dir.Step(n,"down"))) continue;
                    if (float.IsNaN(ground.Feet(n)) && !OnFoot.In(b,shared,Dir.Step(n,"down")).Open) continue;
                    gaps.Add((c,d));
                }
            if (!open && gaps.Count>0) bad.Add($"the railing of {name} has a gap at {gaps[0].At.X},{gaps[0].At.Y},{gaps[0].At.Z}");
            if (open)
            {
                if (gaps.Count!=3 || gaps.Any(g=>g.Side!=berth.Side || !berth.Cells.Contains(g.At))) bad.Add($"the railing of {name} is open at {gaps.Count} places, and not at the three of its berth");
                foreach (var c in berth.Feet.Take(3))
                    for (int k=1;k<=Air;k++)
                        for (int y=-1;y<4;y++)
                            if (b.Taken.ContainsKey(Dir.Step(c with {Y=c.Y+y},berth.Side,k))) { bad.Add($"something stands before the gap of {name}"); k=Air; break; }
            }
            if (level<12) bad.Add($"the platform of {name} is only {level} blocks high");
            return (bad.Distinct().ToArray(),level,way.Count);
        }

        internal void Check(IEnumerable<Recipe> recipes,Style[] styles,Func<Recipe,Style,bool> fits,Action<bool,string,IEnumerable<string>> say)
        {
            var bad=new List<string>(); var told=new SortedSet<string>(StringComparer.Ordinal); int count=0;
            foreach (var r in recipes.Where(r=>r.Parts.Any(p=>modules.TryGetValue(p.Split(' ')[0].Split('=')[1].TrimEnd('~'),out var m) && m.Ports.Any(q=>q.Kind=="berth"))))
                foreach (var s in styles.Where(s=>fits(r,s)))
                    for (int turn=0;turn<4;turn++)
                        try { var b=assembler.Make(r,s,turn); var (wrong,high,steps)=Look(b,b.Joins.Any(j=>j.B==-1 && j.From.Kind=="berth")); count++; foreach (string w in wrong) bad.Add($"{r.Name}, {s.Name}, turned {turn}: {w}"); told.Add($"{b.Modules[0].M.Name} {high} blocks up"); }
                        catch (Misfit e) { bad.Add($"{r.Name}, {s.Name}, turned {turn}: {e.Message}"); }
            say(bad.Count==0,$"{count} towers with a platform in the sky: somebody walks up, no head hits anything, and the railing is whole or open for three blocks only, with {Air} blocks of air before them",bad);
            if (told.Count>0) Console.WriteLine($"NOTE {string.Join(", ",told)}");
        }

        internal void Broken(Style style,Action<bool,string,IEnumerable<string>> say)
        {
            var bad=new List<string>(); int count=0;
            void Refused(string what,string why,string module,bool open,Action<Building,Placed> damage)
            {
                count++; var b=assembler.Make(new("test",new[] {$"a={module}"},open ? new[] {"a.2"} : Array.Empty<string>()),style);
                if (Look(b,open).Wrong is { Length: >0 } early) { bad.Add($"{what}: the good one is refused, {early[0]}"); return; }
                damage(b,b.Modules[0]); var said=Look(b,open).Wrong;
                if (said.Length==0) bad.Add($"{what} is not refused"); else if (!said.Any(s=>s.Contains(why))) bad.Add($"{what} is refused, but not because \"{why}\": {said[0]}");
            }
            static void Take(Building b,Cell c) { if (b.Taken.Remove(c,out var p)) b.Parts.Remove(p.At); }
            static void Set(Building b,Cell c,string role,string side="") { Take(b,c); b.Parts[c]=b.Taken[c]=new(c,role,side); }
            Cell[] Steps(Building b) => b.Parts.Values.Where(p=>p.Role is "stairs" or "stonesteps").Select(p=>p.At).OrderBy(c=>c.Y).ToArray();
            Refused("a tower with a step missing","platform","sky-keep",false,(b,_)=>{ var s=Steps(b)[7]; Take(b,s); });
            Refused("a tower with a beam across its stairs","platform","sky-stave",false,(b,_)=>{ var s=Steps(b)[6]; Set(b,s with {Y=s.Y+2},"logs","east"); });
            Refused("a platform with a hole in its railing","has a gap","sky-keep",false,(b,m)=>Take(b,m.To(new(0,20,4))));
            Refused("a platform that is open on a second side","open at","sky-spiral",true,(b,m)=>Take(b,m.To(new(0,16,3))));
            Refused("a berth of two","open at","sky-stave",true,(b,m)=>Set(b,m.Port(m.M.Ports.First(p=>p.Kind=="berth")).Cells[0],"fence"));
            Refused("a berth with a tree before it","stands before the gap","sky-keep",true,(b,m)=>{ var q=m.Port(m.M.Ports.First(p=>p.Kind=="berth")); Set(b,Dir.Step(q.Cells[1],q.Side,4),"logs","east"); });
            say(bad.Count==0,$"{count} broken platforms in the sky are refused, each for its own reason",bad);
        }
    }

    // #590. From the second floor up no visible piece of wall is all the same and larger than 4 x 3. Only for the modules that are new since #569.
    internal static class Bare
    {
        internal const int Large=12;
        static readonly HashSet<string> not=new() {"straw","hay","turf","earth","hedge","roof","ridge","tip","hip","flatroof","rock","vines","vinetip"};
        internal static (int Wide,int High,Cell At)[] Walls(Building b,Shared shared,Blocks blocks)
        {
            if (b.Parts.Count==0) return Array.Empty<(int,int,Cell)>();
            int x0=b.Taken.Keys.Min(c=>c.X)-1,x1=b.Taken.Keys.Max(c=>c.X)+1,z0=b.Taken.Keys.Min(c=>c.Z)-1,z1=b.Taken.Keys.Max(c=>c.Z)+1,y1=b.Taken.Keys.Max(c=>c.Y)+1;
            bool Shut(Cell c) => b.Taken.TryGetValue(c,out var p) && (shared.Roles[p.Role].Structure || p.Role is "window" or "glass" or "door");
            // The air around the building, down to its second floor.
            var air=new HashSet<Cell>(); var next=new Queue<Cell>(); var first=new Cell(x0,y1,z0); air.Add(first); next.Enqueue(first);
            while (next.TryDequeue(out var c)) foreach (string d in Dir.All.Append("up").Append("down")) if (Dir.Step(c,d) is var n && n.X>=x0 && n.X<=x1 && n.Z>=z0 && n.Z<=z1 && n.Y>=0 && n.Y<=y1 && !Shut(n) && air.Add(n)) next.Enqueue(n);
            // Somebody outside looks straight at it, and nothing stands before it.
            bool Seen(Cell c,string d) { for (int k=1;;k++) { var n=Dir.Step(c,d,k); if (n.X<x0 || n.X>x1 || n.Z<z0 || n.Z>z1) return true; if (Shut(n)) return false; } }
            var found=new List<(int,int,Cell)>();
            foreach (string d in Dir.All)
            {
                var faces=b.Parts.Values.Where(p=>p.At.Y>=4 && shared.Roles[p.Role].Structure && !not.Contains(p.Role) && air.Contains(Dir.Step(p.At,d)) && Seen(p.At,d) && b.Modules.Any(m=>m.M.Apart && m.Over(p.At.X,p.At.Z) && p.At.Y>=m.Y && p.At.Y<=m.Ceiling))
                    .ToDictionary(p=>p.At,p=>Export.Code(b.Style,shared.Roles[p.Role],p,blocks));
                Cell Along(Cell c,int k,int up) => d is "north" or "south" ? new(c.X+k,c.Y+up,c.Z) : new(c.X,c.Y+up,c.Z+k);
                foreach (var (at,code) in faces)
                {
                    int wide=99;
                    for (int h=0;faces.TryGetValue(Along(at,0,h),out var up) && up==code;h++)
                    {
                        int w=0; while (w<wide && faces.TryGetValue(Along(at,w,h),out var beside) && beside==code) w++; wide=w;
                        if (h>=2 && wide>=3 && wide*(h+1)>Large) found.Add((wide,h+1,at));
                    }
                }
            }
            return found.OrderByDescending(f=>f.Item1*f.Item2).ToArray();
        }
        internal static void Check(Shared shared,Blocks blocks,IReadOnlyDictionary<string,Module> modules,IEnumerable<Recipe> recipes,Style[] styles,Func<Recipe,Style,bool> fits,Action<bool,string,IEnumerable<string>> say,ParallelOptions four,bool broken)
        {
            var assembler=new Assembler(shared,modules); var bad=new System.Collections.Concurrent.ConcurrentBag<string>(); int count=0;
            Parallel.ForEach(from r in recipes where r.Land==null && r.Parts.Any(p=>modules.TryGetValue(p.Split(' ')[0].Split('=')[1].TrimEnd('~'),out var m) && m.Apart && !m.Farm) from s in styles where fits(r,s) select (r,s),four,job=>
            {
                try { var b=assembler.Make(job.r,job.s); System.Threading.Interlocked.Increment(ref count); if (Walls(b,shared,blocks) is { Length: >0 } w) bad.Add($"{job.r.Name}, {job.s.Name}: a bare piece of wall of {w[0].Wide} x {w[0].High} from {w[0].At.X},{w[0].At.Y},{w[0].At.Z}"); }
                catch (Misfit) { }
            });
            say(bad.IsEmpty,$"in {count} buildings with new modules no visible piece of wall from the second floor up is bare and larger than 4 x 3",bad.OrderBy(b=>b));
            if (!broken) return;
            var tower=assembler.Make(new("test",new[] {"a=slim-tower"},Array.Empty<string>()),styles.First(s=>s.Name=="timber-stone")); bool good=Walls(tower,shared,blocks).Length==0;
            foreach (var p in tower.Parts.Values.Where(p=>p.Role=="window" && p.At.Y is >7 and <15).ToArray()) tower.Parts[p.At]=tower.Taken[p.At]=tower.Parts.Values.First(q=>q.Role=="stone" && q.At.Y is >7 and <11) with {At=p.At};
            say(good && Walls(tower,shared,blocks).Length>0,"a tower without its windows is refused as bare",good ? new[] {"it is not refused"} : new[] {"the good one is refused"});
        }
    }
}
