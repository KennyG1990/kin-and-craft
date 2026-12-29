using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VillageSample;
using VillageSample.Library;
using Look = VillageSample.Library.Look;

// Offline regression checks for Batch 10 module assembly guards (#614, #615, #616, #617).
static class ModuleAssemblyTests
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

    internal static void Run(Action<bool, string> check)
    {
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
        var styles = Directory.GetFiles(Path.Combine(folder, "styles"), "*.json")
            .OrderBy(f => f).Select(f => Style.Read(f, shared)).Where(s => !s.Land).ToArray();
        check(styles.Length >= 8 && modules.ContainsKey("bath-house") && modules.ContainsKey("gate-passage"),
            "loaded non-land styles and module library for assembly tests");

        var assembler = new Assembler(shared, modules);

        // #615. A large gate whose approach/exit is blocked by a spiral tower wall or staircase must fail in Assembler.Make across every style.
        var blockedGate = new Recipe("blocked-gate", new[] { "a=cross-store", "b=spiral-tower 2 to a.2", "c=gate-passage~ 2 to a.1" }, new[] { "b.5" });
        foreach (var style in styles)
        {
            bool threw = false;
            try { assembler.Make(blockedGate, style); }
            catch (Misfit) { threw = true; }
            check(threw, $"#615 refuses large gate blocked by spiral tower in {style.Name}");
        }

        // Control: an unobstructed standalone gate passage assembles cleanly across every style.
        var clearGate = new Recipe("clear-gate", new[] { "a=gate-passage" }, new[] { "a.1", "a.2" });
        foreach (var style in styles)
        {
            var built = assembler.Make(clearGate, style);
            check(built.Parts.Values.Any(p => p.Role == "biggate"), $"standalone gate-passage assembles in {style.Name}");
        }

        // #615 non-plain second-leaf check: blocking only leaf 1 (x=3, z=-1) with water on non-plain terrain must still throw Misfit.
        var dryTerrain = new Land("dry-nonplain", (_, _) => -1);
        var leaf1Wet = new Land("leaf1-wet", (_, _) => -1, water: (x, z) => x == 3 && z == -1 ? 0 : -999);
        var dryBuilt = assembler.Make(clearGate, styles[0], 0, dryTerrain);
        string leaf1Err = null;
        try { assembler.Make(clearGate, styles[0], 0, leaf1Wet); }
        catch (Misfit e) { leaf1Err = e.Message; }
        check(dryBuilt.Parts.Values.Any(p => p.Role == "biggate") && leaf1Err != null && leaf1Err.Contains("large gate", StringComparison.Ordinal),
            $"#615 checks second biggate leaf on non-plain terrain (err={leaf1Err ?? "none"})");

        // #614, #616. Spiral tower steps that would stand inside empty-shed must be refused with Misfit across every style.
        var towerShed = new Recipe("tower-shed", new[] { "a=empty-shed", "b=spiral-tower~ 2 to a.1", "c=bunk-room 1 to b.7" }, new[] { "b.6" });
        foreach (var style in styles)
        {
            string reason = null;
            try { assembler.Make(towerShed, style); }
            catch (Misfit e) { reason = e.Message; }
            check(reason != null && (reason.Contains("empty-shed", StringComparison.Ordinal) || reason.Contains("steps", StringComparison.Ordinal)),
                $"#616 refuses steps descending into lower room in {style.Name}: {reason ?? "no Misfit"}");
        }

        // Control: spiral-tower + bunk-room without an obstructing lower shed assembles cleanly.
        var cleanTower = new Recipe("clean-tower", new[] { "a=spiral-tower", "b=bunk-room 1 to a.7" }, new[] { "a.6" });
        foreach (var style in styles)
        {
            var built = assembler.Make(cleanTower, style);
            check(built.Modules.Count == 2, $"clean spiral-tower + bunk-room assembles in {style.Name}");
        }

        // #617. Elevated bath-house basins must carry solid stone columns all the way down to Land.Plain.Solid.
        var bathRecipes = new[]
        {
            new Recipe("bath-half-a", new[] { "a=oven-house", "b=split-stair 2 to a.1", "c=bath-house~ 1 to b.1" }, new[] { "b.6" }),
            new Recipe("bath-half-b", new[] { "a=glassworks~", "b=split-stair~ 3 to a.1", "c=bath-house 1 to b.6" }, new[] { "b.2" }),
        };
        foreach (var recipe in bathRecipes)
            foreach (var style in styles)
            {
                var built = assembler.Make(recipe, style);
                var water = built.Parts.Values.Where(p => p.Role == "water").ToArray();
                bool allElevated = water.Length == 9 && water.All(w => w.At.Y > 0);
                bool allSupported = allElevated && water.All(w =>
                {
                    var below = Dir.Step(w.At, "down");
                    if (!built.Taken.TryGetValue(below, out var basin) || basin.Role != "stone") return false;
                    for (var d = below; !Land.Plain.Solid(d); d = Dir.Step(d, "down"))
                        if (!built.Taken.TryGetValue(d, out var support) || !shared.Roles[support.Role].Structure)
                            return false;
                    return true;
                });
                check(allElevated && allSupported, $"#617 {recipe.Name} supports all {water.Length} elevated water cells with stone in {style.Name}");
            }

        // #611. A cellar extending beneath an octagonal cut corner must not keep an empty eave roof piece in the air.
        var cutCornerCellar = new Recipe("cut-corner-cellar",
            new[] { "a=round-hall", "b=cellar-way 2 to a.2", "c=cold-cellar 1 to b.4", "d=vaulted-cellar 2 to c.2", "e=vaulted-cellar 4 to d.1" },
            new[] { "a.1" });
        foreach (var style in styles)
        {
            var built = assembler.Make(cutCornerCellar, style);
            foreach (var roofPart in built.Parts.Values.Where(p => shared.Roles[p.Role].Fill is "slope" or "valley" or "cap" || p.Role == "deck"))
            {
                bool overRoom = Enumerable.Range(0, built.Modules.Count).Any(i =>
                {
                    var m = built.Modules[i];
                    if (m.M.Yard || built.On[i] is "under" or "rock" || m.Y > roofPart.At.Y) return false;
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                            if (m.Over(roofPart.At.X + dx, roofPart.At.Z + dz)) return true;
                    return false;
                }) || built.Edges.Any(e => e.All.Contains((roofPart.At.X, roofPart.At.Z)));
                check(overRoom, $"#611 roof {roofPart.Role} at {roofPart.At} is supported by an above-ground room in {style.Name}");
            }
            check(!built.Parts.ContainsKey(new Cell(-1, 3, -1)) && !built.Parts.ContainsKey(new Cell(0, 4, 0)),
                $"#611 cut-corner cells (-1,3,-1) and (0,4,0) stay clear of hanging eaves in {style.Name}");
        }

        // #612. A gable window must stay closed when a balcony post stands within the balcony's depth in front of it.
        var galleryFacingGable = new Recipe("gallery-facing-gable",
            new[] { "a=empty-hall", "b=corner-hallway 3 to a.3", "c=stair-hall 3 to b.1", "d=attic-bedroom 2 to c.5" },
            new[] { "a.2" },
            Around: new[] { "covered-gallery d.1 north west" });
        foreach (var style in styles.Where(s => !s.Flat))
        {
            var variants = new List<(string Label, Look Look)> { ("plain", null) };
            for (int n = 0; n < 12; n++) variants.Add(($"look:{n}", Look.Of(style, 0, n)));
            foreach (var (label, look) in variants)
            {
                var built = assembler.Make(galleryFacingGable, style, 0, null, look);
                bool postBeforeWindow = false;
                foreach (var edge in built.Edges.Where(e => e.Over == null))
                    foreach (var (px, pz) in edge.Posts)
                        for (int y = edge.Y + 1; y >= edge.Y - 9; y--)
                        {
                            if (!built.Taken.TryGetValue(new Cell(px, y, pz), out var post) || post.Role is not ("post" or "stone")) continue;
                            foreach (string dir in Dir.All)
                                for (int k = 1; k <= edge.E.Deep; k++)
                                {
                                    var target = Dir.Step(new Cell(px, y, pz), dir, k);
                                    if (!built.Taken.TryGetValue(target, out var seen)) continue;
                                    if (shared.Roles[seen.Role].Light || seen.Role == "door") postBeforeWindow = true;
                                    if (!shared.Roles[seen.Role].In.Open) break;
                                }
                        }
                check(!postBeforeWindow, $"#612 no gable window stands behind a covered-gallery post in {style.Name} ({label})");
                if (look == null)
                {
                    check(built.Taken.TryGetValue(new Cell(4, 5, 0), out var closedWall) && closedWall.Role == "wall",
                        $"#612 gable cell behind post at (4,5,0) stays wall in {style.Name}");
                    check(built.Taken.TryGetValue(new Cell(4, 5, 8), out var openWindow) && shared.Roles[openWindow.Role].Light,
                        $"#612 unobstructed opposite gable window at (4,5,8) remains glass in {style.Name}");
                }
            }
        }

        // #618. A cold cellar reached via split half-floors does not lie fully underground and is refused in Assembler.Make.
        var halfFloorCellar = new Recipe("half-floor-cellar",
            new[] { "a=bedroom-wing", "b=split-stair~ 3 to a.1", "c=smithy~ 2 to b.6", "d=cellar-way 3 to c.4", "e=cold-cellar~ 1 to d.4" },
            new[] { "b.2" });
        foreach (var style in styles)
        {
            string reason = null;
            try { assembler.Make(halfFloorCellar, style); }
            catch (Misfit e) { reason = e.Message; }
            check(reason != null && reason.Contains("does not lie in the ground", StringComparison.Ordinal),
                $"#618 refuses cold cellar not fully in the ground in {style.Name}: {reason ?? "no Misfit"}");
        }
        // Control: normal-depth cold cellar and ground-level half-cellar still assemble cleanly across every style.
        foreach (var ctrl in new[]
        {
            new Recipe("ctrl-cold-cellar", new[] { "a=cellar-way", "b=cold-cellar 1 to a.4" }, new[] { "a.3" }),
            new Recipe("ctrl-half-cellar", new[] { "s=split-stair", "h=half-cellar 1 to s.2", "b=couple-bedroom 3 to s.4" }, new[] { "s.1" })
        })
            foreach (var style in styles)
                check(assembler.Make(ctrl, style).Modules.Count >= 2, $"#618 control {ctrl.Name} assembles cleanly in {style.Name}");

        // #641. A ground-level farm cellar bringing its own earth/turf mound is allowed; a non-earth farm ground cellar is refused.
        const string moundJson = """
        {
          "name": "mound-cellar",
          "category": "farm",
          "title": "Mound cellar",
          "good": "Built on the ground under its own heap of earth and turf.",
          "styles": ["all"],
          "storey": "ground",
          "edge": "stone",
          "underfoot": "earth",
          "room": "cellar",
          "holds": {"vessel": 2, "barrel": 2},
          "roof": {"shape": "flat", "width": 5, "of": "turf"},
          "signs": {"L": "lamp south"},
          "ports": {"1": "door south"},
          "levels": [
            ["%%%%%", "%v.v%", "%B.B%", "%...%", "%%1%%"],
            ["%%%%%", "%...%", "%...%", "%...%", "%%%%%"],
            ["%%%%%", "%.L.%", "%...%", "%...%", "%%%%%"]
          ]
        }
        """;
        const string bareFarmCellarJson = """
        {
          "name": "bare-farm-cellar",
          "category": "farm",
          "title": "Bare farm cellar",
          "good": "Not buried and has no earth mound.",
          "styles": ["all"],
          "storey": "ground",
          "edge": "stone",
          "underfoot": "earth",
          "room": "cellar",
          "holds": {"vessel": 2, "barrel": 2},
          "roof": {"shape": "flat", "width": 5},
          "signs": {"L": "lamp south"},
          "ports": {"1": "door south"},
          "levels": [
            ["%%%%%", "%v.v%", "%B.B%", "%...%", "%%1%%"],
            ["%%%%%", "%...%", "%...%", "%...%", "%%%%%"],
            ["%%%%%", "%.L.%", "%...%", "%...%", "%%%%%"]
          ]
        }
        """;
        const string barnMoundJson = """
        {
          "name": "barn-mound-cellar",
          "category": "barn",
          "title": "Barn mound cellar",
          "good": "Built on the ground under its own heap of earth and turf.",
          "styles": ["all"],
          "storey": "ground",
          "edge": "stone",
          "underfoot": "earth",
          "room": "cellar",
          "holds": {"vessel": 2, "barrel": 2},
          "roof": {"shape": "flat", "width": 5, "of": "turf"},
          "signs": {"L": "lamp south"},
          "ports": {"1": "door south"},
          "levels": [
            ["%%%%%", "%v.v%", "%B.B%", "%...%", "%%1%%"],
            ["%%%%%", "%...%", "%...%", "%...%", "%%%%%"],
            ["%%%%%", "%.L.%", "%...%", "%...%", "%%%%%"]
          ]
        }
        """;
        var withMound = new Dictionary<string, Module>(modules)
        {
            ["mound-cellar"] = Module.Read("mound-cellar", "farm", moundJson, shared),
            ["bare-farm-cellar"] = Module.Read("bare-farm-cellar", "farm", bareFarmCellarJson, shared),
            ["barn-mound-cellar"] = Module.Read("barn-mound-cellar", "barn", barnMoundJson, shared)
        };
        var moundAssembler = new Assembler(shared, withMound);
        foreach (var style in styles)
        {
            var builtMound = moundAssembler.Make(new Recipe("farm-mound", new[] { "a=mound-cellar" }, new[] { "a.1" }), style);
            check(builtMound.Parts.Values.Any(p => p.Role == "turf"), $"#641 allows farm mound cellar with turf roof in {style.Name}");

            var builtBarnMound = moundAssembler.Make(new Recipe("barn-mound", new[] { "a=barn-mound-cellar" }, new[] { "a.1" }), style);
            check(builtBarnMound.Parts.Values.Any(p => p.Role == "turf"), $"#641 allows barn mound cellar with turf roof in {style.Name}");

            string bareErr = null;
            try { moundAssembler.Make(new Recipe("farm-bare", new[] { "a=bare-farm-cellar" }, new[] { "a.1" }), style); }
            catch (Misfit e) { bareErr = e.Message; }
            check(bareErr != null && bareErr.Contains("does not lie in the ground", StringComparison.Ordinal),
                $"#641 refuses ground-level farm cellar without earth/turf in {style.Name}: {bareErr ?? "no Misfit"}");
        }
    }
}
