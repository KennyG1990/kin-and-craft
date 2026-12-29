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
    // #524. Walls around many villages, on flat ground and between hills, with ponds beside them and trees around.
    internal static class Ringworks
    {
        const int Reach=64, Far=Reach+24;
        // Where they get in, and what is around there: height before, kind and height after, for the columns next to it.
        static string Hole(Ringwork w,int cx,int cz)
        {
            var (from,high,to,there)=w.Hole.Value;
            string Tell((int X,int Z) c) => w.Cells.TryGetValue(c,out var k) ? $"{k.Kind}{(w.Narrow.Contains(c) ? "*" : "")} {k.Ground}>{k.Level}+{k.Tall}" : w.Inside.Contains(c) ? "in" : "out";
            return $"{from.X-cx},{from.Z-cz} at {high} ({Tell(from)}) to {to.X-cx},{to.Z-cz} at {there} ({Tell(to)})";
        }

        internal static string Keep=""; // With --keep, the folder for the pieces that nobody can build.
        // #861. One piece of a wall on the ground of a real world, as the game wrote it down: what is in the way, seen from above and in the order in which it was done.
        internal static void Piece(string file)
        {
            var d=JsonDocument.Parse(File.ReadAllText(file)).RootElement; var cells=new Dictionary<Cell,Fill>();
            foreach (var c in d.GetProperty("Cells").EnumerateArray()) cells[new(c[0].GetInt32(),c[1].GetInt32(),c[2].GetInt32())]=new(c[3].GetBoolean(),c[4].ValueKind==JsonValueKind.Null ? float.NaN : c[4].GetSingle());
            Fill Now(Cell c) => cells.TryGetValue(c,out var f) ? f : new(true,float.NaN);
            var bare=VillageSample.Building.Drawn(d.GetProperty("Drawing").GetString()).Moved(new(d.GetProperty("X").GetInt32(),d.GetProperty("Y").GetInt32(),d.GetProperty("Z").GetInt32()));
            var ground=d.GetProperty("Ground").EnumerateArray().Select(n=>n.GetInt32()).ToArray(); int earth=d.GetProperty("Earth").GetInt32();
            foreach (int have in new[] {earth})
            {
                var low=Ringwork.Lower(bare,ground,Ringwork.Lacks(ground)-have); Plan last=null; Rehearsal mind=null; Piece stuck=null; Func<Piece,int> used=null;
                var way=Ringwork.Rehearse(bare,low,Ringwork.Orders,(plan,rank)=>
                {
                    mind=new(Now,(f,more,from)=>Construction.Around(plan,f,more,from),_=>false) {Rank=used=rank};
                    last=plan; stuck=mind.Build(plan,plan.Front[1],out int left); Console.WriteLine($"   {(stuck==null ? "done" : $"stuck at {stuck.Role} {stuck.At}, {left} of {plan.Pieces.Length} left")}, {plan.Pieces.Count(p=>p.Digs)} digs");
                    return (mind.Order,stuck);
                });
                Console.WriteLine($"{Path.GetFileName(file)} with {have} blocks of earth, {ground.Count(n=>n>0)} to dig, {ground.Count(n=>n<0)} to fill, {low.Count(n=>n<0)} after lowering, front {bare.Front[0]} {bare.Front[1]}: {(way==null ? "nobody can build it" : "fine")}");
                if (stuck==null)
                {
                    // Then it is raised by one and by four, also when there are only a few logs at a time.
                    var tops=cells.Where(c=>!c.Value.Free).GroupBy(c=>(c.Key.X,c.Key.Z)).ToDictionary(g=>g.Key,g=>g.Max(c=>c.Key.Y)+1); var plan=bare.Levelled(way.Value.Ground);
                    foreach (var (people,few) in new[] {(1,false),(1,true),(4,false),(4,true)})
                    {
                        var ends=Enumerable.Range(0,20).Select(seed=>(What:Crew.Work(plan,people,seed,out double minutes,level:(x,z)=>tops.TryGetValue((x,z),out int y) ? y : null,rows:used,steps_:false,few:few),minutes,Crew.lifts)).ToArray();
                        Console.WriteLine($"   {people} people{(few ? ", few logs" : "")}: {ends.Count(e=>e.What==null)} of {ends.Length} times, {ends.Average(e=>e.minutes):0.0} minutes, {ends.Count(e=>e.lifts>0)} times with a block to stand on. {ends.FirstOrDefault(e=>e.What!=null).What}");
                    }
                    continue;
                }
                int Top(int x,int z,bool after) => Enumerable.Range(last.Corner.Y-6,last.High+14).Where(y=>new Cell(x,y,z) is var c && (after && last.Pieces.FirstOrDefault(p=>p.At==c) is { } p ? !p.Digs : !Now(c).Free)).DefaultIfEmpty(0).Max()+1;
                // Where somebody can go who comes from the front, when nothing more can be done.
                var goes=mind.From(last.Front[1]).Everywhere().Select(k=>k.Key).GroupBy(c=>(c.X,c.Z)).ToDictionary(g=>g.Key,g=>g.Max(c=>c.Y));
                Console.WriteLine("ways from the front");
                for (int z=last.Corner.Z-3;z<last.Corner.Z+last.Deep+3;z++)
                    Console.WriteLine($"{z} "+string.Join(" ",Enumerable.Range(last.Corner.X-3,last.Wide+6).Select(x=>(goes.TryGetValue((x,z),out int y) ? (y%100).ToString("00") : "..")+(stuck.At.X==x && stuck.At.Z==z ? "*" : " "))));
                foreach (bool after in new[] {false,true})
                {
                    Console.WriteLine(after ? "after it" : "before it");
                    for (int z=last.Corner.Z-3;z<last.Corner.Z+last.Deep+3;z++)
                        Console.WriteLine($"{z} "+string.Join(" ",Enumerable.Range(last.Corner.X-3,last.Wide+6).Select(x=>(Top(x,z,after)%100).ToString("00")+(last.Pieces.Any(p=>p.At.X==x && p.At.Z==z && p.Role=="palisade") ? "|" : last.Front[1].X==x && last.Front[1].Z==z ? "e" : stuck.At.X==x && stuck.At.Z==z ? "*" : last.Pieces.Any(p=>p.At.X==x && p.At.Z==z && p.Digs) ? "v" : last.Pieces.Any(p=>p.At.X==x && p.At.Z==z && p.Ground) ? "^" : " "))));
                }
            }
        }

        // The land around real communities, written down by a test server (/host land). Says for each of them whether there is a line, and what is in the way.
        internal static void Lands(string files)
        {
            foreach (string file in files.Split(';'))
                foreach (var l in JsonDocument.Parse(File.ReadAllText(file)).RootElement.EnumerateArray())
                {
                    int span=l.GetProperty("Wide").GetInt32(), cx=l.GetProperty("Centre")[0].GetInt32(), cy=l.GetProperty("Centre")[1].GetInt32(), cz=l.GetProperty("Centre")[2].GetInt32();
                    var rows=l.GetProperty("Rows"); int size=2*span+1;
                    var level=new int?[size,size]; var loam=new int[size,size]; var under=new int[size,size]; var tree=new bool[size,size]; var top=new string[size,size]; var mine=new bool[size,size]; var beneath=new int?[size,size]; var wild=new bool[size,size];
                    for (int z=0;z<size;z++) for (int x=0;x<size;x++)
                    {
                        var c=rows[z][x];
                        level[x,z]=c[0].ValueKind==JsonValueKind.Null ? null : c[0].GetInt32(); loam[x,z]=c[1].GetInt32(); under[x,z]=c[2].GetInt32(); tree[x,z]=c[3].GetInt32()==1; top[x,z]=c[4].GetString() ?? ""; mine[x,z]=c[5].GetInt32()==1;
                        // What the mod itself says about the ground under a tree. Files from before do not have it.
                        beneath[x,z]=c.GetArrayLength()<8 ? top[x,z].StartsWith("leaves") && !tree[x,z] ? under[x,z] : null : c[6].ValueKind==JsonValueKind.Null ? null : c[6].GetInt32();
                        wild[x,z]=c.GetArrayLength()<8 ? top[x,z]=="water" || tree[x,z] : c[7].GetInt32()==1;
                    }
                    bool Has(int x,int z) => Math.Abs(x-cx)<=span && Math.Abs(z-cz)<=span;
                    var keep=l.GetProperty("Keep").EnumerateArray().Select(k=>(k[0].GetInt32(),k[1].GetInt32())).ToArray();
                    var why=new Dictionary<string,int>(); int free=0;
                    for (int z=0;z<size;z++) for (int x=0;x<size;x++) if (level[x,z]!=null) free++; else { string k=top[x,z].StartsWith("leaves") || top[x,z].StartsWith("log-grown") ? "tree" : top[x,z].Split('-')[0]; why[k]=why.GetValueOrDefault(k)+1; }
                    int? At(int x,int z,bool crowns)
                    {
                        if (!Has(x,z)) return null;
                        int i=x-cx+span, k=z-cz+span;
                        int? y=level[i,k] ?? (crowns ? beneath[i,k] : null);
                        return y is { } g && Math.Abs(g-cy)<=18 ? g : null;
                    }
                    // Whoever wants to get in also goes where a tree hangs low.
                    int? Walked(int x,int z) => !Has(x,z) ? null : level[x-cx+span,z-cz+span] ?? (top[x-cx+span,z-cz+span].StartsWith("leaves") && !tree[x-cx+span,z-cz+span] ? under[x-cx+span,z-cz+span] : null);
                    bool Mine(int x,int z) => Has(x,z) && mine[x-cx+span,z-cz+span];
                    bool Crown(int x,int z) => Has(x,z) && level[x-cx+span,z-cz+span]==null;
                    Console.WriteLine($"{Path.GetFileNameWithoutExtension(file)}, {l.GetProperty("Name").GetString()}: {free} of {size*size} columns are free. In the way: {string.Join(", ",why.OrderByDescending(p=>p.Value).Take(6).Select(p=>p.Key+" "+p.Value))}");
                    foreach (var (what,crowns,over) in new[] {("the narrow kind too",false,false),("and over the mines",false,true),("and under the crowns",true,true)})
                    {
                        var clock=Stopwatch.StartNew();
                        var w=Ringwork.Find((cx,cz),keep,(x,z)=>!over && Mine(x,z) ? null : At(x,z,crowns),(x,z)=>Has(x,z) ? loam[x-cx+span,z-cz+span] : 0,58,null,out string no,(x,z)=>Mine(x,z) || Crown(x,z),(x,z)=>Has(x,z) && wild[x-cx+span,z-cz+span]);
                        if (w!=null) foreach (var part in w.Sections())
                        {
                            var (plan,_)=part.Draw(); // As it is saved and read again.
                            var front=plan.Front[0]; // One step from where the builder stands before.
                            if (front.Y!=part.Exit.Y || Math.Abs(front.X-part.Exit.X)+Math.Abs(front.Z-part.Exit.Z)!=1 || plan.Pieces.Count(p=>p.Role=="palisade")!=part.Pieces.Count(p=>p.Role=="palisade") || !plan.Pieces.All(p=>part.Pieces.Any(q=>q.At==p.At))) Console.WriteLine($"  A PIECE IS ANOTHER ONE AFTER IT WAS SAVED, exit {part.Exit}, and one step from there {front}");
                        }
                        Console.WriteLine($"  {what}: {(w==null ? no : $"a line of {w.Line.Length}, {w.Narrow.Count} of it narrow, {w.Wood} logs, {w.Sections().Count} pieces, gate {(w.Narrow.Contains(w.Gate[0]) ? "narrow" : "wide")}{(w.Keeps((cx,cz),62,Walked,false,2) ? "" : $", SOMEBODY GETS IN: {Hole(w,cx,cz)}")}")}. {clock.ElapsedMilliseconds} ms");
                    }
                }
        }

        internal static void Try(Action<bool,string,IEnumerable<string>> say,ParallelOptions four,int villages,string pictures,int each=5,int crews=0)
        {
            var bad=new ConcurrentBag<string>(); var sheer=new ConcurrentBag<string>(); var drawn=new ConcurrentBag<(int Number,object Picture)>(); var none=new ConcurrentBag<string>(); var told=new ConcurrentBag<(int N,string Text)>(); var roomy=new ConcurrentBag<(int Free,int More,string Where)>();
            double slowest=0; int less=0, built=0, under=0, along=0; var gate=new object();
            bool slow=Environment.GetEnvironmentVariable("SLOW")!=null; var together=new ConcurrentBag<(int People,bool Few,int Lifts,double Minutes,string Problem)>();
            Parallel.For(0,villages,four,n=>
            {
                var dice=new Random(524+n); bool flat=n%4==0, steep=n%4==3;
                var hills=flat ? Array.Empty<(int X,int Z,int High,int Wide)>() : Enumerable.Range(0,9).Select(_=>(X:dice.Next(-70,70),Z:dice.Next(-70,70),High:dice.Next(3,steep ? 16 : 9),Wide:dice.Next(14,30))).ToArray();
                var ponds=Enumerable.Range(0,3).Select(_=>(X:dice.Next(-60,60),Z:dice.Next(-60,60),Wide:dice.Next(3,8))).ToArray();
                bool cliffs=n%12==7; // #587. The hills are tables with sheer sides.
                int High(int x,int z) => (hills.Length==0 ? 0 : hills.Max(h=>Math.Max(0,(int)(h.High*(1.2-Math.Sqrt((x-h.X)*(x-h.X)+(z-h.Z)*(z-h.Z))/h.Wide))))) is var y && cliffs ? y/6*6 : y;
                bool Wet(int x,int z) => ponds.Any(p=>(x-p.X)*(x-p.X)+(z-p.Z)*(z-p.Z)<p.Wide*p.Wide);
                var trees=Enumerable.Range(0,90).Select(_=>(X:dice.Next(-Reach,Reach),Z:dice.Next(-Reach,Reach))).Where(t=>!Wet(t.X,t.Z)).ToHashSet();
                // Nobody builds a house up on a table that they cannot climb.
                var foot=new HashSet<(int,int)>();
                if (cliffs) { var todo=new Queue<(int X,int Z)>(); todo.Enqueue((0,0)); while (todo.TryDequeue(out var c)) foreach (var o in new[] {(X:c.X+1,Z:c.Z),(X:c.X-1,Z:c.Z),(X:c.X,Z:c.Z+1),(X:c.X,Z:c.Z-1)}) if (Math.Abs(o.X)<Reach && Math.Abs(o.Z)<Reach && !Wet(o.X,o.Z) && Math.Abs(High(o.X,o.Z)-High(c.X,c.Z))<=1 && foot.Add(o)) todo.Enqueue(o); }
                var keep=new HashSet<(int X,int Z)>(); var houses=new List<int[]>(); int many=dice.Next(3,14);
                for (int tries=0;houses.Count<many && tries<400;tries++)
                {
                    int w=dice.Next(6,12), d=dice.Next(6,12), far=10+houses.Count*2, x=dice.Next(-far,far)-w/2, z=dice.Next(-far,far)-d/2;
                    var mine=(from a in Enumerable.Range(x,w) from b in Enumerable.Range(z,d) select (a,b)).ToArray();
                    if (mine.Any(c=>Wet(c.a,c.b) || cliffs && !foot.Contains(c)) || (from a in Enumerable.Range(x-3,w+6) from b in Enumerable.Range(z-3,d+6) select (a,b)).Any(keep.Contains)) continue;
                    keep.UnionWith(mine); houses.Add(new[] {x,z,w,d});
                }
                foreach (var t in trees.Where(t=>keep.Contains(t)).ToArray()) trees.Remove(t);
                var land=new int?[2*Far+1,2*Far+1]; // The builder asks for each of them millions of times.
                for (int x=-Far;x<=Far;x++) for (int z=-Far;z<=Far;z++) land[x+Far,z+Far]=Wet(x,z) || trees.Contains((x,z)) ? null : High(x,z);
                int? Level(int x,int z) => Math.Abs(x)>Far || Math.Abs(z)>Far ? null : land[x+Far,z+Far];
                string where=$"village {n}{(flat ? ", flat" : cliffs ? ", cliffs" : steep ? ", steep" : ", hills")}, {houses.Count} houses";
                var watch=Stopwatch.StartNew();
                // #539. Every other village leaves room for those who are still to come.
                int more=n%2==0 ? 0 : 20-Math.Min(20,houses.Count*2);
                var wall=Ringwork.Roomy((0,0),keep,Level,(_,_)=>4,Reach,null,more,out string why);
                lock (gate) slowest=Math.Max(slowest,watch.Elapsed.TotalMilliseconds);
                if (slow) Console.WriteLine($"{where}: the line took {watch.ElapsedMilliseconds} ms");
                if (wall==null) none.Add($"{where}: {why}");
                else
                {
                    foreach (var c in keep) if (!wall.Inside.Contains(c) || wall.Cells.ContainsKey(c)) { bad.Add($"{where}: {c} is not inside"); break; }
                    // #587. Where somebody stands so much higher close by outside that they leap down over any wall.
                    foreach (var c in wall.Line) if (Level(c.X,c.Z) is { } h && (from a in Enumerable.Range(-3,7) from b in Enumerable.Range(-3,7) select (X:c.X+a,Z:c.Z+b)).Any(o=>!wall.Inside.Contains(o) && Level(o.X,o.Z)-h>4)) System.Threading.Interlocked.Increment(ref under);
                    System.Threading.Interlocked.Add(ref along,wall.Line.Length);
                    if (more>0) roomy.Add((wall.Inside.Count(c=>!wall.Cells.ContainsKey(c) && Level(c.X,c.Z)!=null)-keep.Count,more,where));
                    if (!wall.Keeps((0,0),Reach+Ringwork.Wide+3,Level,false,2)) bad.Add($"{where}: somebody gets in with the gate shut");
                    if (wall.Keeps((0,0),Reach+Ringwork.Wide+3,Level,true)) bad.Add($"{where}: nobody gets in with the gate open");
                    foreach (var (c,w) in wall.Cells) if (Level(c.X,c.Z)!=w.Ground) { bad.Add($"{where}: something stands at {c}"); break; }
                    // A guard walks all around, from the ground inside, and past nothing.
                    int? Stand((int X,int Z) c) => wall.Cells.TryGetValue(c,out var w) ? w.Kind is Ringwork.Kind.Walk or Ringwork.Kind.Ramp ? w.Level : w.Kind==Ringwork.Kind.Gate ? w.Level : null : wall.Inside.Contains(c) && !keep.Contains(c) ? Level(c.X,c.Z) : null;
                    var from=wall.Cells.First(c=>c.Value.Kind==Ringwork.Kind.Gate).Key; var seen=new HashSet<(int X,int Z)> {from}; var todo=new Queue<(int X,int Z)>(seen);
                    while (todo.TryDequeue(out var c)) foreach (var o in new[] {(c.X+1,c.Z),(c.X-1,c.Z),(c.X,c.Z+1),(c.X,c.Z-1)}) if (Stand(o) is { } h && Math.Abs(h-Stand(c).Value)<=1 && seen.Add(o)) todo.Enqueue(o);
                    var walk=wall.Cells.Where(c=>c.Value.Kind==Ringwork.Kind.Walk).Select(c=>c.Key).ToArray();
                    if (walk.Count(c=>!seen.Contains(c)) is > 0 and var lost) (cliffs ? sheer : bad).Add($"{where}: nobody gets to {lost} of {walk.Length} blocks of the way on the bank, such as {walk.First(c=>!seen.Contains(c))}");
                    // In the game a fence gate of the kind "n" closes the way from north to south, and one of the kind "w" the way from east to west.
                    foreach (var g in wall.Sections().SelectMany(p=>p.Pieces).Where(p=>p.Role=="gate"))
                        if (Material.Turned("n>across","fencegate-n-closed-free",g.Side).Contains(wall.Out.X!=0 ? "-w-" : "-n-")==false) bad.Add($"{where}: the way leads to {wall.Out}, and the gate stands along it ({g.Side})");
                    // The land that they keep for it is closed, and all that they have is within.
                    var land_=wall.Sections().Select(p=>p.Draw()).SelectMany(d=>d.Plan.Pieces.Select(p=>(p.At.X,p.At.Z)).Concat(d.Ground.Select(k=>Footholds.Place(d.Plan,-Math.Abs(k))).Select(c=>(c.X,c.Z)))).ToHashSet();
                    if (Ringwork.Within(land_,(0,0),Reach+Ringwork.Wide+3) is not { } room) bad.Add($"{where}: the land kept for the wall is open somewhere");
                    else if (keep.Any(c=>!room.Contains(c))) bad.Add($"{where}: a house stands outside of the land that the wall keeps");
                    // The builder puts up one piece after the other, and stands on the ground inside when they begin.
                    var now=new Dictionary<(int X,int Z),int>(); var parts=wall.Sections(); int stuck=0;
                    int? Now(int x,int z) => now.TryGetValue((x,z),out int y) ? y : Level(x,z);
                    foreach (var (wish,k) in parts.Select((p,k)=>(p,k)))
                    {
                        // The gate, and one piece of several. Each of them takes a second or two.
                        Plan plan=null; Piece what=null; int left=0; Func<Piece,int> used=null; var part=wish; var (bare,level)=wish.Draw();
                        if (!level.Where(q=>q>0).Select(q=>Footholds.Place(bare,-q)).ToHashSet().SetEquals(wish.Digs) || !level.Where(q=>q<0).Select(q=>Footholds.Place(bare,q)).ToHashSet().SetEquals(wish.Fills)) bad.Add($"{where}: the ground of part {k} is another one after it was saved");
                        // What no trunk stands on can stay away. A narrow piece has little of that, or none.
                        var stems=bare.Pieces.Where(q=>q.Role=="palisade").Select(q=>(q.At.X,q.At.Z)).ToHashSet(); int spare=wish.Fills.Count(q=>!stems.Contains((q.X,q.Z)));
                        foreach (int less in new[] {5,20})
                            if (Ringwork.Lower(bare,level,less) is var thin && (Ringwork.Lacks(thin)!=Ringwork.Lacks(level)-Math.Min(less,spare) || bare.Pieces.Any(q=>q.Role=="palisade" && wish.Fills.Contains(q.At with {Y=q.At.Y-1}) && !thin.Contains(Footholds.Number(bare,q.At with {Y=q.At.Y-1})))))
                                bad.Add($"{where}: with {less} blocks of earth less the trunks of part {k} have nothing to stand on");
                         bool look=k==0 || k%each==n%each;
                        if (look) lock (gate) built++;
                        if (!look) { }
                        else if (Ringwork.Rehearse(bare,level,Ringwork.Orders,(p,rank)=>{ used=rank; long since=watch.ElapsedMilliseconds; what=Builder.Stuck(plan=p,Now,(-Reach,-Reach,Reach,Reach),out left,_=>false,rank); if (slow) Console.WriteLine($"{where}: part {k}, {p.Pieces.Length} pieces, {watch.ElapsedMilliseconds-since} ms, {(what==null ? "done" : $"{left} left, stuck at {what.At} {what.Role}")}"); return (null,what); }) is { } way)
                        {
                            part=wish with {Digs=way.Ground.Where(q=>q>0).Select(q=>Footholds.Place(bare,-q)).ToArray()};
                            lock (gate) less+=wish.Digs.Length-part.Digs.Length;
                            // #858. The same piece by several people, who dig and fill together.
                            for (int seed=0;seed<crews;seed++)
                                foreach (var (people,few) in new[] {(1,false),(1,true),(4,false),(4,true)})
                                    if (Crew.Work(bare.Levelled(way.Ground),people,seed,out double minutes,level:Now,rows:used,steps_:false,few:few) is { } problem) together.Add((people,few,Crew.lifts,double.NaN,$"{where}, part {k}, {people} people{(few ? ", few logs" : "")}, {seed}: {problem}"));
                                    else together.Add((people,few,Crew.lifts,minutes,null));
                        }
                        else
                        {
                            if (Keep!="") // For --piece.
                            {
                                var ground=new List<object>(); const int m=8;
                                for (int x=bare.Corner.X-m;x<bare.Corner.X+bare.Wide+m;x++) for (int z=bare.Corner.Z-m;z<bare.Corner.Z+bare.Deep+m;z++) for (int y=bare.Corner.Y-m;y<bare.Corner.Y+bare.High+m;y++)
                                    if (y<(Now(x,z) ?? 99)) ground.Add(new object[] {x,y,z,false,1f});
                                File.WriteAllText(Path.Combine(Keep,$"village-{n}-{k}.json"),JsonSerializer.Serialize(new {Drawing=wish.Drawing,bare.Corner.X,bare.Corner.Y,bare.Corner.Z,Ground=level,Earth=10000,Cells=ground}));
                            }
                            stuck++; (cliffs ? sheer : bad).Add($"{where}: nobody can build part {k} of {parts.Count}, at {what.At} ({what.Kind}), {left} of {plan.Pieces.Length} left");
                            if (Environment.GetEnvironmentVariable("SHOW")!=null) lock (gate)
                            {
                                Console.WriteLine($"{where}, part {k}, from {part.Exit} {part.Way}, stuck at {what.At} {what.Kind}");
                                for (int z=plan.Corner.Z-6;z<plan.Corner.Z+plan.Deep+7;z++) Console.WriteLine("   "+string.Concat(Enumerable.Range(plan.Corner.X-6,plan.Wide+13).Select(x=>
                                    (x,z)==(part.Exit.X,part.Exit.Z) ? " @" : (x,z)==(what.At.X,what.At.Z) ? " *" : part.Digs.Any(c=>(c.X,c.Z)==(x,z)) ? " v" : part.Pieces.Any(c=>(c.At.X,c.At.Z)==(x,z)) ? " P" : part.Fills.Where(c=>(c.X,c.Z)==(x,z)).ToArray() is { Length: >0 } f ? $" {f.Length}" : now.TryGetValue((x,z),out int y) ? $"{y,2}".Replace(" ","'") : Level(x,z) is null ? " t" : " .")));
                            }
                        }
                        // #626. As the mod looks at the place before it begins: only what the piece digs away may be there.
                        if (Rings.InTheWay(bare.Levelled(level),c=>c.Y<(Now(c.X,c.Z) ?? 99) ? new(false,1) : new(true,float.NaN)) is { } lies) bad.Add($"{where}: {lies} is in the way of part {k} of {parts.Count}, which they begin at {part.Exit}");
                        if (slow && look) Console.WriteLine($"{where}: part {k} of {parts.Count} with {plan.Pieces.Length} pieces, {watch.ElapsedMilliseconds} ms since the beginning");
                        foreach (var g in part.Digs.GroupBy(c=>(c.X,c.Z))) now[g.Key]=g.Min(c=>c.Y);
                        foreach (var g in part.Fills.Concat(part.Pieces.Where(p=>p.Role!="gate").Select(p=>p.At)).GroupBy(c=>(c.X,c.Z))) now[g.Key]=g.Max(c=>c.Y)+1;
                    }
                    // The way behind them can wait for earth. What the trunks stand on comes out of the ditch of the same piece.
                    int lacks=parts.Max(p=>p.Pieces.Where(q=>q.Role=="palisade").Select(q=>(q.At.X,q.At.Z)).ToHashSet() is var under ? p.Fills.Count(q=>under.Contains((q.X,q.Z)))-p.Digs.Length : 0);
                    if (lacks>0) bad.Add($"{where}: the trunks of a piece take {lacks} blocks of earth more than its ditch gives");
                    told.Add((n,$"{where}: {parts.Count} pieces of work, at most {lacks} earth to bring for one, {wall.Line.Length} long, {wall.Wood} logs, {parts.Sum(p=>p.Digs.Length)} to dig, {parts.Sum(p=>p.Fills.Length)} to fill up, {wall.Cells.Count(c=>c.Value.Kind==Ringwork.Kind.Ramp)} for ramps, highest {wall.Cells.Values.Max(c=>c.Level-c.Ground)}"));
                }
                drawn.Add((n,new {number=n,where,why,reach=Reach,heights=Enumerable.Range(-Reach,2*Reach+1).Select(z=>Enumerable.Range(-Reach,2*Reach+1).Select(x=>Wet(x,z) ? -99 : High(x,z))),trees=trees.Select(t=>new[] {t.X,t.Z}),houses,
                    cells=wall?.Cells.Select(c=>new[] {c.Key.X,c.Key.Z,(int)c.Value.Kind,c.Value.Ground,c.Value.Level})}));
            });
            foreach (var t in told.OrderBy(t=>t.N).Take(14)) Console.WriteLine("     "+t.Text);
            Console.WriteLine($"     {under} of {along} places of these lines lie more than four blocks below ground that is close by outside");
            Console.WriteLine($"     {none.Count} of {villages} find no line: "+string.Join("; ",none.GroupBy(x=>x[(x.LastIndexOf(':')+2)..]).Select(g=>$"{g.Count()} times {g.Key}")));
            // Up on a table with sheer sides all around there is a piece now and then that nobody gets to.
            int tables=Enumerable.Range(0,villages).Count(n=>n%12==7), lame=sheer.Select(s=>s.Split(',')[0]).Distinct().Count();
            if (tables>0) say(lame*3<=tables,$"{tables-lame} of {tables} villages between sheer cliffs can build all of their wall",sheer.OrderBy(b=>b));
            say(bad.IsEmpty,$"{told.Count} villages have a closed wall with everything inside, a gate that lets people in, and a way on it for guards. The slowest took {slowest:0} ms",bad.OrderBy(b=>b));
            Console.WriteLine($"     {built} pieces were built. {less} blocks of the ditch stay, because nobody gets to them");
            foreach (var g in together.GroupBy(t=>(t.People,t.Few)).OrderBy(g=>g.Key))
                say(g.All(t=>t.Problem==null),$"{g.Count()} pieces are built by {g.Key.People} people{(g.Key.People>1 ? ", who all dig" : "")}{(g.Key.Few ? $", with a few logs at a time ({g.Count(t=>t.Lifts>0)} times they took a block to stand on)" : "")}, in {g.Where(t=>t.Problem==null).Select(t=>t.Minutes).DefaultIfEmpty().Average():0.0} minutes each",g.Where(t=>t.Problem!=null).Select(t=>t.Problem).OrderBy(t=>t,StringComparer.Ordinal));
            var narrow=roomy.Where(r=>r.Free<r.More*Ringwork.Each).Select(r=>$"{r.Where}: {r.Free} free columns for {r.More} more people").ToArray();
            Console.WriteLine("     "+string.Join("; ",roomy.OrderBy(r=>r.Free/(double)r.More).Take(6).Select(r=>$"{r.Where}: {r.Free} free columns for {r.More} more")));
            say(narrow.Length<=roomy.Count/5,$"{roomy.Count-narrow.Length} of {roomy.Count} villages have room behind the wall for those who are still to come",narrow);
            say(none.Count<=villages/5,$"at least four of five villages find a line for it",none);
            if (pictures!=null) File.WriteAllText(pictures,JsonSerializer.Serialize(drawn.OrderBy(d=>d.Number).Select(d=>d.Picture)));
        }
    }
}
