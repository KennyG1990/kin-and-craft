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
using Look=VillageSample.Library.Look;

// Reads the library of #200 and proves that its modules make buildings people can live and work in. See docs/howto/modules.md.
// modules [library folder] [--do parts] [--random n] [--seed n] [--only text] [--pictures file] [--threads n]
// Parts, with commas between them: level, land, faces, poor, cross, ways, herds, fields, passages, skies, bare, handmade, wrong, around, chance, builder, growth, rooms, used,
// ramparts. All of them without --do. Only when asked: patterns, what the pattern book has for each purpose (#875), moves, whether a trade can move into a closed workshop, leftout, whether several people finish a home when a part is left out for a while (#885), and shops, which says what builders have to learn for each workshop.
string Option(string name,string other) => Array.IndexOf(args,name) is var n and >=0 ? args[n+1] : other;
string here=AppContext.BaseDirectory;
while (here!=null && !Directory.Exists(Path.Combine(here,"Villagers"))) here=Path.GetDirectoryName(here);
string folder=args.Length>0 && !args[0].StartsWith("--") ? args[0] : Path.Combine(here,"Villagers","assets","kinandcraft","config","villagermodules");
here??=Path.GetFullPath(Path.Combine(folder,"..","..","..","..",".."));
string game=Environment.GetEnvironmentVariable("VINTAGE_STORY") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Vintagestory");
// "fit" tries every building for level ground on every other ground too. It takes minutes, so it has to be named.
int random=int.Parse(Option("--random","400")), seed=int.Parse(Option("--seed","200"));
string only=Option("--only","");
var watch=Stopwatch.StartNew();
int failed=0;
string[] parts=Option("--do","").Split(',',StringSplitOptions.RemoveEmptyEntries);
string[] named="level land faces poor cross ways herds fields passages skies bare handmade wrong around looks variety chance sight builder growth rooms used chosen patterns moves leftout ramparts fit shops homes".Split(' ');
if (parts.Except(named).ToArray() is { Length: >0 } strange) { Console.WriteLine($"FAIL there is no part {string.Join(", ",strange)}. There are: {string.Join(' ',named)}"); return 1; } // #636. Else a spelling mistake passes.
bool Do(string part) => parts.Length==0 ? only=="" || part is "level" or "land" : parts.Contains(part);
void Say(bool ok,string what,IEnumerable<string> details=null)
{
    if (!ok) failed++;
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {what}");
    foreach (string d in (details ?? Array.Empty<string>()).Take(ok ? 0 : 400)) Console.WriteLine("     "+d);
}
var four=new ParallelOptions {MaxDegreeOfParallelism=int.Parse(Option("--threads","2"))}; // Game trials may run beside it.

Assembler.Floored|=!args.Contains("--homes"); // Those are for the builder of today.

// ---- The library itself
var shared=Shared.Read(File.ReadAllText(Path.Combine(folder,"shared.json")));
var blocks=new Blocks(game,Path.Combine(here,"Villagers","assets","kinandcraft"));
Builder.game=blocks.Names;
if (Option("--blocks",null) is { } pattern) { Console.WriteLine(string.Join(" ",blocks.Named(pattern))); return 0; } // Which blocks the game has, to write a style.
var problems=new List<string>();
var modules=new Dictionary<string,Module>();
foreach (string file in Directory.GetFiles(Path.Combine(folder,"modules"),"*.json",SearchOption.AllDirectories).Concat(Directory.GetFiles(Path.Combine(folder,"edgings"))).OrderBy(f=>f))
    try
    {
        string text=File.ReadAllText(file), name=Path.GetFileNameWithoutExtension(file);
        if (Edging.Is(text)) { shared.Edgings.Add(name,Edging.Read(name,"balcony",text,shared)); continue; }
        var m=Module.Read(file,shared); if (!modules.TryAdd(m.Name,m)) problems.Add($"two modules are called {m.Name}");
    }
    catch (Exception e) { problems.Add($"{Path.GetFileName(file)}: {e.Message}"); }
var every=Directory.GetFiles(Path.Combine(folder,"styles"),"*.json").OrderBy(f=>f).Select(f=>Style.Read(f,shared)).ToArray();
var styles=every.Where(s=>!s.Land && !s.Walls).ToArray(); // The others are only for a village that has nothing but the land (#302), and for walls (#540).
foreach (var m in modules.Values) foreach (string s in m.Styles) if (s!="all" && every.All(t=>t.Name!=s)) problems.Add($"{m.Name} suits the unknown style {s}");
// #540. The kits of walls: ramparts [--rings n] [--rehearse n] [--kit name] [--pictures file]
var kits=new List<Kit>();
if (Directory.Exists(Path.Combine(folder,"kits"))) foreach (string file in Directory.GetFiles(Path.Combine(folder,"kits"),"*.json").OrderBy(f=>f))
    try { kits.Add(Kit.Read(Path.GetFileNameWithoutExtension(file),File.ReadAllText(file),modules,shared)); }
    catch (Exception e) when (e is FormatException or KeyNotFoundException) { problems.Add($"{Path.GetFileName(file)}: {e.Message}"); }
if (problems.Count==0) foreach (var m in modules.Values.Where(m=>m.Styles.Any(s=>every.Any(t=>t.Walls && t.Name==s)) && kits.Count>0 && !kits.Any(k=>k.Pieces.Any(p=>p.M==m)))) problems.Add($"{m.Name} is in no kit of walls");
Say(problems.Count==0,$"{modules.Count+shared.Edgings.Count} modules in {modules.Values.Select(m=>m.Category).Concat(shared.Edgings.Values.Select(e=>e.Category)).Distinct().Count()} categories and {styles.Length} styles can be read",problems);
bool Suits(Module m,Style s) => s.Suits(m);

