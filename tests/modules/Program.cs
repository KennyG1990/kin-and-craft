using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using VillageSample;
using VillageSample.Library;
using Building=VillageSample.Library.Building;

// Reads the library of #200 and proves that its modules make buildings people can live and work in. See docs/howto/modules.md.
// modules [library folder] [--random n] [--seed n] [--only text] [--pictures file]
string Option(string name,string other) => Array.IndexOf(args,name) is var n and >=0 ? args[n+1] : other;
string here=AppContext.BaseDirectory;
while (here!=null && !Directory.Exists(Path.Combine(here,"Villagers"))) here=Path.GetDirectoryName(here);
string folder=args.Length>0 && !args[0].StartsWith("--") ? args[0] : Path.Combine(here,"Villagers","assets","villagersample","config","villagermodules");
here??=Path.GetFullPath(Path.Combine(folder,"..","..","..","..",".."));
string game=Environment.GetEnvironmentVariable("VINTAGE_STORY") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Vintagestory");
int random=int.Parse(Option("--random","400")), seed=int.Parse(Option("--seed","200"));
string only=Option("--only","");
var watch=Stopwatch.StartNew();
int failed=0;
void Say(bool ok,string what,IEnumerable<string> details=null)
{
    if (!ok) failed++;
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}");
    foreach (string d in (details ?? Array.Empty<string>()).Take(ok ? 0 : 400)) Console.WriteLine("     "+d);
}
var four=new ParallelOptions {MaxDegreeOfParallelism=4};

// ---- The library itself
var shared=Shared.Read(File.ReadAllText(Path.Combine(folder,"shared.json")));
var blocks=new Blocks(game);
Builder.game=blocks.Names;
var problems=new List<string>();
var modules=new Dictionary<string,Module>();
foreach (string file in Directory.GetFiles(Path.Combine(folder,"modules"),"*.json",SearchOption.AllDirectories).OrderBy(f=>f))
    try { var m=Module.Read(file,shared); if (!modules.TryAdd(m.Name,m)) problems.Add($"two modules are called {m.Name}"); }
    catch (Exception e) { problems.Add($"{Path.GetFileName(file)}: {e.Message}"); }
var every=Directory.GetFiles(Path.Combine(folder,"styles"),"*.json").OrderBy(f=>f).Select(f=>Style.Read(f,shared)).ToArray();
var styles=every.Where(s=>!s.Land).ToArray(); // The others are only for a village that has nothing but the land. (#302)
foreach (var m in modules.Values) foreach (string s in m.Styles) if (s!="all" && every.All(t=>t.Name!=s)) problems.Add($"{m.Name} suits the unknown style {s}");
Say(problems.Count==0,$"{modules.Count} modules in {modules.Values.Select(m=>m.Category).Distinct().Count()} categories and {styles.Length} styles can be read",problems);
bool Suits(Module m,Style s) => m.Styles.Contains("all") || m.Styles.Contains(s.Name);

// #214. Which rooms a village would see in these buildings.
if (args.Contains("--rooms"))
{
    var made=JsonSerializer.Deserialize<Recipe[]>(File.ReadAllText(Path.Combine(here,"tests","modules","recipes.json")),new JsonSerializerOptions {PropertyNameCaseInsensitive=true,ReadCommentHandling=JsonCommentHandling.Skip}).Where(r=>r.Name.Contains(only)).ToArray();
    if (Option("--hamlet",null) is { } hamlet) { Hamlet.Write(hamlet,made,new(shared,modules),styles,shared,blocks,new(File.ReadAllText(Path.Combine(folder,"..","villagerrooms.json")))); return failed; }
    Labels.Check(Say,File.ReadAllText(Path.Combine(folder,"..","villagerrooms.json")));
    if (!args.Contains("labels")) Rooms.Check(Say,File.ReadAllText(Path.Combine(folder,"..","villagerrooms.json")),File.ReadAllText(Path.Combine(folder,"..","..","lang","en.json")),made,new(shared,modules),styles,shared,blocks);
    return failed;
}

