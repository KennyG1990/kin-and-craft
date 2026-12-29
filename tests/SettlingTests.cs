using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using VillageSample;

// #633, #624, #625, #574. Room classification precedence, valley plot diversity, and garden roof-edge clearance.
internal static class SettlingTests
{
    static string FindPath(string relative)
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (string dir = start; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
            {
                string candidate = Path.Combine(dir, relative);
                if (File.Exists(candidate)) return candidate;
            }
        }
        throw new FileNotFoundException("Could not locate " + relative);
    }

    internal static void Run(Action<bool, string> check)
    {
        // #633. storeroom (storage: 2) must come after entrancehall, landing, hallway, and lobby in villagerrooms.json.
        using (var doc = JsonDocument.Parse(File.ReadAllText(FindPath(Path.Combine("Villagers", "assets", "kinandcraft", "config", "villagerrooms.json")))))
        {
            var rooms = doc.RootElement.GetProperty("rooms").EnumerateArray().ToArray();
            int storeroom2 = -1, storeroom3 = -1;
            int lastHall = -1;
            for (int i = 0; i < rooms.Length; i++)
            {
                string name = rooms[i].GetProperty("name").GetString();
                if (name == "storeroom" && rooms[i].TryGetProperty("least", out var least) && least.TryGetProperty("storage", out var st))
                {
                    if (st.GetInt32() == 2) storeroom2 = i;
                    if (st.GetInt32() == 3) storeroom3 = i;
                }
                if (name is "entrancehall" or "landing" or "hallway" or "lobby") lastHall = i;
            }
            check(storeroom3 >= 0 && storeroom3 < lastHall && storeroom2 > lastHall,
                $"#633 storeroom(3)={storeroom3} stays first, while storeroom(2)={storeroom2} follows halls (lastHall={lastHall})");
        }

        // #624, #625. Exact Homes.Valley terrain across three plan footprints (compact 5x5, medium 7x6, larger 9x7).
        const int People = 200, Reach = 40;
        int River(int z) => 22 + (int)Math.Round(5 * Math.Sin(z / 9.0));
        int? Level(int x, int z) => x >= River(z) && x < River(z) + 5 ? null : (int)Math.Max(0, 7 - Math.Sqrt((x + 26) * (x + 26) + (z + 20) * (z + 20)) / 3);
        var houses = new[] { (X: -3, Z: -9), (X: 6, Z: -3), (X: -9, Z: 3) };
        var taken = houses.SelectMany(h => from x in Enumerable.Range(h.X, 7) from z in Enumerable.Range(h.Z, 6) select (X: x, Z: z)).ToArray();
        var built = taken.ToHashSet();
        var road = Enumerable.Range(-Reach, 2 * Reach + 1).Select(x => (X: x, Z: 13 + x / 8)).ToArray();
        var on = road.ToHashSet();
        var trunks = (from x in Enumerable.Range(-38, 30) from z in Enumerable.Range(18, 20) where (x * 7 + z * 13) % 11 == 0 select (X: x, Z: z)).ToArray();
        var trees = trunks.ToHashSet();
        int? Free(int x, int z) => on.Contains((x, z)) || built.Contains((x, z)) || trees.Contains((x, z)) ? null : Level(x, z);
        var water = (from z in Enumerable.Range(-70, 141) from w in Enumerable.Range(0, 5) select (X: River(z) + w, Z: z)).ToArray();
        var (toWater, toPath, toOthers, woods) = (Settling.Near(water), Settling.Near(road), Settling.Near(taken), Settling.Woods(trunks));

        Plan BoxPlan(string name, int w, int d)
        {
            string top = new string('#', w);
            string mid = "#" + new string('.', w - 2) + "#";
            string doorRow = "#" + new string('#', (w - 3) / 2) + "D" + new string('#', w - 3 - (w - 3) / 2) + "#";
            string openDoor = "#" + new string('#', (w - 3) / 2) + "\"" + new string('#', w - 3 - (w - 3) / 2) + "#";
            var ground = Enumerable.Repeat(top, d).ToArray();
            var lvl0 = new[] { top }.Concat(Enumerable.Repeat(mid, d - 2)).Append(doorRow).ToArray();
            var lvl1 = new[] { top }.Concat(Enumerable.Repeat(mid, d - 2)).Append(openDoor).ToArray();
            var lvl2 = Enumerable.Repeat(new string('r', w), d).ToArray();
            string JsonArr(string[] rows) => "[" + string.Join(",", rows.Select(r => JsonSerializer.Serialize(r))) + "]";
            return Plan.Read(
                $"{{\"name\":\"{name}\",\"signs\":{{\"#\":\"wall\",\"D\":\"door south\",\"r\":\"roof east\"}},\"ground\":{JsonArr(ground)},\"levels\":[{JsonArr(lvl0)},{JsonArr(lvl1)},{JsonArr(lvl2)}]}}");
        }

        foreach (var (name, w, d) in new[] { ("tiny-5x5", 5, 5), ("cottage-7x6", 7, 6), ("hall-9x7", 9, 7) })
        {
            var plan = BoxPlan(name, w, d);
            var all = Plots.All(plan, (0, 0), Reach, Free, taken, road);
            double[] Facts(Plots.Plot p)
            {
                var there = plan.Turned(p.Turn);
                int x = p.Corner.X + there.Wide / 2, z = p.Corner.Z + there.Deep / 2;
                return new[] { toWater(x, z), toOthers(x, z), Settling.Middle(Math.Sqrt(x * x + z * z), Reach), toPath(x, z), (Math.Clamp(p.Corner.Y, -8, 8) + 8) / 16.0, woods(x, z) };
            }
            (Plots.Plot Plot, string[] Why)[] Choices(Func<int, string[]> traits) =>
                Enumerable.Range(0, People).Select(n => new Settling(n * 37 + 5, traits(n)).Order(all, Facts).First()).ToArray();
            var chosen = Choices(_ => null);
            var plain = all.MinBy(p => p.Cost).Corner;
            static bool Beside(Cell a, Cell b) => Math.Abs(a.X - b.X) < 4 && Math.Abs(a.Z - b.Z) < 4;
            int same = chosen.Count(c => Beside(c.Plot.Corner, plain));
            int most = chosen.Max(c => chosen.Count(o => Beside(o.Plot.Corner, c.Plot.Corner)));
            check(same * 5 < People && most * 8 <= People, $"#624/#625 {name}: same={same}/200 (<40), most={most}/200 (<=25)");
            check(Choices(_ => null).Select(c => c.Plot).SequenceEqual(chosen.Select(c => c.Plot)), $"#624 {name}: deterministic repeat");
            bool honest = true;
            for (int n = 0; n < People; n++)
                foreach (string why in chosen[n].Why)
                {
                    bool no = why.StartsWith("no", StringComparison.Ordinal);
                    string kind = no ? why[2..] : why;
                    double fact = Facts(chosen[n].Plot)[Array.IndexOf(Settling.Kinds, kind)];
                    var likes = new Settling(n * 37 + 5);
                    if (no ? likes[kind] >= 0 || fact > .5 : likes[kind] <= 0 || fact < .5) honest = false;
                }
            check(honest, $"#624 {name}: all stated plot reasons match traits and terrain facts");
            double Mean(string kind, Func<int, string[]> traits) => Choices(traits).Average(c => Facts(c.Plot)[Array.IndexOf(Settling.Kinds, kind)]);
            double social = Mean("neighbours", _ => new[] { "friendly" }), shy = Mean("neighbours", _ => new[] { "gruff" });
            check(social >= shy + .15, $"#624 {name}: friendly={social:0.00} >= gruff={shy:0.00}+0.15");
            var byWater = chosen.Select((c, n) => (Like: new Settling(n * 37 + 5)["water"], Close: Facts(c.Plot)[0])).ToArray();
            double fond = byWater.Where(b => b.Like > .3).Average(b => b.Close), not = byWater.Where(b => b.Like < -.3).Average(b => b.Close);
            check(fond >= not + .15, $"#624 {name}: water-lovers={fond:0.00} >= water-avoiders={not:0.00}+0.15");
        }

        // #624/#625 regression: duplicate (X,Z) rotations of Worse == least must never push Worse > least into Take(seen).
        var fewPlots = new List<Plots.Plot>();
        for (int t = 0; t < 4; t++)
        {
            fewPlots.Add(new Plots.Plot(new Cell(0, 0, 0), t, 120, 40) { Roomy = true, Reached = true });
            fewPlots.Add(new Plots.Plot(new Cell(1, 0, 0), t, 120, 40) { Roomy = true, Reached = true });
        }
        // High-attractiveness !Roomy (Worse=1) and !Reached (Worse=2) plots should NEVER beat Worse=0.
        for (int i = 2; i < 20; i++)
        {
            fewPlots.Add(new Plots.Plot(new Cell(i, 0, 0), 0, 0, 0) { Roomy = false, Reached = true });
            fewPlots.Add(new Plots.Plot(new Cell(i, 0, 2), 0, 0, 0) { Roomy = true, Reached = false });
        }
        bool keptTier = Enumerable.Range(0, 50).All(seed =>
        {
            var picked = new Settling(seed).Order(fewPlots, p => p.Corner.X < 2
                ? new[] { 0.0, 0.0, 0.0, 0.0, 0.5, 0.0 }
                : new[] { 1.0, 1.0, 1.0, 1.0, 0.9, 1.0 }).First().Plot;
            return picked.Roomy && picked.Reached;
        });
        check(keptTier, "#624/#625 Settling.Order never promotes Worse > least (!Roomy or !Reached) past valid duplicate rotations");

        // #574. Garden tilth beds stay clear of overhanging eaves while still permitting levelable 1-2 block slopes.
        var house = Plan.Read("""
        {
          "name": "roofed-house",
          "signs": {"#": "wall", "D": "door south", "r": "roof south"},
          "ground": [".###.", ".###.", ".###.", "....."],
          "levels": [
            [".###.", ".#.#.", ".#D#.", "....."],
            [".###.", ".#.#.", ".#\"#.", "....."],
            ["rrrrr", "rrrrr", "rrrrr", "rrrrr"]
          ]
        }
        """).Moved(new Cell(0, 0, 0));
        var garden = Plan.Read("""
        {
          "name": "test-garden",
          "signs": {"f": "fence", "+": "gate east"},
          "ground": ["ffff", "f..f", "f..f", "ffff"],
          "tilth": [1,1, 2,1, 1,2, 2,2],
          "exit": [3, 0, 1],
          "way": "east",
          "levels": [
            ["ffff", "f..+", "f..f", "ffff"],
            ["....", "....", "....", "...."]
          ]
        }
        """);
        var houseTaken = house.Space.Select(c => (c.X, c.Z)).Distinct().ToHashSet();
        var eaveCols = house.Space.Where(c => c.Y >= 2).Select(c => (c.X, c.Z)).ToHashSet();
        var plots = Plots.All(garden, (0, 0), 16, (_, _) => 0, houseTaken,
            tills: (x, z, _) => !eaveCols.Contains((x, z)) && !(x == 12 && z == 12));
        // Separate slope check: a gentle 1-2 block diggable soil mound on x>=10 lets garden level down to y=0.
        var slopedPlots = Plots.All(garden, (12, 0), 4, (x, _) => x is 12 or 13 ? 1 : 0, houseTaken,
            soft: (_, _) => 2, tills: (_, _, _) => true);
        check(plots.Count > 0 && plots.All(p =>
        {
            var placed = garden.Turned(p.Turn).Moved(p.Corner);
            bool outsideEaves = placed.Tilth.All(t => houseTaken.All(h => Math.Abs(t.X - h.X) > 3 || Math.Abs(t.Z - h.Z) > 3));
            bool avoidsObstruction = placed.Tilth.All(t => !(t.X == 12 && t.Z == 12));
            return outsideEaves && avoidsObstruction;
        }) && slopedPlots.Count > 0, "#574 camp gardens keep tilth clear of eaves/overhangs while accepting levelable 1-block soil slopes");
    }
}