if (Option("--piece",null) is { } pieces) { foreach (string file in pieces.Split(';')) Ringworks.Piece(file); return 0; }

// #214. Which rooms a village would see in these buildings.
if (args.Contains("--rooms"))
{
    var made=PatternBook.Designs(File.ReadAllText(Path.Combine(folder,"patterns.json"))).Where(r=>r.Land==null && r.Name.Contains(only)).ToArray();
    if (Option("--hamlet",null) is { } hamlet) { Hamlet.Write(hamlet,made,new(shared,modules),styles,shared,blocks,new(File.ReadAllText(Path.Combine(folder,"..","villagerrooms.json")))); return failed; }
    Labels.Check(Say,File.ReadAllText(Path.Combine(folder,"..","villagerrooms.json")));
    Rooms.Dress=Option("--style","");
    Rooms.Only=Option("--just","").Split('|',StringSplitOptions.RemoveEmptyEntries);
    if (!args.Contains("labels")) Rooms.Check(Say,File.ReadAllText(Path.Combine(folder,"..","villagerrooms.json")),File.ReadAllText(Path.Combine(folder,"..","..","lang","en.json")),made,new(shared,modules),styles,shared,blocks,Fits);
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
var looks=new[] {"","corner","base","band","gable","upper","cellar","top","frame","beam","front","coping"};
// Every front of a style, and every word that can stand in the names of its blocks.
IEnumerable<Style> Kinds(Style s) => s.Fronts.Select(f=>s.With(Array.Empty<KeyValuePair<string,string>>(),f.Blocks,0)).Prepend(s).SelectMany(f=>s.Vary.SelectMany(v=>v.Value.Select(w=>f.With(new[] {KeyValuePair.Create(v.Key,w)},Array.Empty<KeyValuePair<string,string[]>>(),0))).Prepend(f));
foreach (var s in every.SelectMany(Kinds))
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
        if (Material.Fits("wall","planks-oak-ud") && role.Name is "wall" or "window" or "roof" or "ridge" or "door" or "bed" or "chest" &&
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
            var look=Option("--look",null)?.Split(':').Select(int.Parse).ToArray(); // village:number
            var b=new Assembler(shared,modules).Make(new("Your building",wish.Split(',',StringSplitOptions.TrimEntries),Option("--out","").Split(' ',StringSplitOptions.RemoveEmptyEntries),int.Parse(Option("--people","0")),Option("--trade",null),Around:Option("--around","").Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)),s,int.Parse(Option("--turn","0")),null,look==null ? null : Look.Of(s,look[0],look[1]));
            var c=Check.Of(b,shared,blocks);
            tried.Add((b,c));
            Say(c.Wrong.Length==0,$"{wish} in {s.Name}",c.Wrong);
            if (args.Contains("--levels") && (s==styles[0] || args.Contains("--all"))) Console.WriteLine(Export.Levels(b));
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
    Making.Chosen(every.Where(s=>s.Land).ToArray(),Say);
    return failed;
}
if (args.Contains("--shelters")) { Homes.Shelters(shared,modules,every,blocks,Say); return failed; }
// #689. --houses 3 --pictures file: so many houses in each style that people build from the land, to look at them.
if (args.Contains("--houses")) { Export.Pictures(Option("--pictures",null),shared,blocks,styles,modules,new Assembler(shared,modules),Homes.Shown(shared,modules,every.Where(s=>s.Land && s.Name.Contains(Option("--style",""))).ToArray(),blocks,int.Parse(Option("--houses","3")),four)); return failed; }
if (args.Contains("--small")) { Homes.Small(shared,modules,every,Say,four); return failed; }
if (args.Contains("--raze")) { Homes.Razed(shared,modules,every,Say,four); return failed; }
if (args.Contains("--crews")) { Homes.Crews(shared,modules,every,Say,int.Parse(Option("--crews","4")),four); return failed; }
if (args.Contains("--homes"))
{
    Homes.Shelters(shared,modules,every,blocks,Say);
    var homes=Homes.Try(shared,modules,every.Where(s=>!s.Flat || Material.Known("flatroof")).ToArray(),blocks,Say,Option("--homes","10"),four,File.ReadAllText(Path.Combine(folder,"..","villagerrooms.json")));
    if (Option("--pictures",null) is { } file) Export.Pictures(file,shared,blocks,styles,modules,new Assembler(shared,modules),homes.ToArray());
    return failed;
}

// ---- Two hundred people and one valley, for a small house in every style
if (args.Contains("--valley"))
{
    foreach (var (s,n) in styles.Select((s,n)=>(s,n)).Where(s=>only.Split("|").Any(o=>s.s.Name.Contains(o,StringComparison.OrdinalIgnoreCase))))
        if (new Architect(shared,modules,s,Material.Known,n,Builder.Can,new()).Think(Wish.Home(1+n%2)).FirstOrDefault() is { } idea) Homes.Valley(new[] {idea},(good,text,why)=>Say(good,$"{s.Name}: {text}",why),four);
    return failed;
}

// ---- Paths between the front doors
if (args.Contains("--paths"))
{
    var plans=new List<Plan>();
    foreach (int people in new[] {1,2,3,4}) plans.AddRange(new Architect(shared,modules,styles[people%styles.Length],Material.Known,people,Builder.Can,new()).Think(Wish.Home(people)).Take(2).Select(i=>i.Plan));
    if (Option("--real",null) is { } real) PathNets.Real(real,Say);
    else PathNets.Try(plans.ToArray(),Say,four,int.Parse(Option("--paths","12")),Option("--pictures",null));
    return failed;
}

