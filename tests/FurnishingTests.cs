using VillageSample;

// #202. A villager furnishes an empty room. Every layout is checked again here, in another way than the search does it.
static class FurnishingTests
{
    static readonly string[] Duties = { "smith", "cook", "baker", "glass", "arborist", "home" };

    // Rows from north to south. A dot is floor, D a door, and everything else is wall or belongs to the player.
    internal static Chamber Read(params string[] rows)
    {
        var cells = rows.SelectMany((row, z) => row.Select((sign, x) => (sign, At: (X: x, Z: z)))).ToArray();
        return new(cells.Where(c => c.sign == '.').Select(c => c.At).ToHashSet(), cells.Where(c => c.sign == 'D').Select(c => c.At).ToHashSet());
    }

    // Rectangles, corners, pillars, and rooms where the player already put something down.
    internal static string[] Random(System.Random dice)
    {
        int wide = dice.Next(2, 9), deep = dice.Next(2, 8);
        var map = Enumerable.Range(0, deep + 2).Select(_ => new string('#', wide + 2).ToCharArray()).ToArray();
        for (int z = 1; z <= deep; z++) for (int x = 1; x <= wide; x++) map[z][x] = '.';
        if (wide > 4 && deep > 4 && dice.Next(3) == 0)
        {
            int w = dice.Next(1, wide - 2), d = dice.Next(1, deep - 2);
            bool east = dice.Next(2) == 0, south = dice.Next(2) == 0;
            for (int z = 0; z < d; z++) for (int x = 0; x < w; x++) map[south ? deep - z : 1 + z][east ? wide - x : 1 + x] = '#';
        }
        for (int n = dice.Next(4) == 0 ? dice.Next(1, 4) : 0; n > 0; n--) map[dice.Next(1, deep + 1)][dice.Next(1, wide + 1)] = 'x';
        for (int n = dice.Next(5) == 0 ? 2 : 1, tries = 0; n > 0 && tries < 99; tries++)
        {
            int side = dice.Next(4), x = side % 2 == 0 ? dice.Next(1, wide + 1) : side == 1 ? wide + 1 : 0, z = side % 2 == 1 ? dice.Next(1, deep + 1) : side == 2 ? deep + 1 : 0;
            int ix = Math.Clamp(x, 1, wide), iz = Math.Clamp(z, 1, deep);
            if (map[iz][ix] == '.' && map[z][x] == '#') { map[z][x] = 'D'; n--; }
        }
        return map.Select(r => new string(r)).ToArray();
    }

    // Walks through the room as a villager would, over the picture with everything in it. Null if all is well.
    internal static string Wrong(string[] rows, Placed[] layout)
    {
        var map = rows.Select(r => r.ToCharArray()).ToArray();
        foreach (var one in layout)
            foreach (var (x, z) in one.Cells)
            {
                if (map[z][x] != '.') return $"the {one.What.Name} stands on {map[z][x]}";
                map[z][x] = 'o';
            }
        char At(int x, int z) => z < 0 || z >= map.Length || x < 0 || x >= map[z].Length ? '#' : map[z][x];
        var next = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
        var doors = (from z in Enumerable.Range(0, map.Length) from x in Enumerable.Range(0, map[z].Length) where map[z][x] == 'D' select (x, z)).ToArray();
        foreach (var (x, z) in doors) if (next.Any(n => At(x + n.Item1, z + n.Item2) == 'o')) return "something stands in front of a door";
        var been = new HashSet<(int, int)>();
        void Walk(int x, int z) { if (At(x, z) == '.' && been.Add((x, z))) foreach (var (a, b) in next) Walk(x + a, z + b); }
        foreach (var (a, b) in next) if (been.Count == 0) Walk(doors[0].x + a, doors[0].z + b);
        foreach (var (x, z) in doors) if (!next.Any(n => been.Contains((x + n.Item1, z + n.Item2)))) return "a door cannot be used";
        int free = map.Sum(r => r.Count(c => c == '.'));
        if (been.Count != free) return $"{free - been.Count} places are cut off";
        foreach (var one in layout)
        {
            if (!one.Cells.Any(c => next.Any(n => been.Contains((c.X + n.Item1, c.Z + n.Item2))))) return $"nobody can stand at the {one.What.Name}";
            if (!one.What.Bed && !been.Contains(Furnishing.Step(one.At, one.Side))) return $"the {one.What.Name} looks at a wall";
        }
        return null;
    }

