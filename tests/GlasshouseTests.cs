using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VillageSample;
using VillageSample.Library;

// Offline regression checks for #581 greenhouse gating, real-glass Load.Of/Stands, and shelter layout/rehearsal.
static class GlasshouseTests
{
    static string ModulesFolder()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (string dir = start; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
            {
                string candidate = Path.Combine(dir, "Villagers", "assets", "kinandcraft", "config", "villagermodules");
                if (File.Exists(Path.Combine(candidate, "shared.json"))) return candidate;
            }
        }
        throw new DirectoryNotFoundException("Could not locate villagermodules folder.");
    }

    static Ways Walkable(Plan plan, Func<Cell, Fill> fill, IEnumerable<Piece> more, Cell start)
    {
        var ground = new Ground(fill);
        var open = more.Where(p => p.Opens).ToDictionary(p => p.At, p => p.Side is "north" or "south");
        int x0 = plan.Corner.X - 6, x1 = plan.Corner.X + plan.Wide + 5;
        int z0 = plan.Corner.Z - 6, z1 = plan.Corner.Z + plan.Deep + 5;
        IEnumerable<Ways.Link> Links(Cell c)
        {
            foreach (var side in Ways.Sides(c).Where(s => s.X >= x0 && s.X <= x1 && s.Z >= z0 && s.Z <= z1))
                if (ground.Step(c, ground.Feet(c), side.X - c.X, side.Z - c.Z) is { } next) yield return new(next);
                else if (open.TryGetValue(side, out bool along) && along == (side.X == c.X))
                    yield return new(new(2 * side.X - c.X, c.Y, 2 * side.Z - c.Z), 2, side);
        }
        return new(start, Links, 4000);
    }

    internal static void Run(Action<bool, string> check)
    {
        // 1. Planning gate (#581).
        check(!Glasshouse.MayPlan(hasGlassmaker: false, glassCount: 64, hasFurnaceAndQuartz: true, alreadyExists: false),
            "refuses greenhouse planning without a glassmaker even when glass and furnace exist");
        check(!Glasshouse.MayPlan(hasGlassmaker: true, glassCount: 0, hasFurnaceAndQuartz: false, alreadyExists: false),
            "refuses greenhouse planning when village has a glassmaker but zero glass and no bloomery quartz");
        check(!Glasshouse.MayPlan(hasGlassmaker: true, glassCount: 16, hasFurnaceAndQuartz: false, alreadyExists: true),
            "refuses second greenhouse planning when one already exists");
        check(Glasshouse.MayPlan(hasGlassmaker: true, glassCount: 16, hasFurnaceAndQuartz: false, alreadyExists: false),
            "allows greenhouse planning with glassmaker and real glass in stock");
        check(Glasshouse.MayPlan(hasGlassmaker: true, glassCount: 0, hasFurnaceAndQuartz: true, alreadyExists: false),
            "allows greenhouse planning with glassmaker, bloomery, and quartz ready to smelt");

        // 2. Real glass stock counting and block matching.
        int counted = Glasshouse.CountGlass(new[]
        {
            new Stock("game:glass-plain", 5),
            new Stock("game:glass-quartz", 3),
            new Stock("game:cobblestone-granite", 64),
            new Stock("game:planks-oak-ud", 32),
        });
        check(counted == 8, $"CountGlass sums only real window glass blocks (expected 8, got {counted})");

        check(Glasshouse.Stands("glass", "glass-plain", keepGlass: true) && Glasshouse.Stands("window", "glass-plain", keepGlass: true),
            "Glasshouse.Stands accepts real glass for greenhouse glass and window roles");
        check(!Glasshouse.Stands("glass", "cobblestone-granite", keepGlass: true) && !Glasshouse.Stands("window", "planks-oak-ud", keepGlass: true),
            "Glasshouse.Stands rejects wall blocks in greenhouse glass/window panes");
        check(Glasshouse.Stands("glass", "cobblestone-granite", keepGlass: false) && Glasshouse.Stands("window", "cobblestone-granite", keepGlass: false),
            "ordinary non-greenhouse buildings keep legacy wall-in-pane fallback");
        check(Glasshouse.AllowsBlock(isSolidAll: true, isGlassMaterial: true, plainCode: null, role: "glass", keepGlass: true) &&
              Glasshouse.AllowsBlock(isSolidAll: true, isGlassMaterial: false, plainCode: "glass-plain", role: "glass", keepGlass: true) &&
              !Glasshouse.AllowsBlock(isSolidAll: false, isGlassMaterial: true, plainCode: "glass-thin-panel", role: "glass", keepGlass: true) &&
              !Glasshouse.AllowsBlock(isSolidAll: false, isGlassMaterial: false, plainCode: "glassslab-plain-down-free", role: "glass", keepGlass: true),
            "Glasshouse.AllowsBlock enforces full-cube solid real glass and rejects non-solid glass blocks");

        check(!Glasshouse.CancelUnpacked("greenhouse", false, false) &&
              Glasshouse.CancelUnpacked("home", false, false) &&
              !Glasshouse.CancelUnpacked("home", true, false),
            "Glasshouse.CancelUnpacked shields autonomous camp greenhouses while keeping normal starter-house cancellation");
        check(Glasshouse.Gathers("greenhouse", false) &&
              !Glasshouse.Gathers("home", false) &&
              Glasshouse.Gathers("home", true),
            "Glasshouse.Gathers lets autonomous camps gather supplies for non-land greenhouses");
        check(Handwork.For("glass", new Dictionary<string, string>(), null, "oak", keepGlass: true) == null &&
              Handwork.For("glass", new Dictionary<string, string>(), null, "oak", keepGlass: false) != null,
            "Handwork.For keeps glass role un-substituted when keepGlass is true and falls back to wall otherwise");

        // 3. Load.Of keepGlass behaviour.
        var pieces = new[]
        {
            new Piece(new(0, 0, 0), "glass", ""),
            new Piece(new(1, 0, 0), "glass", ""),
            new Piece(new(2, 0, 0), "glass", ""),
            new Piece(new(3, 0, 0), "glass", ""),
            new Piece(new(4, 0, 0), "glass", ""),
            new Piece(new(5, 0, 0), "wall", ""),
        };
        int Stack(string _) => 64;
        var emptyUsed = new Dictionary<string, string>();

        var normalFallback = Load.Of(pieces, emptyUsed, new Dictionary<string, int> { ["cobblestone-granite"] = 64 }, Stack, keepGlass: false);
        check(normalFallback.Lacks.Count == 0 && normalFallback.Goods.GetValueOrDefault("cobblestone-granite") == 6 && normalFallback.Used.ContainsKey("pane"),
            "non-greenhouse Load.Of substitutes cobblestone for missing glass and records pane closed");

        var ghNoGlass = Load.Of(pieces, emptyUsed, new Dictionary<string, int> { ["cobblestone-granite"] = 64, ["planks-oak-ud"] = 32 }, Stack, keepGlass: true);
        check(ghNoGlass.Lacks.GetValueOrDefault("glass") == 5 && !ghNoGlass.Goods.ContainsKey("cobblestone-granite") && !ghNoGlass.Used.ContainsKey("pane"),
            "greenhouse Load.Of with zero glass refuses cobblestone substitution and reports glass lacking");

        var ghPartialGlass = Load.Of(pieces, emptyUsed, new Dictionary<string, int> { ["glass-plain"] = 2, ["cobblestone-granite"] = 64 }, Stack, keepGlass: true);
        check(ghPartialGlass.Goods.GetValueOrDefault("glass-plain") == 2 && ghPartialGlass.Lacks.GetValueOrDefault("glass") == 3 && !ghPartialGlass.Used.ContainsKey("pane"),
            "greenhouse Load.Of takes available real glass and waits for the remaining glass without closing with wall blocks");

        // 4. Architect.Shelters greenhouse layout + Plan.Read round-trip + Rehearsal buildability.
        string folder = ModulesFolder();
        var shared = Shared.Read(File.ReadAllText(Path.Combine(folder, "shared.json")));
        var modules = new Dictionary<string, Module>();
        foreach (string file in Directory.GetFiles(Path.Combine(folder, "modules"), "*.json", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(Path.Combine(folder, "edgings"))).OrderBy(f => f))
        {
            string text = File.ReadAllText(file), name = Path.GetFileNameWithoutExtension(file);
            if (Edging.Is(text)) shared.Edgings[name] = Edging.Read(name, "balcony", text, shared);
            else
            {
                var mod = Module.Read(file, shared);
                modules[mod.Name] = mod;
            }
        }
        var style = Directory.GetFiles(Path.Combine(folder, "styles"), "*.json")
            .OrderBy(f => f).Select(f => Style.Read(f, shared)).First(s => !s.Land && !s.Walls);

        var idea = new Architect(shared, modules, style, Material.Known, 7, _ => true, new()).Shelters(new Use(Glasshouse.Plan, ("chest", 1))).FirstOrDefault();
        check(idea != null, "Architect.Shelters plans greenhouse from real module assets");
        if (idea == null) return;

        var roundTrip = Plan.Read(idea.Drawing);
        int glassPieces = roundTrip.Pieces.Count(p => p.Role == "glass");
        bool noCropsOrSoil = !roundTrip.Pieces.Any(p => p.Role is "soil" or "crop" or "herb" or "water");
        Piece stuck = new Rehearsal(c => c.Y < 0 ? new(false, 1) : new(true, float.NaN), (fill, more, from) => Walkable(roundTrip, fill, more, from))
            .Build(roundTrip, roundTrip.Front[1], out int left);
        check(roundTrip.Tilth.Length == 10 && noCropsOrSoil && glassPieces == 82,
            $"greenhouse plan round-trips with 10 tilth beds, 0 crop/soil/water pieces, and 82 glass pieces (tilth={roundTrip.Tilth.Length}, glass={glassPieces})");
        check(stuck == null && left == 0,
            $"greenhouse Rehearsal.Build succeeds end-to-end (stuck={(stuck == null ? "none" : stuck.ToString())}, left={left})");

        var siteChest = new Dictionary<string, int>
        {
            ["cobblestone-granite"] = 128,
            ["debarkedlog-oak-ud"] = 64,
            ["door-solid-oak"] = 4,
            ["chest-east"] = 2,
            ["barrel"] = 2,
            ["packeddirt"] = 64,
            ["glass-plain"] = 128,
        };
        var siteLoad = Load.Of(roundTrip.Pieces, emptyUsed, siteChest, Stack, roundTrip.Style, keepGlass: true);
        check(siteLoad.Lacks.Count == 0 && !siteLoad.Used.ContainsKey("pane"),
            $"greenhouse chest supply covers every role without wall substitution (lacks={string.Join(",", siteLoad.Lacks.Select(kv => kv.Key + ":" + kv.Value))})");
    }
}
