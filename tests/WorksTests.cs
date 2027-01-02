using VillageSample;

// #528, #602. Several buildings at a time: which one comes first, and what each leaves in the chest for the next.
static class WorksTests
{
    internal static void Run(Action<bool, string> check)
    {
        Building B(string id, string plan = "home", bool done = false, bool mends = false, bool quit = false) => new(id, plan, "p" + id, new(0, 3, 0, 0), 0, new()) { Done = done, Mends = mends, Quit = quit };
        string Order(bool cold, params Building[] all) => string.Join(" ", Works.InOrder(all, () => cold).Select(b => b.Id));
        check(Order(false) == "" && Works.InOrder(null, () => true).Length == 0 && Order(false, B("a", done: true), B("b", quit: true), B("c")) == "c", "what stands or is given up is no work any more");
        check(Order(false, B("a"), B("b", "kiln"), B("c")) == "a b c", "they keep the order in which they began");
        check(Order(false, B("a"), B("b", "wall"), B("c", "wall", mends: true)) == "c a b", "a hole in the wall comes before a house");
        check(Order(true, B("k", "kiln"), B("a"), B("c", "wall", mends: true)) == "a c k", "but not before a roof for somebody who has none");
        check(Order(true, B("a") with { Razes = true }, B("c", "wall", mends: true)) == "c a", "a house that they pull down is no roof for anybody");

        string Near(string last, params Building[] all) => string.Join(" ", Works.InOrder(all, () => true, b => b.Id == last).Select(b => b.Id));
        check(Near("b", B("a") with { Asked = true }, B("b"), B("c")) == "b a c" && Near("b", B("b")) == "b", "a house that lacks only its door is finished before any other takes the wood, when the village says so (#910)");

        // Every load and every step of a builder writes the building down again. It must not go to the end of the row by that.
        string Id() => Guid.NewGuid().ToString("N");
        var (one, two, three) = (Id(), Id(), Id());
        Building At(string id) => new(id, "home", Id(), new(3, 4, 3, 0), 0, new());
        var village = Register.Found("w", "owner", "Oak", new Site(0, 4, 0, 0)).Build(At(one)).Build(At(two)).Build(At(three));
        var later = village.Build(village.Buildings[0] with { Used = new() { ["wall"] = "planks-oak-ud" } }).Build(village.Buildings[1] with { Evened = true });
        check(later.Buildings.Length == 3 && later.Buildings[0].Used.Count == 1 && later.Buildings[1].Evened && Works.InOrder(later.Buildings, () => false).Select(b => b.Id).SequenceEqual(new[] { one, two, three }), "a building keeps its place while somebody works on it");

        Load L(Dictionary<string, int> chest, int most, params (string Role, int Count)[] parts) => Load.Of(parts.SelectMany(p => Enumerable.Range(0, p.Count).Select(i => new Piece(new(i, 0, 0), p.Role))), new Dictionary<string, string>(), chest, _ => 64, most: most);
        string Rest(Dictionary<string, int> chest, Load first, Func<string, bool> makes, Dictionary<string, int> meant = null) => string.Join(" ", Works.Rest(chest, first, makes, meant).OrderBy(r => r.Key).Select(r => r.Key + ":" + r.Value));
        Dictionary<string, int> Lies(params (string, int)[] all) => all.ToDictionary(a => a.Item1, a => a.Item2);
        var planks = Lies(("planks-birch-ud", 100), ("stick", 5));
        check(Rest(planks, L(planks, 20, ("wall", 60)), _ => true) == "planks-birch-ud:80 stick:5", "the first building keeps its next load, and the other one gets the rest");
        check(Rest(planks, L(planks, 20, ("wall", 60)), _ => false) == "planks-birch-ud:40 stick:5", "of what nobody can make again it keeps all that it needs");
        var few = Lies(("slantedroofing-birch-east-free", 30), ("drygrass", 12));
        var waits = L(few, int.MaxValue, ("wall", 1), ("roof", 20));
        check(waits.Goods.Count == 0 && waits.Lacks.ContainsKey("wall") && Rest(few, waits, _ => true) == "drygrass:12 slantedroofing-birch-east-free:10", "while it waits for something, the rest that it needs stays there");
        // #608. Cobblestone of what lies around.
        check(Handwork.Of("cobblestone-granite", have: Lies(("clay-red", 4))) is { Count: 2, Tool: null } press && press.From.Contains(("stone-granite", 8)) && press.From.Contains(("clay-red", 1)), "eight stones and any clay make two blocks");
        check(Handwork.Of("cobblestone-coral") == null && Handwork.Wood("cobblestone-granite") == null, "but not of coral, and a rock is no wood");
        check(Masonry.Rock(25, Lies(("stone-granite", 112), ("stone-basalt", 300), ("clay-blue", 13))) == "basalt", "they take the rock that there is most of");
        check(Masonry.Rock(25, Lies(("stone-granite", 90), ("clay-blue", 13))) == null && Masonry.Rock(25, Lies(("stone-granite", 300), ("clay-blue", 6), ("clay-red", 6))) == null, "and nobody begins with too few stones or too little clay");
        check(Masonry.Rock(4, Lies(("stone-granite", 16), ("clay-blue", 2)), "granite") == "granite" && Masonry.Rock(4, Lies(("stone-granite", 15), ("clay-blue", 2)), "granite") == null, "in the middle of it they count what is still missing");
        var stony = new Dictionary<string, string[]> { ["wall"] = new[] { "log-placed-oak-ud" }, ["wall.base"] = new[] { "cobblestone-andesite", "log-placed-oak-ud" } };
        check(Handwork.For("wall.base", null, stony, "birch") is { } low && Handwork.Wood(low) == "birch", "without stones the lowest row is of wood");
        check(Handwork.For("wall.base", null, stony, "birch", rock: "granite") == "cobblestone-granite", "with stones it is of the rock of the land");
        // #889
        check(Handwork.For("parapet", null, null, "birch", stone: "andesite") == "drystonefence-andesite-ew-free" && Handwork.For("halfstone", null, null, "birch", stone: "limestone") == "cobblestoneslab-limestone-down-free" &&
            Handwork.For("parapet", null, null, "birch", stone: "obsidian") == "drystonefence-granite-ew-free" && Handwork.For("parapet", null, null, "birch", stone: "") == "drystonefence-granite-ew-free", "a stone fence and a slab are of the stones that lie there");
        check(Handwork.Plan(new Dictionary<string, int> { [Handwork.For("parapet", null, null, "birch", stone: "andesite")] = 5 }, new Dictionary<string, int>()).Raw is { Count: 1 } loose889 && loose889["stone-andesite"] == 30, "and those are what somebody goes for");
        check(new[] { "parapet", "coping", "corbel", "straw", "trunk", "hurdle", "halfboard", "halfstone", "ladder" }.All(r => Handwork.Can(r) && Handwork.For(r, null, null, "birch", stone: "chalk") is { } code && Material.Fits(r, code) && (Handwork.Of(code) != null || Handwork.Star(code, Handwork.Logs) != null)),
            "villagers make every new part of the pattern book by hand");
        var foot = Building.Drawn(Plan.Draw("home", new[] { new Piece(new(0, 0, 0), "wall.base"), new Piece(new(1, 0, 0), "wall.base"), new Piece(new(0, 1, 0), "wall") }, new[] { new Cell(0, 0, 1) }, new Cell(0, 0, 1), stony, way: "north"));
        var plenty = Lies(("stone-granite", 40), ("clay-blue", 3));
        check(Masonry.Used(foot, false, () => plenty) is { Count: 1 } used && used["wall.base"] == "cobblestone-granite" && Masonry.Used(foot, true, () => plenty).Count == 0, "whoever has no roof does not go for stones first");
        check(Load.Of(foot.Pieces, new Dictionary<string, string> { ["wall.base"] = "cobblestone-granite" }, Lies(("log-placed-oak-ud", 40)), _ => 64, stony, grows: c => Handwork.Rock(c) == null) is { Goods.Count: 0 } wait && wait.Lacks["wall.base"] == 2, "and the builder waits for them instead of taking logs");

        // #599. A bank of earth out of its own ditch. Logs in the same chest are for something else.
        var bank = new Dictionary<string, string[]> { ["wall"] = new[] { Handwork.Packed, "log-placed-*-ud" } };
        Load Bank(Dictionary<string, int> chest, bool digs) => Load.Of(Enumerable.Range(0, 20).Select(i => new Piece(new(i, 0, 0), "wall")).Concat(digs ? new[] { new Piece(new(0, -1, 5), "dig") } : Array.Empty<Piece>()), new Dictionary<string, string>(), chest, _ => 64, bank, 0, c => c == Handwork.Packed);
        check(Bank(Lies(("log-placed-oak-ud", 60)), true) is { } digging && digging.Lacks.GetValueOrDefault("wall") == 20 && !digging.Goods.ContainsKey("log-placed-oak-ud"), "as long as they dig the bank takes no logs");
        check(Bank(Lies(("log-placed-oak-ud", 60), ("soil-medium-none", 18), ("packeddirt", 6)), false) is { Goods.Count: 0 } pressing && pressing.Lacks.GetValueOrDefault("wall") == 20, "with enough soil they press it first");
        check(Bank(Lies(("log-placed-oak-ud", 60), ("packeddirt", 30)), false).Goods.GetValueOrDefault(Handwork.Packed) == 20, "then the bank is of earth");
        check(Bank(Lies(("log-placed-oak-ud", 60), ("soil-medium-none", 6)), false).Goods.GetValueOrDefault("log-placed-oak-ud") == 20, "where the ditch gave too little they do not wait for ever");
        // #689. Walls of cob, roofs of sod, and walls of logs that lie on each other.
        var cob = new Dictionary<string, string[]> { ["wall"] = new[] { Handwork.Cob, "planks-*-ud" }, ["roof"] = new[] { "slantedroofing-sod-*-free", "slantedroofing-*-east-free" } };
        var wooden = new Dictionary<string, string[]> { ["wall"] = new[] { Handwork.Logs, "planks-*-ud" }, ["roof"] = new[] { "slantedroofing-thatch-*-free" } };
        string Of(string code, Dictionary<string, int> have, params string[] land) => Handwork.Of(code, have: have, lies: land.Contains).From[0].Code;
        check(Of(Handwork.Cob, Lies(("soil-low-none", 4)), "soil-medium-none") == "soil-low-none" && Of(Handwork.Cob, Lies(("soil-low-none", 3)), "soil-verylow-none") == "soil-verylow-none" && Of(Handwork.Cob, Lies()) == "soil-medium-none", "cob is made of the earth that they have, or else of the earth that they can dig");
        check(Handwork.Suits(Handwork.Cob, cob) && Handwork.Suits(Handwork.Turfed, cob) && !Handwork.Suits(Handwork.Cob, wooden) && !Handwork.Suits(Handwork.Turfed, wooden) && Handwork.Suits("planks-oak-ud", wooden), "nobody makes cob or sod for a house of something else");
        check(Handwork.For("wall", null, cob, "birch") == Handwork.Cob && Handwork.For("wall", null, cob, "birch", can: c => !Handwork.OfEarth(c)) is { } boards && Handwork.Wood(boards) == "birch", "without earth or grass the walls are of boards");
        var hut = Building.Drawn(Plan.Draw("home", new[] { new Piece(new(0, 0, 0), "wall"), new Piece(new(1, 0, 0), "wall.gable"), new Piece(new(0, 1, 0), "roof", "north") }, new[] { new Cell(0, 0, 1) }, new Cell(0, 0, 1), cob, way: "north"));
        check(Masonry.Earthen(hut) is { Count: 3 } earthen && earthen["wall"] == Handwork.Cob && earthen["wall.gable"] == Handwork.Cob && earthen["roof"] == Handwork.Turfed, "what is meant to be of earth is of earth from the first block on");
        check(Load.Of(hut.Pieces, Masonry.Earthen(hut), Lies(("planks-birch-ud", 9), ("slantedroofing-thatch-east-free", 2)), _ => 64, cob, grows: _ => true) is { Goods.Count: 0 } without && without.Lacks["wall"] == 1 && without.Lacks["roof"] == 1, "and not of the boards and the thatch that are left over");
        Load Laid(params (string, int)[] chest) => Load.Of(Enumerable.Range(0, 20).Select(i => new Piece(new(i, 0, 0), "wall", "east")), new Dictionary<string, string>(), Lies(chest), _ => 64, wooden, grows: c => Handwork.Of(c) != null);
        check(Laid(("planks-birch-ud", 90)) is { Goods.Count: 0 } logless && logless.Lacks["wall"] == 20 && Laid(("planks-birch-ud", 90), ("log-placed-birch-ud", 8)).Goods is { Count: 1 } logs && logs["log-placed-birch-ud"] == 8, "a wall of logs takes the logs that are there, and never boards");
        check(Material.Placed("wall", "log-placed-birch-ud", "east") == "log-placed-birch-we" && Material.Placed("wall", "log-placed-birch-ud", "north") == "log-placed-birch-ns" && Material.Placed("wall", "log-placed-birch-ud", "") == "log-placed-birch-ud" && Material.Placed("wall", "planks-birch-ud", "east") == "planks-birch-ud", "the logs lie along the wall, and at a corner they stand");
        check(Rest(few, waits, _ => true, Lies(("drygrass", 8))) == "drygrass:4 slantedroofing-birch-east-free:10", "and so does the grass that somebody makes something of for it");
    }
}