if (args.Contains("--shapes")) { foreach (var r in RealLand.Read(Option("--shapes",null).Split(';'))) Console.WriteLine($"{r.Name}: {(r.Line==null ? r.Why : $"{r.Line.Line.Length}, {r.Line.Narrow.Count} narrow: {r.Shape()}")}"); return failed; }
if (args.Contains("--land")) { Ringworks.Lands(Option("--land",null)); return failed; }

if (args.Contains("--walls"))
{
    Ringworks.Keep=Option("--keep","");
    Ringworks.Try(Say,four,int.Parse(Option("--walls","12")),Option("--pictures",null),int.Parse(Option("--each","5")),int.Parse(Option("--dig","0")));
    return failed;
}

// ---- Buildings
var assembler=new Assembler(shared,modules);
var recipes=PatternBook.Designs(File.ReadAllText(Path.Combine(folder,"patterns.json")))
    .Where(r=>only.Split("|").Any(o=>r.Name.Contains(o,StringComparison.OrdinalIgnoreCase))).ToArray();
var bad=new ConcurrentBag<string>(); var good=new ConcurrentBag<(Building B,Check C,int Turn,bool Random)>(); var notes=new ConcurrentBag<string>();
// In every style as it is drawn, and turned the other three ways in one style each.
bool Fits(Recipe r,Style s) => (r.Style==null || r.Style==s.Name) && !(s.Flat && r.Parts.Any(p=>modules.TryGetValue(p.Split(' ')[0].Split('=')[1].TrimEnd('~'),out var m) && m.Loft));
var jobs=recipes.SelectMany((r,n)=>styles.Where(s=>Fits(r,s)).ToArray() is var fit && Array.IndexOf(args,"--one")>=0 ? fit.Skip(n%fit.Length).Take(1).Select(s=>(r,s,t:0)) :
    fit.SelectMany((s,i)=>Enumerable.Range(0,int.Parse(Option("--turns","4"))).Where(t=>t==0 || (i+n)%3==t-1).Select(t=>(r,s,t)))).ToArray();
