using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #215 and #216. Looks at a finished building in the way that a village does, and says which rooms it finds.
    internal static class Rooms
    {
        internal static View Look(Building b,Shared shared,Blocks blocks,RoomKinds kinds,Func<Cell,bool> gone=null)
        {
            Role R(Put p) => shared.Roles[p.Role];
            Put P(Cell c) => gone?.Invoke(c)!=true && b.Taken.TryGetValue(c,out var p) ? p : null;
            string Code(Put p) => b.Style.Choices(R(p),p.Side,p.Look).FirstOrDefault();
            var tops=b.Taken.Where(t=>gone?.Invoke(t.Key)!=true && R(t.Value).Structure).GroupBy(t=>(t.Key.X,t.Key.Z)).ToDictionary(t=>t.Key,t=>t.Max(c=>c.Key.Y));
            var dark=b.Taken.Where(t=>gone?.Invoke(t.Key)!=true && R(t.Value).Structure && !R(t.Value).Light).GroupBy(t=>(t.Key.X,t.Key.Z)).ToDictionary(t=>t.Key,t=>t.Max(c=>c.Key.Y));
            bool Under(Dictionary<(int,int),int> over,Cell c) => c.Y<(over.TryGetValue((c.X,c.Z),out int top) ? top : -1) || c.Y<0 && (!b.Dug.Contains(c) || Enumerable.Range(c.Y+1,-1-c.Y).Any(y=>b.Natural(c with {Y=y})));
            bool Hill(Cell c) => b.Land!=Land.Plain && Enumerable.Range(c.Y+1,40).Any(y=>b.Natural(c with {Y=y})); // #568. A room in the mountain has rock above it.
            return new(c=>P(c) is not { } p ? b.Natural(c) ? Stuff.Wall : Stuff.Air : R(p).Fill switch
                {
                    "door" => Stuff.Door, "gate" => Stuff.Gate, "fence" => Stuff.Fence, "stairs" => Stuff.Stairs, "open" => Stuff.Air, "thing" => p.Role=="ladder" ? Stuff.Ladder : p.Role=="axle" ? Stuff.Wall : Stuff.Thing,
                    "solid" when p.Role is "hay" => Stuff.Thing, _ => Stuff.Wall
                },
                c=>!Under(tops,c) && !Hill(c),c=>!Under(dark,c) && !Hill(c),
                c=>P(c) is { } p ? Code(p) is { } code && new[] {"cobble","stone","brick","soil","rock","slate","daub"}.Any(code.Contains) : c.Y<0 && !b.Dug.Contains(c),
                c=>P(c) is { } p && (p.At==c || p.Role is not ("bed" or "stand")) ? kinds.Name(Code(p)) : null);
        }

        // #568. A workshop in a cliff or on a slope is found for what it is, like one on level ground.
        internal static IEnumerable<string> Known(Building b,Shared shared,Blocks blocks,RoomKinds kinds)
        {
            var found=Find(b,Look(b,shared,blocks,kinds),kinds);
            return Compare(b,found,kinds).Concat(found.Any(f=>f.Gaps.Count>0) ? new[] {$"a hole in a closed building: {string.Join(" ",found.Select(f=>Told(f,kinds)))}"} : Array.Empty<string>());
        }
        internal static List<BuildingShape> Find(Building b,View view,RoomKinds kinds) => new RoomFinder(view).Find(
            b.Parts.Values.Where(p=>p.Role is "door" or "gate" or "biggate").Select(p=>p.At).Where(d=>view.At(d) is Stuff.Door or Stuff.Gate),b.Parts.Values.Where(p=>kinds.Place(view.Name(p.At))).Select(p=>p.At));

        internal static string Told(BuildingShape b,RoomKinds kinds) => string.Join(" + ",b.Rooms.Select((r,n)=>$"{string.Join("/",kinds.Of(b,n).DefaultIfEmpty("?"))} [{r.Cover} {r.Floor.Count} floor, {b.Doors(n)} doors, y {r.Floor.Min(f=>f.Y)}: {string.Join(" ",r.Things.GroupBy(t=>t.Name).Select(t=>$"{t.Count()} {t.Key}"))}]"))
            +(b.Gaps.Count>0 ? " GAPS "+string.Join(", ",b.Gaps.Select(g=>$"{g.What} {g.At.X},{g.At.Y},{g.At.Z}")) : "");

        // What a person would call the rooms of each module. The first name on the left of a line is never more right than the second.
        static readonly Dictionary<string,string[]> meant=new()
        {
            ["cottage"]=new[] {"privatebedroom","home"}, ["loft-house"]=new[] {"home","sharedbedroom","couplesbedroom"}, ["entry-hall"]=new[] {"hallway","entrancehall"},
            ["stair-hall"]=new[] {"hallway","entrancehall","landing"}, ["landing"]=new[] {"hallway"}, ["twin-bedroom"]=new[] {"couplesbedroom","sharedbedroom"}, ["couple-bedroom"]=new[] {"couplesbedroom"},
            ["master-bedroom"]=new[] {"couplesbedroom"}, ["childrens-room"]=new[] {"sharedbedroom"}, ["attic-bedroom"]=new[] {"sharedbedroom"}, ["bunk-hall"]=new[] {"bunkhouse"},
            ["bunk-room"]=new[] {"bunkhouse"}, ["storm-shelter"]=new[] {"sharedbedroom"}, ["hearth-room"]=new[] {"livingroom"}, ["parlour"]=new[] {"livingroom"}, ["back-kitchen"]=new[] {"kitchen"},
            ["farm-kitchen"]=new[] {"kitchen"}, ["long-table"]=new[] {"diningroom"}, ["mezzanine-hall"]=new[] {"diningroom","sharedbedroom"}, ["great-hall"]=new[] {"greathall","kitchen","diningroom"},
            ["taproom"]=new[] {"tavern"}, ["school"]=new[] {"diningroom"}, ["shrine"]=new[] {"chapel"}, ["pantry"]=new[] {"cellar","storeroom"}, ["cellar-way"]=new[] {"cellar","storeroom"},
            ["small-store"]=new[] {"cellar","storeroom"}, ["cold-cellar"]=new[] {"cellar","landing"}, ["barrel-cellar"]=new[] {"barrelroom"}, ["storehouse"]=new[] {"storeroom","cellar"},
            ["granary"]=new[] {"storeroom"}, ["attic-store"]=new[] {"storeroom"}, ["weaving-room"]=new[] {"storeroom"}, ["smithy"]=new[] {"smithy"}, ["bakery"]=new[] {"bakery"}, ["pottery"]=new[] {"pottery"},
            ["glassworks"]=new[] {"glassworks"}, ["mill-room"]=new[] {"mill"}, ["carpenters-shop"]=new[] {"carpentersshop"}, ["barn"]=new[] {"stable","empty","hallway"}, ["side-aisle"]=new[] {"stable"},
            ["animal-pen"]=new[] {"animalpen"}, ["hen-yard"]=new[] {"animalpen"}, ["henhouse"]=new[] {"henhouse"}, ["greenhouse"]=new[] {"greenhouse"}, ["kitchen-garden"]=new[] {"garden"},
            ["herb-garden"]=new[] {"garden"}, ["bee-garden"]=new[] {"beeyard"}, ["market-stall"]=new[] {"shop"}, ["empty-small"]=new[] {"empty"}, ["empty-room"]=new[] {"empty"},
            ["empty-long"]=new[] {"empty","hallway"}, ["empty-l"]=new[] {"empty"}, ["empty-hall"]=new[] {"empty"}, ["empty-workshop"]=new[] {"empty"}, ["empty-attic"]=new[] {"empty","hallway"},
            ["hip-attic"]=new[] {"privatebedroom"}, ["bridge-walk"]=new[] {"walk","balcony"}, ["cloister-corner"]=new[] {"walk","yard","hallway"}, ["cloister-walk"]=new[] {"walk","yard"},
            ["closed-bridge"]=new[] {"hallway"}, ["covered-walk"]=new[] {"walk"}, ["covered-corner"]=new[] {"walk"}, ["woodcutters-shed"]=new[] {"veranda"}, ["alcove-room"]=new[] {"sharedbedroom"}, ["bedroom-wing"]=new[] {"couplesbedroom","hallway"},
            ["dormitory"]=new[] {"bunkhouse"}, ["elders-suite"]=new[] {"couplesbedroom","study"}, ["family-bedroom"]=new[] {"sharedbedroom"}, ["guest-room"]=new[] {"privatebedroom"},
            ["jettied-chamber"]=new[] {"sharedbedroom"}, ["study-bedroom"]=new[] {"privatebedroom"}, ["cellar-lobby"]=new[] {"entrancehall"}, ["cellar-passage"]=new[] {"hallway"},
            ["cellar-smithy"]=new[] {"smithy"}, ["deep-cellar"]=new[] {"cellar","landing"}, ["half-cellar"]=new[] {"storeroom","cellar"}, ["vaulted-cellar"]=new[] {"cellar"}, ["bath-house"]=new[] {"kitchen"},
            ["chapel"]=new[] {"chapel"}, ["dais-hall"]=new[] {"livingroom"}, ["infirmary"]=new[] {"home"}, ["market-hall"]=new[] {"shop"}, ["round-hall"]=new[] {"moothall"}, ["sunken-hall"]=new[] {"moothall"},
            ["refectory"]=new[] {"diningroom"}, ["upper-hall"]=new[] {"diningroom"}, ["window-table"]=new[] {"livingroom"}, ["cider-house"]=new[] {"presshouse"}, ["cow-house"]=new[] {"stable"},
            ["dovecote"]=new[] {"henhouse"}, ["great-barn"]=new[] {"storeroom"}, ["sheep-shelter"]=new[] {"stable"}, ["stable"]=new[] {"stable"}, ["antechamber"]=new[] {"entrancehall"},
            ["bedroom-lobby"]=new[] {"hallway"}, ["branching-hallway"]=new[] {"lobby"}, ["corner-hallway"]=new[] {"lobby"}, ["cross-passage"]=new[] {"entrancehall"}, ["crossing-hallways"]=new[] {"lobby"},
            ["fire-passage"]=new[] {"entrancehall"}, ["galleried-hall"]=new[] {"entrancehall","landing"}, ["garden-hallway"]=new[] {"entrancehall"}, ["gate-passage"]=new[] {"entrancehall"},
            ["grand-stairs"]=new[] {"entrancehall","landing"}, ["larder-passage"]=new[] {"storeroom"}, ["link-passage"]=new[] {"hallway"}, ["long-hallway"]=new[] {"entrancehall","hallway"},
            ["mudroom"]=new[] {"entrancehall"}, ["screens-passage"]=new[] {"entrancehall","storeroom","barrelroom","cellar"}, ["short-hallway"]=new[] {"hallway"}, ["sitting-hallway"]=new[] {"entrancehall","lobby"},
            ["wind-porch"]=new[] {"entrancehall"}, ["dairy"]=new[] {"dairy"}, ["great-kitchen"]=new[] {"kitchen"}, ["open-kitchen"]=new[] {"livingroom"}, ["raised-pantry"]=new[] {"storeroom","landing"},
            ["summer-kitchen"]=new[] {"kitchen"}, ["family-house"]=new[] {"sharedbedroom","kitchen"}, ["hall-house"]=new[] {"storeroom","kitchen","sharedbedroom"}, ["inglenook"]=new[] {"livingroom"},
            ["l-cottage"]=new[] {"home"}, ["library"]=new[] {"library"}, ["longhouse"]=new[] {"entrancehall","stable","home"}, ["narrow-cottage"]=new[] {"home"}, ["raised-floor-house"]=new[] {"home"},
            ["round-house"]=new[] {"home"}, ["split-house"]=new[] {"storeroom","kitchen","sharedbedroom"}, ["square-cottage"]=new[] {"home"}, ["sunken-hearth"]=new[] {"kitchen"},
            ["winter-garden"]=new[] {"livingroom"}, ["narrow-house"]=new[] {"kitchen","sharedbedroom"}, ["tower-house"]=new[] {"storeroom","kitchen","sharedbedroom"},
            ["two-by-two"]=new[] {"sharedbedroom","entrancehall","landing","kitchen"}, ["court"]=new[] {"yard"}, ["corner-stair"]=new[] {"livingroom","landing"}, ["split-stair"]=new[] {"landing","entrancehall"},
            ["turning-stair"]=new[] {"entrancehall","landing"}, ["upper-stairs"]=new[] {"landing"}, ["apple-store"]=new[] {"storeroom"}, ["cross-store"]=new[] {"storeroom"}, ["hayloft"]=new[] {"storeroom"},
            ["smokehouse"]=new[] {"kitchen"}, ["tool-shed"]=new[] {"storeroom"}, ["warehouse"]=new[] {"storeroom"}, ["bakers-shop"]=new[] {"bakery"}, ["dye-house"]=new[] {"kitchen"},
            ["furnace-hall"]=new[] {"glassworks"}, ["hand-mill"]=new[] {"mill"}, ["kiln-shed"]=new[] {"pottery"}, ["loom-gallery"]=new[] {"livingroom"}, ["loom-pit"]=new[] {"diningroom"},
            ["mill-tower"]=new[] {"storeroom","mill"}, ["oven-house"]=new[] {"bakery"}, ["potters-studio"]=new[] {"storeroom"}, ["shop-front"]=new[] {"shop"}, ["shop-house"]=new[] {"storeroom","sharedbedroom"},
            ["sunken-smithy"]=new[] {"smithy","landing","entrancehall","cellar"}, ["tailors-room"]=new[] {"livingroom"}, ["tannery"]=new[] {"carpentersshop"}, ["wheelwright"]=new[] {"carpentersshop"},
            ["log-smithy"]=new[] {"smithy"}, ["forge-wing"]=new[] {"smithy"}, ["shoeing-smithy"]=new[] {"smithy"}, ["brook-smithy"]=new[] {"smithy"}, ["cliff-smithy"]=new[] {"smithy"}, ["gabled-rock-smithy"]=new[] {"smithy"},
            ["bank-smithy"]=new[] {"smithy"}, ["coal-loft-smithy"]=new[] {"smithy","entrancehall"}, ["bread-wing"]=new[] {"bakery"}, ["village-oven"]=new[] {"bakery"}, ["cave-bakery"]=new[] {"bakery"}, ["rock-oven"]=new[] {"bakery"},
            ["split-bakery"]=new[] {"bakery","hallway"}, ["bakers-shade"]=new[] {"shop"}, ["kiln-gallery"]=new[] {"storeroom"}, ["potters-court"]=new[] {"storeroom","pottery"}, ["sunken-pottery"]=new[] {"storeroom","landing","entrancehall"},
            ["cliff-pottery"]=new[] {"pottery"}, ["glass-gallery"]=new[] {"glassworks"}, ["rock-glassworks"]=new[] {"glassworks"}, ["slope-glasshouse"]=new[] {"glassworks","entrancehall"},
            ["camp-forge"]=new[] {"smithy"}, ["open-forge"]=new[] {"smithy"}, ["ledge-forge"]=new[] {"smithy"}, ["round-forge"]=new[] {"smithy"}, ["forge-porch"]=new[] {"smithy"}, ["camp-oven"]=new[] {"bakery"}, ["oven-porch"]=new[] {"bakery"},
            ["forest-glasshouse"]=new[] {"glassworks"}, ["turners-hut"]=new[] {"carpentersshop"}, ["timber-rack"]=new[] {"veranda"}, ["cook-hall"]=new[] {"kitchen"}, ["long-hearth"]=new[] {"kitchen"}, ["quern-hut"]=new[] {"mill"},
            ["quern-row"]=new[] {"mill"}, ["butchers-stall"]=new[] {"storeroom"}, ["smoke-hut"]=new[] {"kitchen"}, ["rope-house"]=new[] {"storeroom"}, ["weavers-porch"]=new[] {"storeroom"}, ["tailors-booth"]=new[] {"storeroom"},
            ["kiln-porch"]=new[] {"storeroom","pottery"}, ["tan-shed"]=new[] {"tannery"}, ["tan-yard"]=new[] {"yard"}, ["tan-deck"]=new[] {"yard"}, ["guard-hut"]=new[] {"guardroom"}, ["armoury"]=new[] {"armoury"},
            ["fish-kitchen"]=new[] {"kitchen","storeroom"}, ["fish-deck"]=new[] {"yard"}, ["windmill"]=new[] {"mill"}, ["butchers-shop"]=new[] {"kitchen","shop"}, ["hemp-loft"]=new[] {"storeroom"}, ["rope-gallery"]=new[] {"storeroom"},
            ["smoke-bank"]=new[] {"kitchen","storeroom","cellar"}, ["loom-bank"]=new[] {"storeroom"}, ["guard-bank"]=new[] {"armoury","guardroom"}
        };
        static Rooms() { foreach (var (name,kinds) in FarmRooms.Meant.Concat(RareRooms.Meant).Concat(LaterRooms.Meant)) meant.Add(name,kinds); }
        // Found by their doors, or by what stands in them.
        static bool Expected(Module m) => meant.ContainsKey(m.Name);

        // Yards of a farm are open on purpose, also those with a store or a dovecote in them.
        // With --just "Belfry|Cottage" just the buildings with these words in their name are looked at.
        internal static string[] Only=Array.Empty<string>();
        internal static string Dress=""; // With --style, only in this one.
        static bool Outside(Building b) => b.Modules.All(m=>m.M.Yard && m.M.Farm || RareRooms.Open.Contains(m.M.Name));

        static IEnumerable<string> Compare(Building b,List<BuildingShape> found,RoomKinds kinds)
        {
            var seen=new HashSet<int>(); // A tunnel goes on into the next piece where there is no door between them, so nobody asks for each piece.
            foreach (var shape in found)
                for (int n=0;n<shape.Rooms.Count;n++)
                {
                    var room=shape.Rooms[n];
                    int In(int m) => room.Floor.Count(f=>b.Modules[m].Over(f.X,f.Z) && f.Y>=b.Modules[m].Y-1 && f.Y<b.Modules[m].Ceiling+3);
                    int of=Enumerable.Range(0,b.Modules.Count).OrderByDescending(In).ThenByDescending(m=>b.Modules[m].Y).First();
                    var module=b.Modules[of].M;
                    if (module.Category=="defence") continue;
                    if (room.Cover!=Cover.Closed && (In(of)==0 || room.Floor.All(c=>c.Y>=b.Modules[of].Ceiling))) // Beside or on top of the rooms: a balcony, or a veranda on the ground.
                    {
                        if (kinds.Of(shape,n).FirstOrDefault() is not ("balcony" or "veranda" or "walk" or "yard") and var name) yield return $"what lies around {module.Name} is taken for {name ?? "nothing"}: {Told(shape,kinds)}";
                        continue;
                    }
                    if (room.Cover!=Cover.Closed) seen.UnionWith(Enumerable.Range(0,b.Modules.Count).Where(m=>In(m)>0)); // A court with the walk around it is one yard.
                    else if (module.Category!="tunnel" && In(of)<room.Floor.Count*.8) yield return $"a room of {room.Floor.Count} is only for {In(of)} in the {module.Name}: {Told(shape,kinds)}";
                    seen.Add(of);
                    string main=kinds.Of(shape,n).FirstOrDefault();
                    if (!meant.TryGetValue(module.Name,out var names)) { if (main!=null) yield return $"{module.Name} is no room, but it was found as {main}"; }
                    else if (!names.Contains(main)) yield return $"{module.Name} is taken for {main ?? "nothing"}: {Told(shape,kinds)}";
                }
            for (int m=0;m<b.Modules.Count;m++) if (!seen.Contains(m) && Expected(b.Modules[m].M) && b.Modules[m].M.Category!="tunnel") yield return $"{b.Modules[m].M.Name} was not found, only {string.Join(" / ",found.Select(f=>Told(f,kinds)))}";
        }

        static string Sum(List<BuildingShape> found,RoomKinds kinds) => string.Join(" | ",found.Select(b=>string.Join(" + ",b.Rooms.Select((r,n)=>$"{kinds.Of(b,n).FirstOrDefault()} {r.Floor.Count} {b.Doors(n)}").OrderBy(r=>r))+$" in {b.Rooms.Count}, {b.Gaps.Count} gaps").OrderBy(b=>b));

        internal static void Check(Action<bool,string,IEnumerable<string>> say,string json,string lang,Recipe[] recipes,Assembler maker,Style[] styles,Shared shared,Blocks blocks,Func<Recipe,Style,bool> fits)
        {
            var kinds=new RoomKinds(json); var bad=new List<string>();
            foreach (var (name,codes) in kinds.Things) foreach (string code in codes) if (!blocks.Any(c=>kinds.Name(c)==name && Fits(c,code))) bad.Add($"no block of the game is {code}, so nothing is a {name}");
            say(bad.Count==0,$"{kinds.Things.Count} kinds of things are blocks that the game has",bad); bad.Clear();

            // #221. The handbook has words for everything.
            var words=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string>>(lang);
            string guide=RoomGuide.Text(kinds,(key,with)=> { if (words.TryGetValue(key,out string text)) return string.Format(text,with); bad.Add($"no words for {key}"); return key; });
            foreach (string name in kinds.Names) if (!guide.Contains(words.GetValueOrDefault("room-"+name) ?? "?",StringComparison.OrdinalIgnoreCase)) bad.Add($"the handbook does not say what a {name} is");
            foreach (string tag in new[] {"i","strong","a"}) foreach (string page in new[] {guide,words["guide-rooms"]})
                if (System.Text.RegularExpressions.Regex.Matches(page,$"<{tag}[ >]").Count!=System.Text.RegularExpressions.Regex.Matches(page,$"</{tag}>").Count) bad.Add($"a {tag} is not closed in the handbook");
            say(bad.Count==0,$"the handbook says what each of {kinds.Names.Count()} rooms needs",bad); bad.Clear();
            if (Environment.GetEnvironmentVariable("SHOW_GUIDE")!=null) Console.WriteLine(guide.Replace("<br>","\n"));

            // A room with exactly what a line needs, and rooms that miss one of it.
            foreach (var kind in kinds.All)
            {
                var full=Made(kind,null,0,kinds);
                if (!kinds.Of(full.B,0,full.Life).Contains(kind.Name)) bad.Add($"{kind.Name} with everything it needs is {string.Join("/",kinds.Of(full.B,0,full.Life))}, it lacks {string.Join(", ",kinds.Missing(kind.Name,full.B,0,full.Life).Select(l=>l.What))}");
                foreach (var (what,count) in kind.Least.Where(l=>l.Value>0 && l.Key is not ("walls" or "roof") && !(l.Key=="bed" && kind.Least.ContainsKey("pairs"))))
                {
                    var less=Made(kind,what,-1,kinds);
                    if (RoomKinds.Lacks(kind,kinds.Facts(less.B,0,less.Life)).Any(l=>l.What==what)) continue;
                    bad.Add($"{kind.Name} is still one with less {what}");
                }
                foreach (var (what,count) in kind.Most.Where(l=>l.Key is "bed" or "fire" or "anvil" or "chair" or "table"))
                {
                    var more=Made(kind,what,1,kinds);
                    if (!RoomKinds.Lacks(kind,kinds.Facts(more.B,0,more.Life)).Any(l=>l.What==what && l.Over)) bad.Add($"{kind.Name} is still one with more than {count} {what}");
                }
            }
            say(bad.Count==0,$"{kinds.All.Select(k=>k.Name).Distinct().Count()} kinds of rooms are told apart by each thing that they need or must not have",bad); bad.Clear();

            int buildings=0, rooms=0; double slowest=0; var entrances=new List<string>();
            foreach (var r in recipes.Where(r=>Only.Length==0 || Only.Any(r.Name.Contains)))
                foreach (var style in styles.Where(s=>(Dress=="" || s.Name==Dress) && (r.Style==null || r.Style==s.Name) && fits(r,s)))
                {
                    string first=null;
                    for (int turn=0;turn<4;turn++)
                    {
                        var b=maker.Make(r,style,turn); var view=Look(b,shared,blocks,kinds); var watch=System.Diagnostics.Stopwatch.StartNew();
                        var found=Find(b,view,kinds); slowest=Math.Max(slowest,watch.Elapsed.TotalMilliseconds);
                        buildings++; rooms+=found.Sum(f=>f.Rooms.Count);
                        bad.AddRange(Compare(b,found,kinds).Select(w=>$"{r.Name}, {style.Name}, turned {turn}: {w}"));
                        if (r.Group!="defence" && !Outside(b) && found.Any(f=>f.Gaps.Count>0)) bad.Add($"{r.Name}, {style.Name}, turned {turn}: a hole in a closed building: {string.Join(" ",found.Select(f=>Told(f,kinds)))}");
                        // #229. It is the same front door in every direction.
                        var book=MapBook.Read(null); book.Update(found,(f,n)=>kinds.Of(f,n),0);
                        string doors=string.Join(", ",book.Buildings.Select(k=>Fronts.Of(k,kinds.Group,((int)b.Taken.Keys.Average(c=>c.X),(int)b.Taken.Keys.Average(c=>c.Z))) is {Count: >0} ways ? $"{ways[0].Room.Kind ?? "nothing"} before {string.Join("/",ways.Skip(1).Select(w=>w.Room.Kind ?? "nothing"))}" : "none").OrderBy(d=>d,StringComparer.Ordinal));
                        if (doors.Contains("none")) bad.Add($"{r.Name}, {style.Name}, turned {turn}: no front");
                        if (turn==0 && style==styles[0]) entrances.Add($"{r.Name}: {doors}");
                        string sum=Sum(found,kinds); first??=sum;
                        // #862. The open sides of the ranger's post let the finder stop one cell short when it is turned. Its names are compared above.
                        if (sum!=first && r.Group!="defence" && !b.Modules.Any(m=>m.M.Name=="ranger-watchpost")) bad.Add($"{r.Name}, {style.Name}: turned {turn} it is {sum}, but not turned it is {first}");
                    }
                }
            // One line for each building and what is wrong with it, however many styles and directions show it.
            bad=bad.Select(l=>System.Text.RegularExpressions.Regex.Match(l,@"^(.+?), ([\w-]+)(?:, turned (\d))?: (.+)$")).GroupBy(m=>m.Groups[1].Value+": "+m.Groups[4].Value).Select(g=>$"{g.Key} ({g.Count()} times, first in {g.First().Groups[2].Value})").ToList();
            say(bad.Count==0,$"{rooms} rooms in {buildings} buildings are what they were made for, in every direction. The slowest building took {slowest:0} ms",bad); bad.Clear();
            foreach (string e in entrances) Console.WriteLine("     Front door. "+e);
            Holes(say,kinds,recipes,maker,styles,shared,blocks);

            // Two houses that share a wall, or stand so close that nobody gets through.
            foreach (int apart in new[] {0,1,2})
                for (int turn=0;turn<4;turn++)
                {
                    var one=maker.Make(recipes.First(r=>r.Name=="Cottage for three"),styles[0],turn); var two=maker.Make(recipes.First(r=>r.Name=="Smith's house"),styles[0],turn);
                    var (a,b)=(Look(one,shared,blocks,kinds),Look(two,shared,blocks,kinds));
                    int move=one.Taken.Where(t=>t.Value.Role is "wall" or "stone").Max(t=>t.Key.X)-two.Taken.Where(t=>t.Value.Role is "wall" or "stone").Min(t=>t.Key.X)+apart;
                    Cell Back(Cell c) => c with {X=c.X-move};
                    int wall=one.Taken.Where(t=>t.Value.Role is "wall" or "stone").Max(t=>t.Key.X);
                    bool Shared(Cell c) => apart==0 && c.X==wall && (a.At(c)==Stuff.Door || b.At(Back(c))==Stuff.Door); // A door in there would join them.
                    var both=new View(c=>Shared(c) ? Stuff.Wall : a.At(c) is var s && s!=Stuff.Air ? s : b.At(Back(c)),c=>a.Open(c) && b.Open(Back(c)),c=>a.Sun(c) && b.Sun(Back(c)),c=>a.Cools(c) || b.Cools(Back(c)),c=>a.Name(c) ?? b.Name(Back(c)));
                    var found=new RoomFinder(both).Find(one.Parts.Values.Where(p=>p.Role=="door").Select(p=>p.At).Concat(two.Parts.Values.Where(p=>p.Role=="door").Select(p=>p.At with {X=p.At.X+move})).Where(d=>!Shared(d)));
                    string sum=string.Join(" and ",found.Select(f=>f.Rooms.Count).OrderBy(n=>n));
                    if (sum!="2 and 3" || found.Any(f=>f.Gaps.Count>0)) bad.Add($"{apart} apart, turned {turn}: {sum} rooms, {string.Join(" / ",found.Select(f=>Told(f,kinds)))}");
                }
            say(bad.Count==0,"two houses wall to wall stay two houses",bad); bad.Clear();

            // A house before it has a roof.
            foreach (var r in recipes.Where(r=>r.Name is "Cottage for three" or "House with two wings" or "Smithy" or "Empty L-shape"))
            {
                var b=maker.Make(r,styles[0]); bool Roof(Cell c) => b.Taken.TryGetValue(c,out var p) && (p.Role is "roof" or "ridge" or "valley" || c.Y>2);
                var whole=Find(b,Look(b,shared,blocks,kinds),kinds); var bare=Find(b,Look(b,shared,blocks,kinds,Roof),kinds);
                string Names(List<BuildingShape> f) => string.Join(" ",f.SelectMany(s=>s.Rooms.Select((_,n)=>$"{kinds.Of(s,n).FirstOrDefault()} {s.Rooms[n].Floor.Count}")).OrderBy(n=>n));
                if (Names(whole)!=Names(bare)) bad.Add($"{r.Name}: {Names(bare)} without a roof, but {Names(whole)} with it");
                if (bare.Any(f=>f.Rooms.Any(k=>k.Cover!=Cover.Roofless) || !f.Gaps.Any(g=>g.What=="roof"))) bad.Add($"{r.Name}: nobody says that the roof is missing. {string.Join(" / ",bare.Select(f=>Told(f,kinds)))}");
            }
            say(bad.Count==0,"rooms without a roof are known for what they will be, and the roof is missed",bad); bad.Clear();
        }

        // One part of a wall or roof is missing. The hole is found where it is or right beside it, and nothing else changes.
        static void Holes(Action<bool,string,IEnumerable<string>> say,RoomKinds kinds,Recipe[] recipes,Assembler maker,Style[] styles,Shared shared,Blocks blocks)
        {
            var bad=new List<string>(); int holes=0; var dice=new Random(216);
            foreach (var r in recipes.Where(r=>r.Group is not ("defence" or "outdoors") && r.Name is not ("Pottery" or "Empty shed") && (Only.Length==0 || Only.Any(r.Name.Contains))))
            {
                var b=maker.Make(r,styles[dice.Next(styles.Length)],dice.Next(4)); if (Outside(b)) continue; var whole=Look(b,shared,blocks,kinds);
                var before=Find(b,whole,kinds); string sum=string.Join("+",before.SelectMany(f=>f.Rooms.Where(k=>k.Cover==Cover.Closed).Select(k=>k.Floor.Count)).OrderBy(n=>n));
                var inside=before.SelectMany(f=>f.Rooms.Where(k=>k.Cover==Cover.Closed).SelectMany(k=>k.Floor.SelectMany(c=>Enumerable.Range(0,k.Tall[c]).Select(y=>View.Up(c,y))))).Where(whole.Airy).ToHashSet();
                // Parts with the room on one side and the open air on the other. Over a low part of a room lies no more of it (#862).
                var skin=b.Taken.Keys.Where(c=>whole.At(c)==Stuff.Wall && b.Taken[c].Role!="chimney" && c.Y>=0 && Enumerable.Range(0,5).Any(f=>inside.Contains(View.To(c,View.Back(f))) && whole.Airy(View.To(c,f)) && !inside.Contains(View.To(c,f)) && Free(View.To(c,f)))).OrderBy(c=>(c.X,c.Y,c.Z)).ToArray();
                bool Free(Cell c) { for (int n=0;n<3;n++) { if (whole.Open(c)) return true; var next=Enumerable.Range(0,4).Select(f=>View.To(c,f)).Where(whole.Airy).ToArray(); if (next.Any(whole.Open)) return true; if (next.Length==0) return false; c=next[0]; } return false; }
                foreach (var gone in skin.OrderBy(_=>dice.Next()).Take(12))
                {
                    holes++;
                    var after=Find(b,Look(b,shared,blocks,kinds,c=>c==gone),kinds);
                    var gaps=after.SelectMany(f=>f.Gaps).ToArray();
                    if (gaps.Length!=1 || Math.Abs(gaps[0].At.X-gone.X)+Math.Abs(gaps[0].At.Y-gone.Y)+Math.Abs(gaps[0].At.Z-gone.Z)>1) bad.Add($"{r.Name}: without {b.Taken[gone].Role} at {gone.X},{gone.Y},{gone.Z} the holes are {string.Join(" ",gaps.Select(g=>$"{g.What} {g.At.X},{g.At.Y},{g.At.Z}"))}");
                    else if (string.Join("+",after.SelectMany(f=>f.Rooms.Where(k=>k.Cover==Cover.Closed).Select(k=>k.Floor.Count)).OrderBy(n=>n)) is var now && now!=sum) bad.Add($"{r.Name}: without {b.Taken[gone].Role} at {gone.X},{gone.Y},{gone.Z} the rooms are {now}, not {sum}");
                }
            }
            say(bad.Count==0,$"{holes} holes in walls and roofs are found where they are, and the rooms stay what they are",bad);
        }

        static bool Fits(string code,string pattern) => System.Text.RegularExpressions.Regex.IsMatch(code,"^"+System.Text.RegularExpressions.Regex.Escape(pattern).Replace("\\*",".*")+"$");

        // A room out of thin air that has just what a line needs. More changes one thing by that much.
        static (BuildingShape B,RoomLife Life) Made(RoomKind kind,string change,int more,RoomKinds kinds)
        {
            var need=kind.Least.ToDictionary(l=>l.Key,l=>l.Value);
            if (change!=null) need[change]=more<0 ? need[change]-1 : kind.Most[change]+more;
            int Of(string what,int other=0) => need.TryGetValue(what,out int n) ? n : other;
            int floor=Of("floor",Math.Max(12,Of("beds of soil"))), wide=kind.Most.TryGetValue("narrow",out int narrow) ? narrow : (int)Math.Ceiling(Math.Sqrt(floor));
            var room=new RoomShape {Cover=Of("walls",1)==0 ? Of("roof",1)==0 ? Cover.Yard : Cover.Shelter : Of("roof",1)==0 ? Cover.Roofless : Cover.Closed,High=3};
            if (kind.Most.TryGetValue("walls",out int walls) && walls==0) room.Cover=kind.Most.TryGetValue("roof",out int roof) && roof==0 ? Cover.Yard : Cover.Shelter;
            for (int n=0;n<floor;n++) room.Floor.Add(new(n%wide,Of("up"),n/wide));
            room.Lit=(Of("sun")*floor+99)/100; room.Cool=Of("cool"); room.Warm=100-room.Cool;
            var first=kinds.Groups.ToDictionary(g=>g.Key,g=>g.Value.FirstOrDefault(n=>!kind.Most.ContainsKey(n) || kind.Most[n]>0));
            int x=0; void Put(string name,int count,int step=2) { for (;count>0;count--) { room.Things.Add((name,new(x,0,0))); x+=step; } }
            int beds=Math.Max(Of("bed"),Math.Max(Of("childbeds")+Of("grownbeds"),Of("pairs")*2));
            if (change=="bed" && more>0) beds=need["bed"];
            Put("bed",beds,Of("pairs")>0 ? 1 : 2); x+=2;
            if (change=="casks") Put("chest",Of("barrel"));
            foreach (var (what,count) in need)
                if (what!="bed" && kinds.Things.ContainsKey(what)) Put(what,count);
                else if (first.TryGetValue(what,out string name)) Put(name,count-need.Where(n=>kinds.Things.ContainsKey(n.Key) && kinds.Groups[what].Contains(n.Key)).Sum(n=>n.Value));
            var b=new BuildingShape {Rooms={room}};
            for (int n=1;n<(kind.Most.TryGetValue("rooms",out int r) ? r : 2);n++) b.Rooms.Add(new() {Floor={new(50,0,0),new(51,0,0)}});
            // Without a word about the outside, one more room is behind each of the doors.
            int doors=Of("doors",Of("stairs")>0 ? 0 : 1)-(kind.Least.ContainsKey("doors") ? Of("stairs") : 0), outside=need.ContainsKey("outside") ? Of("outside") : kind.Least.ContainsKey("doors") ? 0 : doors;
            for (int n=0;n<doors;n++) b.Links.Add(new(0,n<outside ? -1 : 1,"door",new(0,0,-1-n)));
            for (int n=0;n<Of("stairs");n++) b.Links.Add(new(0,1,"stairs",new(0,1,-1-n)));
            int children=Of("childbeds");
            return (b,new(c=>children>0,Of("children"),Of("wood"),Of("material"),Of("arms")));
        }
    }
}