// The village looks at a house while somebody builds it.
if (args.Contains("--stages"))
{
    foreach (string file in Option("--stages","").Split(',')) Stages.Check(Say,Plan.Read(File.ReadAllText(file)));
    return failed;
}

// Every block that a style can use is a block of the game, and its faces close a room in the way that the check believes.
problems.Clear(); int codes=0;
var looks=new[] {"","corner","base","band","gable","upper","cellar","top"};
foreach (var s in every)
    foreach (var role in shared.Roles.Values.Where(r=>r.Fill!="open" || r.Blocks.Length>0))
    {
        var choices=Dir.All.SelectMany(side=>looks.SelectMany(look=>s.Choices(role,side,look).Select(code=>(side,look,code)))).DistinctBy(c=>c.code).ToArray();
        if (choices.Length==0) problems.Add($"{s.Name} has no block for {role.Name}");
        foreach (var (side,look,code) in choices)
        {
            codes++;
            if (!blocks.Has(code)) { problems.Add($"{s.Name}: the game has no block {code} for {role.Name}"); continue; }
            if (role.Fill is "door") continue; // Its own behaviour closes it.
            foreach (string face in Dir.All.Append("up").Append("down"))
                if (role.Structure && role.Shuts(side,face)!=blocks[code].Solid.Contains(face)) problems.Add($"{s.Name}: the {face} face of {code} is {(blocks[code].Solid.Contains(face) ? "" : "not ")}solid in the game");
        }
        // What the builder can place today has to be possible with one of the choices.
        if (Material.Any("chest-east") && role.Name is "wall" or "window" or "roof" or "ridge" or "door" or "bed" or "chest" &&
            !s.Choices(role,role.Name=="bed" ? "north" : role.Name=="ridge" ? "north" : "east","").Any(c=>Material.Fits(role.Name,c)))
            problems.Add($"{s.Name}: the builder cannot use any of its blocks for {role.Name}");
    }
Say(problems.Count==0,$"{codes} block codes of the styles are in the {blocks.Count} blocks of the game, with the faces that the check counts on",problems.Distinct());

// One building that somebody wants to try: --build "a=cottage, b=twin-bedroom 2 to a.2" --out "a.1"
if (Option("--build",null) is { } wish)
{
    var tried=new List<(Building,Check)>();
    foreach (var s in styles)
        try
        {
            var b=new Assembler(shared,modules).Make(new("Your building",wish.Split(',',StringSplitOptions.TrimEntries),Option("--out","").Split(' ',StringSplitOptions.RemoveEmptyEntries),int.Parse(Option("--people","0")),Option("--trade",null)),s,int.Parse(Option("--turn","0")));
            var c=Check.Of(b,shared,blocks);
            tried.Add((b,c));
            Say(c.Wrong.Length==0,$"{wish} in {s.Name}",c.Wrong);
            if (args.Contains("--levels") && s==styles[0]) Console.WriteLine(Export.Levels(b));
        }
        catch (Misfit e) { Say(false,$"{wish} in {s.Name} cannot be put together",new[] {e.Message}); }
    if (Option("--pictures",null) is { } drawn) Export.Pictures(drawn,shared,blocks,styles,modules,new Assembler(shared,modules),tried.ToArray());
    return failed;
}