    // Every way to put these things down, for small rooms only.
    static bool Possible(string[] rows, Furniture[] things)
    {
        var free = Read(rows).Floor.ToArray();
        bool Next(List<Placed> done)
        {
            if (done.Count == things.Length) return Wrong(rows, done.ToArray()) is null or "" || Wrong(rows, done.Select(p => p.What.Bed ? p : p with { Side = Furnishing.Sides
                .Select(s => s.Side).FirstOrDefault(s => Wrong(rows, done.Select(q => q == p ? q with { Side = s } : q).ToArray())?.Contains($"the {p.What.Name} looks") != true) ?? "north" }).ToArray()) == null;
            foreach (var at in free)
                foreach (var (side, _, _) in Furnishing.Sides)
                {
                    done.Add(new(things[done.Count], at, side));
                    bool overlaps = done.SelectMany(p => p.Cells).GroupBy(c => c).Any(g => g.Count() > 1) || done[^1].Cells.Any(c => !free.Contains(c));
                    if (!overlaps && Next(done)) return true;
                    done.RemoveAt(done.Count - 1);
                }
            return false;
        }
        return Next(new());
    }

    // The search that every villager uses to find their workplace has to accept it, too.
    static string Unusable(string duty, Placed[] layout)
    {
        if (duty == "home") return null;
        var trade = Trade.All[duty];
        var parts = layout.Select(p => new Part(p.What.Kind, new Site(p.At.X, 4, p.At.Z, 0), null, !p.What.Chest ? null :
            trade.Goods.Where(g => g.Place == p.What.Place).Select(g => new Stock("game:" + g.Code, Math.Max(1, g.Count), g.Holds == null ? int.MaxValue : 100, g.Holds))
                .Concat(Enumerable.Repeat(default(Stock), 16)).Take(16).ToArray()));
        if (trade.Kind == "tree") parts = parts.Append(new Part("tree", new Site(20, 4, 20, 0)));
        var (places, problem) = TradePlaces.Home(new Site(1, 4, 1, 0), trade, parts, at => $"{at.X}/{at.Z}", new());
        return problem ?? (layout.All(p => places[p.What.Place] == new Site(p.At.X, 4, p.At.Z, 0)) ? null : "they would use something for another purpose");
    }

    // Puts one thing after the other down in this room, on foot. Null, or what they cannot get to.
    static string Stuck(Chamber room, Placed[] layout)
    {
        Fill Ground(Cell c) => c.Y < 4 || c.Y > 6 ? new(false, 1) : new(room.Floor.Contains((c.X, c.Z)), room.Floor.Contains((c.X, c.Z)) ? float.NaN : 1);
        Ways From(Func<Cell, Fill> fill, IEnumerable<Piece> more, Cell start)
        {
            var ground = new Ground(fill);
            return new(start, c => Ways.Sides(c).Select(s => ground.Step(c, ground.Feet(c), s.X - c.X, s.Z - c.Z)).Where(s => s != null).Select(s => new Ways.Link(s.Value)), 4000);
        }
        var inside = room.Doors.SelectMany(d => Furnishing.Sides.Select(s => (X: d.X + s.X, Z: d.Z + s.Z))).First(room.Floor.Contains);
        var entrance = new Cell(inside.X, 4, inside.Z);
        var left = new Rehearsal(Ground, From).Build(Plan.Of("room", Furnishing.Pieces(layout, 4), entrance), entrance, out int count);
        return left == null ? null : $"{count} things are left, such as {left}";
    }

