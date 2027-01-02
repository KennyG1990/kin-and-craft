using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using VillageSample;
using VillageSample.Library;
using Building = VillageSample.Building;

// #875. The pattern book and the wish for a closed workshop, without the game.
static class PatternTests
{
    static string Folder()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (string dir = start; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
                if (Path.Combine(dir, "Villagers", "assets", "kinandcraft", "config", "villagermodules") is var found && File.Exists(Path.Combine(found, "patterns.json"))) return found;
        throw new DirectoryNotFoundException("Could not locate the pattern book.");
    }

    internal static void Run(Action<bool, string> check)
    {
        string folder = Folder();
        var shared = Shared.Read(File.ReadAllText(Path.Combine(folder, "shared.json"))); var modules = new Dictionary<string, Module>();
        foreach (string file in Directory.GetFiles(Path.Combine(folder, "modules"), "*.json", SearchOption.AllDirectories).Concat(Directory.GetFiles(Path.Combine(folder, "edgings"))))
            if (File.ReadAllText(file) is var text && Path.GetFileNameWithoutExtension(file) is var name && Edging.Is(text)) shared.Edgings[name] = Edging.Read(name, "balcony", text, shared); else modules[name] = Module.Read(file, shared);
        string json = File.ReadAllText(Path.Combine(folder, "patterns.json"));
        var book = new PatternBook(json, shared, modules);
        var style = Style.Read(Path.Combine(folder, "styles", "log-thatch.json"), shared);

        // The book itself.
        check(book.All.Length > 800 && book.All.All(p => Purposes.Group(p.Group) is { } u && u.Fits(p)), "every design of the book is good for something that somebody can ask for");
        check(Purposes.All.All(u => book.For(u).Any()), "there is a design for every purpose");
        check(new[] { "smith", "potter", "baker", "glass", "cook", "butcher", "builder", "arborist", "weaver" }.All(t => book.For(Purposes.Workshop(t)).Any()), "each of these trades has a closed workshop in the book");
        check(book.For(Purposes.Workshop("smith")).All(p => !p.Lives && p.Inside("anvil") > 0 && p.Inside("chest") >= 3) && !Purposes.Workshop("smith").Fits(book["Forge under a lean-to"]), "a closed smithy has walls around the anvil, and nobody sleeps there");
        check(book.For(Purposes.Of("stable")).All(p => p.Keeps.Length > 0) && !Purposes.Of("stable").Fits(book["Fold of hurdles"]), "a fold without a roof is no stable");
        bool Throws(string text) { try { _ = new PatternBook(text, shared, modules); return false; } catch (FormatException) { return true; } }
        check(Throws("[{\"name\":\"A\",\"parts\":[\"a=no-such-room\"],\"out\":[]}]") && Throws("[{\"name\":\"A\",\"parts\":[\"a=cottage\"],\"out\":[\"a.1\"]},{\"name\":\"A\",\"parts\":[\"a=cottage\"],\"out\":[\"a.1\"]}]"), "a design with an unknown room, or a second one of the same name, is refused");

        // What a builder has to know before they begin.
        bool stony(string r) => Handwork.Can(r) || Masonry.Must(r);
        var bakery = book["Bakery"]; var facts = book.Of(bakery, style);
        check(facts.Wrong == null && facts.Digs == 0 && facts.Wide > 6 && facts.Deep > 6 && facts.High > 4 && facts.Stones is > 0 and < 20 && facts.Brought.Contains("oven") && facts.Brought.Contains("chest"), "of a bakery they know its size, that it takes a few stones, and that the oven has to be brought");
        check(book.Lacks(bakery, style, Handwork.Can)?.Contains("chimney") == true && book.Lacks(bakery, style, stony) == null, "with their hands alone nobody makes its chimney, and with stones they do");
        check(book.Lacks(book["Barn on a bank"], style, stony)?.Contains("steep slope") == true, "a design for a slope is not for level ground");
        check(book.Lacks(book["House over a full basement"], style, _ => true)?.Contains("dug out") == true, "what has to be dug out stays in the book");
        check(book.Lacks(book["Long strips"], style, _ => true)?.Contains("nothing to build") == true, "a field of beds alone is no work for a builder");
        check(PatternBook.Unmade(new[] { "wall", "oven", "chimney", "crop", "rug", "planter", "lantern", "hatch" }, Handwork.Can).SequenceEqual(new[] { "chimney", "hatch" }), "an oven, a planter and a lantern come out of a chest, a rug is missed by nobody, and a trapdoor is made by nobody");

        // The search: their taste, what they have already last, and a reason for each that stays away. It thinks of the next one only when somebody asks.
        int thought = 0; Architect Mind(int taste) => new(shared, modules, style, stony, taste, _ => { thought++; return true; });
        var baker = Purposes.Workshop("baker"); var left = new Dictionary<string, string>();
        var all = Mind(3).Patterns(book, baker, null, left).Select(i => i.Pattern).ToArray();
        check(all.Length >= 3 && all.Distinct().Count() == all.Length && all.Length + left.Count == book.For(baker).Count() && left.Values.All(w => w.Length > 0), "every design for a baker comes to mind once, or there is a reason against it");
        check(Mind(3).Patterns(book, baker).Select(i => i.Pattern).SequenceEqual(all) && Enumerable.Range(0, 12).Select(t => Mind(t).Patterns(book, baker).First().Pattern).Distinct().Count() > 1, "one villager always likes the same best, and not all of them do");
        check(Mind(3).Patterns(book, baker, p => p.Name == all[0]).Select(i => i.Pattern).Last() == all[0], "what stands there already comes last");
        thought = 0; _ = Mind(3).Patterns(book, baker).First(); check(thought == 1, "they put no second one together before somebody asks for it");
        check(!Mind(3).Patterns(book, baker, against: _ => "it is too dear").Any(), "nothing comes to mind that something speaks against");
        var idea = Mind(3).Patterns(book, baker, p => p.Name != "Bakery").First(); var plan = idea.Plan;
        check(idea.Pattern == "Bakery" && plan.Pieces.Any(p => p.Role == "oven") && plan.Pieces.Any(p => p.Role == "chimney") && plan.Pieces.Count(p => p.Role == "chest") == 2 && plan.Entry.At.Y == 0, "the drawing of a bakery has its oven, its chimney and its chests");

        // Stones: first what has to be of stone.
        var must = plan.Pieces.Count(p => Masonry.Must(p.Kind)); Dictionary<string, int> Lies(int stones, int clay) => new() { ["stone-granite"] = stones, ["clay-blue"] = clay };
        var little = Masonry.Needed(plan, Lies(must * 4 + 12, 40)); var much = Masonry.Needed(plan, Lies(4000, 400));
        check(must > 0 && little != null && little.Keys.All(Masonry.Must) && little.Values.All(c => c == "cobblestone-granite") && plan.Pieces.Where(p => Masonry.Must(p.Kind)).All(p => little.ContainsKey(p.Kind)), "with few stones only the chimney is of stone");
        check(much.Count > little.Count && much.Keys.Any(k => k.StartsWith("wall")), "with many the house stands on stone too");
        check(Masonry.Needed(plan, Lies(must * 4 - 8, 40)) == null && Masonry.Needed(plan, Lies(4000, 0)) == null && ClosedShop.Stony(plan, Lies(0, 0))?.Contains("stone") == true && ClosedShop.Stony(plan, Lies(4000, 400)) == null, "without enough stones or clay nobody begins it");

        // When a trade wants one.
        string Id() => Guid.NewGuid().ToString("N");
        Building B(string of, double since = 0, bool done = true, string pattern = null) => new(Id(), of, Id(), new(0, 4, 0, 0), 0, new()) { Done = done, Since = since, Pattern = pattern };
        string Wants(string[] trades, double hour, Building[] stand, bool works = true, bool crowded = false, bool due = true, Predicate<string> ready = null) => ClosedShop.Wants(trades, stand, hour, 24, _ => works, _ => crowded, _ => due, ready ?? (_ => true))?.Duty;
        var one = new[] { "baker", "farmer" };
        check(Wants(one, 147, new[] { B("bakehouse", 100) }) == null && Wants(one, 148, new[] { B("bakehouse", 100) }) == "baker", "after two days in the open a baker wants walls, and not before");
        check(Wants(one, 10, new[] { B("bakehouse") }) == null && Wants(one, 900, new[] { B("bakehouse") }) == "baker", "a bakehouse of an older save counts as old");
        check(Wants(new[] { "farmer" }, 900, new[] { B("bakehouse", 100) }) == null && Wants(one, 900, new[] { B("bakehouse", 100) }, works: false) == null && Wants(one, 900, new[] { B("bakehouse", 100) }, due: false) == null, "not without a baker, not when nobody works there, and not when they found no place a moment ago");
        check(Wants(one, 900, Array.Empty<Building>()) == null && Wants(one, 900, null) == null && Wants(one, 900, new[] { B("bakehouse", 100, false) }) == null, "the open shelter comes first");
        check(Wants(one, 900, new[] { B("bakehouse", 100), B("bakehouse", 0, false, "Bakery") }) == null && Wants(one, 900, new[] { B("bakehouse", 100), B("bakehouse", 200, true, "Bakery") }) == null && Wants(one, 900, new[] { B("bakehouse", 200, true, "Bakery") }) == null, "one closed workshop is enough, also when the open one is gone");
        check(Wants(new[] { "breeder" }, 900, new[] { B("pen", 100) }) == null && Wants(new[] { "breeder" }, 900, new[] { B("pen", 100) }, crowded: true) == "breeder", "a breeder wants a stable when no more animals fit into the pen");
        check(ClosedShop.On || ClosedShop.Wants(one, new[] { B("bakehouse", 100) }, 900, 24, _ => true, _ => true, _ => true) == null, "nobody wants anything while the switch is off");
        check(!ClosedShop.Ready.Contains("breeder") && ClosedShop.Moves.All(m => Purposes.Of(m.Purpose) != null && Trade.All.ContainsKey(m.Duty)) && ClosedShop.Ready.All(r => ClosedShop.Moves.Any(m => m.Duty == r)), "every move has a purpose and a trade of the game");

        // What comes along, and when.
        string[] sold = { "clayoven-north", "chest-east", "barrel", "oillamp-brown-up", "shelf-normal-east", "table-normal", "storagevessel-brown-fired", "planks-oak-ud", "cobblestone-granite", "packeddirt" };
        var brings = ClosedShop.Brings(plan, sold, out var none);
        check(none.Length == 0 && brings["clayoven-north"] == 1 && brings["chest-east"] == 2 && !brings.Keys.Any(k => k.StartsWith("planks") || k.StartsWith("cobble") || k == "packeddirt"), "they bring the oven and the chests, and nothing that they make themselves");
        check(!ClosedShop.Stands(plan.Pieces) && ClosedShop.Stands(plan.Pieces.Where(p => !Material.Frame(p.Role) && !p.Floor)) && !ClosedShop.Stands(new[] { new Piece(new(0, 0, 0), "chimney") }), "the things come when the walls, the roof and the chimney stand");

        // Where they work then.
        var move = ClosedShop.Moves.First(m => m.Duty == "baker"); var places = ClosedShop.Places(move, plan, true);
        int Off(Cell c) => Math.Abs(c.X - places.Value.Main.X) + Math.Abs(c.Z - places.Value.Main.Z) + 4 * Math.Abs(c.Y - places.Value.Main.Y);
        check(places is { } found && plan.Pieces.Any(p => p.Role == "oven" && p.At == found.Main) && found.Chests.Length == 2 && Off(found.Chests[0]) <= Off(found.Chests[1]) && ClosedShop.Unfit(move, plan) == null, "the baker finds the oven and the nearest chests in it, with a place to stand at each");
        check(ClosedShop.Unfit(ClosedShop.Moves.First(m => m.Duty == "smith"), plan) != null && ClosedShop.Places(ClosedShop.Moves.First(m => m.Duty == "glass"), plan, true) == null, "a smith could not work in a bakery");

        // It is saved like every other building, and one without a design is written as before.
        var house = B("bakehouse", 12.5, true, "Bakery") with { Drawing = idea.Drawing, Unfurnished = true }; var again = JsonSerializer.Deserialize<Building>(JsonSerializer.Serialize(house));
        check(again.Pattern == "Bakery" && again.Since == 12.5 && again.Unfurnished && Building.Usable(new[] { again }, Estate.New(new Site(0, 4, 0, 0)))?.Length == 1, "a workshop out of the book is read again as it was saved");
        check(JsonSerializer.Serialize(B("home")) is var plain && !plain.Contains("Pattern") && !plain.Contains("Since") && !plain.Contains("Unfurnished"), "a house without a design says nothing about one");
    }
}
