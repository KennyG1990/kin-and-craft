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

        // #629. Front doors here and there on the ground of real communities, written down by a test server (/host land). Where their paths go up
        // there is one stair, and it faces the way that they go.
        internal static void Real(string files,Action<bool,string,IEnumerable<string>> say)
        {
            int all=0, along=0, other=0, nets=0; var bad=new List<string>(); var wrong=new List<string>(); var seen=new HashSet<string>();
            foreach (string file in files.Split(';'))
                foreach (var l in JsonDocument.Parse(File.ReadAllText(file)).RootElement.EnumerateArray())
                {
                    string name=l.GetProperty("Name").GetString();
                    if (!seen.Add(name)) continue;
                    int span=l.GetProperty("Wide").GetInt32(), before=all; var rows=l.GetProperty("Rows");
                    var high=new int?[2*span+1,2*span+1];
                    for (int z=0;z<=2*span;z++) for (int x=0;x<=2*span;x++) high[x,z]=rows[z][x][0].ValueKind==JsonValueKind.Null ? null : rows[z][x][0].GetInt32();
                    int? Level(int x,int z) => Math.Abs(x)>span || Math.Abs(z)>span ? null : high[x+span,z+span];
                    for (int seed=0;seed<12;seed++)
                    {
                        var dice=new Random(629+seed); var doors=new List<Cell>();
                        for (int n=0;n<400 && doors.Count<8;n++)
                            if ((dice.Next(-34,35),dice.Next(-34,35)) is var (x,z) && Level(x,z) is { } y && doors.All(d=>Math.Abs(d.X-x)+Math.Abs(d.Z-z)>8)) doors.Add(new(x,y,z));
                        if (doors.Count<4) continue;
                        var net=PathNet.Plan(doors,Level,(_,_)=>false,(-46,-46,46,46)); nets++;
                        // In the middle of a path more people walk than at its ends.
                        var steps=net.Cells.Keys.ToDictionary(c=>c,c=>200-Math.Min(150,Math.Abs(c.X)+Math.Abs(c.Z))); int? On((int X,int Z) c) => net.Cells.TryGetValue(c,out int y) ? y : null;
                        var stairs=net.Cells.Keys.Select(c=>(At:c,Way:Paving.Rise(steps,On,c))).Where(c=>c.Way!=null).ToDictionary(c=>c.At,c=>c.Way.Value);
                        foreach (var (at,way) in stairs) if (On((at.X-way.X,at.Z-way.Z))!=net.Cells[at]-1) bad.Add($"{name} {seed}: the stair at {at} faces {way}, and nobody comes up there");
                        foreach (var ((x,z),y) in net.Cells)
                            foreach (var (dx,dz) in new[] {(1,0),(-1,0),(0,1),(0,-1)})
                                if (On((x+dx,z+dz))==y+1)
                                {
                                    all++;
                                    if (!stairs.TryGetValue((x+dx,z+dz),out var way)) bad.Add($"{name} {seed}: no stair at {(x+dx,z+dz)}");
                                    else if (way==(dx,dz)) along++;
                                    else { other++; wrong.Add($"{name} {seed}: at {(x+dx,z+dz)} the stair faces {way}, and somebody also comes up from {(x,z)}"); }
                                }
                    }
                    Console.WriteLine($"     {name}: the paths go up at {all-before} places");
                }
            say(bad.Count==0,$"on the ground of {seen.Count} real communities every place where a path goes up has a stair, and somebody comes up it",bad.Take(10));
            say(all>200 && along>=.9*all,$"{along} of {all} of these places in {nets} nets of paths have a stair that they go straight up. At {other} two ways come up to the same block",wrong.Take(12));
        }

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
            int all=0, loops=0, rises=0, stairs=0; var sideways=new ConcurrentBag<string>(); double slowest=0; var gate=new object();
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
                // #629. Where the path goes up there is one stair, and it faces the way that they go.
                var trodden=net.Cells.Keys.ToDictionary(c=>c,_=>0); int? On((int X,int Z) c) => net.Cells.TryGetValue(c,out int y) ? y : null;
                foreach (var ((x,z),y) in net.Cells)
                    foreach (var (dx,dz) in new[] {(1,0),(-1,0),(0,1),(0,-1)})
                        if (On((x+dx,z+dz))==y+1)
                        {
                            System.Threading.Interlocked.Increment(ref rises);
                            var way=Paving.Rise(trodden,On,(x+dx,z+dz));
                            if (way==(dx,dz)) System.Threading.Interlocked.Increment(ref stairs); else if (way==null) bad.Add($"{where}: no stair at {(x+dx,z+dz)}"); else sideways.Add($"{where}: at {(x+dx,z+dz)} the stair faces {way}, and somebody comes up from {(x,z)}");
                        }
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
            say(rises==0 || stairs>=.9*rises,$"where a path goes up there is a stair along it at {stairs} of {rises} places",sideways.OrderBy(b=>b).Take(12));
            foreach (var t in told.OrderBy(t=>t.Number)) Console.WriteLine("     "+t.Text);
            if (pictures!=null) File.WriteAllText(pictures,JsonSerializer.Serialize(drawn.OrderBy(d=>d.Number).Select(d=>d.Picture)));
        }
    }
}