    // The smith steps back from the anvil before they turn to something else.
    static string NoStand(Chamber room, Placed[] layout)
    {
        var used = layout.SelectMany(p => p.Cells).ToHashSet();
        Site At(string place) => layout.First(p => p.What.Place == place).At is var c ? new Site(c.X, 4, c.Z, 0) : null;
        bool Free(Site s) => room.Floor.Contains((s.X, s.Z)) && !used.Contains((s.X, s.Z));
        if (SmithShop.Stand(At("forge"), At("anvil"), Free).Face == null) return "nobody can work at the forge";
        return Furnishing.Sides.Select(s => At("anvil") with { X = At("anvil").X + s.X, Z = At("anvil").Z + s.Z }).Where(Free).All(s => SmithShop.Aisle(s, At("anvil"), Free) != null) ? null : "nobody gets away from the anvil";
    }

    // What they carry, and what the village remembers.
    static void Kept(Action<bool, string> check)
    {
        var smithy = Furnishing.Plan(Read("######", "#....#", "#....#", "#....#", "#....#", "###D##"), Furnishing.For("smith")).Layout;
        var pieces = Furnishing.Pieces(smithy, 4);
        var chest = new Dictionary<string, int> { ["chest-east"] = 3, ["anvil-copper"] = 1, ["forge"] = 1, ["ingotmold-blue-fired"] = 1, ["firewood"] = 4, ["drygrass"] = 1, ["stick"] = 9 };
        int Stack(string code) => code == "anvil-copper" ? 1 : 32;
        var load = Load.Of(pieces, new Dictionary<string, string>(), chest, Stack);
        check(load.Lacks.Count == 0 && load.Goods.Count == 6 && load.Goods["chest-east"] == 3 && load.Goods["firewood"] == 4, "a smith carries everything at once");
        chest["firewood"] = 3;
        chest.Remove("anvil-copper");
        load = Load.Of(pieces, new Dictionary<string, string>(), chest, Stack);
        check(load.Lacks.Count == 2 && load.Lacks["firewood"] == 4 && load.Lacks["anvil"] == 1, "and says what is missing: " + load.Wanting(c => c));
        var glass = Furnishing.Pieces(Furnishing.Plan(Read("#####", "#...#", "#...#", "#...#", "##D##"), Furnishing.For("glass")).Layout, 4);
        var tower = glass.Where(p => p.Role is "bloomery" or "flue").OrderBy(p => p.At.Y).ToArray();
        check(tower.Length == 2 && tower[1].Role == "flue" && tower[1].At == tower[0].At with { Y = 5 }, "the chimney stands on the bloomery");
        check(Material.Placed("oven", "clayoven-north", "west") == "clayoven-west" && Material.Placed("firepit", "drygrass", "west") == "firepit-cold" &&
            Material.Stands("firepit", "firepit-lit") && Material.Stands("anvil", "anvil-iron") && !Material.Stands("anvil", "forge"), "how things stand in the room");

        var centre = new Site(0, 4, 0, 0);
        string id = Guid.NewGuid().ToString("N"), person = Guid.NewGuid().ToString("N");
        var room = new Building(id, "smith", person, new(3, 4, 4, 0), 0, new()) { Things = pieces, From = new(9, 4, 9, 0),
            Places = smithy.ToDictionary(p => p.What.Place, p => new Site(p.At.X, 4, p.At.Z, 0)) };
        var village = Register.Found("w", "owner", "Test", centre).Build(room);
        var read = Register.Decode(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(village), "w").Buildings.Single();
        check(read.Room && read.Things.SequenceEqual(pieces) && read.Places.Count == 7 && read.Places.All(p => room.Places[p.Key] == p.Value) && read.From == room.From, "the village remembers a room and what goes where");
        check(village.Vacate(person).Buildings == null && Register.Found("w", "owner", "Test", centre).Vacate(person).Buildings == null, "nobody else has to wait for a villager who is gone");
        check(village.Settle(new Workshop(person, "Bera", "smith", room.Places)).Buildings == null, "whoever has a workplace needs no room any more");
        var finished = village.Build(room with { Done = true });
        check(finished.Vacate(person).Buildings.Length == 1 && finished.Settle(new Workshop(person, "Bera", "smith", room.Places)).Buildings.Length == 1, "a finished room is remembered");
        var kept = village.Build(new Building(Guid.NewGuid().ToString("N"), "smith", village.Id, room.At, 0, new()) { Things = Array.Empty<Piece>(), Places = new(), From = room.From, Done = true });
        check(Register.Decode(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(kept), "w").Buildings.Count(b => b.Kept(village.Id)) == 1 && !room.Kept(village.Id), "the player may keep a room for something else");
        var house = new Building(Guid.NewGuid().ToString("N"), "small-house", person, new(3, 4, 4, 0), 0, new());
        check(!System.Text.Json.JsonSerializer.Serialize(house).Contains("Things") && !house.Room, "a house is still saved as before");
        check(new[] { room with { From = null }, room with { Plan = "potter" }, room with { Things = new Piece[] { null } }, room with { Things = new[] { new Piece(new(1, 4, 1), "throne") } } }
            .All(b => Building.Usable(new[] { b }, Estate.New(centre)) == null), "a room that nobody can read is forgotten");
        check(new Workshop(person, "Bera", "smith", room.Places).Valid(Estate.New(centre)), "it becomes the workplace of the smith");

        var note = new OrderNote("smith", Guid.NewGuid().ToString("N"), "furnish", new() { ["supply"] = room.From, ["site"] = room.At, ["store"] = room.From }, new() { ["part"] = 3 })
            { Slots = Array.Empty<int>(), House = id };
        check(note.Furnishes && note.Aside && OrderNote.Load(note.Save()) is { Furnishes: true } again && again.Job.Procedure == "furnishing" && again.Home(4, "game:tongs") == ("supply", -1),
            "furnishing goes on after the game was closed, and the rest goes back into its chest");
        check(OrderNote.Load((note with { Places = new() { ["site"] = room.At } }).Save()) == null, "a broken note does not");
        check(!(note with { Duty = "builder" }).Furnishes && (note with { Duty = "builder" }).Job.Procedure == "building", "a builder still builds");
    }

