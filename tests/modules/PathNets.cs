using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #230. Villages that grow house by house, on flat ground and between hills. Each new house looks for a place beside the
    // paths that are there, and then the paths grow to its front door.
    internal static class PathNets
    {
        sealed record House(Cell Step,HashSet<(int X,int Z)> Walls,Cell Corner,int Wide,int Deep);
        const int Reach=40;

        internal static void Try(Plan[] homes,Action<bool,string,IEnumerable<string>> say,ParallelOptions four,int villages,string pictures)
        {
            // Signs of a small map: # wall, = floor of a porch, , ground in a yard, + gate, . open ground. They begin at the first row.
            Cell? From(params string[] rows)
            {
                char At(int x,int z) => z>=0 && z<rows.Length && x>=0 && x<rows[z].Length ? rows[z][x] : '#';
                int start=rows[0].IndexOf('@'); rows[0]=rows[0].Replace('@',rows[1][start]=='.' ? '.' : rows[1][start]);
                return PathNet.Outside(new(start,0,0),(x,z)=>At(x,z)=='.' ? 0 : null,c=>c.Y==0 && At(c.X,c.Z) is '=' or ',' or '+');
            }
            var starts=new (string What,Cell? Want,Cell? Got)[]
            {
                ("a door on open ground",new(1,0,0),From("#@#","...")), ("a porch with a wall in front",new(0,0,2),From("#@#","==#",".##","...")),
                ("a yard with a gate",new(1,0,4),From("#,@,#","#,,,#","#,,,#","#+###",".....")), ("a yard without a gate",null,From("#,@,#","#,,,#","#####","....."))
            };
            say(starts.All(s=>s.Want==s.Got),"a path begins below the porch and outside the gate",starts.Where(s=>s.Want!=s.Got).Select(s=>$"{s.What}: {s.Got} instead of {s.Want}"));
            var bad=new ConcurrentBag<string>(); var drawn=new ConcurrentBag<(int Number,object Picture)>(); var told=new ConcurrentBag<(int Number,string Text)>();
            int all=0, loops=0; double slowest=0; var gate=new object();
            Parallel.For(0,villages,four,n=>
            {
                var dice=new Random(230+n); bool flat=n%4==0;
                var hills=flat ? Array.Empty<(int X,int Z,int High,int Wide)>() : Enumerable.Range(0,7).Select(_=>(X:dice.Next(-44,44),Z:dice.Next(-44,44),High:dice.Next(2,9),Wide:dice.Next(8,20))).ToArray();
                var pond=(X:dice.Next(-28,28),Z:dice.Next(-28,28),Wide:dice.Next(3,8));
                var fields=Enumerable.Range(0,3).Select(_=>(X:dice.Next(-34,24),Z:dice.Next(-34,24),Wide:dice.Next(5,11),Deep:dice.Next(5,11))).ToArray();
                bool Wet(int x,int z) => (x-pond.X)*(x-pond.X)+(z-pond.Z)*(z-pond.Z)<pond.Wide*pond.Wide;
                bool Field(int x,int z) => fields.Any(f=>x>=f.X && x<f.X+f.Wide && z>=f.Z && z<f.Z+f.Deep);
                int High(int x,int z) => hills.Length==0 ? 0 : hills.Max(h=>Math.Max(0,(int)(h.High*(1.2-Math.Sqrt((x-h.X)*(x-h.X)+(z-h.Z)*(z-h.Z))/h.Wide))));
                var houses=new List<House>(); var walls=new HashSet<(int X,int Z)>(); PathNet net=null; var was=new HashSet<(int X,int Z)>();
                int? Level(int x,int z) => Wet(x,z) || Field(x,z) || walls.Contains((x,z)) ? null : High(x,z);
                double longest=0; int kept=0, old=0;
                PathNet Plan() => PathNet.Plan(houses.Select(q=>q.Step).ToArray(),Level,(_,_)=>false,(-Reach,-Reach,Reach,Reach),was);
                // How far somebody walks who does not care about paths.
                double Direct((int X,int Z) a,(int X,int Z) b)
                {
                    var far=new Dictionary<(int X,int Z),int> {[a]=0}; var next=new Queue<(int X,int Z)>(far.Keys);
                    while (next.TryDequeue(out var c) && c!=b)
                        foreach (var (x,z) in new[] {(c.X+1,c.Z),(c.X-1,c.Z),(c.X,c.Z+1),(c.X,c.Z-1)})
                            if (Math.Abs(x)<=Reach && Math.Abs(z)<=Reach && Level(x,z) is { } y && Math.Abs(y-Level(c.X,c.Z).Value)<=1 && far.TryAdd((x,z),far[c]+1)) next.Enqueue((x,z));
                    return far.TryGetValue(b,out int n) ? n : double.PositiveInfinity;
                }
                for (int h=0;h<14;h++)
                {
                    var plan=homes[dice.Next(homes.Length)]; var paths=net?.Cells.Keys.ToHashSet() ?? new();
                    var places=Plots.Find(plan,(0,0),Reach-14,(x,z)=>paths.Contains((x,z)) ? null : Level(x,z),walls,4,paths);
                    if (places.Count==0) break;
                    var p=places[dice.Next(Math.Min(2,places.Count))]; var there=plan.Turned(p.Turn).Moved(p.Corner);
                    // The step in front of the door stays free. The rest of the house is in the way.
                    var mine=there.Pieces.Where(q=>q.At.Y<p.Corner.Y+2).SelectMany(q=>q.Takes()).Concat(there.Floor).Select(c=>(c.X,c.Z)).Where(c=>c!=(there.Front[0].X,there.Front[0].Z)).ToHashSet();
                    houses.Add(new(there.Front[0],mine,p.Corner,there.Wide,there.Deep)); walls.UnionWith(mine);
                    var watch=Stopwatch.StartNew();
                    net=Plan();
                    lock (gate) slowest=Math.Max(slowest,watch.Elapsed.TotalMilliseconds);
                    old+=was.Count; kept+=was.Count(net.Cells.ContainsKey);
                    was=net.Cells.Keys.ToHashSet();
                }
                string where=$"village {n}";
                if (houses.Count<5) { if (flat) bad.Add($"{where}: only {houses.Count} houses found a place"); return; }
                foreach (var a in net.Apart) bad.Add($"{where}: nobody gets to the door at {a}");
                foreach (var (c,y) in net.Cells) if (Level(c.X,c.Z)!=y) bad.Add($"{where}: the path at {c} goes through something or through the air");
                var ends=houses.Select(h=>(h.Step.X,h.Step.Z)).ToArray();
                foreach (var a in ends) foreach (var b in ends.Where(b=>b.CompareTo(a)>0))
                {
                    double walk=net.Length(a,b), far=Direct(a,b);
                    if (double.IsInfinity(walk)) bad.Add($"{where}: no path from {a} to {b}");
                    if (walk>far*2 && walk-far>12) bad.Add($"{where}: {walk} steps from {a} to {b} on the path, and {far} without it");
                    longest=Math.Max(longest,walk-far>10 ? walk/far : 1);
                }
                // A path that people know does not move away because somebody builds a house.
                if (kept<old) bad.Add($"{where}: only {kept} of {old} cells of path stayed when a house was added");
                // Without the last house its own path goes away, and nothing else moves.
                var full=net; var last=houses[^1]; houses.Remove(last); walls.ExceptWith(last.Walls);
                var less=Plan();
                if (less.Cells.Keys.Any(c=>!full.Cells.ContainsKey(c))) bad.Add($"{where}: a new path when a house went away");
                if (houses.Any(h=>!less.Cells.ContainsKey((h.Step.X,h.Step.Z)))) bad.Add($"{where}: a door lost its path when another house went away");
                foreach (var stub in less.Cells.Keys.Where(c=>houses.All(h=>(h.Step.X,h.Step.Z)!=c) && new[] {(c.X+1,c.Z),(c.X-1,c.Z),(c.X,c.Z+1),(c.X,c.Z-1)}.Count(less.Cells.ContainsKey)<2).Take(1)) bad.Add($"{where}: the path at {stub} leads nowhere");
                // Somebody builds on a path. The others go around it.
                foreach (var busy in less.Cells.Keys.OrderBy(c=>c.X*c.X+c.Z*c.Z).ThenBy(c=>c).Where(c=>houses.All(h=>Math.Abs(h.Step.X-c.X)+Math.Abs(h.Step.Z-c.Z)>4)).Take(1).ToArray())
                {
                    walls.Add(busy); was=less.Cells.Keys.ToHashSet();
                    var around=Plan(); int stayed=less.Cells.Keys.Count(around.Cells.ContainsKey);
                    if (around.Cells.ContainsKey(busy) || around.Apart.Count>less.Apart.Count || houses.Any(h=>double.IsInfinity(around.Length((houses[0].Step.X,houses[0].Step.Z),(h.Step.X,h.Step.Z)))))
                        bad.Add($"{where}: the paths do not go around the new wall at {busy}");
                    if (stayed<less.Cells.Count-25) bad.Add($"{where}: {less.Cells.Count-stayed} of {less.Cells.Count} cells moved because of one wall at {busy}");
                    walls.Remove(busy);
                }
                houses.Add(last); walls.UnionWith(last.Walls);
                System.Threading.Interlocked.Add(ref all,houses.Count);
                told.Add((n,$"village {n}, {(flat ? "flat" : "hills")}: {houses.Count} houses, {net.Cells.Count} cells of path, {net.Cells.Count/(double)houses.Count:0} for each house, longest way around {longest:0.0} times"));
                if (longest>1.7) System.Threading.Interlocked.Increment(ref loops);
                drawn.Add((n,new {number=n,reach=Reach,heights=Enumerable.Range(-Reach,2*Reach+1).Select(z=>Enumerable.Range(-Reach,2*Reach+1).Select(x=>Wet(x,z) ? -1 : Field(x,z) ? -2 : High(x,z))),
                    houses=houses.Select(h=>new {walls=h.Walls.Select(c=>new[] {c.X,c.Z}),door=new[] {h.Step.X,h.Step.Z}}),path=net.Cells.Keys.Select(c=>new[] {c.X,c.Z})}));
            });
            say(bad.IsEmpty,$"{all} front doors in {told.Count} villages are joined by paths that go around houses, fields and water, and stay where they are when the village grows. The slowest took {slowest:0} ms",bad.OrderBy(b=>b));
            foreach (var t in told.OrderBy(t=>t.Number)) Console.WriteLine("     "+t.Text);
            if (pictures!=null) File.WriteAllText(pictures,JsonSerializer.Serialize(drawn.OrderBy(d=>d.Number).Select(d=>d.Picture)));
        }
    }
}
