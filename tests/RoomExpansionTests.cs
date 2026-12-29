using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VillageSample;
using VillageSample.Library;
using Look = VillageSample.Library.Look;

// #600. House extension priority (Bedroom > Pantry > Workshop), fire safety, and 50-house real-module expansion tests.
internal static class RoomExpansionTests
{
    static string FindDir(string relative)
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (string dir = start; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
            {
                string candidate = Path.Combine(dir, relative);
                if (Directory.Exists(candidate)) return candidate;
            }
        }
        throw new DirectoryNotFoundException("Could not locate " + relative);
    }

    internal static void Run(Action<bool, string> check)
    {
        // 1. Priority order (#600): Bedroom > Pantry > Workshop.
        check(RoomExpansion.Choose(true, true, false, 3, false, "smith", true, false, false) == new ExtensionChoice(ExtensionKind.Bedroom),
            "#600 bedrooms for a growing family come before pantry and workshop");
        check(RoomExpansion.Choose(true, false, false, 0, false, "smith", true, false, false) == new ExtensionChoice(ExtensionKind.Pantry),
            "#600 falls through to pantry when no bedroom fits and first hut lacks food storage");
        check(RoomExpansion.Choose(false, false, true, RoomExpansion.FullThreshold, false, "baker", true, false, true) == new ExtensionChoice(ExtensionKind.Pantry),
            "#600 repeated full food chests trigger pantry before workshop");
        check(RoomExpansion.Choose(false, false, true, 1, false, "baker", true, false, true) == new ExtensionChoice(ExtensionKind.Workshop, "baker"),
            "#600 below repeated-full threshold selects baker workshop even under straw roof");
        check(RoomExpansion.Choose(false, false, true, 0, true, "smith", true, false, true) == new ExtensionChoice(ExtensionKind.None),
            "#600 straw roof blocks hot-fire smith workshop attachment");
        check(RoomExpansion.Choose(false, false, true, 0, true, "potter", true, false, true) == new ExtensionChoice(ExtensionKind.None),
            "#600 straw roof blocks hot-fire potter workshop attachment");
        check(RoomExpansion.Choose(false, false, true, 0, true, "glass", true, false, true) == new ExtensionChoice(ExtensionKind.None),
            "#600 straw roof blocks hot-fire glass workshop attachment");
        check(RoomExpansion.Choose(false, false, true, 0, true, "smith", true, false, false) == new ExtensionChoice(ExtensionKind.Workshop, "smith"),
            "#600 non-straw roof allows hot-fire smith workshop when workplace is far or open");
        check(RoomExpansion.Choose(false, false, true, 0, true, "smith", false, false, false) == new ExtensionChoice(ExtensionKind.None),
            "#600 skips workshop when villager already has a close covered workplace");
        check(RoomExpansion.Choose(false, false, true, 0, true, "cook", true, false, true) == new ExtensionChoice(ExtensionKind.Workshop, "cook"),
            "#600 allows cook workshop under straw roof");
        check(!RoomExpansion.CanAttachWorkshop("tailor", false),
            "#600 rejects unsupported workshop trade");
        check(RoomExpansion.IsStrawRoofCode("slantedroofing-thatch-north-free") &&
            RoomExpansion.IsStrawRoofCode("slantedroofing-reed-east-free") &&
            !RoomExpansion.IsStrawRoofCode("slantedroofing-redclay-north-free"),
            "#600 straw roof detector matches thatch/reed and ignores clay/slate/shingle");
        check(RoomExpansion.TouchesBed(new[] { (5, 5) }, new[] { (5, 6) }) &&
            !RoomExpansion.TouchesBed(new[] { (5, 5) }, new[] { (6, 6) }),
            "#600 orthogonal bed adjacency guard distinguishes edge-touching from diagonal corners");

        // 2. Real-module 50-house offline integration suite.
        string configRoot = FindDir(Path.Combine("Villagers", "assets", "kinandcraft", "config", "villagermodules"));
        var shared = Shared.Read(File.ReadAllText(Path.Combine(configRoot, "shared.json")));
        var modules = Directory.EnumerateFiles(Path.Combine(configRoot, "modules"), "*.json", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => Module.Read(p, shared))
            .ToDictionary(m => m.Name);
        var styles = Directory.EnumerateFiles(Path.Combine(configRoot, "styles"), "*.json")
            .OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => Style.Read(p, shared))
            .ToDictionary(s => s.Name);

        static Ways SiteWays(Plan p, Func<Cell, Fill> f, IEnumerable<Piece> more, Cell from) => Construction.Around(p, f, more, from);
        static bool Buildable(Plan plan) => plan != null && new Rehearsal(c => c.Y < 0 ? new(false, 1) : new(true, float.NaN), (f, more, from) => SiteWays(plan, f, more, from)).Build(plan, plan.Front[1], out _) == null;
        static bool CanGrow(Plan grown, Plan old) => Growth.Can(grown, old, SiteWays);

        var nonStrawStyles = new[] { "brick-tile", "dressed-stone", "log-shingle", "timber-stone", "mudbrick-flat" };
        var alwaysStrawStyles = new[] { "log-thatch", "wattle-reed", "turf-timber" };
        var sharedPairs = new ConcurrentDictionary<string, ConcurrentDictionary<string, bool>>();
        Architect MindFor(Style style, int seed, Look look = null, Func<Plan, Plan, bool> grownCheck = null) =>
            new(shared, modules, style, Material.Known, seed, Buildable, sharedPairs.GetOrAdd(style.Name, _ => new()), grownCheck ?? CanGrow, look);

        Look FindLook(Style style, Func<Look, bool> match)
        {
            for (int h = 0; h < 200; h++)
            {
                var look = Look.Of(style, 17, h);
                if (match(look)) return look;
            }
            throw new InvalidOperationException($"No Look matched for {style.Name}");
        }

        // Verify all 9 styles and Look.Of cover variation / fallback thatch rules.
        foreach (string s in alwaysStrawStyles)
            check(MindFor(styles[s], 1).HasStrawRoof, $"#600 {s} detected as straw roof (base)");
        foreach (string s in nonStrawStyles)
            check(!MindFor(styles[s], 1).HasStrawRoof, $"#600 {s} detected as non-straw roof (base)");

        var wattleBamboo = FindLook(styles["wattle-reed"], l => l.Style.Any.GetValueOrDefault("cover") == "bamboo");
        var wattleThatch = FindLook(styles["wattle-reed"], l => l.Style.Any.GetValueOrDefault("cover") is "thatch" or "agedthatch");
        check(MindFor(styles["wattle-reed"], 1, wattleBamboo).HasStrawRoof && MindFor(styles["wattle-reed"], 1, wattleThatch).HasStrawRoof,
            "#600 wattle-reed stays straw-capable under both bamboo (thatch fallback) and thatch Look rolls");

        var turfSod = FindLook(styles["turf-timber"], l => l.Style.Any.GetValueOrDefault("cover") == "sod");
        var turfThatch = FindLook(styles["turf-timber"], l => l.Style.Any.GetValueOrDefault("cover") == "agedthatch");
        check(MindFor(styles["turf-timber"], 1, turfSod).HasStrawRoof && MindFor(styles["turf-timber"], 1, turfThatch).HasStrawRoof,
            "#600 turf-timber stays straw-capable under both sod (thatch fallback) and agedthatch Look rolls");

        var cobbleThatch = FindLook(styles["thatch-cobble"], l => l.Style.Any.GetValueOrDefault("cover") is "thatch" or "agedthatch");
        var cobbleSod = FindLook(styles["thatch-cobble"], l => l.Style.Any.GetValueOrDefault("cover") == "sod");
        check(MindFor(styles["thatch-cobble"], 1, cobbleThatch).HasStrawRoof && !MindFor(styles["thatch-cobble"], 1, cobbleSod).HasStrawRoof,
            "#600 thatch-cobble Look rolls distinguish thatch/agedthatch from sod roof");

        var mudLook = Look.Of(styles["mudbrick-flat"], 17, 1);
        check(!MindFor(styles["mudbrick-flat"], 1, mudLook).HasStrawRoof,
            "#600 mudbrick-flat stays non-straw (flat roofs use packed dirt/planks)");

        // Verify PlanHasStrawRoof and CanExtendFor (HomeCommand / MoreRoom.Extends eligibility filtering).
        bool StyleIsStrawFromHead(string head)
        {
            var w = head.Split(' ');
            if (!styles.TryGetValue(w[0], out var st)) return false;
            var look = w.Length > 3 ? Look.Of(st, int.Parse(w[2]), int.Parse(w[3])) : null;
            return Architect.IsStrawStyle(shared, look?.Style ?? st);
        }
        var brickMind = MindFor(styles["brick-tile"], 19, Look.Of(styles["brick-tile"], 17, 19));
        var sampleHut = MindFor(styles["brick-tile"], 11, Look.Of(styles["brick-tile"], 17, 1))
            .Lasting(Wish.Home(1, true), true).First(x => x.Uses.Length == 1);
        var sampleMulti = brickMind
            .Lasting(Wish.Home(3, false), false).First(x => x.Uses.Length >= 2);
        var sampleWattle = MindFor(styles["wattle-reed"], 19, wattleBamboo)
            .Lasting(Wish.Home(3, false), false).First(x => x.Uses.Length >= 2);
        var sampleTurf = MindFor(styles["turf-timber"], 30, turfSod)
            .Lasting(Wish.Home(3, false), false).First(x => x.Uses.Length >= 2);
        var sampleCobbleThatch = MindFor(styles["thatch-cobble"], 29, cobbleThatch)
            .Lasting(Wish.Home(3, false), false).First(x => x.Uses.Length >= 2);

        check(RoomExpansion.CanExtendFor(sampleHut.Plan, null, Wish.Pantry) &&
            RoomExpansion.CanExtendFor(sampleHut.Plan, null, Wish.Workshop("baker")) &&
            RoomExpansion.CanExtendFor(sampleHut.Plan, null, Wish.Workshop("cook")) &&
            RoomExpansion.CanExtendFor(sampleHut.Plan, null, Wish.Workshop("builder")) &&
            RoomExpansion.CanExtendFor(sampleHut.Plan, null, Wish.Workshop("arborist")) &&
            !RoomExpansion.CanExtendFor(sampleHut.Plan, null, Wish.Workshop("smith")) &&
            !RoomExpansion.CanExtendFor(sampleHut.Plan, null, Wish.Workshop("glass")) &&
            !RoomExpansion.CanExtendFor(sampleHut.Plan, null, Wish.Workshop("potter")),
            "#600 CanExtendFor rejects 1-room hut for hot-fire workshops while allowing pantry and non-hot trades");

        var usedThatchRoof = new Dictionary<string, string> { ["roof"] = "slantedroofing-thatch-east-free" };
        check(!RoomExpansion.CanExtendFor(sampleMulti.Plan, usedThatchRoof, Wish.Workshop("smith")) &&
            RoomExpansion.CanExtendFor(sampleMulti.Plan, usedThatchRoof, Wish.Workshop("baker")) &&
            !RoomExpansion.CanExtendFor(sampleWattle.Plan, null, Wish.Workshop("potter"), 8, StyleIsStrawFromHead) &&
            !RoomExpansion.CanExtendFor(sampleTurf.Plan, null, Wish.Workshop("glass"), 8, StyleIsStrawFromHead) &&
            !RoomExpansion.CanExtendFor(sampleCobbleThatch.Plan, null, Wish.Workshop("smith"), 8, StyleIsStrawFromHead) &&
            RoomExpansion.CanExtendFor(sampleWattle.Plan, null, Wish.Workshop("baker"), 8, StyleIsStrawFromHead),
            "#600 CanExtendFor rejects straw roofs (used/thatch fallback/Look) for hot-fire trades while allowing non-hot");

        var sampleMultiPlan = sampleMulti.Plan;
        var withPantry = brickMind.Grow(sampleMulti, Wish.Pantry).First();
        var withBaker = brickMind.Grow(sampleMulti, Wish.Workshop("baker")).First();
        var selectedHome = new[] { sampleHut.Plan, sampleWattle.Plan, sampleMultiPlan }
            .FirstOrDefault(p => RoomExpansion.CanExtendFor(p, null, Wish.Workshop("smith"), 8, StyleIsStrawFromHead));
        check(!RoomExpansion.CanExtendFor(withPantry.Plan, null, Wish.Pantry) &&
            RoomExpansion.CanExtendFor(withPantry.Plan, null, Wish.Workshop("smith")) &&
            !RoomExpansion.CanExtendFor(withBaker.Plan, null, Wish.Workshop("smith")) &&
            selectedHome == sampleMultiPlan,
            "#600 CanExtendFor skips duplicate pantry/workshop and selects further eligible house over closest ineligible hut");

        // Build 50-house real-module cohort with Look.Of across all 9 styles (35 non-straw + 15 straw, 10 one-room huts total).
        var cohort = new List<(Idea House, Architect Mind, bool Straw, bool OneRoomPlain)>();
        for (int i = 0; i < 35; i++)
        {
            var style = styles[nonStrawStyles[i % nonStrawStyles.Length]];
            var look = Look.Of(style, 17, 10 + i);
            var mind = MindFor(style, 100 + i * 7, look, (_, _) => true);
            bool plain = i >= 28;
            Idea house = plain
                ? mind.Lasting(Wish.Home(1 + (i % 2), true), true).FirstOrDefault(x => x.Uses.Length == 1 && x.Needs.GetValueOrDefault("chest") == 0)
                : mind.Lasting(Wish.Home(2 + (i % 4), false), false).FirstOrDefault(x => x.Uses.Length >= 2);
            if (house != null) cohort.Add((house, mind, false, plain));
        }
        var strawCohortStyles = new[] { "log-thatch", "wattle-reed", "turf-timber", "thatch-cobble" };
        for (int i = 0; i < 15; i++)
        {
            var style = styles[strawCohortStyles[i % strawCohortStyles.Length]];
            var look = style.Name == "thatch-cobble"
                ? FindLook(style, l => l.Style.Any.GetValueOrDefault("cover") is "thatch" or "agedthatch" && l.House >= i)
                : Look.Of(style, 17, 100 + i);
            var mind = MindFor(style, 300 + i * 11, look, (_, _) => true);
            bool plain = i >= 12;
            Idea house = plain
                ? mind.Lasting(Wish.Home(1 + (i % 2), true), true).FirstOrDefault(x => x.Uses.Length == 1 && x.Needs.GetValueOrDefault("chest") == 0)
                : mind.Lasting(Wish.Home(2 + (i % 4), false), false).FirstOrDefault(x => x.Uses.Length >= 2);
            if (house != null) cohort.Add((house, mind, true, plain));
        }
        check(cohort.Count == 50 && cohort.All(c => !c.Straw || c.Mind.HasStrawRoof),
            $"#600 generated all 50 test houses across 9 styles with valid Look (got {cohort.Count})");

        int invariantFailures = 0;
        int pantryOk = 0, plainHutPantryOk = 0, bakerOk = 0, bakerStrawOk = 0;
        int cookOk = 0, builderOk = 0, arboristOk = 0;
        int smithNonStrawOk = 0, glassNonStrawOk = 0, potterNonStrawOk = 0;
        int hotEligible = 0, smithStrawOk = 0, smithOneRoomOk = 0;
        int glassStrawOk = 0, glassOneRoomOk = 0, potterStrawOk = 0, potterOneRoomOk = 0;
        var rehearsalChecked = new Dictionary<string, int>();

        var pantryWish = Wish.Pantry;
        var bakerWish = Wish.Workshop("baker");
        var smithWish = Wish.Workshop("smith");
        var glassWish = Wish.Workshop("glass");
        var potterWish = Wish.Workshop("potter");
        var cookWish = Wish.Workshop("cook");
        var builderWish = Wish.Workshop("builder");
        var arboristWish = Wish.Workshop("arborist");

        static bool OpensOffLiving(Idea grown, int addedIdx) =>
            grown.House.Joins.Any(j => j.B == addedIdx && (grown.Uses[j.A].Meets || grown.Uses[j.A].Of("firepit") > 0));

        static bool HasWorkshopExteriorAccess(Idea grown, int addedIdx)
        {
            var addedMod = grown.House.Modules[addedIdx];
            if (addedMod.M.Closed)
            {
                var extJoins = grown.House.Joins.Where(j => j.B < 0).ToArray();
                return extJoins.Length >= 2 && extJoins.Any(j => j.A == addedIdx && j.From.Cells.All(c =>
                {
                    var step = Dir.Step(c, j.From.Side);
                    return !grown.House.Modules.Any(m => m.Over(step.X, step.Z));
                }));
            }
            return addedMod.M.Rim.Any(g =>
            {
                var at = addedMod.To(new Cell(g.X, 0, g.Z));
                if (grown.House.Taken.ContainsKey(at) || grown.House.Taken.ContainsKey(new Cell(at.X, 1, at.Z))) return false;
                return new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.Any(d =>
                {
                    int sx = at.X + d.Item1, sz = at.Z + d.Item2;
                    return !grown.House.Modules.Any(m => m.Over(sx, sz)) &&
                           !grown.House.Taken.ContainsKey(new Cell(sx, 0, sz)) &&
                           !grown.House.Taken.ContainsKey(new Cell(sx, 1, sz));
                });
            });
        }

        foreach (var (house, mind, straw, oneRoomPlain) in cohort)
        {
            var bedGround = new HashSet<(int X, int Z)>();
            for (int mIdx = 0; mIdx < house.House.Modules.Count; mIdx++)
            {
                var mod = house.House.Modules[mIdx];
                if (house.Uses[mIdx].Of("bed") > 0 || mod.M.Holds.ContainsKey("bed") ||
                    house.Things.Any(t => t.Role == "bed" && mod.Over(t.At.X, t.At.Z) && !mod.Rim(t.At.X, t.At.Z)))
                    foreach (var g in mod.M.Ground) bedGround.Add((g.X + mod.X, g.Z + mod.Z));
            }
            var housePlan = house.Plan;
            int beforeChests = house.Needs.GetValueOrDefault("chest");
            int beforePits = housePlan.Pits.Length;

            Idea VerifyCandidates(Use wish, Func<Idea, Plan, int, bool> checkSpecific)
            {
                Idea accepted = null;
                int scanned = 0;
                foreach (var candidate in mind.Grow(house, wish).Take(24))
                {
                    scanned++;
                    int addedIdx = candidate.House.Modules.Count - 1;
                    var candPlan = candidate.Plan;
                    bool chestsOk = candidate.Needs.GetValueOrDefault("chest") - beforeChests >= 2;
                    bool opensOk = OpensOffLiving(candidate, addedIdx);
                    bool rememberOk = Architect.Remember(candPlan, shared, modules, styles.Values.ToArray()) != null;
                    bool extOk = !wish.IsWorkshop || HasWorkshopExteriorAccess(candidate, addedIdx);
                    bool bedOk = !wish.HotFire || !RoomExpansion.TouchesBed(
                        candidate.House.Modules[addedIdx].M.Ground.Select(g => (g.X + candidate.House.Modules[addedIdx].X, g.Z + candidate.House.Modules[addedIdx].Z)),
                        bedGround);
                    bool specOk = checkSpecific(candidate, candPlan, addedIdx);
                    if (!chestsOk || !opensOk || !rememberOk || !extOk || !bedOk || !specOk)
                    {
                        invariantFailures++;
                        continue;
                    }
                    if (accepted == null)
                    {
                        rehearsalChecked[wish.Name] = rehearsalChecked.GetValueOrDefault(wish.Name) + 1;
                        if (Buildable(candPlan) && CanGrow(candPlan, housePlan))
                            accepted = candidate;
                    }
                    if (accepted != null && scanned >= 2)
                        break;
                }
                return accepted;
            }

            if (VerifyCandidates(pantryWish, (g, _, idx) => g.House.Modules[idx].M.Category is "storage" or "empty") != null)
            {
                pantryOk++;
                if (oneRoomPlain && beforeChests == 0) plainHutPantryOk++;
            }

            if (VerifyCandidates(bakerWish, (g, _, idx) =>
                g.Needs.GetValueOrDefault("oven") >= 1 &&
                g.House.Modules[idx].M.Category == "workshop" &&
                (g.House.Modules[idx].M.Trades.Length == 0 || g.House.Modules[idx].M.Trades.Contains("baker"))) != null)
            {
                bakerOk++;
                if (straw) bakerStrawOk++;
            }

            if (VerifyCandidates(cookWish, (g, _, idx) =>
                g.Needs.GetValueOrDefault("firepit") >= 1 &&
                g.House.Modules[idx].M.Name != "dye-house" &&
                (g.House.Modules[idx].M.Category == "kitchen" || g.House.Modules[idx].M.Bare)) != null)
                cookOk++;

            if (VerifyCandidates(builderWish, (g, _, idx) =>
                g.House.Modules[idx].M.Trades.Contains("builder") ||
                g.House.Modules[idx].M.Name == "tool-shed" ||
                g.House.Modules[idx].M.Bare) != null)
                builderOk++;

            if (VerifyCandidates(arboristWish, (g, _, idx) =>
                g.House.Modules[idx].M.Trades.Contains("arborist") ||
                g.House.Modules[idx].M.Name is "woodcutters-shed" or "tool-shed" ||
                g.House.Modules[idx].M.Bare) != null)
                arboristOk++;

            void RunHotTrade(Use wish, Func<Idea, Plan, int, bool> spec, ref int okNonStraw, ref int okStraw, ref int okOneRoom)
            {
                if (straw)
                {
                    if (mind.Grow(house, wish).Any()) { okStraw++; invariantFailures++; }
                }
                else if (oneRoomPlain)
                {
                    if (mind.Grow(house, wish).Any()) { okOneRoom++; invariantFailures++; }
                }
                else if (VerifyCandidates(wish, spec) != null)
                {
                    okNonStraw++;
                }
            }

            if (!straw && !oneRoomPlain) hotEligible++;
            RunHotTrade(smithWish, (g, _, idx) =>
                g.Needs.GetValueOrDefault("anvil") >= 1 &&
                g.Needs.GetValueOrDefault("forge") >= 1 &&
                g.Needs.GetValueOrDefault("firepit") >= 1 &&
                g.Needs.GetValueOrDefault("mold") >= 1 &&
                g.House.Modules[idx].M.Category == "workshop" &&
                (g.House.Modules[idx].M.Trades.Length == 0 || g.House.Modules[idx].M.Trades.Contains("smith")),
                ref smithNonStrawOk, ref smithStrawOk, ref smithOneRoomOk);

            RunHotTrade(glassWish, (g, _, idx) =>
                g.Needs.GetValueOrDefault("bloomery") >= 1 &&
                g.House.Modules[idx].M.Category == "workshop" &&
                (g.House.Modules[idx].M.Trades.Length == 0 || g.House.Modules[idx].M.Trades.Contains("glass")),
                ref glassNonStrawOk, ref glassStrawOk, ref glassOneRoomOk);

            RunHotTrade(potterWish, (g, p, idx) =>
                p.Pits.Length - beforePits >= 1 &&
                g.House.Modules[idx].M.Category == "workshop" &&
                (g.House.Modules[idx].M.Trades.Length == 0 || g.House.Modules[idx].M.Trades.Contains("potter")),
                ref potterNonStrawOk, ref potterStrawOk, ref potterOneRoomOk);
        }

        check(invariantFailures == 0, $"#600 zero invariant violations across all grown extensions (got {invariantFailures})");
        foreach (var w in new[] { pantryWish, bakerWish, smithWish, glassWish, potterWish, cookWish, builderWish, arboristWish })
            check(rehearsalChecked.GetValueOrDefault(w.Name) > 0, $"#600 real Rehearsal + Growth.Can ran for {w.Name} ({rehearsalChecked.GetValueOrDefault(w.Name)} candidates)");
        check(pantryOk >= 18, $"#600 pantry extension succeeded on {pantryOk}/50 houses (>= 18 expected)");
        check(plainHutPantryOk == 10, $"#600 all 10 first-huts without chests gained pantry (got {plainHutPantryOk}/10)");
        check(bakerOk >= 18, $"#600 baker workshop extension succeeded on {bakerOk}/50 houses (>= 18 expected)");
        check(bakerStrawOk >= 1, $"#600 non-hot baker workshop allowed on straw-roof houses ({bakerStrawOk}/15)");
        check(cookOk >= 18, $"#600 cook workshop extension succeeded on {cookOk}/50 houses (>= 18 expected)");
        check(builderOk >= 18, $"#600 builder workshop extension succeeded on {builderOk}/50 houses (>= 18 expected)");
        check(arboristOk >= 18, $"#600 arborist workshop extension succeeded on {arboristOk}/50 houses (>= 18 expected)");
        check(hotEligible >= 20 && smithNonStrawOk >= 3,
            $"#600 smith workshop succeeded on {smithNonStrawOk}/{hotEligible} eligible non-straw houses (>= 3 expected)");
        check(smithStrawOk == 0 && smithOneRoomOk == 0, $"#600 straw/bedroom bans kept smith at 0 (straw={smithStrawOk}, oneRoom={smithOneRoomOk})");
        check(hotEligible >= 20 && glassNonStrawOk >= 3,
            $"#600 glass workshop succeeded on {glassNonStrawOk}/{hotEligible} eligible non-straw houses (>= 3 expected)");
        check(glassStrawOk == 0 && glassOneRoomOk == 0, $"#600 straw/bedroom bans kept glass at 0 (straw={glassStrawOk}, oneRoom={glassOneRoomOk})");
        check(hotEligible >= 20 && potterNonStrawOk >= 3,
            $"#600 potter workshop succeeded on {potterNonStrawOk}/{hotEligible} eligible non-straw houses (>= 3 expected)");
        check(potterStrawOk == 0 && potterOneRoomOk == 0, $"#600 straw/bedroom bans kept potter at 0 (straw={potterStrawOk}, oneRoom={potterOneRoomOk})");

        // Regression (#600): upstairs furniture must not block ground-floor doorway checks when growing 2-storey houses.
        var mudFlat = styles["mudbrick-flat"];
        int twoStoreyOk = 0;
        for (int i = 0; i < 6; i++)
        {
            var twoLook = Look.Of(mudFlat, 17, 10 + i);
            var twoMind = MindFor(mudFlat, 100 + i * 7, twoLook);
            var twoHouse = twoMind.Lasting(Wish.Home(2, false), false).FirstOrDefault(x => x.Uses.Any(u => u.High));
            if (twoHouse == null) continue;
            var twoPlan = twoHouse.Plan;
            var grown = twoMind.Grow(twoHouse, bakerWish)
                .Take(12)
                .FirstOrDefault(g => Buildable(g.Plan) && CanGrow(g.Plan, twoPlan) && g.Needs.GetValueOrDefault("oven") >= 1);
            if (grown != null) twoStoreyOk++;
        }
        check(twoStoreyOk >= 4, $"#600 2-storey mudbrick-flat houses grow baker workshops without upstairs furniture blocking doors ({twoStoreyOk}/6)");
    }
}