    // The same in Society Sim: they look at the room, get the things, and set them up. The game is closed in between.
    internal static async Task Simulated(Action<bool, string> check)
    {
        string order = Guid.NewGuid().ToString("N");
        using var sim = await SpecialistTests.Hire("smith", order);
        var terms = sim.Survey.Grant.Terms;
        var chest = new Site(7, 4, 1, 0);
        var view = sim.Survey with { Sites = new[] { new WorkSite("site", new Site(4, 4, 8, 0), 6, true, false), new WorkSite("supply", chest, 2, true, false),
            new WorkSite("store", chest, 2, true, true), sim.Survey.Sites.Single(s => s.Name == "bed") } };
        var job = Society.Actions.FurnishJob("smith", order);
        string stage = job.First;
        var seen = new List<string>();
        for (int part = 0; part < 2; part++)
        {
            using var work = new Society.Actions(terms.World, terms.Person, "smith-" + order) { Survey = view };
            while (true)
            {
                var s = await work.NextOf(job, stage);
                if (part == 0 && s.Offer.Verb == "furnish") break;
                check(await work.Settle(s, true, 4) == "completed", s.Offer.Verb + " at " + s.Target);
                seen.Add(s.Offer.Verb + "/" + s.Target);
                if (s.Offer.Verb == "deposit") break;
                if (s.Offer.Verb != "walk") stage = Society.Actions.OutputOf(job, stage);
            }
            if (part == 0) check(await Society.ResidentClock.Reconcile(terms.World, terms.Person, job, stage, false, new Site(5, 4, 8, 0)) == Reconciled.Open, "the room is not finished");
        }
        check(string.Join(" ", seen) is var way && way.StartsWith("walk/site look/site walk/supply gather/supply walk/site ") && way.EndsWith("furnish/site walk/store deposit/store"), way);
    }

