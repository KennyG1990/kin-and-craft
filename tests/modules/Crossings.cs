using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #541. Whether a bridge is one. Somebody walks over it from bank to bank, on nothing but the bridge. Without it they would not
    // get there. The water still finds its way through below, nobody falls off, and a gate on it shuts the way.
    internal sealed class Crossings
    {
        readonly Shared shared; readonly Blocks blocks; readonly IReadOnlyDictionary<string,Module> modules; readonly Assembler assembler;
        internal Crossings(Shared shared,Blocks blocks,IReadOnlyDictionary<string,Module> modules) { (this.shared,this.blocks,this.modules)=(shared,blocks,modules); assembler=new(shared,modules); }

        static readonly HashSet<string> walks=new() {"floor","woodfloor","stonefloor","deck","boards","cobble","turf","path","track","gravel","logs","stairs","stonesteps","pathsteps","halfstone","halfboard","pathhalf"};
        // The first cell on the land beyond each end.
        static Cell[] Ends(Building b) => b.Joins.Where(j=>j.B==-1).Select(j=>Dir.Step(j.From.Feet[0],j.From.Side)).ToArray();
        Cell? Foot(Ground ground,Cell c) => new[] {c,Dir.Step(c,"down"),Dir.Step(c,"up")}.Where(n=>!float.IsNaN(ground.Feet(n))).Cast<Cell?>().FirstOrDefault();

        // Everywhere that somebody gets to who does not leave the bridge and its steps.
        Ways Over(Building b,Cell from,bool gates)
        {
            var on=b.Modules.SelectMany(m=>m.M.Ground.Select(g=>(g.X+m.X,g.Z+m.Z))).Concat(b.Steps.Select(s=>(s.X,s.Z))).Concat(Ends(b).Select(e=>(e.X,e.Z))).ToHashSet();
            return OnFoot.Walk(c=>on.Contains((c.X,c.Z)) ? OnFoot.In(b,shared,c) : new(false,float.NaN),b.Parts.Values.Where(p=>p.Role=="door" || gates && p.Role is "gate" or "biggate").Select(p=>(p.At,p.Side)),from,OnFoot.Edge(b,4));
        }

        internal string[] Wrong(Building b)
        {
            var bad=new List<string>(); var ground=new Ground(c=>OnFoot.In(b,shared,c));
            var ends=Ends(b).Select(e=>Foot(ground,e)).ToArray();
            if (ends.Length==0 || ends.Contains(null)) return new[] {"it has no end on land"};
            var from=ends[0].Value; var way=Over(b,from,true); var there=way.Everywhere();
            foreach (var to in ends.Skip(1)) if (!there.ContainsKey(to.Value)) bad.Add($"nobody gets over it from {from.X},{from.Y},{from.Z} to {to.Value.X},{to.Value.Y},{to.Value.Z}");
            // Whether there is anything to cross.
            var bare=new Building {Land=b.Land}; var edge=OnFoot.Edge(b,5);
            var plain=new Ground(c=>OnFoot.In(bare,shared,c));
            if (ends.Length>1 && Foot(plain,from) is { } start)
            {
                var around=OnFoot.Walk(c=>OnFoot.In(bare,shared,c),Array.Empty<(Cell,string)>(),start,edge).Everywhere();
                foreach (var to in ends.Skip(1))
                    if (Foot(plain,to.Value) is { } far && around.TryGetValue(far,out int steps) && there.TryGetValue(to.Value,out int over) && steps<over*3/2) bad.Add($"there is nothing to cross: {steps} steps without it, {over} with it");
            }
            // The water: from one side of the building to the other, below it.
            var wet=(from x in Enumerable.Range(edge.West,edge.East-edge.West+1) from z in Enumerable.Range(edge.North,edge.South-edge.North+1) let a=b.Land.Look(x,z) where a.Water>a.Top from y in Enumerable.Range(a.Top+1,a.Water-a.Top) select new Cell(x,y,z)).ToHashSet();
            if (!wet.Any(w=>b.Modules.Any(m=>m.Over(w.X,w.Z)))) bad.Add("there is no water below it");
            // Along the water, which is across the way over it.
            else
            {
                bool east=ends.Length<2 || Math.Abs(ends[^1].Value.Z-from.Z)>=Math.Abs(ends[^1].Value.X-from.X);
                if (ends.Length<2) east=b.Joins.First(j=>j.B==-1).From.Side is "north" or "south";
                bool Flows(Func<Cell,bool> free)
                {
                    var seen=new HashSet<Cell>(wet.Where(w=>free(w) && (east ? w.X==edge.West : w.Z==edge.North))); var next=new Queue<Cell>(seen);
                    while (next.TryDequeue(out var c))
                    {
                        if (east ? c.X==edge.East : c.Z==edge.South) return true;
                        foreach (string d in Dir.All.Append("up").Append("down")) if (Dir.Step(c,d) is var n && wet.Contains(n) && free(n) && seen.Add(n)) next.Enqueue(n);
                    }
                    return false;
                }
                if (Flows(_=>true) && !Flows(c=>!b.Taken.ContainsKey(c))) bad.Add("it dams the water");
            }
            // Edges, also of steps and logs, down to the water or to the ground. Nobody climbs onto posts and walls.
            foreach (var c in there.Keys.Where(c=>b.Taken.TryGetValue(Dir.Step(c,"down"),out var on) && walks.Contains(on.Role) || b.Taken.TryGetValue(c,out on) && walks.Contains(on.Role)).OrderBy(c=>c.X).ThenBy(c=>c.Z))
            {
                float feet=ground.Feet(c); bool Open(Cell n) => OnFoot.In(b,shared,n).Open;
                if (Dir.All.Select(d=>Dir.Step(c,d)).Where(n=>Open(n) && Open(Dir.Step(n,"up"))).Select(n=>{ int down=1; while (down<12 && Open(n with {Y=n.Y-down})) down++; return feet-(n.Y-down+1); }).DefaultIfEmpty().Max() is var drop && drop>1.01f)
                { bad.Add($"somebody falls {drop:0.#} blocks from {c.X},{c.Y},{c.Z}"); break; }
            }
            if (b.Parts.Values.Any(p=>p.Role is "gate" or "biggate") && ends.Skip(1).Any(to=>Over(b,from,false).Everywhere().ContainsKey(to.Value))) bad.Add("its gate does not shut the way");
            return bad.ToArray();
        }

        internal void Check(Recipe[] recipes,Style[] styles,Func<Recipe,Style,bool> fits,Action<bool,string,IEnumerable<string>> say,ParallelOptions four)
        {
            var bad=new ConcurrentBag<string>(); var made=new ConcurrentBag<(string Name,string Land,int Steps,int Rise,bool Both)>();
            var some=recipes.Where(r=>r.Group=="bridge").ToArray();
            Parallel.ForEach(some.SelectMany((r,n)=>styles.Where(s=>fits(r,s)).Select((s,i)=>(r,s,t:(i+n)%4))),four,job=>
            {
                string what=$"{job.r.Name}, {job.s.Name}, turned {job.t}";
                if (Spot.Find(assembler,job.r,job.s,Waters.Of(job.r.Land).Turned(job.t),shared,blocks,new[] {job.t},out string why,24) is not { } found) { bad.Add($"{what}: {why}"); return; }
                foreach (string w in Wrong(found.B)) bad.Add($"{what}: {w}");
                var ends=Ends(found.B); var ground=new Ground(c=>OnFoot.In(found.B,shared,c));
                int steps=ends.Length>1 && Foot(ground,ends[0]) is { } a && Foot(ground,ends[1]) is { } z ? Over(found.B,a,true).Everywhere().GetValueOrDefault(z) : 0;
                made.Add((job.r.Name,job.r.Land,steps,ends.Length>1 ? Math.Abs(found.B.Land.Top(ends[0].X,ends[0].Z)-found.B.Land.Top(ends[1].X,ends[1].Z)) : 0,ends.Length>1));
            });
            say(bad.IsEmpty,$"{made.Count} bridges and landings from {some.Length} recipes: {made.Count(m=>m.Both)} are walked over from bank to bank, with water flowing below, and nobody falls off",bad.OrderBy(b=>b));
            Console.WriteLine($"NOTE the way over them is {made.Where(m=>m.Both).Select(m=>m.Steps).DefaultIfEmpty().Min()} to {made.Where(m=>m.Both).Select(m=>m.Steps).DefaultIfEmpty().Max()} steps long. The banks differ by {string.Join(", ",made.Where(m=>m.Both).GroupBy(m=>m.Rise).OrderBy(g=>g.Key).Select(g=>$"{g.Key} ({g.Count()} times)"))} blocks");
        }

        // What has to be refused, each for its own reason.
        internal void Broken(Style style,Action<bool,string,IEnumerable<string>> say)
        {
            var bad=new List<string>(); int count=0;
            void Refused(string what,string why,string parts,string outs,string land,Action<Building> damage)
            {
                count++;
                if (Spot.Find(assembler,new("test",parts.Split(", "),outs.Split(' '),Foot:"posts"),style,Waters.Of(land),shared,blocks,new[] {0},out string no,24) is not { } found) { bad.Add($"{what}: the good one finds no place, {no}"); return; }
                if (Wrong(found.B) is { Length: >0 } early) { bad.Add($"{what}: the good one is refused, {early[0]}"); return; }
                damage(found.B); var said=Wrong(found.B);
                if (said.Length==0) bad.Add($"{what} is not refused"); else if (!said.Any(s=>s.Contains(why))) bad.Add($"{what} is refused, but not because \"{why}\": {string.Join("; ",said)}");
            }
            static void Take(Building b,params Cell[] cells) { foreach (var c in cells) if (b.Taken.Remove(c,out var p)) { b.Parts.Remove(p.At); foreach (var t in b.Taken.Where(t=>t.Value==p).Select(t=>t.Key).ToArray()) b.Taken.Remove(t); } }
            static void Put(Building b,Cell c,string role,string side="") { Take(b,c); b.Parts[c]=b.Taken[c]=new(c,role,side); }
            static Cell[] Row(Building b,int z) => b.Taken.Keys.Where(c=>c.Z==z).ToArray();
            int Middle(Building b) => (b.Parts.Keys.Min(c=>c.Z)+b.Parts.Keys.Max(c=>c.Z))/2;
            Refused("a bridge with a gap","nobody gets over it","a=pile-bridge-end, b=pile-bridge-span 1 to a.2, c=pile-bridge-span 1 to b.2, d=pile-bridge-end 2 to c.2","a.1 d.1","river",b=>{ int z=Middle(b); Take(b,Row(b,z)); Take(b,Row(b,z+1)); });
            Refused("a bridge with a beam at the height of the head","nobody gets over it","a=garden-footbridge","a.1 a.2","brook",b=>{ foreach (var c in b.Parts.Values.Where(p=>p.Role=="floor").Select(p=>Dir.Step(p.At,"up",2)).ToArray()) Put(b,c,"logs","east"); });
            Refused("planks over dry land","nothing to cross","a=ditch-planks","a.1 a.2","ditch",b=>b.Land=new("dry",(_,_)=>-1));
            Refused("a causeway without its openings","dams the water","a=causeway, b=causeway 1 to a.2, c=causeway 1 to b.2","a.1 c.2","marsh",b=>{ foreach (var c in b.Modules.SelectMany(m=>m.M.Ground.Select(g=>(X:g.X+m.X,Z:g.Z+m.Z))).Distinct().ToArray()) for (int y=-2;y>b.Land.Top(c.X,c.Z);y--) if (!b.Taken.ContainsKey(new(c.X,y,c.Z))) Put(b,new(c.X,y,c.Z),"stone"); });
            Refused("a bridge without its rail","somebody falls","a=pile-bridge-end, b=pile-bridge-span 1 to a.2, c=pile-bridge-span 1 to b.2, d=pile-bridge-end 2 to c.2","a.1 d.1","river",b=>Take(b,b.Parts.Values.First(p=>p.Role=="fence" && p.At.Z==Middle(b)+1).At));
            Refused("steep steps without a rail","somebody falls","a=drum-bridge","a.1 a.2","stream",b=>Take(b,b.Parts.Values.Where(p=>p.Role=="fence").OrderByDescending(p=>p.At.Y).ToArray().Select(p=>p.At).ToArray()));
            Refused("a gate that is turned the wrong way","nobody gets over it","a=gate-bridge","a.1 a.2","stream",b=>{ var g=b.Parts.Values.First(p=>p.Role=="gate"); Put(b,g.At,"gate","east"); });
            Refused("a gate with a gap beside it","does not shut the way","a=gate-bridge","a.1 a.2","stream",b=>{ var g=b.Parts.Values.First(p=>p.Role=="gate"); Take(b,Dir.Step(g.At,"east")); });
            Refused("a landing on dry land","no water below it","a=landing-stage","a.1","lake",b=>b.Land=new("dry",(_,_)=>-1));
            // What the assembler and the reader refuse.
            void Never(string what,string why,Func<object> make) { count++; try { make(); bad.Add($"{what} is not refused"); } catch (Exception e) when (e is Misfit or FormatException) { if (!e.Message.Contains(why)) bad.Add($"{what} is refused, but not because \"{why}\": {e.Message}"); } }
            Building On(Land land,string part,string outs) => assembler.Make(new("test",new[] {part},outs.Split(' ',StringSplitOptions.RemoveEmptyEntries),Foot:"posts"),style,0,land);
            Never("a boardwalk through a meadow","needs water",()=>On(new("dry",(_,_)=>-1),"a=boardwalk","a.1 a.2"));
            Never("a bridge that ends in the air","needs a bank",()=>On(new("short",(_,z)=>z<2 ? -1 : -5,null,(_,_)=>-2),"a=garden-footbridge","a.1 a.2"));
            Never("a pier in water that is too deep","too far below",()=>On(new("deep",(_,z)=>z is <0 or >20 ? -1 : -30,null,(_,_)=>-2),"a=pile-bridge-span",""));
            Never("a bridge with a room on it","leads over something, and is a room",()=>Module.Read("hut","bridge","{\"name\":\"hut\",\"category\":\"bridge\",\"title\":\"Hut\",\"good\":\"Nothing.\",\"styles\":[\"all\"],\"spans\":true,\"levels\":[[\"#\"]]}",shared));
            say(bad.Count==0,$"{count} broken bridges are refused, each for its own reason",bad);
        }
    }
}
