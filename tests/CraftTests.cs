using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

// #425. Goods of other mods, what is made by a recipe of the game, and the file that a mod brings.
static class CraftTests
{
    internal static void Run(Action<bool, string> check)
    {
        check(Codes.Full("stick") == "game:stick" && Codes.Full("ropewerks:coil-flax") == "ropewerks:coil-flax" && Codes.Full(null) == null, "a code without a mod is one of the game");
        check(Codes.Short("game:stick") == "stick" && Codes.Short("ropewerks:coil-flax") == "ropewerks:coil-flax" && Codes.Short("ab:c") == "ab:c", "and one of another mod stays as it is");
        var coil = new Stock("ropewerks:coil-flax", 3);
        check(TradePlaces.Is(coil, new Good("supply", "ropewerks:coil-flax", 1, "coil")) && !TradePlaces.Is(coil, new Good("supply", "coil-flax", 1, "coil")), "a coil from another mod is known in a chest");
        check(!TradePlaces.Is(new("ropewerks:stick", 3), new Good("supply", "stick", 1, "stick")), "and a stick of another mod is no stick of the game");

        // By recipes as the game has them.
        var woods = new[] { "plank-birch", "plank-oak", "plank-pine" };
        var flax = new Craft("ropewerks:coil-flax", 1, Array.Empty<string>(), 1, new Craft.Part(9, "flaxtwine"));
        var winch = new Craft("ropewerks:winch-north", 1, new[] { "hammer" }, 4, new Craft.Part(8, woods), new Craft.Part(2, "metalnailsandstrips-copper", "metalnailsandstrips-iron"), new Craft.Part(1, "woodenaxle-ud"), new Craft.Part(4, "stick"));
        var quern = new Craft("quern-granite", 1, new[] { "hammer", "chisel" }, 2, new Craft.Part(4, "rock-granite"), new Craft.Part(3, "stick"));
        var pegs = new Craft("ships:peg", 8, new[] { "knife" }, 1, new Craft.Part(1, "stick"));
        var glue = new[] { new Craft("ships:glue", 1, Array.Empty<string>(), 1, new Craft.Part(2, "resin")), new Craft("ships:glue", 1, Array.Empty<string>(), 1, new Craft.Part(1, "fat"), new Craft.Part(1, "ships:chalk")) };
        // Two parts that can be the same thing.
        var mixed = new Craft("ships:frame", 1, Array.Empty<string>(), 1, new Craft.Part(3, woods), new Craft.Part(2, "plank-oak"));
        Handwork.Learn(new[] { flax, winch, quern, pegs, mixed }.Concat(glue));
        try
        {
            Dictionary<string, int> Have(params (string, int)[] all) => all.ToDictionary(a => a.Item1, a => a.Item2);
            Func<Handwork.Work, bool> tools = w => w.Tools.All(o => o is "hammer" or "knife");
            var plan = Handwork.Plan(new[] { KeyValuePair.Create("ropewerks:coil-flax", 4) }, Have(("flaxtwine", 20)), tools);
            check(plan.Raw.Single() is { Key: "flaxtwine", Value: 16 } && plan.Now == null && plan.Little.Times == 2, "20 twine are two coils, and 16 more are missing for four");
            plan = Handwork.Plan(new[] { KeyValuePair.Create("ropewerks:winch-north", 1) }, Have(("plank-birch", 5), ("plank-pine", 9), ("metalnailsandstrips-iron", 2), ("woodenaxle-ud", 1), ("stick", 4)), tools);
            check(plan.Raw.Count == 0 && plan.Now.Work.From.Any(f => f == ("plank-pine", 8)) && plan.Now.Work.Tools.Single() == "hammer" && plan.Now.Work.Wear == 4, "of three kinds of wood they take the one that is enough");
            plan = Handwork.Plan(new[] { KeyValuePair.Create("ropewerks:winch-north", 1) }, Have(("plank-birch", 5), ("metalnailsandstrips-iron", 2), ("woodenaxle-ud", 1), ("stick", 4)), tools);
            check(plan.Now == null && plan.Raw.Count > 0 && plan.Raw.Keys.All(k => k.StartsWith("log-placed-birch") || k.StartsWith("plank-birch")), "and when none is enough they add to the one that they have");
            check(Handwork.Plan(new[] { KeyValuePair.Create("quern-granite", 1) }, Have(("rock-granite", 4), ("stick", 3)), tools) is { Now: null } none && none.Raw.ContainsKey("quern-granite"), "without the chisel nobody makes a quern");
            check(Handwork.Plan(new[] { KeyValuePair.Create("quern-granite", 1) }, Have(("rock-granite", 4), ("stick", 3)), t => true).Now.Work.Tools.SequenceEqual(new[] { "hammer", "chisel" }), "and with both tools they do");
            check(Handwork.Plan(new[] { KeyValuePair.Create("ships:peg", 20) }, Have(("stick", 9)), tools).Now is { Times: 3, Work.Count: 8 }, "twenty pegs are three times eight");
            check(Handwork.Plan(new[] { KeyValuePair.Create("ships:glue", 1) }, Have(("fat", 1), ("ships:chalk", 1)), tools) is { Raw.Count: 0, Now: { } } other && other.Now.Work.From.Length == 2, "of two recipes they follow the one that they have everything for");
            check(Handwork.With("ships:glue", new[] { "resin" }).From.Single() == ("resin", 2) && Handwork.With("ropewerks:winch-north", new[] { "plank-birch", "metalnailsandstrips-copper", "woodenaxle-ud", "stick" }).From.Any(f => f == ("plank-birch", 8)), "and they know it again by what they carry");
            check(Handwork.Of("ships:frame", have: Have(("plank-oak", 9))).From.Single() == ("plank-oak", 5) && Handwork.Of("ships:frame", have: Have(("plank-oak", 2), ("plank-birch", 3))).From.Length == 2, "one kind of wood can do for two parts, and does not count twice");
            check(Handwork.Of("plank-oak").Tools.Single() == "saw" && Handwork.Of("firewood").Wear == 1 && Handwork.Of("ropewerks:coil-reed") == null, "what people could make before is as it was");
        }
        finally { Handwork.Learn(Array.Empty<Craft>()); }

        // The file.
        var said = new List<string>();
        TradeFile Read(string text, string mod = "ropewerks") { said.Clear(); return TradeFile.Read(text, mod, said.Add); }
        var file = Read("""{ "trade": "ropemaker", "name": "rope maker", "skill": "cloth", "makes": [ { "code": "coil-flax", "keep": 8 }, "coil-reed", { "code": "game:rope", "keep": 16 } ], }""");
        check(said.Count == 0 && file is { Trade: "ropemaker", Name: "rope maker", Title: "Rope maker", Skill: "cloth", Doing: "working as a rope maker" }, "the file of a mod is read " + string.Join("; ", said));
        check(file.Makes.SequenceEqual(new TradeFile.Product[] { new("ropewerks:coil-flax", 8), new("ropewerks:coil-reed", 1), new("game:rope", 16) }), "a product without a mod is one of the mod that the file is from");
        void Wrong(string text, string part, bool rest)
        {
            var got = Read(text);
            check(said.Any(s => s.Contains(part)) && got != null == rest, $"{part}: {string.Join("; ", said)}");
        }
        Wrong("{ \"trade\": \"ropemaker\",\n \"makes\": [ \"coil\" ", "in line 2", false);
        Wrong("[]", "one trade", false);
        Wrong("""{ "makes": ["coil"] }""", "needs a \"trade\"", false);
        Wrong("""{ "trade": "Rope Maker", "makes": ["coil"] }""", "small letters", false);
        Wrong("""{ "trade": "ropemaker" }""", "needs \"makes\"", false);
        Wrong("""{ "trade": "ropemaker", "makes": [ {"kode": "coil"} ] }""", "product 1 needs a \"code\"", false);
        Wrong("""{ "trade": "ropemaker", "makes": [ "coil", {"code": "coil-*"} ] }""", "product 2 needs a \"code\"", true);
        Wrong("""{ "trade": "ropemaker", "makes": [ "coil", "ropewerks:coil" ] }""", "again", true);
        Wrong("""{ "trade": "ropemaker", "makes": [ {"code": "coil", "keep": 0} ] }""", "between 1 and", true);
        Wrong("""{ "trade": "ropemaker", "makes": [ {"code": "coil", "keep": "many"} ] }""", "between 1 and", true);
        Wrong("""{ "trade": "ropemaker", "product": 1, "makes": ["coil"] }""", "\"product\", which means nothing", true);
        Wrong("""{ "trade": "ropemaker", "skill": "ropes", "makes": ["coil"] }""", "has the skill \"ropes\"", true);
        Wrong("""{ "trade": "ropemaker", "name": "<b>rope</b>", "makes": ["coil"] }""", "has the name", true);
        Wrong("""{ "trade": "ropemaker", "doing": "<a href=x>rope</a>", "makes": ["coil"] }""", "something else than words", true);

        Crafters.Take(new[] { file, Read("""{ "trade": "smith", "makes": [ {"code": "hinge", "keep": 2} ] }"""), Read("""{ "trade": "ropemaker", "makes": [ {"code": "ladder-flax", "keep": 2}, "coil-flax" ] }""", "ladders") }, d => d == "smith");
        try
        {
            check(Crafters.Has("ropemaker") && !Crafters.Has("smith") && Crafters.Duty("Rope maker") == "ropemaker" && Crafters.Makes("smith").Single().Code == "ropewerks:hinge", "a file adds a trade, or gives one that exists more to make");
            check(Crafters.Makes("ropemaker").Count() == 5, "and two mods can add to the same one");
            var stock = new Dictionary<string, int> { ["ropewerks:coil-flax"] = 6, ["ropewerks:coil-reed"] = 1, ["game:rope"] = 4, ["ladders:ladder-flax"] = 2, ["ladders:coil-flax"] = 1 };
            check(Crafters.Short("ropemaker", c => stock.GetValueOrDefault(c)).SequenceEqual(new[] { ("game:rope", 12), ("ropewerks:coil-flax", 2) }), "they make first what is missing most");
            Crafters.Keep(c => c != "ropewerks:hinge" && !c.StartsWith("ladders:"));
            check(Crafters.Makes("ropemaker").Count() == 3 && !Crafters.Makes("smith").Any() && Crafters.All.Single().Trade == "ropemaker", "what nobody can make is left out");
            check(Crafters.Short("ropemaker", _ => 99).Length == 0 && Crafters.Short("baker", _ => 0).Length == 0, "and nothing when everything is there");
        }
        finally { Crafters.Take(Array.Empty<TradeFile>(), _ => false); }
        check(!Crafters.Has("ropemaker"), "without that mod there is no such trade");
        Crafters.Take(new[] { file }, Duties.Own);
        Crafters.Keep(_ => false);
        check(Crafters.Has("ropemaker") && !Crafters.All.Any() && !Arrivals.Works("ropemaker"), "a trade with nothing to make stays known, and nobody comes with it");
        Crafters.Take(Array.Empty<TradeFile>(), _ => false);

        // The name of a trade is what everybody reads, so two of them cannot have the same.
        said.Clear();
        Crafters.Take(new[] { Read("""{ "trade": "farrier", "name": "smith", "makes": ["shoe"] }"""), Read("""{ "trade": "smith", "makes": ["shoe"] }""") }, Duties.Own, (mod, what) => said.Add(mod + " " + what));
        check(said.Count == 1 && Crafters.Of("farrier") is { Title: "Farrier" } && !Crafters.Has("smith") && Duties.Training("Smith") == "smith" && Duties.Training("Farrier") == "farrier", "a trade with the name of another one goes by its own word: " + string.Join("; ", said));
        check(new[] { "smith", "home", "guard", "workshop", "breeder", "farmer", "butcher" }.All(Duties.Own) && !Duties.Own("farrier") && !Duties.Own("ropemaker"), "this mod knows which trades are its own");
        Crafters.Take(Array.Empty<TradeFile>(), _ => false);

        // Every name is there once, also between two mods.
        said.Clear();
        Crafters.Take(new[] { Read("""{ "trade": "ropemaker", "name": "rope maker", "makes": ["a"] }"""), Read("""{ "trade": "roper", "name": "Rope maker", "makes": ["b"] }""", "ships"), Read("""{ "trade": "carpenter", "makes": ["c"] }"""),
            Read("""{ "trade": "child", "makes": ["d"] }"""), Read("""{ "trade": "feller", "name": "wood cutter", "makes": ["e"] }"""), Read("""{ "trade": "shipwright", "name": "ship's carpenter", "makes": ["f"] }""") }, Duties.Own, (mod, what) => said.Add(mod + " " + what));
        check(Crafters.Known.Select(t => t.Trade).OrderBy(t => t).SequenceEqual(new[] { "feller", "ropemaker", "roper", "shipwright" }) && Crafters.Known.Select(t => t.Title).Distinct().Count() == 4 && Crafters.Of("roper").Title == "Roper",
            "no two trades have the same name: " + string.Join(" / ", said));
        check(Crafters.Known.All(t => Duties.Training(t.Title) == t.Trade), "and everybody with one of them finds their work by it");
        // Its mod is gone, and somebody still has the trade.
        Crafters.Take(Array.Empty<TradeFile>(), _ => false); Trade.Add(Crafters.Known);
        check(Crafters.Remember("ropemaker") && !Crafters.Remember("ropemaker") && Trade.All.ContainsKey("ropemaker") && Duties.Training("Ropemaker") == "ropemaker" && !Crafters.All.Any(), "a trade without its mod stays one, and nobody comes with it");
        check(Crafters.Missed("ropemaker") && !Crafters.Missed("ropemaker") && !Crafters.Missed("smith"), "the log says so once, also when the village has remembered the trade already");
        check(!Crafters.Remember("smith") && !Crafters.Remember("done") && !Crafters.Remember("") && !Crafters.Remember("Rope maker"), "and nothing else becomes a trade that way");
        Crafters.Take(Array.Empty<TradeFile>(), _ => false); Trade.Add(Crafters.Known);

        // Also the parts of a product, down to what the land has.
        Craft One(string makes, params (int, string)[] from) => new(makes, 1, Array.Empty<string>(), 1, from.Select(f => new Craft.Part(f.Item1, f.Item2)).ToArray());
        var book = new Dictionary<string, Craft[]>
        {
            ["ropewerks:coil-reed"] = new[] { One("ropewerks:coil-reed", (3, "rope")) },
            ["rope"] = new[] { One("rope", (6, "cattailtops")), One("rope", (6, "papyrustops")) },
            ["a:net"] = new[] { One("a:net", (2, "a:mesh")) },
            ["a:mesh"] = new[] { One("a:mesh", (1, "a:net")), One("a:mesh", (4, "stick")) },
            ["a:ring"] = new[] { One("a:ring", (1, "a:ring")) },
            ["a:box"] = new[] { One("a:box", (2, "a:board")) },
            ["a:board"] = new[] { One("a:board", (1, "a:crate")), One("a:board", (1, "a:beam")) },
            ["a:crate"] = new[] { One("a:crate", (4, "a:board")) },
            ["cattailtops"] = new[] { One("cattailtops", (1, "a:basket")) }
        };
        // Short pieces for less, of the same things. And another way, which is no shorter piece.
        var pieces = new[] { One("a:coil", (3, "rope")), One("a:coil", (2, "rope")), One("a:coil", (1, "rope")), One("a:coil", (2, "flaxtwine")), new Craft("a:coil", 2, Array.Empty<string>(), 1, new Craft.Part(5, "rope")) };
        check(Crafts.Whole(pieces).Select(c => c.From[0].Count).SequenceEqual(new[] { 3, 2, 5 }) && Crafts.Whole(pieces)[1].From[0].Any[0] == "flaxtwine", "nobody makes a short coil when there is a recipe for a whole one");
        said.Clear();
        var chain = Crafts.Chain(new[] { "ropewerks:coil-reed", "a:net", "a:ring", "a:lost", "a:box", "firewood" }, c => book.TryGetValue(c, out var w) ? (w, null) : (Array.Empty<Craft>(), "no recipe makes it"), (c, why) => said.Add(c + " " + why));
        check(chain.Select(c => c.Makes).OrderBy(c => c, StringComparer.Ordinal).SequenceEqual(new[] { "a:board", "a:box", "a:mesh", "a:net", "rope", "rope", "ropewerks:coil-reed" }), "they learn the parts as well: " + string.Join(", ", chain.Select(c => c.Makes)));
        check(chain.Single(c => c.Makes == "a:mesh").From.Single().Any.Single() == "stick", "but nothing out of what is made of it");
        check(chain.Single(c => c.Makes == "a:board").From.Single().Any.Single() == "a:beam" && chain.All(c => c.Makes != "cattailtops"), "nobody takes a crate apart for its boards, and reeds come from the land");
        check(said.Count == 2 && said[0].StartsWith("a:ring every recipe") && said[1] == "a:lost no recipe makes it", "and what nobody can make is said: " + string.Join("; ", said));
        Handwork.Learn(chain);
        try
        {
            var (raw, now, little) = Handwork.Plan(new[] { KeyValuePair.Create("ropewerks:coil-reed", 1) }, new Dictionary<string, int> { ["cattailtops"] = 12 });
            check((now ?? little) is { Work: { Makes: "rope" }, Times: 2 } && raw.Single() is { Key: "cattailtops", Value: 6 }, "with reeds for two ropes they make those, and go for the rest");
            string Of(string lies) => Handwork.Plan(new[] { KeyValuePair.Create("rope", 1) }, new Dictionary<string, int>(), lies: c => c == lies).Raw.Single().Key;
            check(Of("papyrustops") == "papyrustops" && Of("cattailtops") == "cattailtops", "of several ways they take the one that the land has something for");
            Handwork.Learn(chain.Prepend(One("rope", (3, "wildvine-section-north"))));
            check(Of("cattailtops") == "cattailtops" && Of("none") != "wildvine-section-north", "and never one for which nobody can get anything, as long as there is another");
            check(Handwork.Plan(new[] { KeyValuePair.Create("rope", 1) }, new Dictionary<string, int> { ["wildvine-section-north"] = 3 }, lies: _ => true) is { Raw.Count: 0, Now.Work.From: var with } && with.Single().Code == "wildvine-section-north", "but what lies in the chest comes first");
            // What lies in several chests. Nobody makes a part once more that lies in another one, and they bring what is there.
            (Dictionary<string, int> Raw, Handwork.Step Step, Dictionary<string, int> Fetch) Between(int many, Dictionary<string, int> here, Dictionary<string, int> near)
            {
                var fetch = new Dictionary<string, int>();
                var (left, first, less) = Handwork.Plan(new[] { KeyValuePair.Create("ropewerks:coil-reed", many) }, here, near: near, fetch: fetch);
                return (left, first ?? less, fetch);
            }
            Dictionary<string, int> Lies(params (string, int)[] all) => all.ToDictionary(a => a.Item1, a => a.Item2);
            check(Between(1, Lies(("cattailtops", 6), ("rope", 1)), Lies()) is { Step.Work.Makes: "rope" } on && on.Raw["cattailtops"] == 6, "one finished rope does not keep them from making the next one");
            check(Between(1, Lies(("rope", 1)), Lies(("rope", 2))) is { Raw.Count: 0, Step: null } two && two.Fetch["rope"] == 2, "ropes in another chest are brought here");
            check(Between(1, Lies(("cattailtops", 12)), Lies(("rope", 3))) is { Raw.Count: 0, Step: null } three && three.Fetch["rope"] == 3, "and nobody makes them once more");
            check(Between(1, Lies(("cattailtops", 7)), Lies(("cattailtops", 5), ("rope", 1))) is { Raw.Count: 0, Step.Work.Makes: "rope" } four && four.Fetch["rope"] == 1 && four.Fetch["cattailtops"] == 5, "what lies in many chests is enough together");
            check(Between(2, Lies(("rope", 3)), Lies()) is { Step: { Times: 1, Work.Makes: "ropewerks:coil-reed" } } && Between(2, Lies(("rope", 3)), Lies()).Raw.Count == 1, "they make one when there is not enough for two");
            Handwork.Learn(new[] { new Craft("a:mesh", 1, new[] { "knife", "hammer" }, 2, new Craft.Part(1, "a:wire")) });
            check(Handwork.Plan(new[] { KeyValuePair.Create("a:mesh", 1) }, Lies(("a:wire", 5)), w => w.Wear < 2) is { Now: null, Little: null } blunt && blunt.Raw.Single().Key == "a:mesh", "nobody begins with a tool that breaks before it is done");
            Handwork.Learn(new[] { One("a:one", (1, "a:two")), One("a:two", (1, "a:one")) });
            check(Handwork.Plan(new[] { KeyValuePair.Create("a:one", 1) }, Lies()).Raw.Single().Key == "a:one", "what is made out of itself in a roundabout way does not go on for ever");
            Handwork.Learn(new[] { new Craft("a:glue", 1, Array.Empty<string>(), 1, new Craft.Part(6, "cattailtops")), new Craft("a:glue", 1, Array.Empty<string>(), 1, new Craft.Part(2, "cattailtops"), new Craft.Part(1, "fat")) });
            check(Handwork.With("a:glue", Lies(("cattailtops", 2), ("fat", 1))).From.Length == 2, "at the chest it is still the recipe that they came for");
            Handwork.Learn(chain);
            check(Find.For("cattailtops") is { Again: true, Digs: false } && Find.Of("tallplant-coopersreed-water-normal-free", "cattailtops") != null && Find.Of("tallplant-coopersreed-land-harvested-free", "cattailroot") == null, "reeds are cut, and the root stays");
            Crafters.Take(new[] { Read("""{ "trade": "ropemaker", "makes": ["coil-reed"] }""") }, Duties.Own);
            check(Crafters.Uses("ropemaker", new[] { null, "game:rope" }) && Crafters.Uses("ropemaker", new[] { "ropewerks:coil-reed" }) && !Crafters.Uses("ropemaker", new[] { "game:stick", null }), "a chest with rope in it is one to work at");
            // #607. What is left of a coil is no coil.
            Dictionary<string, double> Has(params (string, double)[] all) => all.ToDictionary(a => a.Item1, a => a.Item2);
            bool Left(Dictionary<string, double> has, Dictionary<string, double>[] fresh, params string[] marks) => Craft.Rest(has, fresh, marks);
            check(!Left(Has(), new[] { Has() }) && Left(Has(("blocks", 6.6)), new[] { Has() }), "a coil with a number on it is the rest of one, when a new one has none");
            check(Left(Has(("blocks", 3)), new[] { Has(("blocks", 10)) }) && !Left(Has(("blocks", 10)), new[] { Has(("blocks", 10)) }) && !Left(Has(("blocks", 20)), new[] { Has(("blocks", 10)) }), "and so is one with less on it than a new one");
            check(!Left(Has(("quality", .4)), new[] { Has() }, "quality") && Left(Has(("quality", .4), ("blocks", 2)), new[] { Has() }, "quality"), "what every new one here carries does not make it a rest");
            check(!Left(Has(("blocks", 5)), new[] { Has(("blocks", 10)), Has(("blocks", 5)) }) && !Left(Has(("blocks", 5)), Array.Empty<Dictionary<string, double>>()), "one that some recipe gives is a new one");
            // #558. One switch for each mod, and whatever stands on one that is off is off too.
            var mods = new[] { ("physics", new[] { "game" }), ("ropes", new[] { "game", "physics" }), ("ships", new[] { "physics", "ropes" }), ("lamps", new[] { "game" }), ("a", new[] { "b" }), ("b", new[] { "a" }) };
            string Off(params (string Id, bool On)[] set) => string.Join(",", Switches.Off(mods, set.ToDictionary(p => p.Id, p => p.On)));
            check(Switches.Off(mods, null).Length == 0 && Off() == "" && Off(("ropes", true), ("gone", false)) == "", "every mod is on as long as nobody has switched it off");
            check(Off(("ropes", false)) == "ropes,ships" && Off(("physics", false), ("ships", true)) == "physics,ropes,ships" && Off(("lamps", false)) == "lamps", "a mod that needs one that is off is off too, and no other one");
            check(Off(("b", false)) == "a,b", "two mods that need each other do not go on for ever");
            LinkedMod Row(bool here = true, bool works = true, bool next = true, bool follows = true, string needs = null) => new("x", "X", "1", here, works, true, next, follows, null, Array.Empty<string>(), Array.Empty<string>(), needs);
            check(new[] { Row(), Row(next: false), Row(works: false), Row(works: false, next: false), Row(here: false), Row(follows: false), Row(works: false, next: false, needs: "Y"), Row(needs: "Y", next: false), Row(works: false, next: false, follows: false), Row(works: false, follows: false) }
                .Select(Switches.State).SequenceEqual(new[] { "on", "goes", "comes", "off", "gone", "always", "needs", "goes", "off", "comes" }), "the page says how it stands with each mod");
            int own = Trade.All.Count;
            Trade.Add(Crafters.All);
            check(Trade.All["ropemaker"] is { Place: Trade.Chest, Stores: false, Supply: Trade.Chest } bench && bench.Keeps.Single() == (Trade.Chest, "chest", "work chest") && Trade.All.Count == own + 1, "whoever makes them works at one chest");

            // #607. Partial coil rests in a chest do not count as whole coils, whether fresh coils carry attributes or none.
            var noAttrs = new Dictionary<string, string>();
            var chests = new[]
            {
                ("ropewerks:coil-flax", 1, new Dictionary<string, string> { ["blocks"] = "3.5" }),
                ("ropewerks:coil-flax", 1, new Dictionary<string, string> { ["blocks"] = "2.0" }),
                ("ropewerks:coil-flax", 1, new Dictionary<string, string> { ["blocks"] = "6.6" })
            };
            int RestStock(IEnumerable<(string Code, int Count, Dictionary<string, string> Attrs)> box, Dictionary<string, string> fresh) =>
                StockMatch.CountFresh(box, s => s.Code == "ropewerks:coil-flax", s => StockMatch.SameAttributes(s.Attrs, fresh), s => s.Count);
            Crafters.Take(new[] { Read("""{ "trade": "ropemaker", "makes": [ { "code": "coil-flax", "keep": 2 } ] }""") }, Duties.Own);
            check(RestStock(chests, noAttrs) == 0 && Crafters.Short("ropemaker", _ => RestStock(chests, noAttrs)).Single() == ("ropewerks:coil-flax", 2),
                "three rests of a coil count as zero whole coils");
            var mixedChest = chests.Concat(new[] { ("ropewerks:coil-flax", 2, noAttrs) }).ToArray();
            check(RestStock(mixedChest, noAttrs) == 2 && Crafters.Short("ropemaker", _ => RestStock(mixedChest, noAttrs)).Length == 0,
                "two fresh coils alongside three rests count as two");
            var numberedFresh = new Dictionary<string, string> { ["blocks"] = "10" };
            var numberedChest = new[]
            {
                ("ropewerks:coil-flax", 1, new Dictionary<string, string> { ["blocks"] = "4" }),
                ("ropewerks:coil-flax", 2, new Dictionary<string, string> { ["blocks"] = "10" })
            };
            check(RestStock(numberedChest, numberedFresh) == 2,
                "full items with matching fresh attributes count while partial numbered rests do not");

            // #578. Builders know hand-craftable farm fold and barrack parts, and rock wildcards are not wood.
            foreach (string role in new[] { "hay", "parapet", "henbox", "trough", "flatroof", "stairs" })
                check(Handwork.Can(role), $"Handwork.Can allows {role}");
            check(Handwork.Wood("drystonefence-granite-ew-free") == null, "drystonefence rock variant is not treated as wood");
            check(Handwork.For("parapet", null, null, "oak") == "drystonefence-granite-ew-free", "parapet resolves to real granite drystone fence instead of oak");
            check(Handwork.For("door", null, null, "pine") == null && Handwork.For("door", null, null, "pine", anyDoor: true) == "door-solid-pine" &&
                Handwork.Plan(new Dictionary<string, int> { ["door-solid-pine"] = 1 }, new Dictionary<string, int> { ["log-placed-pine-ud"] = 1 }) is { Raw.Count: 0, Now.Work.Makes: "plank-pine" },
                "the first cottage gets a door of the wood that lies there, although its plan names none (#941)");
            check(Handwork.For("hay", null, null, "oak") == "hay-normal-ud", "hay resolves to hay-normal-ud without style override");
            check(Handwork.Of("drystonefence-obsidian-ew-free") == null && Handwork.Of("drystonefence-mixed-ew-free") == null, "un-craftable and mixed drystone fences are excluded from generic stone recipe");
            check(Material.Lying("stairs", "plankstairs-oak-up-east-free") == "plankstairs-oak-up-north-free", "oriented stairs map to chest form");
            check(Material.Lying("gate", "wattlegate-sticks-w-closed-left-free") == "wattlegate-sticks-n-closed-left-free", "oriented wattle gate maps to chest form");
            check(Handwork.Of("wattle-sticks-ew-free") is { Count: 5, Tool: "knife" } wf && wf.From.Single() == ("stick", 5), "wattle fence recipe matches");
            check(Handwork.Of("wattlegate-sticks-n-closed-left-free") is { Count: 1, Tool: "knife" } wg && wg.From.Single() == ("stick", 3), "wattle gate recipe matches");
            check(Handwork.Of("drystonefence-granite-ew-free") is { Count: 1, Tool: null } df && df.From.Single() == ("stone-granite", 6), "drystone fence recipe matches");
            check(Handwork.Of("henbox") is { Count: 1, Tool: null } hb && hb.From.Length == 2, "henbox recipe matches");
            check(Handwork.Of("trough-genericwood-small-ns") is { Count: 1, Tool: null } tr && tr.From.Single() == ("plank-oak", 3), "small trough recipe matches");
            check(Handwork.Of("plankstairs-oak-up-north-free") is { Count: 1, Tool: null } ps && ps.From.Single() == ("plank-oak", 3), "plank stairs recipe matches");
        }
        finally { Handwork.Learn(Array.Empty<Craft>()); Crafters.Take(Array.Empty<TradeFile>(), _ => false); Trade.Add(Crafters.All); }
    }
}
