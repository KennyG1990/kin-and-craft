using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using VillageSample;

static class WildlifeTests
{
    internal static async Task Run(Action<bool, string> check)
    {
        // 1. Pure offer generation & tags across hungry, mountain-coiler, near-village flyer, and dusk hearth companion.
        var hungryFox = new CreatureSnapshot(101, "chronofox", false, false, false, false, 0f, 0.22f, 0.85f, 1.0f, false, 520, 3, 520, 0, 500, 3, 500, 28.0, 520, 3, 520, "diurnal");
        var foxOffers = WildlifeModel.BuildOffers(hungryFox, 12f, 1);
        check(foxOffers.Any(o => o.ActionId == "forage" && o.Cost == 1) && WildlifeModel.TagsFor(hungryFox).Contains("land"),
            "hungry wild Chronofox receives low-cost forage offer outside village");

        var wyrm = new CreatureSnapshot(102, "sovereignwyrm", true, false, true, false, 0f, 0.80f, 0.90f, 3.2f, false, 540, 24, 540, 0, 500, 3, 500, 56.0, 560, 42, 560, "all");
        var wyrmTags = WildlifeModel.TagsFor(wyrm);
        var wyrmOffers = WildlifeModel.BuildOffers(wyrm, 14f, 1);
        check(wyrmTags.Contains("coiler") && wyrmTags.Contains("wild_flyer") && wyrmOffers.Any(o => o.ActionId == "coil_peak"),
            "colossal Sovereign Wyrm exposes coiler & flyer tags and peak-coiling offer");

        var roofManta = new CreatureSnapshot(103, "galewingmanta", true, false, false, false, 0f, 0.70f, 0.80f, 1.1f, false, 502, 8, 502, 0, 500, 3, 500, 6.0, 560, 42, 560, "diurnal");
        check(WildlifeModel.BuildOffers(roofManta, 12f, 1).Any(o => o.ActionId == "avoid_village" && o.Cost == 0),
            "wild flyer directly over a village receives priority avoid_village offer");

        var bondedFox = hungryFox with { EntityId = 104, IsBonded = true, Trust = 100f, Satiety = 0.85f };
        check(WildlifeModel.BuildOffers(bondedFox, 18.5f, 1).Any(o => o.ActionId == "visit_village_hearth"),
            "bonded dusk companion receives visit_village_hearth offer");

        // 2. Ecological respawn planning obeys climate matching, superflat generalist fallback, maxQuantity, and death replacement.
        var catalog = new CreatureSpecies[]
        {
            new("glimmerkit", false, true, false, "diurnal", -25, 36, 0f, 1f, 8, false),
            new("chronofox", false, false, false, "diurnal", -25, 34, 0.05f, 1f, 6, false),
            new("rimeowlet", true, true, false, "nocturnal", -38, 8, 0.15f, 1f, 5, false),
            new("sovereignwyrm", true, false, true, "all", -30, 34, 0.05f, 1f, 1, true),
            new("cindernewt", false, true, false, "diurnal", -5, 48, 0f, 0.85f, 5, false)
        };

        var zoneAfterDeath = new HabitatZoneState(
            4000, 4000, 512000, 3, 512000, 0, 14f, 0.5f,
            new Dictionary<string, int> { ["glimmerkit"] = 1, ["sovereignwyrm"] = 1 },
            2,
            new[] { ("chronofox", 10.0) });

        var replacePlan = WildlifeModel.PlanRespawns(
            new[] { zoneAfterDeath },
            catalog,
            new Dictionary<string, int> { ["glimmerkit"] = 1, ["sovereignwyrm"] = 1 },
            2,
            nowHours: 11.5,
            respawnCooldownHours: 0.5,
            zoneTargetWild: 4,
            globalWildCap: 16,
            maxPerStep: 1,
            seed: 7);
        check(replacePlan.Length == 1 && replacePlan[0].SpeciesCode == "chronofox" && replacePlan[0].Reason == "replacement:chronofox",
            "prioritizes replacing died species in depleted habitat once cooldown elapses");

        // #867. Whoever stands close to the edge of a square gets nothing from beyond it.
        var edge = new RespawnPlan("glimmerkit", 4, -1, 4 * 128 + 3, 110, -5, 0, false, false, "ecology");
        var ring = Enumerable.Range(0, 360).Select(n => (X: edge.AnchorX + 40 * Math.Cos(n * Math.PI / 180), Z: edge.AnchorZ + 40 * Math.Sin(n * Math.PI / 180))).ToArray();
        check(ring.Any(p => edge.Holds(p.X, p.Z)) && ring.Any(p => !edge.Holds(p.X, p.Z)) &&
            ring.Where(p => edge.Holds(p.X, p.Z)).All(p => p.X >= 512 && p.X < 640 && p.Z >= -128 && p.Z < 0) && !edge.Holds(511.9, -5) && !edge.Holds(515, 0),
            "a new creature only appears inside the square that it is meant for");

        var blockedByCap = WildlifeModel.PlanRespawns(
            new[] { zoneAfterDeath with { RecentLosses = new[] { ("sovereignwyrm", 10.0) } } },
            catalog,
            new Dictionary<string, int> { ["glimmerkit"] = 1, ["sovereignwyrm"] = 1 },
            2,
            nowHours: 12.0,
            respawnCooldownHours: 0.5,
            zoneTargetWild: 4,
            globalWildCap: 16,
            maxPerStep: 1,
            seed: 7);
        check(blockedByCap.Length == 1 && blockedByCap[0].SpeciesCode != "sovereignwyrm",
            "enforces MaxQuantity cap on sovereignwyrm instead of over-spawning apex dragons");

        var emptyClimateZone = zoneAfterDeath with { Temp = -90f, Rain = 0f, RecentLosses = Array.Empty<(string, double)>() };
        var fallbackPlan = WildlifeModel.PlanRespawns(
            new[] { emptyClimateZone },
            catalog,
            new Dictionary<string, int>(),
            0,
            nowHours: 12.0,
            respawnCooldownHours: 0.5,
            zoneTargetWild: 4,
            globalWildCap: 16,
            maxPerStep: 1,
            seed: 3);
        check(fallbackPlan.Length == 1 && fallbackPlan[0].SpeciesCode is "glimmerkit" or "chronofox",
            "falls back cleanly to temperate generalists on extreme/superflat climate readings");

        var saturatedColdZone = zoneAfterDeath with { Temp = -35f, Rain = 0.30f, SpeciesCounts = new Dictionary<string, int>(), TotalWild = 0, RecentLosses = Array.Empty<(string, double)>() };
        var saturatedColdPlan = WildlifeModel.PlanRespawns(
            new[] { saturatedColdZone },
            catalog,
            new Dictionary<string, int> { ["rimeowlet"] = 5 },
            5,
            nowHours: 12.0,
            respawnCooldownHours: 0.5,
            zoneTargetWild: 4,
            globalWildCap: 16,
            maxPerStep: 1,
            seed: 3);
        check(saturatedColdPlan.Length == 0,
            "does not fall back to warm temperate generalists when matching biome species are at MaxQuantity");

        // 3. Real SocietySim.Cli.exe integration test: bind, choose directives, settle, kill mid-directive, respawn as birth, persist across reopen!
        string engineDir = Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME");
        if (string.IsNullOrWhiteSpace(engineDir) || !File.Exists(Path.Combine(engineDir, "engine", "SocietySim.Cli.exe")))
        {
            string fallback = Path.GetFullPath("run/local-gemini");
            if (File.Exists(Path.Combine(fallback, "engine", "SocietySim.Cli.exe")))
                Environment.SetEnvironmentVariable("VILLAGE_SOCIETY_HOME", fallback);
        }

        string tempHome = Path.Combine(Path.GetTempPath(), "villagers-wildlife-test-" + Guid.NewGuid().ToString("N")[..8]);
        string engineExe = Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME") ?? "", "engine", "SocietySim.Cli.exe");
        string savedHome = Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME");
        try
        {
            Directory.CreateDirectory(Path.Combine(tempHome, "engine"));
            foreach (var f in Directory.GetFiles(Path.GetDirectoryName(engineExe)!))
                File.Copy(f, Path.Combine(tempHome, "engine", Path.GetFileName(f)), true);

            Environment.SetEnvironmentVariable("VILLAGE_SOCIETY_HOME", tempHome);
            string saveId = "test-wildlife-world";

            // Cycle 1: bind hungry fox & wild rooftop flyer -> Society Sim issues directives for both.
            var r1 = await Society.WildlifeClock.Step(
                saveId,
                new[] { hungryFox, roofManta },
                Array.Empty<CreatureLoss>(),
                new HashSet<long>(),
                12.0,
                12f,
                1);
            check(r1.EngineActive && r1.Directives.Length == 2 && r1.SimArrivals == 2 && r1.SimClosing == 2,
                $"Society Sim wildlife engine initializes, binds arrivals, and issues directives (directives={r1.Directives.Length}, closing={r1.SimClosing})");
            check(r1.Directives.Any(d => d.EntityId == roofManta.EntityId && d.Directive == "avoid_village"),
                "Society Sim prioritizes avoid_village for rooftop wild manta");

            // Cycle 2: simulate expired directive on fox (settled cleanly), and manta KILLED MID-DIRECTIVE before expiry!
            var settledFox = hungryFox with { HasActiveDirective = false, Satiety = 0.78f, Energy = 0.30f };
            var r2 = await Society.WildlifeClock.Step(
                saveId,
                new[] { settledFox },
                new[] { new CreatureLoss(roofManta.EntityId, roofManta.Species, 0, 0, Died: true) },
                new HashSet<long>(),
                14.5,
                14.5f,
                2);
            check(r2.EngineActive && r2.SimDeaths == 1 && r2.SimClosing == 1,
                $"Society Sim settles pending intent before terminal death lifecycle event (deaths={r2.SimDeaths}, closing={r2.SimClosing})");

            // Cycle 3: spawn ecological replacement marked as Society Sim birth, close & reopen session to verify durability!
            var respawned = new CreatureSnapshot(105, "glimmerkit", false, true, false, false, 0f, 0.70f, 0.85f, 0.95f, false, 535, 3, 535, 0, 500, 3, 500, 49.0, 535, 3, 535, "diurnal");
            var r3 = await Society.WildlifeClock.Step(
                saveId,
                new[] { settledFox with { HasActiveDirective = true }, respawned },
                Array.Empty<CreatureLoss>(),
                new HashSet<long> { respawned.EntityId },
                15.0,
                15f,
                3);
            check(r3.EngineActive && r3.SimBirths == 1 && r3.SimArrivals == 2 && r3.SimDeaths == 1 && r3.SimClosing == 2 &&
                  r3.Directives.Any(d => d.EntityId == respawned.EntityId),
                $"Society Sim records ecological respawn as birth and guides newborn (births={r3.SimBirths}, closing={r3.SimClosing})");

            await Society.WildlifeClock.Release();

            // Cycle 4: reopen saved Society Sim wildlife checkpoint and verify demographic totals survive!
            var r4 = await Society.WildlifeClock.Step(
                saveId,
                new[] { settledFox with { HasActiveDirective = true }, respawned with { HasActiveDirective = true } },
                Array.Empty<CreatureLoss>(),
                new HashSet<long>(),
                15.5,
                15.5f,
                4);
            check(r4.EngineActive && r4.SimBirths == 1 && r4.SimDeaths == 1 && r4.SimClosing == 2,
                $"reopened wildlife Society Sim session preserves demographics across save/restart (births={r4.SimBirths}, deaths={r4.SimDeaths}, closing={r4.SimClosing})");

            // Cycle 5 -> 6: wild flyer bonded mid-avoid_village directive settles cleanly instead of crashing resolveAction on missing tag.
            var wildFlyer = roofManta with { EntityId = 106, IsBonded = false, HasActiveDirective = false };
            var r5 = await Society.WildlifeClock.Step(
                saveId,
                new[] { settledFox with { HasActiveDirective = true }, respawned with { HasActiveDirective = true }, wildFlyer },
                Array.Empty<CreatureLoss>(),
                new HashSet<long>(),
                16.0,
                16f,
                5);
            check(r5.EngineActive && r5.Directives.Any(d => d.EntityId == wildFlyer.EntityId && d.Directive == "avoid_village"),
                "Society Sim assigns avoid_village to newly arrived wild flyer 106");

            var newlyBondedFlyer = wildFlyer with { IsBonded = true, Trust = 95f, HasActiveDirective = true };
            var r6 = await Society.WildlifeClock.Step(
                saveId,
                new[] { settledFox with { HasActiveDirective = true }, respawned with { HasActiveDirective = true }, newlyBondedFlyer },
                Array.Empty<CreatureLoss>(),
                new HashSet<long>(),
                16.5,
                18.5f,
                6);
            check(r6.EngineActive && r6.SimClosing == 3 && r6.Directives.Any(d => d.EntityId == wildFlyer.EntityId && d.Directive != "avoid_village"),
                $"Society Sim settles invalidated avoid_village directive cleanly and replaces it immediately when flyer bonds mid-directive (closing={r6.SimClosing})");
        }
        finally
        {
            await Society.WildlifeClock.Release();
            Environment.SetEnvironmentVariable("VILLAGE_SOCIETY_HOME", savedHome);
            try { if (Directory.Exists(tempHome)) Directory.Delete(tempHome, true); }
            catch { }
        }
    }
}