if (Do("level") || Do("used") || Do("builder")) Parallel.ForEach(jobs.Where(j=>j.r.Land==null && (Do("level") || j.t==0)),four,job=>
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
if (Do("level")) Say(bad.IsEmpty,$"{jobs.Count(j=>j.r.Land==null)} buildings from {recipes.Count(r=>r.Land==null)} recipes, in {styles.Length} styles and four directions, pass the check",bad.OrderBy(b=>!b.Contains("turned 0")).ThenBy(b=>b));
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

if (Do("level"))
{
    var homes=good.Where(g=>g.Turn==0 && g.B.Style==styles[0] && g.B.Parts.Values.Any(p=>p.Role=="bed") && g.B.Modules.Count>1).ToArray(); var through=homes.Where(g=>Check.Past(g.B).Length>0).Select(g=>g.B.Name).OrderBy(n=>n).ToArray();
    Console.WriteLine($"NOTE in {through.Length} of {homes.Length} buildings with beds people walk through a bedroom to get to another room: {string.Join(", ",through)}");
}
foreach (string n in notes.Concat(good.SelectMany(g=>g.C.Notes)).GroupBy(n=>n).Select(g=>$"NOTE {g.Count()} times: {g.Key}")) Console.WriteLine(n);

// ---- On hills, in gullies and at cliffs
var lands=Land.Grounds.Where(l=>l!=Land.Plain && l.Name.Contains(Option("--land",""),StringComparison.OrdinalIgnoreCase)).ToArray();
var placed=new ConcurrentBag<(Building B,Check C)>();
if (Do("land") || Do("used"))
{
    // A recipe for a certain ground has to find a place there in every style and direction. The others may, or not.
    bad.Clear(); int made=0;
    Parallel.ForEach(jobs.Where(j=>j.r.Land!=null && (Do("land") || j.t==0)),four,job=>
    {
        string what=$"{job.r.Name}, {job.s.Name}, turned {job.t}, {job.r.Land}";
        try
        {
            if (Spot.Find(assembler,job.r,job.s,Waters.Of(job.r.Land).Turned(job.t),shared,blocks,new[] {job.t},out string why,24) is { } found) { System.Threading.Interlocked.Increment(ref made); good.Add((found.B,found.C,job.t,false)); if (job.t==0) placed.Add(found); }
            else bad.Add($"{what}: {why}");
        }
        catch (Exception e) when (e is Misfit or KeyNotFoundException or FormatException or InvalidOperationException) { bad.Add($"{what}: cannot be put together, {e.Message}"); }
    });
    Say(bad.IsEmpty,$"{made} buildings from {recipes.Count(r=>r.Land!=null)} recipes for uneven ground find a place there",bad.OrderBy(b=>!b.Contains("turned 0")).ThenBy(b=>b));
}
// ---- The same cliffs and slopes, but round, hollow, ragged and slanting: --do faces --face ragged (#568)
if (Do("faces"))
{
    bool Must(Recipe r) => r.Group=="workshop";
    var kinds=new RoomKinds(File.ReadAllText(Path.Combine(folder,"..","villagerrooms.json"))); var odd=new List<string>(); int known=0;
    foreach (var (b,c,turn) in Faces.Try(assembler,jobs,Must,Option("--face",""),shared,blocks,four,Say))
    {
        good.Add((b,c,turn,false));
        if (b.Group!="workshop") continue;
        known++; odd.AddRange(Rooms.Known(b,shared,blocks,kinds).Select(w=>$"{b.Name}, {b.Style.Name}, turned {turn}: {w}"));
    }
    Say(odd.Count==0,$"{known} workshops in cliffs and on slopes are found for what they were made for",odd);
}
// ---- Which workshops can be built today, and what is missing for the others: --do level,land,shops (#568)
if (parts.Contains("shops")) Shops.Told(good.Where(g=>g.Turn==0 && recipes.Any(r=>r.Name==g.B.Name && r.Group=="workshop")).Select(g=>g.B),b=>b.Land==Land.Plain ? "level ground" : b.Land.Name);
// ---- What people can make who own nothing but logs, grass, earth and loose stones: --do poor (#568)
if (Do("poor"))
    foreach (var (b,c,turn) in Hands.Try(assembler,recipes,every.Where(s=>s.Land).ToArray(),new RoomKinds(File.ReadAllText(Path.Combine(folder,"..","villagerrooms.json"))),shared,blocks,four,Say)) good.Add((b,c,turn,false));
if (Do("fit") || only!="" && lands.Length>0)
{

    var free=recipes.Where(r=>r.Land==null && r.Group is not ("outdoors" or "bridge" or "way")).ToArray(); var fit=new ConcurrentBag<(string Land,string Name,int Digs,int Fill)>(); var no=new ConcurrentBag<(string Land,string Why)>();
    Parallel.ForEach((from r in free.Select((r,i)=>(r,i)) from l in lands select (r.r,l,s:styles[r.i%styles.Length])),four,job=>
    {
        if (Spot.Find(assembler,job.r,job.s,job.l,shared,blocks,Enumerable.Range(0,4),out string why) is { } found) { fit.Add((job.l.Name,job.r.Name,found.B.Digs,found.B.Taken.Keys.Count(c=>c.Y<0))); if (only!="") placed.Add(found); }
        else no.Add((job.l.Name,$"{job.r.Name}: {why}"));
    });
    foreach (var l in lands) Console.WriteLine($"NOTE {l.Name}: {fit.Count(f=>f.Land==l.Name)} of {free.Length} buildings that were made for level ground find a place there, with {(fit.Any(f=>f.Land==l.Name) ? fit.Where(f=>f.Land==l.Name).Average(f=>f.Digs) : 0):0} blocks dug on average");
    if (args.Contains("--why")) foreach (var n in no.OrderBy(n=>n)) Console.WriteLine($"     {n.Land}: {n.Why}");
}

// ---- Bridges are walked over, and pieces of ways join. (#541)
if (Do("cross")) { var over=new Crossings(shared,blocks,modules); over.Check(recipes,styles,Fits,Say,four); if (only=="") over.Broken(styles.First(s=>s.Name=="timber-stone"),Say); }
if (Do("ways")) { var meet=new Meetings(shared,blocks,modules,styles.First(s=>s.Name=="timber-stone")); meet.Check(Say,four); meet.Broken(Say); }
// ---- Animals stay where they are kept. (#542)
if (Do("herds")) { var herds=new Herds(shared,blocks,modules); Console.WriteLine($"NOTE in the game: {herds.Told}"); herds.Check(recipes,styles,Fits,Say,four); if (only=="") herds.Broken(styles.First(s=>s.Name=="timber-stone"),Say); }
// ---- What is planted can grow. (#542)
if (Do("fields")) { var fields=new Fields(shared,blocks,modules); fields.Check(recipes,styles,Fits,Say,four); if (only=="") fields.Broken(styles.First(s=>s.Name=="timber-stone"),Say); }
// ---- Mazes, tunnels and secret rooms have a way in and a way out. (#569) Platforms in the sky. (#591) No bare walls. (#590)
if (Do("passages")) { var through=new Passages(shared,blocks,modules,styles.First(s=>s.Name=="timber-stone")); through.Check(recipes,styles,Fits,Say,four); if (only=="") through.Broken(Say); }
if (Do("skies")) { var skies=new Skies(shared,modules); skies.Check(recipes,styles,Fits,Say); if (only=="") skies.Broken(styles.First(s=>s.Name=="timber-stone"),Say); }
if (Do("bare")) Bare.Check(shared,blocks,modules,recipes,styles,Fits,Say,four,only=="");
// ---- What a camp could make by hand: how many modules of each kind, whoever builds them. The part poor is about whole buildings that say hand=yes. (#541)
if (Do("handmade")) Handmade.Count(shared,modules.Values.Where(m=>m.Category is "bridge" or "way" || m.Apart),args.Contains("--why"));

// ---- Wrong examples
if (Do("wrong"))
{
    var wrong=new Wrong(shared,blocks,styles[^1],modules,folder);
    wrong.Examples(); wrong.Grounds(); wrong.Levels(); wrong.Shops(); wrong.ByHand(every.First(s=>s.Land));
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

// ---- A veranda and a gallery around every house of the library, whatever its shape
if (Do("around"))
{
    bad.Clear(); int rings=0; var shapes=new ConcurrentDictionary<string,bool>(); var no=new ConcurrentBag<string>();
    var houses=recipes.Where(r=>r.Around==null && r.Group is not ("defence" or "outdoors" or "bridge" or "way")).Concat(modules.Values.Where(m=>m.Closed && m.Storey is "ground" or "any" && !m.Ports.Any(p=>p.Must) && m.Ports.Any(p=>p.Kind is "door" or "wide"))
        .Select(m=>new Recipe(m.Name,new[] {$"a={m.Name}"},new[] {$"a.{m.Ports.First(p=>p.Kind is "door" or "wide").Mark}"}))).ToArray();
    Parallel.ForEach(houses.Select((r,i)=>(r,i)),four,job=>
    {
        var those=styles.Where(s=>Fits(job.r,s)).ToArray(); if (those.Length==0) return;
        var s=those[job.i%those.Length]; Building plain;
        try { plain=assembler.Make(job.r,s); } catch (Misfit) { return; }
        var ids=job.r.Parts.Select(p=>p.Split('=')[0]).ToArray();
        var wishes=new List<string> {$"veranda {ids[Enumerable.Range(0,ids.Length).FirstOrDefault(i=>plain.Modules[i].Y==0 && plain.Modules[i].M.Closed)]} all"};
        for (int i=0;i<ids.Length;i++)
            if (plain.Modules[i].Y>0 && plain.Modules[i].M.Closed) foreach (var p in plain.Modules[i].M.Ports.Where(p=>p.Kind=="door" && !plain.Joins.Any(j=>j.A==i && j.From.Mark==p.Mark || j.B==i && j.To?.Mark==p.Mark)))
                foreach (string kind in new[] {"gallery","wide-gallery","covered-gallery"}) wishes.Add($"{kind} {ids[i]}.{p.Mark} all");
        foreach (string wish in wishes)
        {
            Building b; string what=$"{job.r.Name}, {s.Name}: {wish}";
            try { b=assembler.Make(job.r with {Around=new[] {wish}},s,job.i%4); } catch (Misfit e) { no.Add(e.Message); continue; }
            System.Threading.Interlocked.Increment(ref rings);
            if (Check.Of(b,shared,blocks).Wrong is { Length: >0 } w) bad.Add($"{what}: {string.Join("; ",w.Take(2))}");
            // The shape of the house: its cells from its own corner, so that the same plan counts once.
            var plan=b.Modules.Where(m=>m.Y==b.Edges[0].Y && !m.M.Yard).SelectMany(m=>m.M.Ground.Select(g=>(X:g.X+m.X,Z:g.Z+m.Z))).Distinct().ToArray();
            shapes[string.Join(' ',plan.Select(c=>(c.X-plan.Min(q=>q.X))*100+c.Z-plan.Min(q=>q.Z)).OrderBy(n=>n))]=true;
        }
    });
    Say(bad.IsEmpty,$"{rings} balconies and verandas all the way around {shapes.Count} shapes of houses pass the check. {no.Count} others have something in the way",bad.OrderBy(b=>b));
    foreach (var g in no.GroupBy(n=>System.Text.RegularExpressions.Regex.Replace(n,"^(.*?) (is in the way|does not go)","something $2")).OrderByDescending(g=>g.Count()).Take(6)) Console.WriteLine($"     {g.Count()} times: {g.Key}");
}

// ---- The same buildings, each with a look of its own: other materials, fronts, roofs and windows from a number
if (Do("looks"))
{
    // How the blocks of a house lie in a chest depends on its front. Somebody has read it for the plain style before, for a shelter.
    var mixed=styles.Where(s=>s.Lying.Count>0).SelectMany(s=>s.Fronts.Select(f=>(s,f,with:s.With(s.Any,f.Blocks,0)))).Where(x=>x.f.Blocks.Any(b=>
        x.with.Lying.GetValueOrDefault(b.Key,Array.Empty<string>()).Except(new Style {Any=x.s.Any,Blocks=x.f.Blocks}.Lying.GetValueOrDefault(b.Key,Array.Empty<string>())).Any())).Select(x=>$"{x.s.Name}, {x.f.Name}").ToArray();
    Say(mixed.Length==0,$"the builder looks for the blocks of the {styles.Sum(s=>s.Fronts.Length)} fronts, not for those of the plain style",mixed);
    bad.Clear(); int made=0; var seen=new ConcurrentBag<Look>(); int many=int.Parse(Option("--looks","3"));
    Parallel.ForEach(recipes.Where(r=>r.Land==null).SelectMany((r,n)=>styles.Where(s=>Fits(r,s)).SelectMany(s=>Enumerable.Range(0,many).Select(i=>(r,s,n:n*many+i)))),four,job=>
    {
        var look=Look.Of(job.s,seed,job.n); string what=$"{job.r.Name}, number {job.n}, {look.Told}";
        try
        {
            var b=assembler.Make(job.r,job.s,job.n%4,null,look);
            System.Threading.Interlocked.Increment(ref made); seen.Add(look);
            foreach (string w in Check.Of(b,shared,blocks).Wrong) bad.Add($"{what}: {w}");
        }
        catch (Misfit e) { bad.Add($"{what}: cannot be put together, {e.Message}"); }
    });
    Say(bad.IsEmpty,$"{made} buildings of the recipes, each with a look from its number, pass the check",bad.OrderBy(b=>b));
}

// ---- Whole villages of thirty buildings from their numbers, and how many of these are twins
if (Do("variety"))
{
    bad.Clear(); int villages=int.Parse(Option("--villages","16")); bool levels=args.Contains("--storeys"); // Builders make one level today, so homes with more have to be asked for.
    var all=new ConcurrentBag<(int Village,Style S,List<(Building B,Check C,string Told)> Houses,Variety V)>();
    Parallel.For(0,villages,four,v=>
    {
        var plan=new Variety(shared,blocks,assembler,modules.Values,recipes,styles[v%styles.Length],v,levels) {Odd=new()};
        all.Add((v,styles[v%styles.Length],plan.Village(Variety.Size),plan));
    });
    foreach (var v in all) if (v.Houses.Count<Variety.Size) bad.Add($"village {v.Village} in {v.S.Name} has only {v.Houses.Count} buildings");
    // The same numbers, the same houses.
    foreach (var v in all.Where(v=>v.Village<4)) for (int n=0;n<Variety.Size;n+=7)
    {
        var (one,two)=(v.V.Think(n),new Variety(shared,blocks,assembler,modules.Values,recipes,v.S,v.Village,levels).Think(n));
        if (one==null!=(two==null) || one!=null && (Rows(one.Value.B)!=Rows(two.Value.B) || one.Value.Told!=two.Value.Told)) bad.Add($"village {v.Village}, number {n} is not the same house every time");
    }
    Say(bad.IsEmpty,"the same numbers give the same house every time, and every village is complete",bad.OrderBy(b=>b));
    string Rows(Building b) => string.Join(";",b.Parts.Values.OrderBy(p=>p.At.X).ThenBy(p=>p.At.Y).ThenBy(p=>p.At.Z).Select(p=>$"{p.At.X} {p.At.Y} {p.At.Z} {p.Role} {p.Side} {p.Look}"));
    // A house turned, mirrored and in other blocks is a twin. The same rooms with one more, or in another place, are not.
    bad.Clear(); int found=0,apart=0; var eye=all.First().V; var pair=styles.Where(s=>!s.Flat).Take(2).ToArray();
    Recipe Mirrored(Recipe r) => r with {Parts=r.Parts.Select(p=>{ var w=p.Split(' '); w[0]=w[0].EndsWith('~') ? w[0].TrimEnd('~') : w[0]+"~"; return string.Join(" ",w); }).ToArray()};
    foreach (var r in recipes.Where(r=>r.Land==null && r.Style==null && r.Around==null && r.Group is "home" or "workshop" or "farm" && Fits(r,pair[0]) && Fits(r,pair[1])).Take(40))
    {
        var (one,two)=(assembler.Make(r,pair[0]),assembler.Make(Mirrored(r),pair[1],1+found%3));
        if (eye.Shape(one)!=eye.Shape(two) && eye.Alike(one,two)<.95) bad.Add($"{r.Name} turned and mirrored has another shape"); // An edge of a roof over a lower roof of the same house is the style.
        else if (Variety.Rooms(one)!=Variety.Rooms(two)) bad.Add($"{r.Name} turned and mirrored has other rooms"); else found++;
        if (r.Parts.Length<2) continue;
        try { var less=assembler.Make(r with {Parts=r.Parts[..^1],Out=r.Out.Where(o=>!o.StartsWith(r.Parts[^1].Split('=')[0]+".")).ToArray()},pair[0],whole:false); if (eye.Shape(one)==eye.Shape(less) || Variety.Rooms(one)==Variety.Rooms(less)) bad.Add($"{r.Name} counts as the twin of the same house without {r.Parts[^1]}"); else apart++; } catch (Misfit) { }
    }
    Say(bad.IsEmpty && found>0 && apart>0,$"{found} houses are found again after turning, mirroring and new blocks, and {apart} without their last room are not",bad.OrderBy(b=>b));
    bad.Clear();
    int twins=0,near=0,pairs=0;
    Parallel.ForEach(all,four,v=>
    {
        for (int i=0;i<v.Houses.Count;i++) for (int k=0;k<i;k++)
        {
            var (a,b)=(v.Houses[i].B,v.Houses[k].B); System.Threading.Interlocked.Increment(ref pairs);
            if (v.V.Shape(a)==v.V.Shape(b) || Variety.Rooms(a)==Variety.Rooms(b)) { System.Threading.Interlocked.Increment(ref twins); bad.Add($"twins in village {v.Village}: {string.Join(", ",a.Recipe)} and {string.Join(", ",b.Recipe)}"); }
            else if (v.V.Alike(a,b)>=.9) System.Threading.Interlocked.Increment(ref near);
        }
    });
    var houses=all.SelectMany(v=>v.Houses.Select(h=>(v.Village,h.B,Shape:v.V.Shape(h.B),Rooms:Variety.Rooms(h.B)))).ToArray();
    Say(bad.IsEmpty,$"{houses.Length} buildings in {villages} villages pass the check, and none is the twin of another one in its village",bad.OrderBy(b=>b));
    var homes=houses.Where(h=>h.B.Group=="thought").ToArray();
    Console.WriteLine($"NOTE {pairs} pairs within villages: {twins} twins, and {near} that are alike in nine of ten blocks. {all.Sum(v=>v.V.Again)} times the first idea stood there already. The most frequent main room of a village is in {all.Average(v=>v.Houses.GroupBy(h=>Variety.Main(h.B)).Max(g=>g.Count())):0.0} of its buildings");
    Console.WriteLine($"NOTE between the villages: {houses.Length-houses.Select(h=>h.Shape).Distinct().Count()} buildings have the shape of another one, {homes.Length-homes.Select(h=>h.Shape).Distinct().Count()} of them homes. {houses.Length-houses.Select(h=>h.Rooms).Distinct().Count()} have its rooms, {homes.Length-homes.Select(h=>h.Rooms).Distinct().Count()} of them homes");
    Console.WriteLine($"NOTE {homes.Length} homes, {homes.Count(h=>Variety.Tall(h.B))} on more than one level. {houses.SelectMany(h=>h.B.Modules.Select(m=>m.M.Name)).Distinct().Count()} of {modules.Count} modules are in them. Tried {all.Sum(v=>v.V.Tried)} times, and only the check refused {all.Sum(v=>v.V.Refused)}");
    if (args.Contains("--why")) foreach (var g in all.SelectMany(v=>v.V.Odd).GroupBy(o=>System.Text.RegularExpressions.Regex.Replace(o[(o.IndexOf(": ")+2)..],@"-?[0-9]+(,-?[0-9]+)*","#")).OrderByDescending(g=>g.Count()).Take(25)) Console.WriteLine($"     {g.Count()} x {g.Key}  <- {g.First()}");
    if (Option("--village",null) is { } picture) Export.Pictures(picture[(picture.IndexOf(':')+1)..],shared,blocks,styles,modules,assembler,all.First(v=>v.Village==int.Parse(picture.Split(':')[0])).Houses.Select(h=>(h.B,h.C)).ToArray());
}


// ---- Buildings by chance
var used=good.SelectMany(g=>g.B.Modules.Select(m=>m.M.Name).Concat(g.B.Edges.Select(e=>e.E.Name))).ToHashSet();
if (random>0 && Do("chance"))
{
    bad.Clear(); int made=0, no=0; var sizes=new ConcurrentBag<int>();
    Parallel.For(0,random,four,n=>
    {
        var dice=new Random(seed*100000+n);
        var s=styles[n%styles.Length];
        var chance=new Chance(modules.Values.Where(m=>Suits(m,s) && !m.Yard && m.Category is not ("defence" or "outdoors" or "hillside" or "gully" or "bridge" or "way")),assembler,s,dice);
        if (chance.Next(n,dice.Next(2,8)) is not { } r) { System.Threading.Interlocked.Add(ref no,chance.Refused); return; }
        int turn=dice.Next(4);
        string what=$"{r.Name}, {s.Name}, turned {turn}: {string.Join(", ",r.Parts)}, out {string.Join(' ',r.Out)}{(r.Around==null ? "" : ", around "+r.Around[0])}";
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

// What the builder does not know yet. Floors wait for a builder who knows them, and nobody misses them before that.
string[] Learn(Building b) => Builder.Learn(b).Where(r=>r is not ("woodfloor" or "stonefloor")).ToArray();

// ---- Does a builder see the same to every side?
if (Do("sight")) Builder.Sight(Say);

// ---- Can the builder of today put it up?
if (Do("builder"))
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

    // Today's builder needs solid ground below, so bridges are not in here, and something above it to begin with. (#541)
    var dry=good.Where(g=>!g.B.Modules.Any(m=>m.M.Spans) && g.B.Parts.Keys.Any(c=>c.Y>=0)).ToArray(); var whole=dry.Where(g=>!g.Random).ToArray();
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

    // An arm ends about six blocks above the feet. What stands in the middle of a flat roof is lower, but nobody gets close to it.
    bool High(string why,Style s) => int.Parse(why.Split(',')[^2])>=(s.Flat ? 4 : 5);
    Parallel.ForEach(dry.Where(g=>Learn(g.B).Length==0 && g.B.Digs==0),four,g=>
    {
        if (Builder.Build(g.B,shared,false) is { } why) { if (High(why,g.B.Style)) high[g.B.Name]=true; (High(why,g.B.Style) ? tall : g.Random ? other : bad).Add($"{g.B.Name} in {g.B.Style.Name}, turned {g.Turn}: {why}  <- {string.Join(", ",g.B.Recipe)}"); }
        else System.Threading.Interlocked.Increment(ref today);
    });
    Say(bad.IsEmpty,$"the builder of today can finish {today} of {today+tall.Count+other.Count+bad.Count} buildings that need only parts it knows. {tall.Count} are too high without a ladder, and {other.Count} that chance made need another order of work",bad.OrderBy(b=>b.Length));
    // With stand-ins for what the builder cannot place yet, whether arms and ladders would do.
    Parallel.ForEach(whole.Where(g=>g.Turn==0),four,g=>
    {
        if (Learn(g.B).Length==0 && g.B.Digs==0) return;
        System.Threading.Interlocked.Increment(ref later);
        if (Builder.Build(g.B,shared,true) is { } why) { if (High(why,g.B.Style)) { System.Threading.Interlocked.Increment(ref ladder); high[g.B.Name]=true; } else stuck.Add($"{g.B.Name} in {g.B.Style.Name}: {why}"); } else System.Threading.Interlocked.Increment(ref homes);
    });
    Console.WriteLine($"NOTE with every part known, today's way of building would finish {homes} of {later} other recipes above the ground. {ladder} need a ladder, and {stuck.Count} another order of work");
    foreach (string s in stuck.OrderBy(s=>s)) Console.WriteLine("     "+s);

    // What is missing for each recipe. A new thing to put into a room counts as furniture, whatever it is.
    var each=whole.Where(g=>g.Turn==0).OrderBy(g=>g.B.Style.Name!="timber-stone").DistinctBy(g=>g.B.Name).ToArray();
    var one=each.Select(g=>(g.B.Name,Needs:Learn(g.B).Select(r=>shared.Roles[r].Structure || shared.Roles[r].Fill is "door" or "gate" or "fence" or "low" or "water" ? r : "furniture")
        .Concat(g.B.Digs>0 ? new[] {"dig"} : Array.Empty<string>()).Concat(high.ContainsKey(g.B.Name) ? new[] {"ladder"} : Array.Empty<string>()).ToHashSet())).ToArray();
    var ready=one.Where(o=>o.Needs.Count==0).Select(o=>o.Name).OrderBy(n=>n).ToArray();
    Console.WriteLine($"NOTE {ready.Length} of {one.Length} recipes can be built today: {string.Join(", ",ready)}");
    Console.WriteLine($"NOTE to learn, by how many recipes need it: {string.Join(", ",one.SelectMany(o=>o.Needs).GroupBy(r=>r).OrderByDescending(r=>r.Count()).Select(r=>$"{r.Key} {r.Count()}"))}");
    Console.WriteLine($"NOTE new furniture, by how many recipes need it: {string.Join(", ",each.SelectMany(g=>Learn(g.B)).Where(r=>!one.Any(o=>o.Needs.Contains(r))).GroupBy(r=>r).OrderByDescending(r=>r.Count()).Select(r=>$"{r.Key} {r.Count()}"))}");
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
if (Do("growth"))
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
    Parallel.ForEach(cases.OrderBy(_=>dice.Next()).Take(random==0 ? 60 : 200),four,c=>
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
if (Do("rooms"))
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
            if (Fit.Furnish(file,m,trade,r,styles.Where(s=>Fits(r,s)).ToArray(),shared,blocks,modules,new Random(seed),out int tries)!=null) found[trade]=tries;
        });
        foreach (string trade in m.Trades) if (found.ContainsKey(trade)) fits++; else problems.Add($"no {trade} fits into {m.Name}");
        if (found.Keys.Except(m.Trades).ToArray() is { Length: >0 } more) Console.WriteLine($"NOTE {m.Name} has room for {string.Join(", ",more.OrderBy(t=>t))} too");
    }
    Say(problems.Count==0,$"{modules.Values.Count(m=>m.Bare)} empty rooms are big enough for the {fits} trades that they name",problems);
}
// ---- Walls around whole villages (#540)
if (Do("ramparts"))
{
    var walls=kits.Where(k=>k.Name.Contains(Option("--kit",""))).ToArray();
    var real=(Option("--real",null)?.Split(';').SelectMany(f=>Directory.Exists(f) ? Directory.GetFiles(f,"*.json") : new[] {f}) is { } files ? RealLand.Read(files).ToArray() : null); // Saved communities.
    if (Option("--ring",null) is { } ring) { foreach (var k in walls) Rings.Tell(k,shared,real?.FirstOrDefault(l=>l.Line!=null && l.Name.StartsWith(ring)) is { } l ? Rings.Real(l) : Rings.Think(ring.Split(':')[0],int.Parse(ring.Split(':')[1])),Option("--at",null)); return 0; } // brook:0 and 1,2,3
    if (real!=null && args.Contains("--fine")) { Rings.Fine(Say,walls,every,shared,four,real); Console.WriteLine($"{(failed==0 ? "PASS" : "FAIL")} {watch.Elapsed.TotalSeconds:0} s"); return failed; }
    if (real!=null) { Rings.OnLand(Say,walls,every,shared,blocks,four,real,!args.Contains("--quick"),Option("--pictures",null)); Console.WriteLine($"{(failed==0 ? "PASS" : "FAIL")} {watch.Elapsed.TotalSeconds:0} s"); return failed; }
    Rings.Try(Say,walls,every,shared,blocks,four,int.Parse(Option("--rings","24")),int.Parse(Option("--rehearse","3")),parts.Contains("ramparts") ? Option("--pictures",null) : null);
    int refused=0; var let=new List<string>(); // What has to be refused.
    foreach (var k in walls) { var wrong=new WrongWalls(shared,every.First(s=>s.Name==k.Style),k,modules,folder); wrong.Examples(); refused+=wrong.Count; let.AddRange(wrong.Bad); }
    Say(let.Count==0,$"{refused} wrong walls, lines and kits are refused for the right reason",let);
    if (parts.Contains("ramparts") && parts.Length==1) { Console.WriteLine($"{(failed==0 ? "PASS" : "FAIL")} {watch.Elapsed.TotalSeconds:0} s"); return failed; }
}

string[] unused=modules.Keys.Concat(shared.Edgings.Keys).Except(used).Except(kits.SelectMany(k=>k.Pieces).Select(p=>p.M.Name)) // Rings.Try looks at those.
    // Shelters of the camps come from no recipe. Homes.Shelters looks at each of them. (#326)
    .Where(name=>!(modules.TryGetValue(name,out var m) && m.Shelter && m.Styles.Any() && m.Styles.All(s=>every.Any(t=>t.Land && t.Name==s)))).ToArray();
if (Do("used")) Say(unused.Length==0,$"every module is in a building of the recipes that passes",unused);

var book=new PatternBook(File.ReadAllText(Path.Combine(folder,"patterns.json")),shared,modules);
if (parts.Contains("patterns")) Patterns.Told(book,every,four,Say);
if (parts.Contains("leftout")) LeftOut.Told(shared,modules,every,int.Parse(Option("--tastes","3")),four,Say);
if (parts.Contains("moves")) Moves.Told(File.ReadAllText(Path.Combine(folder,"patterns.json")),shared,modules,every,blocks,four,Say);
if (parts.Contains("chosen")) Picked.Told(shared,modules,every,kits.SelectMany(k=>k.Pieces).Select(p=>p.M.Name).Distinct(),int.Parse(Option("--tastes","24")),book,four,Say);

if (Option("--pictures",null) is { } pictures)
    Export.Pictures(pictures,shared,blocks,styles,modules,assembler,good.Where(g=>g.Turn==0).Select(g=>(g.B,g.C)).Concat(only=="" ? Array.Empty<(Building,Check)>() : placed.Where(p=>recipes.Any(r=>r.Name==p.B.Name && r.Land==null)).Select(p=>{ p.B.Name+=" on "+p.B.Land.Name; return p; })).OrderBy(g=>Array.FindIndex(recipes,r=>g.B.Name.StartsWith(r.Name))).ToArray());
Console.WriteLine($"{(failed==0 ? "PASS" : "FAIL")} {watch.Elapsed.TotalSeconds:0} s");
return failed;