    internal static void Run(Action<bool, string> check)
    {
        Kept(check);
        check(Furnishing.For("potter") == null && Furnishing.For("smith").Length == 7 && Furnishing.For("smith")[4].Name == "anvil", "what a trade needs in a room");
        var small = Read("####", "#..#", "#D##");
        check(Furnishing.Plan(small, Furnishing.For("cook")).Problem?.Contains("too small") == true, "a room that is too small");
        check(Furnishing.Plan(Read("####", "#..#", "####"), Furnishing.For("cook")).Problem == "This room has no door.", "a room without a door");
        check(Furnishing.Plan(Read("#####", "#.#.#", "#D###"), Furnishing.For("cook")).Problem == "Not every part of this room can be reached.", "a room in two parts");
        var some = Furnishing.Plan(Read("#####", "#...#", "#...#", "##D##"), Furnishing.For("smith"));
        check(some.Layout == null && some.Problem.StartsWith("This room is too small. There is no room for the "), "says what does not fit: " + some.Problem);

        var dice = new System.Random(202);
        var fits = Duties.ToDictionary(d => d, _ => 0);
        int rooms = 0, proven = 0, made = 0;
        long slowest = 0;
        for (; rooms < 60; rooms++)
        {
            var rows = Random(dice);
            var room = Read(rows);
            foreach (string duty in Duties)
            {
                var things = Furnishing.For(duty);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var (layout, problem) = Furnishing.Plan(room, things);
                slowest = Math.Max(slowest, watch.ElapsedMilliseconds);
                string where = $"\n{duty}\n" + string.Join("\n", rows);
                if (layout == null)
                {
                    if (string.IsNullOrEmpty(problem)) throw new Exception("No reason." + where);
                    if (room.Floor.Count > 9 || things.Length > 3) continue;
                    if (!problem.StartsWith("Not every") && Possible(rows, things)) throw new Exception("There is a way." + where);
                    proven++;
                    continue;
                }
                if ((Wrong(rows, layout) ?? Unusable(duty, layout) ?? Stuck(room, layout) ?? (duty == "smith" ? NoStand(room, layout) : null)) is { } wrong)
                    throw new Exception($"{wrong}.{where}\n" + string.Join(", ", layout.Select(p => $"{p.What.Name} {p.At} {p.Side}")));
                if (!Furnishing.Plan(room, things).Layout.SequenceEqual(layout)) throw new Exception("Not the same a second time." + where);
                fits[duty]++;
                made++;
            }
        }
        check(made > 200 && fits.All(f => f.Value > 30), $"{made} layouts for {rooms} rooms: " + string.Join(", ", fits.Select(f => $"{f.Key} {f.Value}")) + $". Slowest {slowest} ms");
        check(proven > 5, $"{proven} times there really was no way");

        // The checks have to notice something wrong.
        string[] plain = { "#####", "#...#", "#...#", "#...#", "##D##" };
        var chest = new Furniture("store", "chest", "store chest");
        Placed Chest(int x, int z, string side = "south") => new(chest, (x, z), side);
        check(Wrong(plain, new[] { Chest(2, 3) }) == "something stands in front of a door", "a chest in front of the door is wrong");
        check(Wrong(plain, new[] { Chest(2, 1), Chest(1, 2) }) == "1 places are cut off", "a corner behind chests is wrong");
        check(Wrong(plain, new[] { Chest(1, 1, "north") })?.Contains("looks at a wall") == true, "a chest that looks at a wall is wrong");
        check(Wrong(plain, new[] { Chest(1, 1), Chest(1, 1) }) != null && Wrong(plain, new[] { Chest(0, 0) }) != null, "two things in one place, or one in a wall");
    }
}