// ---- Houses that villagers think of
if (args.Contains("--thinking"))
{
    Homes.Time(shared,modules,styles,Say,int.Parse(Option("--thinking","40")),four);
    return failed;
}
if (args.Contains("--making"))
{
    foreach (var s in every.Where(s=>s.Land)) Making.Check(game,shared,modules,s,Say);
    return failed;
}
if (args.Contains("--shelters")) { Homes.Shelters(shared,modules,every,blocks,Say); return failed; }
if (args.Contains("--small")) { Homes.Small(shared,modules,every,Say,four); return failed; }
if (args.Contains("--raze")) { Homes.Razed(shared,modules,every,Say,four); return failed; }
if (args.Contains("--crews")) { Homes.Crews(shared,modules,every,Say,int.Parse(Option("--crews","4")),four); return failed; }
if (args.Contains("--homes"))
{
    Homes.Shelters(shared,modules,every,blocks,Say);
    var homes=Homes.Try(shared,modules,every,blocks,Say,Option("--homes","10"),four,File.ReadAllText(Path.Combine(folder,"..","villagerrooms.json")));
    if (Option("--pictures",null) is { } file) Export.Pictures(file,shared,blocks,styles,modules,new Assembler(shared,modules),homes.ToArray());
    return failed;
}

// ---- Paths between the front doors
if (args.Contains("--paths"))
{
    var plans=new List<Plan>();
    foreach (int people in new[] {1,2,3,4}) plans.AddRange(new Architect(shared,modules,styles[people%styles.Length],Material.Known,people,Builder.Can,new()).Think(Wish.Home(people)).Take(2).Select(i=>i.Plan));
    PathNets.Try(plans.ToArray(),Say,four,int.Parse(Option("--paths","12")),Option("--pictures",null));
    return failed;
}

// ---- Buildings
var assembler=new Assembler(shared,modules);
var recipes=JsonSerializer.Deserialize<Recipe[]>(File.ReadAllText(Path.Combine(here,"tests","modules","recipes.json")),new JsonSerializerOptions {PropertyNameCaseInsensitive=true,ReadCommentHandling=JsonCommentHandling.Skip})
    .Where(r=>r.Name.Contains(only,StringComparison.OrdinalIgnoreCase)).ToArray();
