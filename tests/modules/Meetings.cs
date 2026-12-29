using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #541. Pieces of ways: every end that says it is a path is joined to every other one, and somebody walks from one piece into the
    // other and on to all of its ends. The paving goes on without a gap, and a gate shuts the way.
    internal sealed class Meetings
    {
        readonly Shared shared; readonly Blocks blocks; readonly IReadOnlyDictionary<string,Module> modules; readonly Assembler assembler; readonly Style style;
        internal Meetings(Shared shared,Blocks blocks,IReadOnlyDictionary<string,Module> modules,Style style) { (this.shared,this.blocks,this.modules,this.style)=(shared,blocks,modules,style); assembler=new(shared,modules); }

        static readonly HashSet<string> paving=new() {"path","cobble","track","gravel","stonefloor","floor","logs","stairs","stonesteps","pathsteps","pathhalf","halfstone","halfboard","boards"};
        static readonly Land made=new("made",(_,_)=>-1);

        // The ground as it would be where these pieces lie: at every place as high as the nearest of their ends.
        static Land Under(Building b)
        {
            var ends=b.Modules.Where(m=>m.M.Storey!="under").SelectMany(m=>m.M.Ports.Where(p=>p.Kind=="path" || p.Kind=="door" && p.Feet[0].Y>=m.M.Level).Select(p=>m.Port(p).Feet[0])).ToArray();
            return ends.All(e=>e.Y==0) ? Land.Plain : new("made",(x,z)=>ends.MinBy(e=>(Math.Abs(e.X-x)+Math.Abs(e.Z-z))*100+e.Y).Y-1);
        }
        Building Put(string[] parts)
        {
            var r=new Recipe("test",parts,Array.Empty<string>());
            return assembler.Make(r,style,0,Under(assembler.Start(r,style,0,made)));
        }
        Ways Along(Building b,Cell from,bool gates)
        {
            var on=b.Modules.SelectMany(m=>m.M.Ground.Select(g=>(g.X+m.X,g.Z+m.Z))).ToHashSet();
            return OnFoot.Walk(c=>on.Contains((c.X,c.Z)) ? OnFoot.In(b,shared,c) : new(false,float.NaN),b.Parts.Values.Where(p=>p.Role=="door" || gates && p.Role is "gate" or "biggate").Select(p=>(p.At,p.Side)),from,OnFoot.Edge(b,4));
        }
        // From one paved cell to the next, up or down by one block at most.
        HashSet<Cell> Paved(Building b,Cell from)
        {
            bool Is(Cell c) => b.Taken.TryGetValue(c,out var p) && paving.Contains(p.Role);
            var seen=new HashSet<Cell>(); var next=new Queue<Cell>(); if (Is(from)) { seen.Add(from); next.Enqueue(from); }
            while (next.TryDequeue(out var c)) foreach (string d in Dir.All) foreach (int up in new[] {0,1,-1}) if (Dir.Step(c,d) is var n && n with {Y=n.Y+up} is var to && Is(to) && seen.Add(to)) next.Enqueue(to);
            return seen;
        }

        internal string[] Wrong(Building b)
        {
            var bad=new List<string>(); var ground=new Ground(c=>OnFoot.In(b,shared,c));
            var ends=b.Modules.SelectMany((m,i)=>m.M.Ports.Where(p=>p.Kind=="path").Select(p=>(M:m,At:m.Port(p).Cells[0]))).DistinctBy(e=>e.At).ToArray();
            Cell? Foot(Cell c) => new[] {c,Dir.Step(c,"up")}.Where(n=>!float.IsNaN(ground.Feet(n))).Cast<Cell?>().FirstOrDefault();
            if (ends.FirstOrDefault(e=>Foot(e.At)==null) is {M: not null} shut) return new[] {$"nobody can stand where {shut.M.M.Name} ends"};
            var there=Along(b,Foot(ends[0].At).Value,true).Everywhere(); var paved=Paved(b,ends[0].At);
            foreach (var e in ends)
                if (!there.ContainsKey(Foot(e.At).Value)) bad.Add($"nobody walks from {ends[0].M.M.Name} to an end of {e.M.M.Name}");
                else if (!paved.Contains(e.At)) bad.Add($"the paving stops before an end of {e.M.M.Name}");
            // A gate shuts the way through its own piece.
            foreach (var m in b.Modules.Where(m=>m.M.Category=="way" && m.M.Parts.Any(p=>p.Role=="gate")))
            {
                var own=m.M.Ports.Where(p=>p.Kind is "path").Select(p=>m.Port(p).Cells[0]).ToArray();
                if (own.Length>1 && Along(b,Foot(own[0]).Value,false).Everywhere().ContainsKey(Foot(own[1]).Value)) bad.Add($"the gate of {m.M.Name} does not shut the way");
            }
            return bad.ToArray();
        }

        // Every piece with a path, and what the ports need that have to lead somewhere: a small house at the door, or a cellar.
        static IEnumerable<string> House(Module m,string id) => m.Ports.Where(p=>p.Must && p.Kind=="door").Take(1).Select(p=>$"{id}h={(p.Feet[0].Y<m.Level ? "barrel-cellar" : "cottage")} 1 to {id}.{p.Mark}");
        internal void Check(Action<bool,string,IEnumerable<string>> say,ParallelOptions four)
        {
            var bad=new ConcurrentBag<string>(); int joined=0;
            // Those that need water or a steep bank have their own land in the recipes.
            var all=modules.Values.Where(m=>!m.Spans && (m.Needs.Count==0 || m.Category=="way") && m.Storey=="ground" && m.Ports.Any(p=>p.Kind=="path")).OrderBy(m=>m.Name,StringComparer.Ordinal).SelectMany(m=>m.Ports.Where(p=>p.Kind=="path").Select(p=>(M:m,p.Mark))).ToArray();
            Parallel.ForEach(from i in Enumerable.Range(0,all.Length) from k in Enumerable.Range(0,i+1) from flip in new[] {"","~"} where all[i].M.Category=="way" || all[k].M.Category=="way" select (A:all[i],B:all[k],flip),four,job=>
            {
                string what=$"{job.A.M.Name} {job.A.Mark} and {job.B.M.Name}{job.flip} {job.B.Mark}";
                try
                {
                    var b=Put(new[] {$"a={job.A.M.Name}"}.Concat(House(job.A.M,"a")).Append($"b={job.B.M.Name}{job.flip} {job.B.Mark} to a.{job.A.Mark}").Concat(House(job.B.M,"b")).ToArray());
                    var no=Wrong(b); if (no.Length>0) bad.Add($"{what}: {no[0]}"); else System.Threading.Interlocked.Increment(ref joined);
                }
                catch (Misfit e) { bad.Add($"{what}: {e.Message}"); }
            });
            say(bad.IsEmpty,$"{joined} pairs of the {all.Length} ends of {all.Select(a=>a.M.Name).Distinct().Count()} pieces of ways join, and somebody walks from each end to every other one on paving",bad.OrderBy(b=>b));
        }

        internal void Broken(Action<bool,string,IEnumerable<string>> say)
        {
            var bad=new List<string>(); int count=0;
            void Refused(string what,string why,Func<Building> make,Action<Building> damage)
            {
                count++; string[] said;
                try { var b=make(); if (Wrong(b) is { Length: >0 } early) { bad.Add($"{what}: the good one is refused, {early[0]}"); return; } damage(b); said=Wrong(b); } catch (Misfit e) { said=new[] {e.Message}; }
                if (said.Length==0) bad.Add($"{what} is not refused"); else if (!said.Any(s=>s.Contains(why))) bad.Add($"{what} is refused, but not because \"{why}\": {said[0]}");
            }
            static void Take(Building b,Cell c) { if (b.Taken.Remove(c,out var p)) b.Parts.Remove(p.At); }
            static void Set(Building b,Cell c,string role,string side="") { Take(b,c); b.Parts[c]=b.Taken[c]=new(c,role,side); }
            Refused("two ways with a wall between them","nobody",()=>Put(new[] {"a=wall-way","b=wall-way 1 to a.2"}),b=>{ var c=b.Joins[0].From.Cells[0]; for (int x=-2;x<3;x++) Set(b,new(c.X+x,0,c.Z),"stone"); for (int x=-2;x<3;x++) Set(b,new(c.X+x,1,c.Z),"stone"); });
            Refused("a way with a hole in its paving","paving stops",()=>Put(new[] {"a=cobbled-way","b=cobbled-way 1 to a.2"}),b=>{ int z=b.Joins[0].From.Cells[0].Z+2; foreach (var p in b.Parts.Values.Where(p=>p.At.Z==z && p.At.Y==-1).ToArray()) Take(b,p.At); });
            Refused("a gate that is turned the wrong way","nobody walks",()=>Put(new[] {"a=lych-gate"}),b=>{ var g=b.Parts.Values.First(p=>p.Role=="gate"); Set(b,g.At,"gate","east"); });
            Refused("a gate with a gap beside it","does not shut the way",()=>Put(new[] {"a=lych-gate"}),b=>{ var g=b.Parts.Values.First(p=>p.Role=="gate"); Take(b,Dir.Step(g.At,"east")); });
            Refused("steps with a hole in them","nobody walks",()=>Put(new[] {"a=turning-steps"}),b=>{ foreach (var s in b.Parts.Values.Where(p=>p.Role=="pathsteps").GroupBy(p=>p.At.Y).OrderBy(g=>g.Key).Skip(1).First().ToArray()) foreach (var c in new[] {s.At,Dir.Step(s.At,"down")}) { Take(b,c); b.Dug.Add(c); } });
            Refused("a path against the side of a house","does not meet",()=>Put(new[] {"a=cobbled-way","b=cottage 1 to a.2"}),_=>{ });
            say(bad.Count==0,$"{count} broken ways are refused, each for its own reason",bad);
        }
    }
}
