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
            int couples=0,together=0; var kinds=new ThreadLocal<RoomKinds>(()=>new(rooms));
            var pairs=styles.ToDictionary(s=>s,_=>new ConcurrentDictionary<string,bool>());
            Parallel.ForEach(jobs,four,job=>
            {
                string what=$"{job.people} people, taste {job.taste}, {job.s.Name}";
                var watch=Stopwatch.StartNew();
                var ideas=new Architect(shared,modules,job.s,job.s.Land ? Handwork.Can : Material.Known,job.taste,Builder.Can,pairs[job.s]).Think(Wish.Home(job.people,job.s.Land)).Take(job.taste<3 ? 3 : 1).ToArray();
                double ms=watch.Elapsed.TotalMilliseconds;
                if (ideas.Length==0) { bad.Add($"{what}: no idea"); return; }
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
                    if (plan.Pieces.Count(p=>!p.Floor)!=b.Parts.Count) bad.Add($"{which}: {plan.Pieces.Length} of {b.Parts.Count} parts are on the drawing");
                    // #236. From the front door to every room without going through one where somebody sleeps.
                    bool Sleeps(int m) => b.Modules[m].M.Ground.Any(g=>b.Parts.TryGetValue(b.Modules[m].To(new(g.X,0,g.Z)),out var p) && p.Role=="bed");
                    var seen=new HashSet<int> {b.Joins.First(j=>j.B<0).A}; var open=new Queue<int>(seen);
                    while (open.TryDequeue(out int m))
                        if (b.Modules.Count==1 || !Sleeps(m)) foreach (int to in b.Joins.Where(j=>j.B>=0 && (j.A==m || j.B==m)).Select(j=>j.A==m ? j.B : j.A)) if (seen.Add(to)) open.Enqueue(to);
                    if (seen.Count<b.Modules.Count) bad.Add($"{which}: {b.Modules.Count-seen.Count} rooms are only reached through a bedroom");
                    // #237. A floor in every room and under every door, and of stone around the fire.
                    var laid=plan.Pieces.Where(p=>p.Floor).Select(p=>p.At).ToHashSet();
                    var bare=plan.Floor.Where(c=>!laid.Contains(c with {Y=-1}) && !plan.Pieces.Any(p=>p.At==c && Material.Frame(p.Role))).ToArray();
                    if (bare.Length>0) bad.Add($"{which}: no floor under {string.Join(", ",bare.Select(c=>$"{plan.Pieces.FirstOrDefault(p=>p.At==c)?.Role ?? "nothing"} at {c.X}, {c.Z}"))}");
                    foreach (var fire in plan.Pieces.Where(p=>p.Role=="firepit"))
                        if (plan.Pieces.Any(p=>p.Role=="woodfloor" && Math.Max(Math.Abs(p.At.X-fire.At.X),Math.Abs(p.At.Z-fire.At.Z))<2)) bad.Add($"{which}: boards beside the fire");
                    if (beds!=job.people) bad.Add($"{which}: {beds} beds");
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
            say(bad.IsEmpty,$"{shown.Count} villagers thought of houses for 1 to 6 people, and all can be built and lived in",bad.OrderBy(b=>b));
            Places(shown.Select(s=>s.I).ToArray(),say,four);
            Shortages(shown.OrderBy(s=>s.People).ThenBy(s=>s.Taste).DistinctBy(s=>s.I.Drawing).Select(s=>(s.People+" people, taste "+s.Taste,s.I.Plan)).ToArray(),say,four);
            foreach (var g in shown.GroupBy(s=>s.People).OrderBy(g=>g.Key))
                Console.WriteLine($"     {g.Key} people: {g.Select(s=>string.Join(' ',s.B.Modules.Select(m=>$"{m.M.Name}{m.X},{m.Z}"))).Distinct().Count()} different houses, {g.Min(s=>s.B.Parts.Count)} to {g.Max(s=>s.B.Parts.Count)} parts, half of them within {g.OrderBy(s=>s.Ms).ElementAt(g.Count()/2).Ms:0} ms, slowest {g.Max(s=>s.Ms):0} ms. Such as: {g.OrderBy(s=>s.Taste).First().I.Told}");
            return shown.OrderBy(s=>s.People).ThenBy(s=>s.Taste).GroupBy(s=>s.People).SelectMany(g=>g.DistinctBy(s=>string.Join(' ',s.B.Modules.Select(m=>m.M.Name))).Take(3)).Select(s=>{ s.B.Name=$"Home for {s.People}, villager {s.Taste}"; s.B.Group="thought"; return (s.B,s.C); }).ToList();
        }

        // How long somebody thinks who knows nothing yet about rooms side by side, as after each start of the game. Every villager
        // builds a house in their head until one works. That takes nearly all the time, so it is what counts.
        internal static void Time(Shared shared,IReadOnlyDictionary<string,Module> modules,Style[] styles,Action<bool,string,IEnumerable<string>> say,int count,ParallelOptions four)
        {
            var times=new ConcurrentBag<(double S,int Built,double In,string What)>();
            Parallel.ForEach(from people in Enumerable.Range(1,6) from taste in Enumerable.Range(0,count) select (people,taste:taste*37%1000),four,job=>
            {
                var style=styles[job.taste%styles.Length]; int built=0; var inside=new Stopwatch(); var watch=Stopwatch.StartNew();
                bool Can(Plan plan) { built++; inside.Start(); bool can=Builder.Can(plan); inside.Stop(); return can; }
                var idea=new Architect(shared,modules,style,Material.Known,job.taste,Can,new()).Think(Wish.Home(job.people)).FirstOrDefault();
                times.Add((watch.Elapsed.TotalSeconds,built,inside.Elapsed.TotalSeconds,$"{job.people} people, taste {job.taste}, {style.Name}{(idea==null ? ", no idea" : "")}"));
            });
            foreach (var t in times.OrderByDescending(t=>t.S).Take(12)) Console.WriteLine($"     {t.S:0.0} s, {t.Built} houses built in their head in {t.In:0.0} s: {t.What}");
            var sorted=times.OrderBy(t=>t.S).ToArray();
            // The time depends on the computer. The number of houses doesn't.
            say(sorted.All(t=>t.Built<=25),$"{sorted.Length} villagers build {times.Max(t=>t.Built)} houses in their head at most. They think {sorted[sorted.Length/2].S:0.0} s in the middle and {sorted[^1].S:0.0} s at most",
                sorted.Where(t=>t.Built>25).Select(t=>$"{t.What}: {t.Built} houses"));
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
                    if (!Builder.Can(there,Level,(p.Corner.X-6,p.Corner.Z-6,p.Corner.X+there.Wide+5,p.Corner.Z+there.Deep+5))) System.Threading.Interlocked.Increment(ref left); else good++;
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
                    double near=there.Space.Min(c=>Way(c.X,c.Z));
                    doors.Add((far,near));
                    if (near>most || far>=middle) turned.Add($"the door of a house at {p.Corner} is {far:0.0} from the path, its middle {middle:0.0} and its nearest part {near:0.0}");
                    most=7.5;
                }
            });
            say(turned.IsEmpty,$"{ideas.Length} houses stand beside a path with their door to it. The furthest door is {doors.Max().Far:0.0} away, in a house that begins at {doors.Max().Near:0.0}",turned.OrderBy(t=>t));
            say(bad.IsEmpty && none*5<=ideas.Length*3 && left*5<all,$"{all-left} of {all} places for {ideas.Length} houses on 3 kinds of ground each can really be built on. {none} times of {ideas.Length*3} there was none for this house",bad.OrderBy(b=>b));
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
