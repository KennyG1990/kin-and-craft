using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #197. Houses that villagers think of. Each has to pass the same check as the houses that a person designed, and
    // somebody has to be able to build it with the parts that the builder knows.
    internal static class Homes
    {
        internal static List<(Building B,Check C)> Try(Shared shared,IReadOnlyDictionary<string,Module> modules,Style[] styles,Blocks blocks,Action<bool,string,IEnumerable<string>> say,string tastes,ParallelOptions four,string rooms)
        {
            var bad=new ConcurrentBag<string>(); var shown=new ConcurrentBag<(int People,int Taste,Building B,Check C,Idea I,double Ms)>();
            // So many villagers, or the ones from one number to another, such as 20-25.
            var span=tastes.Split('-').Select(int.Parse).ToArray(); var (first,count)=span.Length==1 ? (0,span[0]) : (span[0],span[1]-span[0]+1);
            var jobs=(from people in Enumerable.Range(1,6) from taste in Enumerable.Range(first,count) from s in styles where !s.Land || people<=4 select (people,taste,s)).ToArray();
            var grown=new ConcurrentBag<(int People,int Rooms,double Ms,Idea I)>();
            var broken=Rules.ToDictionary(r=>r,_=>new ConcurrentBag<string>()); int looked=0, poor=0;
            int couples=0,together=0; var kinds=new ThreadLocal<RoomKinds>(()=>new(rooms));
            var pairs=new ConcurrentDictionary<string,ConcurrentDictionary<string,bool>>();
            Parallel.ForEach(jobs,four,job=>
            {
                string what=$"{job.people} people, taste {job.taste}, {job.s.Name}";
                var watch=Stopwatch.StartNew(); var look=Look.Of(job.s,job.taste%5,job.taste*16+job.people);
                int tried=0; double head=0; bool Can(Plan p) { tried++; var w=Stopwatch.StartNew(); bool can=Builder.Can(p); head+=w.Elapsed.TotalMilliseconds; return can; }
                var ideas=new Architect(shared,modules,job.s,job.s.Land ? Handwork.Can : Material.Known,job.taste,Can,pairs.GetOrAdd(job.s.Name,_=>new()),Builder.Adds,look).Lasting(Wish.Home(job.people,job.s.Land),job.s.Land).Take(job.taste<3 ? 3 : 1).ToArray();
                double ms=watch.Elapsed.TotalMilliseconds;
                if (Environment.GetEnvironmentVariable("SHOW_THINKING")!=null) Console.WriteLine($"     {what}: {ideas.FirstOrDefault()?.Told ?? "nothing"} after {ms/1000:0.0} s, {tried} houses built in the head for {head/1000:0.0} s: {string.Join(" + ",ideas.FirstOrDefault()?.House.Modules.Select(m=>m.M.Name) ?? Array.Empty<string>())}");
                if (ideas.Length==0) { bad.Add($"{what}: no idea"); return; }
                if (job.taste<Growers) Grows(shared,modules,styles,job.s,job.taste,look,pairs[job.s.Name],ideas,what,bad,grown);
                foreach (var idea in ideas)
                {
                    var b=Whole(idea,shared);
                    string which=$"{what}: {string.Join(" + ",b.Modules.Select(m=>m.M.Name))}";
                    var c=Check.Of(b,shared,blocks);
                    foreach (string w in c.Wrong) bad.Add($"{which}: {w}");
                    // The door that they thought of is the front door that the village sees later, wherever the village lies.
                    var book=MapBook.Read(null); book.Update(Rooms.Find(b,Rooms.Look(b,shared,blocks,kinds.Value),kinds.Value),(f,n)=>kinds.Value.Of(f,n),0);
                    var (west,north)=(b.Parts.Values.Min(p=>p.At.X)-idea.Plan.Pieces.Min(p=>p.At.X),b.Parts.Values.Min(p=>p.At.Z)-idea.Plan.Pieces.Min(p=>p.At.Z)); // The drawing begins at its own corner.
                    var step=idea.Plan.Front[0] with {X=idea.Plan.Front[0].X+west,Z=idea.Plan.Front[0].Z+north};
                    foreach (var side in new[] {(-90,0),(90,0),(0,-90),(0,90)})
                        if (book.Buildings.Count!=1 || Fronts.Of(book.Buildings[0],kinds.Value.Group,side) is not {Count: >0} fronts || (fronts[0].Out.X,fronts[0].Out.Z)!=(step.X,step.Z)) bad.Add($"{which}: nobody comes in from {step}, but from {string.Join(" ",book.Buildings.SelectMany(k=>Fronts.Of(k,kinds.Value.Group,side)).Select(w=>w.Out))}");
                    int beds=b.Parts.Values.Count(p=>p.Role=="bed");
                    var plan=Plan.Read(idea.Drawing);
                    if (plan.Pieces.Length!=b.Parts.Count) bad.Add($"{which}: {plan.Pieces.Length} of {b.Parts.Count} parts are on the drawing");
                    if (Behind(b) is > 0 and var behind) bad.Add($"{which}: {behind} rooms are only reached through a bedroom");
                    // #237. A floor in every room and under every door, and of stone around the fire.
                    var laid=plan.Pieces.Where(p=>p.Floor).Select(p=>p.At).ToHashSet();
                    var bare=plan.Floor.Where(c=>!laid.Contains(c with {Y=-1}) && !plan.Pieces.Any(p=>p.At==c && Material.Frame(p.Role))).ToArray();
                    if (bare.Length>0) bad.Add($"{which}: no floor under {string.Join(", ",bare.Select(c=>$"{plan.Pieces.FirstOrDefault(p=>p.At==c)?.Role ?? "nothing"} at {c.X}, {c.Z}"))}");
                    foreach (var fire in plan.Pieces.Where(p=>p.Role=="firepit"))
                        if (plan.Pieces.Any(p=>p.Role=="woodfloor" && p.At.Y==fire.At.Y-1 && Math.Max(Math.Abs(p.At.X-fire.At.X),Math.Abs(p.At.Z-fire.At.Z))<2)) bad.Add($"{which}: boards beside the fire");
                    // #227. Upstairs is only what they say is upstairs, and there is no other room up there.
                    if (Enumerable.Range(0,b.Modules.Count).Any(m=>b.Modules[m].Y>0!=idea.Uses[m].High)) bad.Add($"{which}: {idea.Told}");
                    if (beds!=job.people) bad.Add($"{which}: {beds} beds");
                    System.Threading.Interlocked.Increment(ref looked); if (job.s.Land) System.Threading.Interlocked.Increment(ref poor);
                    foreach (string rule in Breaks(b,idea,job.people,job.s.Land)) broken[rule].Add(which);
                    if (beds>1)
                    {
                        System.Threading.Interlocked.Increment(ref couples);
                        var heads=plan.Pieces.Where(p=>p.Role=="bed").ToArray();
                        if (heads.Any(a=>heads.Any(o=>o.Side==a.Side && Ways.Sides(a.At).Contains(o.At)))) System.Threading.Interlocked.Increment(ref together);
                    }
                    if (idea==ideas[0])
                    {
                        shown.Add((job.people,job.taste,b,c,idea,ms));
                    }
                }
            });
            say(together==couples,$"in {together} of {couples} houses for two and more a couple sleeps side by side",Array.Empty<string>());
            Broken(shown.Select(s=>(s.People,s.B,s.I)),say);
            foreach (string rule in Rules) say(broken[rule].IsEmpty,$"{looked} houses: {rule}{(rule==Food ? $". {poor} of them are the first houses of a camp, which has no chests yet" : "")}",broken[rule].OrderBy(b=>b));
            say(bad.IsEmpty,$"{shown.Count} villagers thought of houses for 1 to 6 people, and all can be built and lived in",bad.OrderBy(b=>b));
            var small=grown.Where(g=>g.People<5).ToArray();
            // #227. The stairs take one of the doors of a living room, so a house with rooms upstairs has ground for one more room and not for two.
            bool Twice(Idea i,int people) => people<3 && !i.Uses.Any(u=>u.High);
            if (small.Length>0) say(small.All(g=>g.Rooms>0) && small.Count(g=>Twice(g.I,g.People) && g.Rooms>1)*4>=small.Count(g=>Twice(g.I,g.People))*3,$"{small.Count(g=>g.Rooms>0)} of {small.Length} houses for up to four people can grow by a room, and {small.Count(g=>Twice(g.I,g.People) && g.Rooms>1)} of {small.Count(g=>Twice(g.I,g.People))} on one floor for one or two by a second one. Nothing in them moves. They think {grown.Average(g=>g.Ms)/1000:0.0} s about it, and {grown.Max(g=>g.Ms)/1000:0.0} s at most",
                small.Where(g=>g.Rooms==0 || Twice(g.I,g.People) && g.Rooms<2).Select(g=>$"{g.People} people, {g.I.House.Style.Name}, by {g.Rooms}: {string.Join(" + ",g.I.House.Modules.Select(m=>m.M.Name))}").Distinct().OrderBy(w=>w));
            if (small.Length>0) Crowds(grown.Where(g=>g.Rooms>0).Select(g=>g.I).ToArray(),say,four);
            Places(shown.Select(s=>s.I).ToArray(),say,four);
            Valley(shown.Select(s=>s.I).ToArray(),say,four);
            Shortages(shown.OrderBy(s=>s.People).ThenBy(s=>s.Taste).DistinctBy(s=>s.I.Drawing).Select(s=>(s.People+" people, taste "+s.Taste,s.I.Plan)).ToArray(),say,four);
            // Whoever has several bedrooms can have a hallway to them, and it is a matter of taste.
            var several=shown.Where(s=>s.I.Uses.Count(u=>u.Of("bed")>0)>1).ToArray(); int halls=several.Count(s=>s.I.Uses.Any(u=>u.Leads));
            Console.WriteLine($"NOTE {halls} of {several.Length} houses with several bedrooms have a hallway: {string.Join(", ",several.SelectMany(s=>s.B.Modules.Where((_,i)=>s.I.Uses[i].Leads)).GroupBy(m=>m.M.Name).OrderByDescending(g=>g.Count()).Select(g=>$"{g.Key} {g.Count()}"))}");
            foreach (var g in shown.GroupBy(s=>s.People).OrderBy(g=>g.Key))
                Console.WriteLine($"     {g.Key} people: {g.Select(s=>string.Join(' ',s.B.Modules.Select(m=>$"{m.M.Name}{m.X},{m.Z}"))).Distinct().Count()} different houses, {g.Min(s=>s.B.Parts.Count)} to {g.Max(s=>s.B.Parts.Count)} parts, half of them within {g.OrderBy(s=>s.Ms).ElementAt(g.Count()/2).Ms:0} ms, slowest {g.Max(s=>s.Ms):0} ms. Such as: {g.OrderBy(s=>s.Taste).First().I.Told}");
            return shown.OrderBy(s=>s.People).ThenBy(s=>s.Taste).GroupBy(s=>s.People).SelectMany(g=>g.DistinctBy(s=>string.Join(' ',s.B.Modules.Select(m=>m.M.Name))).Take(3)).Select(s=>{ s.B.Name=$"Home for {s.People}, villager {s.Taste}"; s.B.Group="thought"; return (s.B,s.C); }).ToList();
        }

        internal static (Building B,Check C)[] Shown(Shared shared,IReadOnlyDictionary<string,Module> modules,Style[] styles,Blocks blocks,int count,ParallelOptions four)
        {
            var jobs=(from s in styles from n in Enumerable.Range(0,count) select (s,n)).ToArray(); var made=new (Building B,Check C)[jobs.Length];
            Parallel.For(0,jobs.Length,four,j=>
            {
                var (s,n)=jobs[j]; int people=1+n%4;
                if (new Architect(shared,modules,s,Handwork.Can,n*7+3,Builder.Can,new(),Builder.Adds,Look.Of(s,n,n*16)).Think(Wish.Home(people,true)).FirstOrDefault() is not { } idea) return;
                var b=Whole(idea,shared); b.Name=$"{s.Title} {n+1}, for {people}"; b.Group="thought"; made[j]=(b,Check.Of(b,shared,blocks));
                foreach (string w in made[j].C.Wrong) Console.WriteLine($"FAIL {b.Name}: {w}");
            });
            return made.Where(m=>m.B!=null).ToArray();
        }

        // #570. The rules of a house, each by itself.
        const string Food="there is a place for food, and it is not in a bedroom";
        static readonly string[] Rules={"there is a common room with a fire","the front door leads into the common room or a hallway","no bedroom opens off another one","nobody walks through a pantry","a bedroom has at most three beds","there are as many beds as people",Food};
        static int In(Building b,int m,string role) => b.Parts.Values.Count(p=>p.Role==role && p.At.Y>=b.Modules[m].Y && p.At.Y<b.Modules[m].Y+3 && b.Modules[m].Over(p.At.X,p.At.Z));
        // #236. From the front door to every room without going through one where somebody sleeps. How many are left out.
        static int Behind(Building b)
        {
            var seen=new HashSet<int> {b.Joins.First(j=>j.B<0).A}; var open=new Queue<int>(seen);
            while (open.TryDequeue(out int m))
                if (b.Modules.Count==1 || In(b,m,"bed")==0) foreach (int to in b.Joins.Where(j=>j.B>=0 && (j.A==m || j.B==m)).Select(j=>j.A==m ? j.B : j.A)) if (seen.Add(to)) open.Enqueue(to);
            return b.Modules.Count-seen.Count;
        }

        // Good houses with one thing wrong. A check that never fails proves nothing.
        static void Broken(IEnumerable<(int People,Building B,Idea I)> houses,Action<bool,string,IEnumerable<string>> say)
        {
            const string through="nobody walks through a bedroom"; var bad=new HashSet<string>(); var tried=Rules.Append(through).ToDictionary(r=>r,_=>0);
            foreach (var (people,good,idea) in houses.Where(h=>h.B.Modules.Count>2).DistinctBy(h=>h.I.Drawing).Take(60))
            {
                string which=$"{people} people, {string.Join(" + ",good.Modules.Select(m=>m.M.Name))}"; bool poor=good.Style.Land;
                IEnumerable<string> Said(Building b,Idea i) => Breaks(b,i,people,poor).Concat(Behind(b)>0 ? new[] {through} : Array.Empty<string>());
                if (Said(good,idea).Any()) bad.Add($"{which} is wrong before anything was changed");
                void Try(string rule,Action<Building> change,Use[] uses=null)
                {
                    var b=new Building {Name=good.Name,Style=good.Style,Modules=good.Modules,Joins=new(good.Joins),Parts=new(good.Parts)};
                    change(b); tried[rule]++;
                    if (!Said(b,uses==null ? idea : idea with {Uses=uses}).Contains(rule)) bad.Add($"{which}: nobody notices that this is broken: {rule}");
                }
                void Drop(Building b,Func<Put,bool> what,int keep=0) { foreach (var at in b.Parts.Where(p=>what(p.Value)).Select(p=>p.Key).Skip(keep).ToArray()) b.Parts.Remove(at); }
                var rooms=Enumerable.Range(0,good.Modules.Count).ToArray(); var sleep=rooms.Where(m=>In(good,m,"bed")>0).ToArray();
                int door=good.Joins.FindIndex(j=>j.B<0);
                Try(Rules[0],b=>Drop(b,p=>p.Role=="firepit"));
                Try(Rules[1],b=>b.Joins[door]=b.Joins[door] with {A=sleep[0]});
                Try(Rules[5],b=>Drop(b,p=>p.Role=="bed",people-1));
                if (!poor) Try(Food,b=>Drop(b,p=>p.Role=="chest",1));
                int middle=rooms.First(m=>good.Joins.Count(j=>j.B>=0 && (j.A==m || j.B==m))>1);
                Try(Rules[3],_=>{},idea.Uses.Select((u,m)=>m==middle ? new Use("pantry",("chest",1)) : u).ToArray());
                var free=good.Modules[sleep[0]].M.Ground.Select(g=>good.Modules[sleep[0]].To(new(g.X,0,g.Z))).Where(c=>!good.Parts.ContainsKey(c)).Take(4).ToArray();
                if (free.Length+In(good,sleep[0],"bed")>3) Try(Rules[4],b=>{ foreach (var c in free) b.Parts[c]=new Put(c,"bed","n"); });
                if (sleep.Length<2) continue;
                Try(Rules[2],b=>b.Joins.Add(b.Joins[door] with {A=sleep[0],B=sleep[1]}));
                // The second bedroom has its door in the first one, and no other.
                Try(through,b=>{ b.Joins.RemoveAll(j=>j.B>=0 && (j.A==sleep[1] || j.B==sleep[1])); b.Joins.Add(b.Joins.First(j=>j.B<0) with {A=sleep[0],B=sleep[1]}); });
            }
            say(bad.Count==0 && tried.Values.All(n=>n>0),$"{tried.Values.Sum()} houses with one thing wrong are noticed, for each of {tried.Count} rules"+(tried.Values.All(n=>n>0) ? "" : ", but none for "+string.Join(", ",tried.Where(t=>t.Value==0).Select(t=>t.Key))),bad.OrderBy(b=>b));
        }

        static IEnumerable<string> Breaks(Building b,Idea idea,int people,bool poor)
        {
            var uses=idea.Uses; bool one=b.Modules.Count==1;
            int In(int m,string role) => Homes.In(b,m,role);
            var beds=Enumerable.Range(0,b.Modules.Count).Select(m=>In(m,"bed")).ToArray();
            var inside=b.Joins.Where(j=>j.B>=0).ToArray(); int door=b.Joins.First(j=>j.B<0).A;
            if (!Enumerable.Range(0,beds.Length).Any(m=>In(m,"firepit")>0 && (one || beds[m]==0))) yield return Rules[0];
            if (!one && (beds[door]>0 || uses[door].Stores)) yield return Rules[1];
            if (inside.Any(j=>beds[j.A]>0 && beds[j.B]>0)) yield return Rules[2];
            if (Enumerable.Range(0,beds.Length).Any(m=>uses[m].Stores && inside.Count(j=>j.A==m || j.B==m)>1)) yield return Rules[3];
            if (!one && beds.Any(n=>n>3)) yield return Rules[4];
            if (beds.Sum()!=people) yield return Rules[5];
            // The first chest is for other goods.
            if (!poor && Enumerable.Range(0,beds.Length).Where(m=>one || beds[m]==0).Sum(m=>In(m,"chest"))<2) yield return Rules[6];
        }

        const int Growers=4; // Every villager would take long.
        // #311. The same house with one and two more bedrooms, and the house as it is remembered from its drawing.
        static void Grows(Shared shared,IReadOnlyDictionary<string,Module> modules,Style[] styles,Style style,int taste,Look look,ConcurrentDictionary<string,bool> pairs,Idea[] ideas,string what,ConcurrentBag<string> bad,ConcurrentBag<(int,int,double,Idea)> grown)
        {
            var mind=new Architect(shared,modules,style,style.Land ? Handwork.Can : Material.Known,taste,Builder.Can,pairs,Builder.Adds,look);
            var idea=ideas[0]; int people=idea.House.People;
            var watch=Stopwatch.StartNew();
            var now=mind.WithYard(idea,style.Land);
            double ms=watch.Elapsed.TotalMilliseconds;
            // Read from the drawing, turned and turned back, it is the same house.
            var plan=now.Plan; var again=Architect.Remember(plan.Turned(3).Turned(1),shared,modules,styles);
            string All(Building b) => string.Join('\n',b.Parts.Values.Select(p=>p.ToString()).OrderBy(p=>p,StringComparer.Ordinal));
            if (again==null || All(again.House)!=All(now.House) || again.Entrance!=now.Entrance || !again.Uses.Select(u=>u.Name+u.Of("bed")).SequenceEqual(now.Uses.Select(u=>u.Name+u.Of("bed")))) bad.Add($"{what}: nobody can go on with it");
            var covers=now.Covers; int rooms=0;
            if (now.Yard.Any(c=>covers.Contains((c.X,c.Z)))) bad.Add($"{what}: its yard is in the house");
            if (now.Yard.Length>0 && again!=null)
            {
                // Whoever remembers it finds room for two more in the yard, and everything old stays where it is.
                var use=Wish.Bedroom(2,style.Land); var free=now.Yard.Select(c=>(c.X,c.Z)).ToHashSet(); free.UnionWith(covers);
                var last=again;
                while (rooms<2 && mind.Grow(last,use).FirstOrDefault(i=>i.Covers.IsSubsetOf(free) && Builder.Adds(i.Plan,last.Plan)) is { } more)
                {
                    var stands=last.Parts.Where(p=>!Material.Frame(p.Role) && p.Role is not ("woodfloor" or "stonefloor")).Select(p=>p.ToString()).ToHashSet();
                    if (!stands.IsSubsetOf(more.Parts.Select(p=>p.ToString()))) bad.Add($"{what}: something in the house moved");
                    if (more.Parts.Count(p=>p.Role=="bed")!=people+2*++rooms) bad.Add($"{what}: {more.Parts.Count(p=>p.Role=="bed")} beds after {rooms} more rooms");
                    // Everything that goes is replaced or in the way, and in the end it is the house of the drawing.
                    var was=last.Plan; var over=more.Plan.Onto(0,was).Over(was);
                    foreach (var p in over.Pieces.Where(p=>p.Goes && !Material.Frame(p.Look))) bad.Add($"{what}: they take away the {p.Look} at {p.At.X},{p.At.Y},{p.At.Z}");
                    int goes=over.Pieces.Count(p=>p.Goes); if (goes>Math.Max(40,was.Pieces.Length/8)) bad.Add($"{what}: {goes} of {was.Pieces.Length} parts of the old house go: {string.Join(", ",over.Pieces.Where(p=>p.Goes).GroupBy(p=>p.Look).Select(g=>$"{g.Count()} {g.Key}"))}");
                    foreach (var (way,fetch,other) in new (string,Func<string,int>,int)[] {("enough of everything",_=>64,0),("four at a time",_=>4,0),("somebody in the way",_=>16,7)})
                        if (Builder.Work(over,fetch,other==0 ? null : p=>p%other==other-1,old:was) is { } problem) bad.Add($"{what}, the new room, {way}: {problem}");
                    // They read it again before the second room, as after a year.
                    last=Architect.Remember(more.Plan,shared,modules,styles);
                    string[] Lines(Idea i) => i==null ? new[] {"nothing"} : i.Parts.Select(p=>p.ToString()).Concat(i.Plan.Rooms).OrderBy(p=>p,StringComparer.Ordinal).ToArray();
                    if (!Lines(last).SequenceEqual(Lines(more)))
                    {
                        bad.Add($"{what}: after the new room nobody can go on with it: {string.Join(" | ",Lines(last).Except(Lines(more)).Take(4))} instead of {string.Join(" | ",Lines(more).Except(Lines(last)).Take(4))}"); break;
                    }
                }
                if (rooms==0) bad.Add($"{what}: it has a yard and no way to use it");
                if (rooms==1 && people<3 && Environment.GetEnvironmentVariable("SHOW_GROWTH")!=null)
                {
                    var ways=mind.Grow(last,use).Take(24).ToArray();
                    Console.WriteLine($"GROWTH {what} [{string.Join(" ",last.House.Modules.Select(m=>$"{m.M.Name}@{m.X},{m.Z}"))}] joins {string.Join(" ",last.House.Joins.Select(j=>$"{j.A}{j.From.Mark}>{j.B}"))}: {ways.Length} ways. "+
                        string.Join(" ; ",ways.Select(w=>$"{w.House.Modules[^1].M.Name}@{w.House.Modules[^1].X},{w.House.Modules[^1].Z} by {w.House.Joins[^1].From.Mark}: {(w.Covers.IsSubsetOf(free) ? "" : "outside ")}{Builder.Work(w.Plan.Onto(0,last.Plan).Over(last.Plan),_=>64,null,old:last.Plan) ?? "fine"}").Take(6)));
                }
            }
            grown.Add((people,rooms,ms,now));
        }

        // #311. Six families build on a meadow, one after the other. Each house has its yard, and nobody builds in it.
        static void Crowds(Idea[] ideas,Action<bool,string,IEnumerable<string>> say,ParallelOptions four)
        {
            var bad=new ConcurrentBag<string>(); var gaps=new ConcurrentBag<double>(); const int families=6, villages=24;
            Parallel.For(0,villages,four,n=>
            {
                var dice=new Random(n); var houses=new HashSet<(int,int)>(); var yards=new HashSet<(int,int)>(); var middles=new List<(double X,double Z)>(); int roomy=0;
                for (int f=0;f<families;f++)
                {
                    var plan=ideas[dice.Next(ideas.Length)].Plan;
                    if (Plots.Find(plan,(0,0),40,(x,z)=>houses.Contains((x,z)) || x*x+z*z<30 ? null : 3,houses,yards:yards).FirstOrDefault() is not { Moved: 0 } p || p.Corner==default) { bad.Add($"village {n}: no place for house {f+1}"); continue; }
                    var there=plan.Turned(p.Turn).Moved(p.Corner);
                    if (p.Roomy) roomy++;
                    if (there.Space.Any(c=>yards.Contains((c.X,c.Z)))) bad.Add($"village {n}: house {f+1} stands in the yard of another one");
                    if (there.Yard.Any(c=>houses.Contains((c.X,c.Z)))) bad.Add($"village {n}: the yard of house {f+1} has a house in it");
                    if (middles.Count>0) gaps.Add(middles.Min(m=>Math.Sqrt(Math.Pow(m.X-p.Corner.X-there.Wide/2.0,2)+Math.Pow(m.Z-p.Corner.Z-there.Deep/2.0,2))));
                    middles.Add((p.Corner.X+there.Wide/2.0,p.Corner.Z+there.Deep/2.0));
                    foreach (var c in there.Space) houses.Add((c.X,c.Z));
                    foreach (var c in there.Yard) yards.Add((c.X,c.Z));
                }
                if (roomy<families) bad.Add($"village {n}: only {roomy} of {families} houses can grow");
            });
            // Where there is no room for a yard they still build.
            foreach (var idea in ideas.Take(6))
                if (Plots.Find(idea.Plan,(0,0),20,(x,z)=>Math.Abs(x)<9 && Math.Abs(z)<9 ? 3 : null,Array.Empty<(int,int)>()) is { Count: 0 } && Plots.Find(idea.Plan.Bare,(0,0),20,(x,z)=>Math.Abs(x)<9 && Math.Abs(z)<9 ? 3 : null,Array.Empty<(int,int)>()).Count>0) bad.Add("nobody builds in a small clearing");
            say(bad.IsEmpty,$"{villages} villages of {families} houses: every house keeps its yard. From the middle of one to the next it is {(gaps.IsEmpty ? 0 : gaps.Average()):0} blocks",bad.OrderBy(b=>b));
        }

        // #454. An old house comes down, with everything in it.
        internal static void Razed(Shared shared,IReadOnlyDictionary<string,Module> modules,Style[] styles,Action<bool,string,IEnumerable<string>> say,ParallelOptions four)
        {
            var jobs=(from s in styles from people in new[] {1,2,3,4} from n in Enumerable.Range(0,8) select (s,people,taste:n*97+n)).ToArray();
            var seen=new System.Collections.Concurrent.ConcurrentBag<(bool Down,int Parts,int Steps,int Floors,string What)>();
            Parallel.ForEach(jobs,four,j=>
            {
                var mind=new Architect(shared,modules,j.s,j.s.Land ? Handwork.Can : Material.Known,j.taste,Builder.Can,new(),Builder.Adds);
                if (mind.Think(Wish.Home(j.people,j.s.Land)).FirstOrDefault() is not { } idea) return;
                var old=idea.Plan; var plan=old.Razed("old house",!j.s.Land);
                var there=old.Pieces.Where(p=>!p.Floor).SelectMany(p=>p.Takes().Select(c=>(c,Construction.Put(p)))).ToDictionary(p=>p.c,p=>p.Item2);
                var stones=j.taste%2==0 ? plan.Front.Select(c=>c with {Y=c.Y-1}).ToHashSet() : new(); // #439. Stones lie before the door, a little lower than the ground.
                Fill Now(Cell c) => there.TryGetValue(c,out var f) ? f : stones.Contains(c) ? new(false,.9375f) : c.Y<0 ? new(false,1) : new(true,float.NaN);
                var order=stones.Count>0 ? Growth.Raze(plan,old,plan.Pieces.Where(p=>!p.Goes).ToArray(),plan.Front[1],Now,(f,more,from)=>Construction.Around(plan,f,more,from)) :
                    Growth.Raze(plan,old,plan.Pieces.Where(p=>!p.Goes).ToArray(),plan.Front[1],Now,(f,more,from)=>Check.Walk(f,more.Where(p=>p.Opens).Select(p=>(p.At,p.Side)),from,(plan.Corner.X-6,plan.Corner.Z-6,plan.Corner.X+plan.Wide+5,plan.Corner.Z+plan.Deep+5)));
                // In the village the earth below the boards looks as if it were there already. It still comes last, and no part is left out.
                bool whole=order!=null && order.Where(n=>n>=0).Order().SequenceEqual(Enumerable.Range(0,plan.Pieces.Length)) &&
                    !order.Where(n=>n>=0).SkipWhile(n=>plan.Pieces[n].Goes).Any(n=>plan.Pieces[n].Goes);
                seen.Add((whole,plan.Pieces.Length,order?.Count(n=>n<0) ?? 0,old.Pieces.Count(p=>p.Floor),$"{j.people} people, taste {j.taste}, {j.s.Name}: {old.Wide} x {old.Deep}, {plan.Pieces.Length} parts, {order?.Count(n=>n<0)} steps"));
            });
            say(seen.All(s=>s.Down),$"{seen.Count} houses come down from the top to the ground, with up to {seen.Max(s=>s.Parts)} parts and {seen.Max(s=>s.Steps)} blocks to stand on. {seen.Count(s=>s.Floors>0)} have a floor, and half of them have a stone path before the door",seen.Where(s=>!s.Down).Select(s=>s.What));
        }

        // How long somebody thinks who knows nothing yet about rooms side by side, as after each start of the game. Every villager
        // builds a house in their head until one works. That takes nearly all the time, so it is what counts.
        // #440. A camp is founded where a house of 8 x 13 has room. So whoever finds no place for the houses that they like has to think of
        // one about that small, whatever their taste is. Three people need a longer one. When that has no place either they ask for one for two.
        internal static void Small(Shared shared,IReadOnlyDictionary<string,Module> modules,Style[] styles,Action<bool,string,IEnumerable<string>> say,ParallelOptions four)
        {
            static int Most(int people) => people<3 ? 8*13 : people==3 ? 7*19 : 12*20;
            var jobs=(from s in styles from people in new[] {1,2,3,4} from n in Enumerable.Range(0,10) select (s,people,taste:n*97+n)).ToArray();
            var pairs=styles.ToDictionary(s=>s,_=>new System.Collections.Concurrent.ConcurrentDictionary<string,bool>());
            var seen=new System.Collections.Concurrent.ConcurrentBag<(int People,int Usual,int Small,string What)>(); int most=0;
            Parallel.ForEach(jobs,four,j=>
            {
                int built=0;
                bool Can(Plan plan) { built++; return Builder.Can(plan); }
                var mind=new Architect(shared,modules,j.s,j.s.Land ? Handwork.Can : Material.Known,j.taste,Can,pairs[j.s],Builder.Adds);
                int Area(Idea i) => i.Plan.Wide*i.Plan.Deep;
                int usual=mind.Lasting(Wish.Home(j.people,j.s.Land),j.s.Land).Take(4).Min(Area);
                mind.Tight=true; mind.Under=usual; built=0;
                var small=mind.Think(Wish.Home(j.people,j.s.Land)).Take(8).MinBy(Area);
                lock (seen) most=Math.Max(most,built);
                seen.Add((j.people,usual,small==null ? usual : Area(small),$"{j.people} people, taste {j.taste}, {j.s.Name}: {small?.Plan.Wide} x {small?.Plan.Deep}, and {usual} blocks when there is room"));
            });
            say(most<=60,$"they build {most} of them in their head at most",Array.Empty<string>());
            foreach (var g in seen.GroupBy(s=>s.People).OrderBy(g=>g.Key))
                say(g.All(s=>s.Small<=Most(g.Key)),$"on narrow land {g.Count()} houses for {g.Key} take {g.Min(s=>s.Small)} to {g.Max(s=>s.Small)} blocks of ground. Where there is room it is {g.Min(s=>s.Usual)} to {g.Max(s=>s.Usual)}",g.Where(s=>s.Small>Most(g.Key)).Select(s=>s.What));
        }

        internal static void Time(Shared shared,IReadOnlyDictionary<string,Module> modules,Style[] styles,Action<bool,string,IEnumerable<string>> say,int count,ParallelOptions four)
        {
            var times=new ConcurrentBag<(double S,int Built,double In,string What)>();
            Parallel.ForEach(from people in Enumerable.Range(1,6) from taste in Enumerable.Range(0,count) select (people,taste:taste*37%1000),four,job=>
            {
                var style=styles[job.taste%styles.Length]; int built=0; var inside=new Stopwatch(); var watch=Stopwatch.StartNew();
                bool Can(Plan plan) { built++; inside.Start(); bool can=Builder.Can(plan); inside.Stop(); return can; }
                var idea=new Architect(shared,modules,style,Material.Known,job.taste,Can,new(),look:Look.Of(style,job.taste%5,job.taste*16+job.people)).Think(Wish.Home(job.people)).FirstOrDefault();
                times.Add((watch.Elapsed.TotalSeconds,built,inside.Elapsed.TotalSeconds,$"{job.people} people, taste {job.taste}, {style.Name}{(idea==null ? ", no idea" : "")}"));
            });
            foreach (var t in times.OrderByDescending(t=>t.S).Take(12)) Console.WriteLine($"     {t.S:0.0} s, {t.Built} houses built in their head in {t.In:0.0} s: {t.What}");
            var sorted=times.OrderBy(t=>t.S).ToArray();
            // The time depends on the computer. The number of houses doesn't.
            say(sorted.All(t=>t.Built<=25),$"{sorted.Length} villagers build {times.Max(t=>t.Built)} houses in their head at most. They think {sorted[sorted.Length/2].S:0.0} s in the middle and {sorted[^1].S:0.0} s at most",
                sorted.Where(t=>t.Built>25).Select(t=>$"{t.What}: {t.Built} houses"));
        }

        // #349. The houses of a camp, by one builder and by several people together. In minutes that is only an estimate.
        internal static void Crews(Shared shared,IReadOnlyDictionary<string,Module> modules,Style[] styles,Action<bool,string,IEnumerable<string>> say,int seeds,ParallelOptions four)
        {
            var jobs=(from s in styles where s.Land from people in new[] {1,2,3,4} from taste in new[] {0,1,2} select (s,people,taste)).ToArray();
            var plans=new ConcurrentBag<(string Name,Plan Plan,Plan Old)>();
            Parallel.ForEach(jobs,four,j=>
            {
                var mind=new Architect(shared,modules,j.s,Handwork.Can,j.taste,Builder.Can,new());
                if (mind.Think(Wish.Home(j.people)).FirstOrDefault() is not { } idea) return;
                string name=$"{j.people} people, taste {j.taste}, {j.s.Name}";
                plans.Add((name,idea.Plan,null));
                // #434. And a room for two more, onto the house that stands.
                if (mind.Grow(idea,Wish.Bedroom(2,j.s.Land)).FirstOrDefault(i=>Builder.Adds(i.Plan,idea.Plan)) is { } more) plans.Add((name,more.Plan.Onto(0,idea.Plan).Over(idea.Plan),idea.Plan));
            });
            foreach (bool room in new[] {false,true})
                Crews(plans.Where(p=>p.Old!=null==room).OrderBy(p=>p.Name,StringComparer.Ordinal).ToArray(),room ? "rooms are added to a house" : "houses are built",say,seeds,four);
        }
        static void Crews((string Name,Plan Plan,Plan Old)[] homes,string what,Action<bool,string,IEnumerable<string>> say,int seeds,ParallelOptions four)
        {
            double alone=0;
            foreach (var (people,sleeper) in new[] {(1,false),(2,false),(3,false),(1,true),(2,true)})
            {
                var bad=new ConcurrentBag<string>(); var took=new ConcurrentBag<double>();
                Parallel.For(0,homes.Length*seeds,four,n=>
                {
                    var home=homes[n/seeds];
                    if (Crew.Work(home.Plan,people,n%seeds,out double minutes,sleeper,home.Old) is { } problem) bad.Add($"{home.Name}, {n%seeds}: {problem}"); else took.Add(minutes);
                });
                double middle=took.IsEmpty ? 0 : took.Average(); if (people==1 && !sleeper) alone=middle;
                say(bad.IsEmpty && homes.Length>0,$"{homes.Length} {what} by {people} {(people==1 ? "person" : "people together")}{(sleeper ? " while another one sleeps beside it" : "")}, {seeds} times each, in {middle:0.0} minutes. That is {100*middle/Math.Max(.01,alone):0} %",bad.OrderBy(b=>b));
            }
        }

        // The chest never holds everything. They have to say what is missing, go on when it comes, and finish.
        static void Shortages((string Name,Plan Plan)[] homes,Action<bool,string,IEnumerable<string>> say,ParallelOptions four)
        {
            var bad=new ConcurrentBag<string>();
            var ways=new (string Name,System.Func<string,int> Fetch,int Other)[]
            {
                ("everything there",_=>999,0), ("64 at a time",_=>64,0), ("ten at a time",_=>10,0), ("one ridge block at a time",c=>c.Contains("ridge") ? 1 : 64,0),
                ("one roof block at a time",c=>c.Contains("roofing-") ? 1 : 64,0), ("one bed at a time",c=>c.StartsWith("bed") ? 1 : 64,0),
                ("somebody in the way now and then",_=>64,9), ("somebody in the way often",_=>20,3)
            };
            Parallel.For(0,homes.Length*ways.Length,four,n=>
            {
                var (home,way)=(homes[n/ways.Length],ways[n%ways.Length]);
                if (Builder.Work(home.Plan,way.Fetch,way.Other==0 ? null : p=>p%way.Other==way.Other-1) is { } problem) bad.Add($"{home.Name}, {way.Name}: {problem}");
            });
            say(bad.IsEmpty,$"{homes.Length} houses are finished in {ways.Length} ways to run out of material or to be disturbed",bad.OrderBy(b=>b));
            bad=new();
            Parallel.ForEach(homes,four,home => { if (Builder.Work(home.Plan,null,exact:true) is { } problem) bad.Add($"{home.Name}: {problem}"); });
            say(bad.IsEmpty,$"{homes.Length} houses are finished with exactly what a camp brings for them",bad.OrderBy(b=>b));
            bad=new();
            Parallel.ForEach(homes,four,home => { if (Builder.Work(home.Plan,null,exact:true,late:true) is { } problem) bad.Add($"{home.Name}: {problem}"); });
            say(bad.IsEmpty,$"{homes.Length} houses are finished by somebody who already stands on a part of the wall",bad.OrderBy(b=>b));
        }

        // #326. The shelter for a kiln of a camp. The pit is one block deep, nothing that burns is close to its fire, and somebody
        // can build it on flat land and on rough land.
        internal static void Shelters(Shared shared,IReadOnlyDictionary<string,Module> modules,Style[] styles,Blocks blocks,Action<bool,string,IEnumerable<string>> say)
        {
            var bad=new List<string>(); int all=0,places=0;
            var use=new Use("kiln",("pit",1),("chest",2));
            foreach (var style in styles.Where(s=>s.Land))
                for (int taste=0;taste<4;taste++)
                {
                    var ideas=new Architect(shared,modules,style,Handwork.Can,taste,Builder.Can).Shelters(use).ToArray();
                    if (ideas.Length==0) bad.Add($"taste {taste}, {style.Name}: no idea");
                    foreach (var idea in ideas)
                    {
                        all++;
                        string which=$"{idea.House.Name}, {style.Name}";
                        foreach (string w in Check.Of(idea.House,shared,blocks).Wrong) bad.Add($"{which}: {w}");
                        var plan=idea.Plan;
                        if (plan.Pits.Length!=1 || plan.Pieces.Count(p=>p.Role=="chest")!=2 || plan.Pieces.Any(p=>p.Floor || p.Role=="door")) { bad.Add($"{which}: {plan.Pits.Length} pits and {plan.Pieces.Count(p=>p.Role=="chest")} chests"); continue; }
                        for (int turn=0;turn<4;turn++)
                        {
                            var there=plan.Turned(turn).Moved(new(3,5,-7)); var flame=there.Pits[0] with {Y=there.Pits[0].Y+1};
                            if (flame.Y!=5) bad.Add($"{which}: the fire is at {flame}");
                            if (there.Pieces.SelectMany(p=>p.Takes().Select(c=>(p.Role,At:c))).Where(p=>Math.Abs(p.At.X-flame.X)+Math.Abs(p.At.Y-flame.Y)+Math.Abs(p.At.Z-flame.Z)<3).ToArray() is { Length: >0 } near) bad.Add($"{which}: {near[0].Role} burns");
                            if (!there.Pieces.Any(p=>Material.Roof(p.Role) && p.At.X==flame.X && p.At.Z==flame.Z)) bad.Add($"{which}: rain falls into the fire");
                            // The potter stands two steps from the pit, in one line with it.
                            var full=there.Pieces.SelectMany(p=>p.Takes()).ToHashSet();
                            if (!new[] {(1,0),(-1,0),(0,1),(0,-1)}.Any(d=>Enumerable.Range(1,2).All(n=>Enumerable.Range(0,2).All(up=>!full.Contains(new(flame.X+d.Item1*n,flame.Y+up,flame.Z+d.Item2*n)))))) bad.Add($"{which}: nobody can stand at the pit");
                        }
                        foreach (var land in new Func<int,int,int?>[] {(x,z)=>5,(x,z)=>5+(x&7)/6,(x,z)=>5+(x+z&15)/9})
                        {
                            var plots=Plots.Find(plan,(0,0),24,land,Array.Empty<(int,int)>(),soft:(_,_)=>new(3));
                            if (plots.Count==0) bad.Add($"{which}: no place on rough land");
                            foreach (var p in plots)
                            {
                                var there=plan.Turned(p.Turn).Moved(p.Corner); var pit=there.Pits[0];
                                var ground=there.Levelled(Plots.Ground(there,land)).Pieces.Where(q=>q.Ground).ToDictionary(q=>q.At,q=>q.Role);
                                places++;
                                // Solid: whether there is earth when they are done.
                                bool Solid(Cell c) => ground.TryGetValue(c,out string what) ? what=="earth" : c.Y<land(c.X,c.Z);
                                if (Solid(pit) || !Solid(pit with {Y=pit.Y-1}) || !Ways.Sides(pit).All(Solid)) bad.Add($"{which}: no pit at {pit} on rough land");
                                if (Ways.Sides(pit).Any(c=>Solid(c with {Y=c.Y+1}))) bad.Add($"{which}: earth in the way beside the pit at {pit}");
                            }
                        }
                    }
                }
            say(bad.Count==0 && all>0,$"{all} shelters for a kiln can be built, at {places} places",bad.Distinct());

            // #622. The bakehouse of a camp. All of it is under the roof, and somebody can stand at the quern, in front of the oven and at both chests.
            bad.Clear(); all=places=0;
            foreach (var style in styles.Where(s=>s.Land))
                for (int taste=0;taste<4;taste++)
                {
                    var ideas=new Architect(shared,modules,style,Handwork.Can,taste,Builder.Can).Shelters(new("bakehouse",("oven",1),("quern",1),("chest",2))).ToArray();
                    if (ideas.Length==0) bad.Add($"taste {taste}, {style.Name}: no idea");
                    foreach (var idea in ideas)
                    {
                        all++;
                        string which=$"{idea.House.Name}, {style.Name}"; var plan=idea.Plan;
                        foreach (string wrong in Check.Of(idea.House,shared,blocks).Wrong) bad.Add($"{which}: {wrong}");
                        var full=plan.Pieces.SelectMany(p=>p.Takes()).ToHashSet(); var things=plan.Pieces.Where(p=>p.Role is "oven" or "quern" or "chest").ToArray();
                        if (things.Length!=4) bad.Add($"{which}: {string.Join(", ",things.Select(p=>p.Role))}");
                        foreach (var p in things)
                        {
                            if (!plan.Pieces.Any(r=>Material.Roof(r.Role) && r.At.X==p.At.X && r.At.Z==p.At.Z)) bad.Add($"{which}: rain falls onto the {p.Role}");
                            if (Ways.Sides(p.At).All(c=>full.Contains(c) || full.Contains(c with {Y=c.Y+1}))) bad.Add($"{which}: nobody can stand at the {p.Role}");
                        }
                        foreach (var land in new Func<int,int,int?>[] {(x,z)=>5,(x,z)=>5+(x&7)/6,(x,z)=>5+(x+z&15)/9})
                        {
                            var plots=Plots.Find(plan,(0,0),24,land,Array.Empty<(int,int)>(),soft:(_,_)=>new(3));
                            if (plots.Count==0) bad.Add($"{which}: no place on rough land");
                            places+=plots.Count;
                        }
                    }
                }
            say(bad.Count==0 && all>0,$"{all} bakehouses can be built, at {places} places",bad.Distinct());

            // #639. The smithy of a camp. The smith stands on level ground beside each thing, and never where a foot can climb onto the anvil.
            bad.Clear(); all=places=0;
            foreach (var style in styles.Where(s=>s.Land))
                for (int taste=0;taste<4;taste++)
                {
                    var ideas=new Architect(shared,modules,style,Handwork.Can,taste,Builder.Can).Shelters(new("smithy",("forge",1),("anvil",1),("mold",1),("firepit",1),("chest",3))).ToArray();
                    if (ideas.Length==0) bad.Add($"taste {taste}, {style.Name}: no idea");
                    foreach (var idea in ideas)
                    {
                        all++;
                        string which=$"{idea.House.Name}, {style.Name}"; var plan=idea.Plan;
                        foreach (string wrong in Check.Of(idea.House,shared,blocks).Wrong) bad.Add($"{which}: {wrong}");
                        var full=plan.Pieces.SelectMany(p=>p.Takes()).ToHashSet(); var things=plan.Pieces.Where(p=>p.Role is "forge" or "anvil" or "mold" or "firepit" or "chest").ToArray(); var anvil=plan.Pieces.First(p=>p.Role=="anvil").At;
                        if (things.Length!=7) bad.Add($"{which}: {string.Join(", ",things.Select(p=>p.Role))}");
                        foreach (var p in things)
                        {
                            if (!plan.Pieces.Any(r=>Material.Roof(r.Role) && r.At.X==p.At.X && r.At.Z==p.At.Z)) bad.Add($"{which}: rain falls onto the {p.Role}");
                            var stand=Ways.Sides(p.At).Where(c=>!full.Contains(c) && !full.Contains(c with {Y=c.Y+1})).ToArray();
                            if (p.Role=="anvil" ? stand.Length<2 : !stand.Any(c=>!Ways.Sides(c).Contains(anvil))) bad.Add($"{which}: nobody can stand at the {p.Role}");
                        }
                        foreach (var land in new Func<int,int,int?>[] {(x,z)=>5,(x,z)=>5+(x&7)/6,(x,z)=>5+(x+z&15)/9})
                        {
                            var plots=Plots.Find(plan,(0,0),24,land,Array.Empty<(int,int)>(),soft:(_,_)=>new(3));
                            if (plots.Count==0) bad.Add($"{which}: no place on rough land");
                            places+=plots.Count;
                        }
                    }
                }
            say(bad.Count==0 && all>0,$"{all} smithies can be built, at {places} places",bad.Distinct());

            // #661. The glassworks of a camp. The furnace and its chimney stand free under the roof, so that somebody gets to it on every side.
            bad.Clear(); all=places=0;
            foreach (var style in styles.Where(s=>s.Land))
                for (int taste=0;taste<4;taste++)
                {
                    var ideas=new Architect(shared,modules,style,Handwork.Can,taste,Builder.Can).Shelters(new("glassworks",("bloomery",1),("flue",1),("chest",2))).ToArray();
                    if (ideas.Length==0) bad.Add($"taste {taste}, {style.Name}: no idea");
                    foreach (var idea in ideas)
                    {
                        all++;
                        string which=$"{idea.House.Name}, {style.Name}"; var plan=idea.Plan;
                        foreach (string wrong in Check.Of(idea.House,shared,blocks).Wrong) bad.Add($"{which}: {wrong}");
                        var full=plan.Pieces.SelectMany(p=>p.Takes()).ToHashSet(); var things=plan.Pieces.Where(p=>p.Role is "bloomery" or "chest").ToArray(); var fire=plan.Pieces.First(p=>p.Role=="bloomery").At;
                        if (things.Length!=3) bad.Add($"{which}: {string.Join(", ",things.Select(p=>p.Role))}");
                        if (!plan.Pieces.Any(p=>p.Role=="flue" && p.At==fire with {Y=fire.Y+1})) bad.Add($"{which}: no chimney on the furnace");
                        foreach (var p in things)
                        {
                            if (!plan.Pieces.Any(r=>Material.Roof(r.Role) && r.At.X==p.At.X && r.At.Z==p.At.Z)) bad.Add($"{which}: rain falls onto the {p.Role}");
                            int stand=Ways.Sides(p.At).Count(c=>!full.Contains(c) && !full.Contains(c with {Y=c.Y+1}));
                            if (stand<(p.Role=="bloomery" ? 4 : 1)) bad.Add($"{which}: only {stand} places at the {p.Role}");
                        }
                        foreach (var land in new Func<int,int,int?>[] {(x,z)=>5,(x,z)=>5+(x&7)/6,(x,z)=>5+(x+z&15)/9})
                        {
                            var plots=Plots.Find(plan,(0,0),24,land,Array.Empty<(int,int)>(),soft:(_,_)=>new(3));
                            if (plots.Count==0) bad.Add($"{which}: no place on rough land");
                            places+=plots.Count;
                        }
                    }
                }
            say(bad.Count==0 && all>0,$"{all} glassworks can be built, at {places} places",bad.Distinct());

            // #638. The charcoal pit of a camp. The ground closes all of it, and nothing that burns stands close by.
            bad.Clear(); all=places=0;
            foreach (var style in styles.Where(s=>s.Land))
                for (int taste=0;taste<4;taste++)
                {
                    var ideas=new Architect(shared,modules,style,Handwork.Can,taste,Builder.Can).Shelters(new(Coal.Name,("pit",Coal.Pits))).ToArray();
                    if (ideas.Length==0) bad.Add($"taste {taste}, {style.Name}: no idea");
                    foreach (var idea in ideas)
                    {
                        all++;
                        string which=$"{idea.House.Name}, {style.Name}"; var plan=idea.Plan;
                        foreach (string wrong in Check.Of(idea.House,shared,blocks).Wrong) bad.Add($"{which}: {wrong}");
                        if (plan.Pits.Length!=Coal.Pits || plan.Pieces.Any(p=>p.Floor || Material.Roof(p.Role))) { bad.Add($"{which}: {plan.Pits.Length} pits"); continue; }
                        for (int turn=0;turn<4;turn++)
                        {
                            var there=plan.Turned(turn).Moved(new(3,5,-7)); var burns=there.Pits.Append(Coal.Fire(there.Pits)).ToHashSet(); var cover=Coal.Cover(there.Pits);
                            if (Coal.Fire(there.Pits).Y!=5 || cover.Length!=6) bad.Add($"{which}: the fire is at {Coal.Fire(there.Pits)}");
                            foreach (var near in there.Pieces.SelectMany(p=>p.Takes()).Where(p=>burns.Any(b=>Math.Max(Math.Abs(p.X-b.X),Math.Abs(p.Z-b.Z))<3))) bad.Add($"{which}: something stands at {near}, too close to the fire");
                            foreach (var hole in burns.SelectMany(c=>Ways.Sides(c).Append(c with {Y=c.Y+1})).Where(c=>c.Y>=5 && !burns.Contains(c) && !cover.Contains(c))) bad.Add($"{which}: open at {hole}");
                        }
                        foreach (var land in new Func<int,int,int?>[] {(x,z)=>5,(x,z)=>5+(x&7)/6,(x,z)=>5+(x+z&15)/9})
                        {
                            var plots=Plots.Find(plan,(0,0),24,land,Array.Empty<(int,int)>(),soft:(_,_)=>new(3));
                            if (plots.Count==0) bad.Add($"{which}: no place on rough land");
                            foreach (var p in plots)
                            {
                                var there=plan.Turned(p.Turn).Moved(p.Corner);
                                var ground=there.Levelled(Plots.Ground(there,land)).Pieces.Where(q=>q.Ground).ToDictionary(q=>q.At,q=>q.Role);
                                places++;
                                bool Solid(Cell c) => ground.TryGetValue(c,out string what) ? what=="earth" : c.Y<land(c.X,c.Z);
                                foreach (var pit in there.Pits)
                                {
                                    if (Solid(pit) || !Solid(pit with {Y=pit.Y-1})) bad.Add($"{which}: no pit at {pit} on rough land");
                                    foreach (var gap in Ways.Sides(pit).Where(c=>!there.Pits.Contains(c) && !Solid(c))) bad.Add($"{which}: the pit is open at {gap} on rough land");
                                }
                                foreach (var full in Coal.Cover(there.Pits).Append(Coal.Fire(there.Pits)).Where(Solid)) bad.Add($"{which}: earth in the way at {full}");
                            }
                        }
                    }
                }
            say(bad.Count==0 && all>0,$"{all} charcoal pits can be dug, at {places} places",bad.Distinct());

            // #355. The store of a camp. Rain does not fall onto a chest, and somebody can stand in front of each of them.
            bad.Clear(); all=places=0;
            var store=new Use("store",("chest",4));
            foreach (var style in styles.Where(s=>s.Land))
                for (int taste=0;taste<4;taste++)
                {
                    var ideas=new Architect(shared,modules,style,Handwork.Can,taste,Builder.Can).Shelters(store).ToArray();
                    if (ideas.Length==0) bad.Add($"taste {taste}, {style.Name}: no idea");
                    foreach (var idea in ideas)
                    {
                        all++;
                        string which=$"{idea.House.Name}, {style.Name}"; var plan=idea.Plan;
                        foreach (string w in Check.Of(idea.House,shared,blocks).Wrong) bad.Add($"{which}: {w}");
                        var full=plan.Pieces.SelectMany(p=>p.Takes()).ToHashSet(); var chests=plan.Pieces.Where(p=>p.Role=="chest").ToArray();
                        if (chests.Length!=4 || plan.Pits.Length>0) bad.Add($"{which}: {chests.Length} chests and {plan.Pits.Length} pits");
                        foreach (var c in chests)
                        {
                            if (!plan.Pieces.Any(p=>Material.Roof(p.Role) && p.At.X==c.At.X && p.At.Z==c.At.Z)) bad.Add($"{which}: rain falls onto the chest at {c.At}");
                            if (!Ways.Sides(c.At).Any(s=>!full.Contains(s) && !full.Contains(s with {Y=s.Y+1}))) bad.Add($"{which}: nobody can stand at the chest at {c.At}");
                        }
                        foreach (var land in new Func<int,int,int?>[] {(x,z)=>5,(x,z)=>5+(x&7)/6,(x,z)=>5+(x+z&15)/9})
                        {
                            int found=Plots.Find(plan,(0,0),24,land,Array.Empty<(int,int)>(),soft:(_,_)=>new(3)).Count;
                            if (found==0) bad.Add($"{which}: no place on rough land");
                            places+=found;
                        }
                    }
                }
            say(bad.Count==0 && all>0,$"{all} stores for a camp can be built, at {places} places",bad.Distinct());

            // #366. The pen of an animal breeder. No animal gets out or at the hay, and somebody can walk from the chest to the trough.
            bad.Clear(); all=places=0;
            var pen=new Use("pen",("manger",1),("chest",1));
            foreach (var style in styles.Where(s=>s.Land))
                for (int taste=0;taste<4;taste++)
                {
                    var ideas=new Architect(shared,modules,style,Handwork.Can,taste,Builder.Can).Shelters(pen).ToArray();
                    if (ideas.Length==0) bad.Add($"taste {taste}, {style.Name}: no idea");
                    foreach (var idea in ideas)
                    {
                        all++;
                        string which=$"{idea.House.Name}, {style.Name}"; var plan=idea.Plan;
                        foreach (string w in Check.Of(idea.House,shared,blocks).Wrong) bad.Add($"{which}: {w}");
                        var full=plan.Pieces.SelectMany(p=>p.Takes()).ToHashSet();
                        Piece[] Of(string role) => plan.Pieces.Where(p=>p.Role==role).ToArray();
                        if (Of("manger").Length!=1 || Of("chest").Length!=1 || Of("gate").Length!=1) { bad.Add($"{which}: {Of("manger").Length} troughs, {Of("chest").Length} chests and {Of("gate").Length} gates"); continue; }
                        var trough=Of("manger")[0].Takes().ToArray(); var gate=Of("gate")[0].At;
                        // Everywhere that something can walk to from there on the flat. A yard and a half around it is enough to be outside.
                        HashSet<Cell> Walks(IEnumerable<Cell> from,bool opens)
                        {
                            var seen=from.Where(c=>!full.Contains(c)).ToHashSet(); var next=new Queue<Cell>(seen);
                            while (next.TryDequeue(out var c))
                                foreach (var s in Ways.Sides(c))
                                    if (s.X>=plan.Corner.X-2 && s.Z>=plan.Corner.Z-2 && s.X<plan.Corner.X+plan.Wide+2 && s.Z<plan.Corner.Z+plan.Deep+2 && (!full.Contains(s) || opens && s==gate) && seen.Add(s)) next.Enqueue(s);
                            return seen;
                        }
                        var herd=Walks(trough.SelectMany(Ways.Sides),false);
                        if (herd.Any(c=>c.X<plan.Corner.X || c.Z<plan.Corner.Z)) bad.Add($"{which}: the animals get out");
                        if (herd.Count<30) bad.Add($"{which}: only {herd.Count} blocks for the animals");
                        if (Ways.Sides(Of("chest")[0].At).Any(herd.Contains)) bad.Add($"{which}: the animals get at the hay");
                        if (trough.SelectMany(Ways.Sides).Any(c=>Of("fence").Any(f=>f.At==c))) bad.Add($"{which}: an animal can climb over the fence from the trough");
                        if (!Walks(Ways.Sides(Of("chest")[0].At),true).Overlaps(herd)) bad.Add($"{which}: nobody gets from the hay to the trough");
                        foreach (var land in new Func<int,int,int?>[] {(x,z)=>5,(x,z)=>5+(x&7)/6,(x,z)=>5+(x+z&15)/9})
                        {
                            int found=Plots.Find(plan,(0,0),24,land,Array.Empty<(int,int)>(),soft:(_,_)=>new(3)).Count;
                            if (found==0) bad.Add($"{which}: no place on rough land");
                            places+=found;
                        }
                    }
                }
            say(bad.Count==0 && all>0,$"{all} pens for a camp can be built, at {places} places",bad.Distinct());

            // #486. The vegetable garden. The builder leaves the beds alone, every one of them is beside the path, and nothing gets in.
            bad.Clear(); all=places=0;
            foreach (var style in styles.Where(s=>s.Land))
                foreach (var plot in new[] {new Use(Garden.Name,("tilth",Garden.Beds)),new Use(Garden.Field,("tilth",Garden.Acre))}) // #620
                for (int taste=0;taste<4;taste++)
                {
                    var ideas=new Architect(shared,modules,style,Handwork.Can,taste,Builder.Can).Shelters(plot).ToArray();
                    if (ideas.Length<2) bad.Add($"taste {taste}, {style.Name}: {ideas.Length} ideas for a {plot.Name}");
                    if (ideas.Any(i=>i.Plan.Tilth.Length>=Garden.Acre != (plot.Name==Garden.Field))) bad.Add($"{style.Name}: a garden is as large as a field, or the other way round");
                    foreach (var idea in ideas)
                    {
                        string which=$"{idea.House.Name}, {style.Name}";
                        foreach (string w in Check.Of(idea.House,shared,blocks).Wrong) bad.Add($"{which}: {w}");
                        for (int turn=0;turn<4;turn++)
                        {
                            all++;
                            var plan=idea.Plan.Turned(turn).Moved(new(100,5,200));
                            var full=plan.Pieces.SelectMany(p=>p.Takes()).ToHashSet(); var gate=plan.Pieces.Single(p=>p.Role=="gate").At;
                            var beds=plan.Tilth.Select(c=>c with {Y=c.Y+1}).ToHashSet();
                            if (beds.Count!=plan.Tilth.Length || beds.Count<Garden.Beds || beds.Any(c=>c.Y!=5)) bad.Add($"{which}: {beds.Count} beds");
                            if (plan.Pieces.Any(p=>beds.Contains(p.At) || beds.Contains(p.At with {Y=p.At.Y+1}))) bad.Add($"{which}: something stands on a bed or is laid into it");
                            // Through the gate and along the path, without a step on a bed.
                            var seen=new HashSet<Cell> {plan.Front[0]}; var next=new Queue<Cell>(seen);
                            while (next.TryDequeue(out var c))
                                foreach (var s in Ways.Sides(c))
                                    if (plan.Beside(s.X,s.Z) && (!full.Contains(s) || s==gate) && !beds.Contains(s) && seen.Add(s)) next.Enqueue(s);
                            if (beds.Any(b=>!Ways.Sides(b).Any(seen.Contains))) bad.Add($"{which}: nobody gets to a bed");
                            // What comes from outside while the gate is closed.
                            var wild=new HashSet<Cell> {plan.Front[0]}; next=new(wild);
                            while (next.TryDequeue(out var c))
                                foreach (var s in Ways.Sides(c))
                                    if (plan.Beside(s.X,s.Z) && !full.Contains(s) && wild.Add(s)) next.Enqueue(s);
                            if (beds.Any(wild.Contains)) bad.Add($"{which}: a hare gets in");
                        }
                        if (!VillageSample.Plan.Read(idea.Drawing).Tilth.ToHashSet().SetEquals(idea.Plan.Tilth)) bad.Add($"{which}: the drawing forgets the beds");
                        foreach (var land in new Func<int,int,int?>[] {(x,z)=>5,(x,z)=>5+(x&7)/6,(x,z)=>5+(x+z&15)/9})
                        {
                            int found=Plots.Find(idea.Plan,(0,0),24,land,Array.Empty<(int,int)>(),soft:(_,_)=>new(3)).Count;
                            if (found==0) bad.Add($"{which}: no place on rough land");
                            places+=found;
                        }
                    }
                }
            say(bad.Count==0 && all>0,$"{all} gardens for a camp can be built, at {places} places",bad.Distinct());
        }

        // Ground with hills, a pond and other houses. They have to find a place where somebody can really build.
        internal static void Places(Idea[] ideas,Action<bool,string,IEnumerable<string>> say,ParallelOptions four)
        {
            var bad=new ConcurrentBag<string>(); int none=0,all=0,left=0;
            Parallel.For(0,ideas.Length*3,four,n=>
            {
                var plan=ideas[n%ideas.Length].Plan; var dice=new Random(n);
                var hills=Enumerable.Range(0,9).Select(_=>(X:dice.Next(-40,40),Z:dice.Next(-40,40),High:dice.Next(1,6),Wide:dice.Next(4,14))).ToArray();
                var pond=(X:dice.Next(-25,25),Z:dice.Next(-25,25)); 
                var houses=Enumerable.Range(0,4).Select(_=>(X:dice.Next(-22,16),Z:dice.Next(-22,16))).ToArray();
                bool In((int X,int Z) h,int x,int z) => x>=h.X && x<h.X+7 && z>=h.Z && z<h.Z+6;
                int? Level(int x,int z) => (x-pond.X)*(x-pond.X)+(z-pond.Z)*(z-pond.Z)<30 || houses.Any(h=>In(h,x,z)) ? null :
                    hills.Max(h=>Math.Max(0,(int)(h.High*(1.2-Math.Sqrt((x-h.X)*(x-h.X)+(z-h.Z)*(z-h.Z))/h.Wide))));
                var taken=houses.SelectMany(h=>from x in Enumerable.Range(h.X,7) from z in Enumerable.Range(h.Z,6) select (x,z)).ToArray();
                var plots=Plots.Find(plan,(0,0),36,Level,taken);
                System.Threading.Interlocked.Add(ref all,plots.Count);
                if (plots.Count==0) System.Threading.Interlocked.Increment(ref none);
                // They think each place through, and leave out where the ground around it is in their way.
                int good=0;
                foreach (var p in plots)
                {
                    var there=plan.Turned(p.Turn).Moved(p.Corner);
                    if (there.Floor.Any(c=>Level(c.X,c.Z)!=c.Y)) bad.Add($"ground {n}: a floor in the air or in the hill at {p.Corner}");
                    if (there.Space.Any(c=>taken.Any(t=>Math.Max(Math.Abs(t.x-c.X),Math.Abs(t.z-c.Z))<3))) bad.Add($"ground {n}: too close to another house at {p.Corner}");
                    if (Builder.Stuck(there,Level,(p.Corner.X-6,p.Corner.Z-6,p.Corner.X+there.Wide+5,p.Corner.Z+there.Deep+5),out int rest) is { } stuck)
                    {
                        System.Threading.Interlocked.Increment(ref left);
                        if (Environment.GetEnvironmentVariable("SHOW_PLACES")!=null)
                        {
                            var ring=(from x in Enumerable.Range(p.Corner.X-3,there.Wide+6) from z in Enumerable.Range(p.Corner.Z-3,there.Deep+6) select Level(x,z)-p.Corner.Y).ToArray();
                            Console.WriteLine($"PLACE {n%ideas.Length} {(ideas[n%ideas.Length].Uses.Any(u=>u.High) ? "up" : "flat")} ground {n} turn {p.Turn}: {rest} of {there.Pieces.Length} left, {stuck.Role} at {stuck.At.X-p.Corner.X},{stuck.At.Y-p.Corner.Y},{stuck.At.Z-p.Corner.Z} of {there.Wide}x{there.Deep}. Around it {ring.Min()} to {ring.Max()}, none {ring.Count(r=>r==null)}. {string.Join(" + ",ideas[n%ideas.Length].House.Modules.Select(m=>m.M.Name))}");
                        }
                    }
                    else good++;
                }
                // Then they think of another house.
                if (plots.Count>0 && good==0) System.Threading.Interlocked.Increment(ref none);
            });
            // On open ground with a path through it, every house stands beside the path and its door looks there.
            var road=Enumerable.Range(-36,73).Select(x=>(X:x,Z:12+x/6)).ToArray(); var on=road.ToHashSet();
            double Way(double x,double z) => road.Min(p=>Math.Sqrt((p.X-x)*(p.X-x)+(p.Z-z)*(p.Z-z)));
            var turned=new ConcurrentBag<string>(); var doors=new ConcurrentBag<(double Far,double Near)>();
            Parallel.ForEach(ideas,four,idea=>
            {
                // The first place is right beside the path. Each other one is three blocks away from it, and can lie that much further back.
                double most=4.5;
                foreach (var p in Plots.Find(idea.Plan,(0,0),36,(x,z)=>on.Contains((x,z)) ? null : 0,Array.Empty<(int,int)>(),4,road))
                {
                    var there=idea.Plan.Turned(p.Turn).Moved(p.Corner); var door=there.Front[1];
                    double far=Way(door.X,door.Z), middle=Way(p.Corner.X+there.Wide/2.0,p.Corner.Z+there.Deep/2.0);
                    // A door in the corner between two wings is further away than they are.
                    double near=there.Space.Concat(there.Yard).Min(c=>Way(c.X,c.Z)); // Its yard can lie in front of it.
                    doors.Add((far,near));
                    if (near>most || far>=middle) turned.Add($"the door of a house at {p.Corner} is {far:0.0} from the path, its middle {middle:0.0} and its nearest part {near:0.0}");
                    most=7.5;
                }
            });
            say(turned.IsEmpty,$"{ideas.Length} houses stand beside a path with their door to it. The furthest door is {doors.Max().Far:0.0} away, in a house that begins at {doors.Max().Near:0.0}",turned.OrderBy(t=>t));
            say(bad.IsEmpty && none*5<=ideas.Length*3 && left*5<all,$"{all-left} of {all} places for {ideas.Length} houses on 3 kinds of ground each can really be built on. {none} times of {ideas.Length*3} there was none for this house",bad.OrderBy(b=>b));
        }

        // #250. Many people look at the same valley, with a river, a wood, a hill and some houses. They do not all want the same place.
        internal static void Valley(Idea[] ideas,Action<bool,string,IEnumerable<string>> say,ParallelOptions four)
        {
            const int People=200, Reach=40;
            var problems=new List<string>();
            int River(int z) => 22+(int)Math.Round(5*Math.Sin(z/9.0));
            int? Level(int x,int z) => x>=River(z) && x<River(z)+5 ? null : (int)Math.Max(0,7-Math.Sqrt((x+26)*(x+26)+(z+20)*(z+20))/3);
            var houses=new[] {(X:-3,Z:-9),(X:6,Z:-3),(X:-9,Z:3)};
            var taken=houses.SelectMany(h=>from x in Enumerable.Range(h.X,7) from z in Enumerable.Range(h.Z,6) select (X:x,Z:z)).ToArray(); var built=taken.ToHashSet();
            var road=Enumerable.Range(-Reach,2*Reach+1).Select(x=>(X:x,Z:13+x/8)).ToArray(); var on=road.ToHashSet();
            var trunks=(from x in Enumerable.Range(-38,30) from z in Enumerable.Range(18,20) where (x*7+z*13)%11==0 select (X:x,Z:z)).ToArray(); var trees=trunks.ToHashSet();
            int? Free(int x,int z) => on.Contains((x,z)) || built.Contains((x,z)) || trees.Contains((x,z)) ? null : Level(x,z);
            var water=(from z in Enumerable.Range(-70,141) from w in Enumerable.Range(0,5) select (X:River(z)+w,Z:z)).ToArray();
            var (toWater,toPath,toOthers,woods)=(Settling.Near(water),Settling.Near(road),Settling.Near(taken),Settling.Woods(trunks));
            // The same house for everybody, so that only the place is a matter of taste.
            var plan=ideas.OrderBy(i=>i.Plan.Pieces.Length).First().Plan;
            var all=Plots.All(plan,(0,0),Reach,Free,taken,road);
            double[] Facts(Plots.Plot p)
            {
                var there=plan.Turned(p.Turn); int x=p.Corner.X+there.Wide/2, z=p.Corner.Z+there.Deep/2;
                return new[] {toWater(x,z),toOthers(x,z),Settling.Middle(Math.Sqrt(x*x+z*z),Reach),toPath(x,z),(Math.Clamp(p.Corner.Y,-8,8)+8)/16.0,woods(x,z)};
            }
            (Plots.Plot Plot,string[] Why)[] Choices(Func<int,string[]> traits) => Enumerable.Range(0,People).AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(1,four.MaxDegreeOfParallelism))
                .Select(n=>new Settling(n*37+5,traits(n)).Order(all,Facts).First()).ToArray();
            var chosen=Choices(_=>null);
            var plain=all.MinBy(p=>p.Cost).Corner;
            bool Beside(Cell a,Cell b) => Math.Abs(a.X-b.X)<4 && Math.Abs(a.Z-b.Z)<4;
            int same=chosen.Count(c=>Beside(c.Plot.Corner,plain)), most=chosen.Max(c=>chosen.Count(o=>Beside(o.Plot.Corner,c.Plot.Corner)));
            // With the taste of nobody, only by chance: how many of them would end up there.
            int Worse(Plots.Plot p) => (p.Reached ? 0 : 2)+(p.Roomy ? 0 : 1); int least=all.Min(Worse); var good=all.Where(p=>Worse(p)==least).ToArray();
            var there=chosen.MaxBy(c=>chosen.Count(o=>Beside(o.Plot.Corner,c.Plot.Corner))).Plot.Corner; double chance=People*good.Count(p=>Beside(p.Corner,there))/(double)good.Length;
            Console.WriteLine($"     {good.Length} of {all.Count} places have room and a way. By chance {chance:0.0} of {People} would live where {most} do");
            var spots=good.Where(p=>Beside(p.Corner,there)).ToArray(); var work=good.Select(p=>(double)p.Same).OrderBy(c=>c).ToArray();
            string All(Func<Plots.Plot,double[]> of,Plots.Plot[] some) => string.Join(" ",Settling.Kinds.Select((k,n)=>$"{k} {some.Average(p=>of(p)[n]):0.00}"));
            Console.WriteLine($"     Work there {spots.Min(p=>p.Same):0} to {spots.Max(p=>p.Same):0}; elsewhere {work[0]:0}, {work[work.Length/10]:0}, {work[work.Length/2]:0}, {work[^1]:0}. There {All(Facts,spots)}; elsewhere {All(Facts,good)}");
            if (same*5>=People) problems.Add($"{same} take the place that is best by numbers");
            if (most*8>People) problems.Add($"{most} want the same place");
            foreach (var c in chosen) if (Free(c.Plot.Corner.X,c.Plot.Corner.Z) is null && plan.Turned(c.Plot.Turn).Moved(c.Plot.Corner).Floor.Any(f=>Free(f.X,f.Z)!=c.Plot.Corner.Y)) problems.Add($"nobody can build at {c.Plot.Corner}");
            // The same person chooses the same again, and each reason is true.
            if (!Choices(_=>null).Select(c=>c.Plot).SequenceEqual(chosen.Select(c=>c.Plot))) problems.Add("somebody chose another place the second time");
            for (int n=0;n<People;n++)
                foreach (string why in chosen[n].Why)
                {
                    bool no=why.StartsWith("no"); string kind=no ? why[2..] : why; double fact=Facts(chosen[n].Plot)[Array.IndexOf(Settling.Kinds,kind)];
                    var likes=new Settling(n*37+5);
                    if (no ? likes[kind]>=0 || fact>.5 : likes[kind]<=0 || fact<.5) problems.Add($"person {n} says {why}, and that is not true");
                }
            // One trait turned around moves them where everybody would expect it.
            double Mean(string kind,Func<int,string[]> traits) => Choices(traits).Average(c=>Facts(c.Plot)[Array.IndexOf(Settling.Kinds,kind)]);
            double social=Mean("neighbours",_=>new[] {"friendly"}), shy=Mean("neighbours",_=>new[] {"gruff"});
            if (social<shy+.15) problems.Add($"friendly people live {social:0.00} close to others, and gruff ones {shy:0.00}");
            var by=chosen.Select((c,n)=>(Like:new Settling(n*37+5)["water"],Close:Facts(c.Plot)[0])).ToArray();
            double fond=by.Where(b=>b.Like>.3).Average(b=>b.Close), not=by.Where(b=>b.Like<-.3).Average(b=>b.Close);
            if (fond<not+.15) problems.Add($"whoever loves water lives {fond:0.00} close to it, and who does not {not:0.00}");
            say(problems.Count==0,$"{People} people choose {chosen.Select(c=>(c.Plot.Corner.X/4,c.Plot.Corner.Z/4)).Distinct().Count()} different places in the same valley out of {all.Count}. {same} take the one that is best by numbers, and {most} at most want the same one",problems);
            foreach (var g in chosen.SelectMany(c=>c.Why).GroupBy(w=>w).OrderByDescending(g=>g.Count())) Console.WriteLine($"     {g.Count(),3} say: {Settling.Told(new[] {g.Key})}");
            Console.WriteLine($"     {chosen.Count(c=>c.Why.Length==0),3} have no reason to give. {shown(chosen)}");
            static string shown((Plots.Plot Plot,string[] Why)[] c) => string.Join(" ",c.Take(60).Select(p=>$"{p.Plot.Corner.X},{p.Plot.Corner.Z}"));
        }

        // With the furniture that they worked out themselves.
        static Building Whole(Idea idea,Shared shared)
        {
            var b=idea.House;
            foreach (var p in idea.Things) { b.Parts[p.At]=p; foreach (var c in p.Takes(shared.Roles[p.Role])) b.Taken[c]=p; }
            return b;
        }
    }
}