var bad=new ConcurrentBag<string>(); var good=new ConcurrentBag<(Building B,Check C,int Turn,bool Random)>(); var notes=new ConcurrentBag<string>();
var jobs=recipes.SelectMany(r=>styles.Where(s=>r.Style==null || r.Style==s.Name).SelectMany(s=>Enumerable.Range(0,4).Select(t=>(r,s,t)))).ToArray();
Parallel.ForEach(jobs,four,job=>
{
    string what=$"{job.r.Name}, {job.s.Name}, turned {job.t}";
    try
    {
        var b=assembler.Make(job.r,job.s,job.t);
        foreach (var m in b.Modules.Where(m=>!Suits(m.M,job.s))) bad.Add($"{what}: {m.M.Name} does not suit this style");
        var c=Check.Of(b,shared,blocks);
        foreach (string w in c.Wrong) bad.Add($"{what}: {w}");
        if (c.Wrong.Length==0) good.Add((b,c,job.t,false));
    }
    catch (Exception e) when (e is Misfit or KeyNotFoundException or FormatException or InvalidOperationException) { bad.Add($"{what}: cannot be put together, {e.Message}"); }
});
Say(bad.IsEmpty,$"{jobs.Length} buildings from {recipes.Length} recipes, in {styles.Length} styles and four directions, pass the check",bad.OrderBy(b=>!b.Contains("turned 0")).ThenBy(b=>b));
// The same buildings as drawings that a builder in the game can use: --only "Watchtower" --drawings run/drawings
if (Option("--drawings",null) is { } drawings)
{
    Directory.CreateDirectory(drawings);
    foreach (var (b,_,_,_) in good.Where(g=>g.Turn==0 && g.B.Digs==0 && g.B.Joins.Any(j=>j.B<0)).OrderBy(g=>g.B.Parts.Count))
    {
        if (Builder.Learn(b) is {Length: >0} learn) { Console.WriteLine($"     {b.Name}, {b.Style.Name}: nobody can build {string.Join(", ",learn)}"); continue; }
        var idea=new Idea(b,Array.Empty<Use>(),Array.Empty<Put>(),0,0);
        string file=Path.Combine(drawings,$"{b.Name.ToLowerInvariant().Replace(' ','-').Replace("'","")}-{b.Style.Name}.json");
        File.WriteAllText(file,idea.Drawing);
        Console.WriteLine($"     {Path.GetFileName(file)}: {Builder.Told(idea.Plan)}");
    }
    return failed;
}

foreach (string n in notes.Concat(good.SelectMany(g=>g.C.Notes)).GroupBy(n=>n).Select(g=>$"NOTE {g.Count()} times: {g.Key}")) Console.WriteLine(n);

// ---- Wrong examples
if (only=="")
{
    var wrong=new Wrong(shared,blocks,styles[^1],modules,folder);
    wrong.Examples();
    Say(wrong.Bad.Count==0,$"{wrong.Count} wrong examples are refused, each for its own reason",wrong.Bad);
    var all=new ConcurrentBag<string>(); int damages=0;
    Parallel.ForEach(recipes.Select((r,i)=>(r,i)),four,job=>
    {
        var one=new Wrong(shared,blocks,styles[job.i%styles.Length],modules,folder);
        one.Damage(new[] {job.r},new Random(seed+job.i));
        foreach (string b in one.Bad) all.Add(b);
        System.Threading.Interlocked.Add(ref damages,one.Count);
    });
    Say(all.IsEmpty,$"{damages} good buildings with one thing broken are refused",all.OrderBy(a=>a));
}

// ---- Buildings by chance
var used=good.SelectMany(g=>g.B.Modules.Select(m=>m.M.Name)).ToHashSet();
if (random>0)
{
    bad.Clear(); int made=0, no=0; var sizes=new ConcurrentBag<int>();
    Parallel.For(0,random,four,n=>
    {
        var dice=new Random(seed*100000+n);
        var s=styles[n%styles.Length];
        var chance=new Chance(modules.Values.Where(m=>Suits(m,s) && m.Category is not ("defence" or "outdoors")),assembler,s,dice);
        if (chance.Next(n,dice.Next(2,8)) is not { } r) { System.Threading.Interlocked.Add(ref no,chance.Refused); return; }
        int turn=dice.Next(4);
        string what=$"{r.Name}, {s.Name}, turned {turn}: {string.Join(", ",r.Parts)}, out {string.Join(' ',r.Out)}";
        System.Threading.Interlocked.Add(ref no,chance.Refused);
        try
        {
            var b=assembler.Make(r,s,turn);
            System.Threading.Interlocked.Increment(ref made); sizes.Add(b.Modules.Count);
            var c=Check.Of(b,shared,blocks);
            if (c.Wrong.Length>0) bad.Add($"{string.Join("; ",c.Wrong.Take(3))}  <- {what}");
            else good.Add((b,c,turn,true));
        }
        catch (Misfit) { System.Threading.Interlocked.Increment(ref no); }
    });
    Say(bad.IsEmpty,$"{made} buildings that chance put together from 2 to {sizes.DefaultIfEmpty().Max()} modules pass the check. {no} other tries could not be put together",bad.OrderBy(b=>b.Length));
}

// ---- Can the builder of today put it up?
if (only=="")
{
    // The cottage is the small house that villagers build in the game today, so the rules here say the same as the mod does.
    var small=Plan.Read(File.ReadAllText(Path.Combine(folder,"..","villagerplans","small-house.json")));
    HashSet<(Cell,string,string)> Same(Plan p)
    {
        int x=p.Pieces.Min(q=>q.At.X), z=p.Pieces.Min(q=>q.At.Z);
        return p.Pieces.Where(q=>!q.Floor).Select(q=>(q.At with {X=q.At.X-x,Z=q.At.Z-z},q.Role,q.Role is "wall" or "window" or "ridge" ? "" : q.Side)).ToHashSet();
    }
    var cottages=Enumerable.Range(0,4).Select(t=>assembler.Make(new("Cottage",new[] {"a=cottage"},new[] {"a.1"}),styles[0],t)).Select(b=>Same(Plan.Read(Export.Plan(b,shared,b.Parts.Values)))).ToArray();
    Say(cottages.Any(c=>c.SetEquals(Same(small))),"the module cottage makes the small house of today, piece for piece",
        cottages.Select(c=>$"{c.Except(Same(small)).Count()} pieces more and {Same(small).Except(c).Count()} less, such as {c.Except(Same(small)).FirstOrDefault()} and {Same(small).Except(c).FirstOrDefault()}"));

    var whole=good.Where(g=>!g.Random).ToArray();
    bad.Clear(); int today=0,later=0,homes=0,ladder=0; var stuck=new ConcurrentBag<string>(); var tall=new ConcurrentBag<string>(); var other=new ConcurrentBag<string>(); var high=new ConcurrentDictionary<string,bool>();
    // Blocks to stand on have to be brought, put down, taken away and brought back, also when something is missing.
    var wrong=new ConcurrentBag<string>(); var tried=new ConcurrentBag<(string Name,int Most)>();
    var several=whole.Where(g=>g.Turn==0 && Builder.Learn(g.B).Length==0 && g.B.Digs==0).DistinctBy(g=>g.B.Name).ToArray();
    var rounds=new (string Name,System.Func<string,int> Fetch,System.Func<int,bool> Other)[] {("everything there",_=>999,null),("ten at a time",_=>10,null),("somebody in the way now and then",_=>64,p=>p%9==8)};
    Parallel.For(0,several.Length*rounds.Length,four,n=>
    {
        var (g,way)=(several[n/rounds.Length],rounds[n%rounds.Length]);
        if (Builder.Finish(g.B,shared,way.Fetch,way.Other,out int most) is { } why) wrong.Add($"{g.B.Name}, {way.Name}: {why}");
        if (most>0 && n%rounds.Length==0) tried.Add((g.B.Name,most));
    });
    Say(wrong.IsEmpty,$"{tried.Count} buildings that nobody reaches from the ground are finished, and no block to stand on is left behind. {(tried.IsEmpty ? 0 : tried.Max(t=>t.Most))} such blocks at once are the most",wrong.OrderBy(w=>w));

    // An arm ends about six blocks above the feet.
    bool High(string why) => int.Parse(why.Split(',')[^2])>=5;
    Parallel.ForEach(good.Where(g=>Builder.Learn(g.B).Length==0 && g.B.Digs==0),four,g=>
    {
        if (Builder.Build(g.B,shared,false) is { } why) { if (High(why)) high[g.B.Name]=true; (High(why) ? tall : g.Random ? other : bad).Add($"{g.B.Name}, turned {g.Turn}: {why}  <- {string.Join(", ",g.B.Recipe)}"); }
        else System.Threading.Interlocked.Increment(ref today);
    });
    Say(bad.IsEmpty,$"the builder of today can finish {today} of {today+tall.Count+other.Count+bad.Count} buildings that need only parts it knows. {tall.Count} are too high without a ladder, and {other.Count} that chance made need another order of work",bad.OrderBy(b=>b.Length));
    // With stand-ins for what the builder cannot place yet, whether arms and ladders would do.
    Parallel.ForEach(whole.Where(g=>g.Turn==0),four,g=>
    {
        if (Builder.Learn(g.B).Length==0 && g.B.Digs==0) return;
        System.Threading.Interlocked.Increment(ref later);
        if (Builder.Build(g.B,shared,true) is { } why) { if (High(why)) { System.Threading.Interlocked.Increment(ref ladder); high[g.B.Name]=true; } else stuck.Add($"{g.B.Name} in {g.B.Style.Name}: {why}"); } else System.Threading.Interlocked.Increment(ref homes);
    });
    Console.WriteLine($"NOTE with every part known, today's way of building would finish {homes} of {later} other recipes above the ground. {ladder} need a ladder, and {stuck.Count} another order of work");
    foreach (string s in stuck.OrderBy(s=>s)) Console.WriteLine("     "+s);

    // What is missing for each recipe. A new thing to put into a room counts as furniture, whatever it is.
    var one=whole.Where(g=>g.Turn==0 && g.B.Style==styles[0]).Select(g=>(g.B.Name,Needs:Builder.Learn(g.B).Select(r=>shared.Roles[r].Structure || shared.Roles[r].Fill is "door" or "gate" or "fence" or "low" or "water" ? r : "furniture")
        .Concat(g.B.Digs>0 ? new[] {"dig"} : Array.Empty<string>()).Concat(high.ContainsKey(g.B.Name) ? new[] {"ladder"} : Array.Empty<string>()).ToHashSet())).ToArray();
    var ready=one.Where(o=>o.Needs.Count==0).Select(o=>o.Name).OrderBy(n=>n).ToArray();
    Console.WriteLine($"NOTE {ready.Length} of {one.Length} recipes can be built today: {string.Join(", ",ready)}");
    Console.WriteLine($"NOTE to learn, by how many recipes need it: {string.Join(", ",one.SelectMany(o=>o.Needs).GroupBy(r=>r).OrderByDescending(r=>r.Count()).Select(r=>$"{r.Key} {r.Count()}"))}");
    Console.WriteLine($"NOTE new furniture, by how many recipes need it: {string.Join(", ",whole.Where(g=>g.Turn==0 && g.B.Style==styles[0]).SelectMany(g=>Builder.Learn(g.B)).Where(r=>!one.Any(o=>o.Needs.Contains(r))).GroupBy(r=>r).OrderByDescending(r=>r.Count()).Select(r=>$"{r.Key} {r.Count()}"))}");
    // In what order it pays to teach the builder.
    var left=one.Select(o=>o.Needs.ToHashSet()).ToList(); var order=new List<string>();
    while (left.Any(l=>l.Count>0))
    {
        string next=left.Where(l=>l.Count>0).SelectMany(l=>l).Distinct().MaxBy(r=>left.Where(l=>l.Contains(r)).Sum(l=>Math.Pow(.25,l.Count-1)));
        foreach (var l in left) l.Remove(next);
        order.Add($"{next} {left.Count(l=>l.Count==0)}");
    }
    Console.WriteLine($"NOTE taught in this order, so many recipes can be built: {string.Join(", ",order)}");
}

// ---- A house that stands grows by one room: walls and roof but for a gap, the gap from outside, the doorway, the furniture.
if (only=="")
{
    var s=styles[0]; var cases=new List<(Recipe Before,Recipe After)>();
    var rooms=modules.Values.Where(m=>m.Closed && m.Storey is "ground" or "any" && m.Roofs.Length>0 && Suits(m,s) && !m.Ports.Any(p=>p.Must) && m.Category!="defence").ToArray();
    foreach (var m in rooms.Where(m=>m.Category!="empty"))
        foreach (var front in m.Ports.Where(p=>p.Kind=="door").Take(1))
            foreach (var p in m.Ports.Where(p=>p.Kind is "door" or "wide" && p.Mark!=front.Mark))
                foreach (var n in rooms)
                    foreach (var q in n.Ports.Where(q=>q.Kind==p.Kind))
                        foreach (string flip in new[] {"","~"})
                            cases.Add((new(m.Name,new[] {$"a={m.Name}"},new[] {$"a.{front.Mark}"}),new($"{m.Name} and {n.Name}",new[] {$"a={m.Name}",$"b={n.Name}{flip} {q.Mark} to a.{p.Mark}"},new[] {$"a.{front.Mark}"})));
    var dice=new Random(seed);
    bad.Clear(); int grown=0,highs=0,none=0; var odd=new ConcurrentBag<string>();
    Parallel.ForEach(cases.OrderBy(_=>dice.Next()).Take(random),four,c=>
    {
        Building was,now;
        try { (was,now)=(assembler.Make(c.Before,s),assembler.Make(c.After,s)); } catch (Misfit) { System.Threading.Interlocked.Increment(ref none); return; }
        if (Check.Of(was,shared,blocks).Wrong.Concat(Check.Of(now,shared,blocks).Wrong).FirstOrDefault() is { } no) { bad.Add($"{string.Join(", ",c.After.Parts)}: {no}"); return; }
        if (Builder.Grow(was,now,shared) is not { } why) System.Threading.Interlocked.Increment(ref grown);
        else if (why.Contains(',') && int.Parse(why.Split(',')[^2])>=5) System.Threading.Interlocked.Increment(ref highs);
        else odd.Add($"{string.Join(", ",c.After.Parts)}: {why}");
    });
    Say(bad.IsEmpty,$"{grown} houses that stand can grow by one room. {highs} more need a ladder, {odd.Count} another order of work, and {none} rooms do not fit there",bad.OrderBy(b=>b));
    foreach (string o in odd.OrderBy(o=>o)) Console.WriteLine("     "+o);
}

// ---- An empty room is big enough for every trade that it names.
if (only=="")
{
    problems.Clear(); int fits=0;
    foreach (var m in modules.Values.Where(m=>m.Bare))
    {
        var r=recipes.FirstOrDefault(r=>r.Group=="empty" && r.Parts.Any(p=>p.Split(' ')[0].Split('=')[1].TrimEnd('~')==m.Name));
        if (r==null) { problems.Add($"no recipe of the group empty uses {m.Name}"); continue; }
        if (m.Empty.Count(c=>c.Y==0 && !m.Rim.Contains((c.X,c.Z))) is var free && free!=m.Free) problems.Add($"{m.Name} has {free} free cells, not {m.Free}");
        string file=Directory.GetFiles(Path.Combine(folder,"modules"),m.Name+".json",SearchOption.AllDirectories).Single();
        var found=new ConcurrentDictionary<string,int>();
        Parallel.ForEach(new[] {"builder","arborist","weaver","carpenter","miller","cook","baker","smith","glass","potter"},four,trade=>
        {
            if (Fit.Furnish(file,m,trade,r,styles,shared,blocks,modules,new Random(seed),out int tries)!=null) found[trade]=tries;
        });
        foreach (string trade in m.Trades) if (found.ContainsKey(trade)) fits++; else problems.Add($"no {trade} fits into {m.Name}");
        if (found.Keys.Except(m.Trades).ToArray() is { Length: >0 } more) Console.WriteLine($"NOTE {m.Name} has room for {string.Join(", ",more.OrderBy(t=>t))} too");
    }
    Say(problems.Count==0,$"{modules.Values.Count(m=>m.Bare)} empty rooms are big enough for the {fits} trades that they name",problems);
}
string[] unused=modules.Keys.Except(used)
    // Shelters of the camps come from no recipe. Homes.Shelters looks at each of them. (#326)
    .Where(name=>!(modules.TryGetValue(name,out var m) && m.Shelter && m.Styles.Any() && m.Styles.All(s=>every.Any(t=>t.Land && t.Name==s)))).ToArray();
if (only=="") Say(unused.Length==0,$"every module is in a building of the recipes that passes",unused);

if (Option("--pictures",null) is { } pictures)
    Export.Pictures(pictures,shared,blocks,styles,modules,assembler,good.Where(g=>g.Turn==0).Select(g=>(g.B,g.C)).OrderBy(g=>Array.FindIndex(recipes,r=>r.Name==g.B.Name)).ToArray());
Console.WriteLine($"{(failed==0 ? "PASS" : "FAIL")} {watch.Elapsed.TotalSeconds:0} s");
return failed;
