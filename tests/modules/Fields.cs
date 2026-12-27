using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #542. Whether something can grow where a module plants it. The rules are those of the game: a crop stands on farmland, a bed is moist
    // when water lies at the same level at most three blocks away, rain only falls under the open sky, and a greenhouse is a closed room of at most
    // fourteen blocks each way with more glass than roof above it. Glass keeps the rain off, so everything under it needs water in the ground.
    // The sun gives 22 and loses one with every block that it goes sideways, and below 19 a crop grows more slowly.
    internal sealed class Fields
    {
        const int Reach=3, Largest=14, Sideways=3;
        static readonly HashSet<string> crops=new() {"crop","greens","roots","rice","flax","sunflower"}, bushes=new() {"herb","berry","bramble"};
        static readonly string[] fertile={"soil","turf","earth"};
        readonly Shared shared; readonly Blocks blocks; readonly Assembler assembler; readonly IReadOnlyDictionary<string,Module> modules; readonly Herds herds;
        internal Fields(Shared shared,Blocks blocks,IReadOnlyDictionary<string,Module> modules)
        {
            (this.shared,this.blocks,this.modules)=(shared,blocks,modules); assembler=new(shared,modules); herds=new(shared,blocks,modules);
        }
        static bool Grows(Put p) => crops.Contains(p.Role) || bushes.Contains(p.Role) || p.Role=="fruittree";
        static bool Has(Module m) => m.Parts.Any(p=>Grows(p) || p.Role=="flower") || m.Below.Any(p=>p.Role is "soil" or "tilth");
        static Put On(Building b,Cell c) => b.Taken.GetValueOrDefault(c);
        bool Open(Building b,Cell c) => On(b,c) is { } p ? shared.Roles[p.Role] is var r && !r.Structure && r.Fill!="door" : !b.Natural(c);

        internal string[] Wrong(Building b)
        {
            var bad=new List<string>(); void Bad(string what,Cell c) => bad.Add($"{what} at {c.X},{c.Y},{c.Z}");
            var trees=b.Parts.Values.Where(p=>p.Role=="fruittree").Select(p=>p.At).ToArray();
            foreach (var m in b.Modules.Where(m=>Has(m.M)))
            {
                var here=b.Parts.Values.Where(p=>m.Over(p.At.X,p.At.Z)).ToArray();
                var plants=here.Where(Grows).ToArray();
                var tilth=m.M.Below.Where(p=>p.Role=="tilth").Select(p=>m.To(p.At)).ToArray(); // #620. The farmer digs these beds and sows them later.
                var soil=here.Where(p=>p.Role=="soil").Select(p=>p.At).Concat(tilth).ToArray();
                foreach (var t in tilth)
                {
                    if (!Open(b,Dir.Step(t,"up"))) Bad("nobody can sow the bed, something stands on it",t);
                    else if (!Sunny(b,Dir.Step(t,"up"))) Bad("no sun gets to the bed that the farmer digs",t);
                }
                foreach (var p in here.Where(p=>p.Role=="flower"))
                    if ((On(b,Dir.Step(p.At,"down"))?.Role ?? (b.Natural(Dir.Step(p.At,"down")) ? "turf" : "nothing")) is var on && !fertile.Contains(on)) Bad($"the flower does not grow on {on},",p.At);
                bool glass=m.M.Room=="greenhouse";
                foreach (var p in plants)
                {
                    var under=Dir.Step(p.At,"down"); string on=On(b,under)?.Role ?? (b.Natural(under) ? "turf" : "nothing");
                    if (crops.Contains(p.Role) ? on!="soil" : !fertile.Contains(on)) Bad($"the {p.Role} does not grow on {on},",p.At);
                    if ((m.M.Farm || p.Role!="herb") && !Sunny(b,p.At)) Bad($"no sun gets to the {p.Role}, there is {Lid(b,p.At).Role} above it,",p.At);
                }
                // Water in the ground. A field that has none lives from the rain, and then nothing may keep it off.
                var water=b.Parts.Values.Where(p=>p.Role=="water").Select(p=>p.At).ToArray();
                bool wet=here.Any(p=>p.Role=="water");
                foreach (var s in soil)
                {
                    bool near=water.Any(w=>w.Y==s.Y && Math.Max(Math.Abs(w.X-s.X),Math.Abs(w.Z-s.Z))<=Reach);
                    if ((glass || wet) && !near) Bad("the bed has no water in reach",s);
                    if (!near && On(b,Dir.Step(s,"up"))?.Role is not ("herb" or "flower") && Enumerable.Range(s.Y+1,24).Select(y=>On(b,s with {Y=y})).FirstOrDefault(p=>p!=null && shared.Roles[p.Role].Structure) is { } lid) Bad($"no rain gets to the bed through the {lid.Role}, and it has no water",s);
                }
                foreach (var w in here.Where(p=>p.Role=="water"))
                    foreach (var c in Ways.Sides(w.At).Append(Dir.Step(w.At,"down"))) if (On(b,c) is { } q ? shared.Roles[q.Role].Fill is "open" or "thing" or "fence" or "gate" or "door" : !b.Natural(c)) { Bad("the water runs out",w.At); break; }
                // A fruit tree grows about four high and two to each side.
                foreach (var t in trees.Where(t=>m.Over(t.X,t.Z)))
                {
                    if ((from y in Enumerable.Range(1,5) from x in new[] {-1,0,1} from z in new[] {-1,0,1} where y>1 || x==0 && z==0 select new Cell(t.X+x,t.Y+y,t.Z+z)).Any(c=>!Open(b,c))) Bad("the tree has no room to grow",t);
                    if (trees.Any(o=>o!=t && Math.Max(Math.Abs(o.X-t.X),Math.Abs(o.Z-t.Z))<3)) Bad("the tree stands too close to another one",t);
                }
                if (glass && plants.Length>0) Warm(b,m,plants[0].At,bad);
                // Whoever has a gate wants to keep something out.
                if (m.M.Yard && b.Land==Land.Plain && (here.Any(p=>p.Role=="gate") || m.M.Ports.Any(p=>p.Kind=="gate")) && plants.Length+tilth.Length>0 && herds.Enters(b,"hare",plants.Select(p=>p.At).Concat(tilth).Select(c=>(c.X,c.Z)).ToHashSet()) is { } way) bad.Add($"a hare gets to the beds of {m.M.Name}: {way}");
            }
            return bad.Distinct().ToArray();
        }

        Put Lid(Building b,Cell c) => Enumerable.Range(c.Y+1,24).Select(y=>On(b,c with {Y=y})).FirstOrDefault(p=>p!=null && p.Role!="glass" && shared.Roles[p.Role].Structure);
        bool Sunny(Building b,Cell from)
        {
            var seen=new HashSet<Cell> {from}; var now=seen.ToList();
            for (int far=0;far<=Sideways;far++)
            {
                if (now.Any(c=>Lid(b,c)==null)) return true;
                now=now.SelectMany(c=>Ways.Sides(c).Append(Dir.Step(c,"up")).Append(Dir.Step(c,"down"))).Where(c=>(Open(b,c) || On(b,c)?.Role=="glass") && seen.Add(c)).ToList();
            }
            return false;
        }

        // A greenhouse as the game counts it.
        void Warm(Building b,Placed m,Cell from,List<string> bad)
        {
            var room=new HashSet<Cell> {from}; var next=new Queue<Cell>(room);
            while (next.TryDequeue(out var c))
                foreach (var n in Ways.Sides(c).Append(Dir.Step(c,"up")).Append(Dir.Step(c,"down")))
                    if (Open(b,n) && room.Add(n)) { if (room.Count>6000) { bad.Add($"{m.M.Name} is not closed, so it is no greenhouse"); return; } next.Enqueue(n); }
            int wide=room.Max(c=>c.X)-room.Min(c=>c.X)+1, high=room.Max(c=>c.Y)-room.Min(c=>c.Y)+1, deep=room.Max(c=>c.Z)-room.Min(c=>c.Z)+1;
            if (Math.Max(wide,Math.Max(high,deep))>Largest) bad.Add($"{m.M.Name} is {wide} by {deep} and {high} high inside, too large for a greenhouse");
            var columns=room.GroupBy(c=>(c.X,c.Z)).Select(g=>g.MaxBy(c=>c.Y)).ToArray();
            int lit=columns.Count(c=>Enumerable.Range(c.Y+1,24).All(y=>On(b,c with {Y=y}) is not { } p || p.Role=="glass" || !shared.Roles[p.Role].Structure));
            if (lit*2<=columns.Length) bad.Add($"{m.M.Name} has glass over {lit} of {columns.Length} places, too few for a greenhouse");
        }

        internal void Check(Recipe[] recipes,Style[] styles,Func<Recipe,Style,bool> fits,Action<bool,string,IEnumerable<string>> say,ParallelOptions four)
        {
            var bad=new ConcurrentBag<string>(); int count=0;
            string Name(string part) => part.Split(' ')[0].Split('=')[1].TrimEnd('~');
            var some=recipes.Where(r=>r.Parts.Any(p=>modules.TryGetValue(Name(p),out var m) && Has(m))).ToArray();
            Parallel.ForEach(some.SelectMany((r,n)=>styles.Where(s=>fits(r,s)).Select((s,i)=>(r,s,i:(i+n)%4)).Where(j=>j.i<2)),four,job=>
            {
                string what=$"{job.r.Name}, {job.s.Name}"; Building b;
                if (job.r.Land==null) try { b=assembler.Make(job.r,job.s,job.i); } catch (Misfit e) { bad.Add($"{what}: cannot be put together, {e.Message}"); return; } else if (Spot.Find(assembler,job.r,job.s,Waters.Of(job.r.Land).Turned(job.i),shared,blocks,new[] {job.i},out string why,24) is { } found) b=found.B; else { bad.Add($"{what}: {why}"); return; }
                foreach (string w in Wrong(b)) bad.Add($"{what}: {w}");
                System.Threading.Interlocked.Increment(ref count);
            });
            say(bad.IsEmpty && count>0,$"{count} fields, gardens and glasshouses from {some.Length} recipes: every plant has earth, sun and room, water stays in its channel and is near enough, and no hare gets through a fence",bad.OrderBy(b=>b));
            var all=modules.Values.Where(Has).ToArray();
            Console.WriteLine($"NOTE of {all.Length} modules with beds {all.Count(m=>m.Below.Concat(m.Parts).Any(p=>p.Role=="water"))} have water in reach, and the others live from the rain: {string.Join(", ",all.Where(m=>!m.Below.Concat(m.Parts).Any(p=>p.Role=="water")).Select(m=>m.Name).OrderBy(n=>n))}");
        }

        // What has to be refused, each for its own reason.
        internal void Broken(Style style,Action<bool,string,IEnumerable<string>> say)
        {
            var bad=new List<string>(); int count=0;
            Building Make(string name) => assembler.Make(new Recipe(name,new[] {$"a={name}"},modules[name].Ports.Where(p=>p.Kind!="path").Take(1).Select(p=>$"a.{p.Mark}").ToArray()),style,0);
            static void Take(Building b,params Cell[] cells) { foreach (var c in cells) if (b.Taken.Remove(c,out var p)) { b.Parts.Remove(p.At); foreach (var t in b.Taken.Where(t=>t.Value==p).Select(t=>t.Key).ToArray()) b.Taken.Remove(t); } }
            static void Put(Building b,Cell c,string role,string side="") { Take(b,c); b.Parts[c]=b.Taken[c]=new(c,role,side); }
            Cell First(Building b,Func<Put,bool> is_) => b.Parts.Values.Where(is_).OrderBy(p=>p.At.X).ThenBy(p=>p.At.Z).ThenBy(p=>p.At.Y).First().At;
            void Refused(string name,string what,string why,Action<Building> damage)
            {
                count++; var b=Make(name);
                if (Wrong(b) is { Length: >0 } early) { bad.Add($"{what}: {name} is refused before that, {early[0]}"); return; }
                damage(b); var said=Wrong(b);
                if (said.Length==0) bad.Add($"{what} is not refused"); else if (!said.Any(s=>s.Contains(why))) bad.Add($"{what} is refused, but not because \"{why}\": {string.Join("; ",said.Take(3))}");
            }
            void Dry(Building b) { foreach (var w in b.Parts.Values.Where(p=>p.Role=="water").Select(p=>p.At).ToArray()) Put(b,w,"soil"); }
            Refused("glass-hut","a glasshouse without water","has no water in reach",Dry);
            Refused("long-glasshouse","a long glasshouse with water only at one end","has no water in reach",b=>{ var one=b.Parts.Values.Where(p=>p.Role=="water").Select(p=>p.At).OrderBy(c=>c.X).ToArray(); foreach (var w in one.Skip(2)) Put(b,w,"soil"); });
            Refused("glass-hut","water one level below the beds","has no water in reach",b=>{ foreach (var w in b.Parts.Values.Where(p=>p.Role=="water").Select(p=>p.At).ToArray()) { Put(b,w,"stone"); Put(b,Dir.Step(w,"down"),"water"); } });
            Refused("glass-hut","a missing pane","is not closed",b=>Take(b,First(b,p=>p.Role=="glass" && p.At.Y==1)));
            Refused("glass-hut","boards in place of the panes","no sun gets to",b=>{ foreach (var g in b.Parts.Values.Where(p=>p.Role=="glass").Select(p=>p.At).ToArray()) Put(b,g,"boards"); });
            Refused("orangery","a glasshouse with more roof than glass","too few for a greenhouse",b=>{ foreach (var g in b.Parts.Values.Where(p=>p.Role=="glass" && p.At.Y>3).Select(p=>p.At).ToArray()) Put(b,g,"boards"); });
            Refused("long-glasshouse","a glasshouse of more than fourteen blocks","too large for a greenhouse",b=>
            {
                // The wall in the east is moved two blocks out.
                int east=b.Parts.Values.Max(p=>p.At.X); var end=b.Parts.Values.Where(p=>p.At.X==east).ToArray();
                var last=b.Parts.Values.Where(p=>p.At.X==east-1 && p.Role is "glass" or "stone").ToArray();
                foreach (var p in end) Take(b,p.At);
                foreach (int n in new[] {0,1}) foreach (var p in b.Parts.Values.Where(p=>p.At.X==east-1 && p.Role is not ("soil" or "water") && !Grows(p)).ToArray()) Put(b,p.At with {X=east+n},p.Role,p.Side);
                foreach (var p in end) Put(b,p.At with {X=east+2},p.Role=="door" ? "stone" : p.Role,p.Side);
            });
            Refused("bending-strips","a crop on grass","does not grow on turf",b=>Take(b,Dir.Step(First(b,p=>p.Role=="crop"),"down")));
            Refused("bending-strips","a wide roof over a crop","no sun gets to",b=>{ var c=First(b,p=>p.Role=="crop"); for (int x=-4;x<5;x++) for (int z=-4;z<5;z++) Put(b,new(c.X+x,3,c.Z+z),"boards"); });
            Refused("bending-strips","a narrow roof over a bed","no rain gets to the bed",b=>Put(b,First(b,p=>p.Role=="crop") with {Y=4},"boards"));
            Refused("bending-strips","glass over a field that lives from the rain","no rain gets to the bed through the glass",b=>Put(b,First(b,p=>p.Role=="crop") with {Y=4},"glass"));
            Refused("rice-paddy","a bank with a hole in it","the water runs out",b=>{ var w=First(b,p=>p.Role=="water"); var side=Dir.Step(w,"west"); Take(b,side); b.Dug.Add(side); });
            Refused("island-field","a bed far from the water","has no water in reach",b=>{ foreach (var w in b.Parts.Values.Where(p=>p.Role=="water" && p.At.X<9).Select(p=>p.At).ToArray()) Put(b,w,"earth"); });
            Refused("orchard","a fruit tree under a roof","has no room to grow",b=>Put(b,First(b,p=>p.Role=="fruittree") with {Y=5},"boards"));
            Refused("orchard","a fruit tree beside a wall","has no room to grow",b=>{ var t=First(b,p=>p.Role=="fruittree"); for (int y=0;y<4;y++) Put(b,new(t.X+1,y,t.Z),"stone"); });
            Refused("orchard","two fruit trees side by side","too close to another one",b=>{ var t=First(b,p=>p.Role=="fruittree"); Put(b,new(t.X+2,t.Y,t.Z),"fruittree"); });
            Refused("orchard","a fruit tree on stone","does not grow on stone",b=>Put(b,Dir.Step(First(b,p=>p.Role=="fruittree"),"down"),"stone"));
            Refused("berry-rows","a fence with a gap","a hare gets to the beds",b=>Take(b,First(b,p=>p.Role=="hurdle" && p.At.Z>2)));
            Refused("basin-garden","a gate that stands open","a hare gets to the beds",b=>Take(b,First(b,p=>p.Role=="gate")));
            Cell Bed(Building b) => b.Modules[0].To(b.Modules[0].M.Below.First(p=>p.Role=="tilth").At); // #620
            Refused("grain-field","a field for the farmer with a gap in the fence","a hare gets to the beds",b=>Take(b,First(b,p=>shared.Roles[p.Role].Fill=="fence")));
            Refused("small-field","a stone on a bed that the farmer digs","nobody can sow the bed",b=>Put(b,Dir.Step(Bed(b),"up"),"stone"));
            Refused("strip-field","a roof over a bed that the farmer digs","no rain gets to the bed",b=>Put(b,Bed(b) with {Y=4},"boards"));
            say(bad.Count==0,$"{count} fields and glasshouses are broken on purpose, and each one is refused for its own reason",bad);
        }
    }
}
