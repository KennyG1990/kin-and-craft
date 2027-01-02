using System;
using System.Collections.Generic;
using VillageSample;

internal static class CampToolsTests
{
    internal static void Run(Action<bool, string> check)
    {
        var trunk = new Site(100, 3, 100, 0);
        var heap = new Site(102, 3, 100, 0);
        var tools = new Site(104, 3, 100, 0);
        var worn = new Site(106, 3, 100, 0);
        var saw = new Site(108, 3, 100, 0);
        var emptyBench = new Site(110, 3, 100, 0);
        bool Bench(Site p) => p != null && p != trunk && p != heap;

        check(CampTools.PickAxeChest(tools, worn, saw, emptyBench, Bench) == tools, "prefers existing arborist tools chest");
        check(CampTools.PickAxeChest(null, worn, saw, emptyBench, Bench) == worn, "uses chest with worn axe next");
        check(CampTools.PickAxeChest(null, null, saw, emptyBench, Bench) == saw, "uses chest with saw when no axe exists");
        check(CampTools.PickAxeChest(trunk, heap, trunk, emptyBench, Bench) == emptyBench,
            "falls back to empty bench chest when trunk/heap contain saw or no saw exists");
        check(CampTools.PickAxeChest(trunk, heap, null, null, Bench) == null,
            "never picks trunk or heap as axe bench chest");

        check(CampTools.MissingFlintAxeRaw(0, 0, 0) == "flint", "zero stock gathers flint first");
        check(CampTools.MissingFlintAxeRaw(0, 0, 4, incomingFlint: 1, incomingSticks: 0) == null,
            "skips extra gathering when flint is in flight and sticks are stocked");
        check(CampTools.MissingFlintAxeRaw(0, 1, 0) == "stick", "has flint but no sticks gathers sticks next");
        check(CampTools.MissingFlintAxeRaw(1, 0, 0) == "stick", "has knapped axehead but no sticks gathers sticks");
        check(CampTools.MissingFlintAxeRaw(1, 0, 1) == null, "has axehead and stick -> ready to assemble axe");
        check(CampTools.MissingFlintAxeRaw(0, 1, 1) == null, "has flint and stick -> ready for Prepare");

        check(CampTools.OnlyWood(new[] {"door","firewood"}) && CampTools.OnlyWood(new[] {"door"}) && CampTools.OnlyWood(new[] {"firewood","grass"}) && !CampTools.OnlyWood(new[] {"grass"}) && !CampTools.OnlyWood(new[] {"door","roof.south"}) && !CampTools.OnlyWood(Array.Empty<string>()),
            "a first cottage is left to all of them when only its door and its firewood are missing (#941)");
        check(CampTools.NeedsSawMessage(more: false, land: true, hasArborist: true, hasSaw: false, bare: false),
            "unsupplied sawless camp with trees emits saw requirement message");
        check(!CampTools.NeedsSawMessage(more: true, land: true, hasArborist: true, hasSaw: false, bare: false),
            "growth check does not override initial roof lacking message");
        check(!CampTools.NeedsSawMessage(more: false, land: true, hasArborist: true, hasSaw: true, bare: false),
            "camp with saw needs no saw warning");
        check(!CampTools.NeedsSawMessage(more: false, land: true, hasArborist: true, hasSaw: false, bare: true),
            "bare land needs trees/timber before saw warning");
        check(!CampTools.NeedsSawMessage(more: false, land: false, hasArborist: true, hasSaw: false, bare: false),
            "brought-stock first house does not trigger saw warning");

        // #692: treeless arborists in a camp get lifted to Timber target (48) so standstill breaks.
        check(CampTools.NeedsTimberTarget(rising: false, treeless: true),
            "#692, #892 lifts arborist timber target where no trees are left, in every village");
        check(CampTools.NeedsTimberTarget(rising: true, treeless: false),
            "rising building always lifts timber target");
        check(!CampTools.NeedsTimberTarget(rising: false, treeless: false),
            "camp without treeless note or rising building keeps normal stock target");

        // #693: only actual houses with beds (non-razing, non-wall) defer nextHouse to find free beds.
        check(CampTools.WaitsForBedsAfter("home", razes: false, hasBed: true),
            "completed house with beds waits for bed scan");
        check(!CampTools.WaitsForBedsAfter("wall", razes: false, hasBed: false),
            "#693 wall piece does not wait an hour before next plan");
        check(!CampTools.WaitsForBedsAfter("wall gate", razes: false, hasBed: false),
            "#693 wall gate does not wait an hour before next plan");
        check(!CampTools.WaitsForBedsAfter("pen", razes: false, hasBed: false),
            "#693 bedless shelter does not wait an hour before next plan");
        check(!CampTools.WaitsForBedsAfter("home", razes: true, hasBed: true),
            "razed house does not wait an hour before next plan");

        // #690: failed craft, extension, or larger-house searches clear nextHouse cooldown.
        check(CampTools.ClearsCooldownOnNoPlace(hadOld: true, hadCraft: false, hadLarger: false),
            "#690 clears nextHouse when no room could be added");
        check(CampTools.ClearsCooldownOnNoPlace(hadOld: false, hadCraft: true, hadLarger: false),
            "#690 clears nextHouse when shelter/pen had no place");
        check(CampTools.ClearsCooldownOnNoPlace(hadOld: false, hadCraft: false, hadLarger: true),
            "#690 clears nextHouse when larger house had no place");
        check(!CampTools.ClearsCooldownOnNoPlace(hadOld: false, hadCraft: false, hadLarger: false),
            "regular house failure keeps nextHouse throttle");

        // #657: hearth firewood protection across multiple unfinished houses & ReserveFirewood helper.
        check(CampTools.FreeFirewood(total: 10, reservedHearths: 8, isTrunk: true) == 2,
            "#657 reserves firewood for two unfinished hearths (8) in trunk");
        check(CampTools.FreeFirewood(total: 6, reservedHearths: 8, isTrunk: true) == 0,
            "#657 clamps remaining free trunk firewood at 0 when below two-house reserve");
        check(CampTools.FreeFirewood(total: 6, reservedHearths: 8, isTrunk: false) == 6,
            "#657 does not reserve hearth firewood in non-trunk chests");
        var trunkFire = new[] { new Stock("game:firewood", 5), new Stock("game:oak-log", 4), new Stock("game:firewood", 6) };
        var filteredFire = CampTools.ReserveFirewood(trunkFire, 8);
        check(filteredFire.Length == 2 && filteredFire[0].Code == "game:oak-log" &&
            filteredFire[1].Code == "game:firewood" && filteredFire[1].Count == 3,
            "#657 ReserveFirewood deducts across split firewood stacks for porridge/supply errands");

        // #658: only crafting out of the builder's chest blocks another trunk crafter.
        var benchChest = new Site(112, 3, 100, 0);
        check(CampTools.IsMakingAtChest("planks-oak-ud", trunk, trunk, mounted: false),
            "#658 active part crafting out of trunk blocks a second trunk crafter");
        check(!CampTools.IsMakingAtChest("hammer-copper", benchChest, trunk, mounted: false),
            "#658 smith crafting at bench chest does not block trunk part crafting");
        check(!CampTools.IsMakingAtChest("redmeat-cooked", benchChest, trunk, mounted: false),
            "#658 roasting meat elsewhere does not block trunk part crafting");
        check(!CampTools.IsMakingAtChest("planks-oak-ud", trunk, trunk, mounted: true),
            "#658 mounted worker does not block trunk part crafting");

        // #660: first minute after start defers wooded assumption when chunks are unloaded.
        check(CampTools.WoodedDecision(foundTree: false, cornersLoaded: false, grovesWhole: false, grovesHasTrees: false, elapsedSinceStartMs: 5000) == (false, false),
            "#660 incomplete terrain scan in first minute waits briefly instead of assuming trees");
        check(CampTools.WoodedDecision(foundTree: true, cornersLoaded: false, grovesWhole: false, grovesHasTrees: false, elapsedSinceStartMs: 5000) == (true, true),
            "#660 real nearby tree immediately caches wooded=true");
        check(CampTools.WoodedDecision(foundTree: false, cornersLoaded: true, grovesWhole: true, grovesHasTrees: false, elapsedSinceStartMs: 5000) == (false, true),
            "#660 completely scanned treeless area caches wooded=false");
        check(CampTools.WoodedDecision(foundTree: false, cornersLoaded: false, grovesWhole: false, grovesHasTrees: false, elapsedSinceStartMs: 65000) == (true, true),
            "#660 after 60s unloaded far corners stop holding up camps");

        // #685: full wood chest (<= 4 empty slots) counts as enough for building ahead.
        check(CampTools.HasAheadStock(logs: 43, grass: 358, maxEmptySlots: 4, hasGrassPatch: () => true),
            "#685 full timber chest with <= 4 free slots counts as ahead-ready");
        check(!CampTools.HasAheadStock(logs: 43, grass: 358, maxEmptySlots: 5, hasGrassPatch: () => true),
            "#685 roomy chest with 43 logs / 358 grass keeps gathering toward 48/400");
        check(CampTools.HasAheadStock(logs: 48, grass: 400, maxEmptySlots: 8, hasGrassPatch: () => true),
            "#685 reaching full 48/400 quota triggers ahead building");

        // #675: starting firebricks constant and rebuild eligibility check.
        check(GlassParts.StartingFirebricks == 36,
            "#675 glassworks brings 36 extra firebricks");
        check(!GlassParts.CanRebuildFrom(new[] { new[] { new Stock(GlassParts.BrickCode, 9), new Stock("game:ore-quartz", 4) } }, basePlaced: false),
            "#675 fewer than 12 firebricks with broken bloomery cannot rebuild");
        check(GlassParts.CanRebuildFrom(new[] { new[] { new Stock(GlassParts.BrickCode, 12) } }, basePlaced: false),
            "#675 12 firebricks suffice to rebuild full bloomery");
        check(GlassParts.CanRebuildFrom(new[] { new[] { new Stock(GlassParts.BrickCode, 4) } }, basePlaced: true),
            "#675 4 firebricks suffice when base already stands");

        // #705: fleeing avoids open pits/low drops and walker slows before steep drops/water.
        check(Course.IsOpenPit(102, new[] { 113, 113, 114, 112, 113, 102, 103, 112 }),
            "#705 detects deep hollow/pit surrounded by high rim");
        check(!Course.IsOpenPit(112, new[] { 112, 113, 112, 111, 112, 113, 112, 112 }),
            "#705 normal terrain is not flagged as pit");
        check(Course.IsLowRefuge(spotY: 103, startY: 113, villageY: 113),
            "#705 rejects refuge > 5 blocks below starting height");
        check(!Course.IsLowRefuge(spotY: 111, startY: 113, villageY: 113),
            "#705 keeps shallow 2-block step as safe refuge");
        var fwd = Course.ForwardCells((10.5, 20.5), (15.5, 20.5));
        check(fwd.Length == 2 && fwd[0] == (11, 20) && fwd[1] == (12, 20) &&
            Course.ForwardCells((10.5, 20.5), (10.5, 20.5)).Length == 0,
            "#705 computes forward lookahead cells cleanly without NaN/div0");
        check(Course.HazardSpeed(4f, hazardous: true) < 4f && Course.HazardSpeed(4f, hazardous: false) == 4f,
            "#705 slows movement before steep drop/water and restores speed on safe ground");
        check(Course.BetterRefuge(18.0, isLow: false, mostSafe: 10.0, mostLow: 15.0) == 1 &&
            Course.BetterRefuge(19.0, isLow: true, mostSafe: 18.0, mostLow: 15.0) == 2 &&
            Course.BetterRefuge(12.0, isLow: false, mostSafe: 18.0, mostLow: 15.0) == 0,
            "#705 refuge selector prefers farther safe surface over deeper low fallback");
        // Somebody stands 30 blocks from the houses, and a drifter comes from the side away from them, 7 blocks off. Then from the side of the houses.
        double Best(double foe) => Enumerable.Range(0, 16).Select(n => n * Math.PI / 8).Where(a => Math.Cos(a - foe) < .7)
            .MaxBy(a => Course.Worth(Gap(18 * Math.Cos(a) - 7 * Math.Cos(foe), 18 * Math.Sin(a) - 7 * Math.Sin(foe)), Gap(18 * Math.Cos(a) + 30, 18 * Math.Sin(a))));
        double Gap(double x, double z) => Math.Sqrt(x * x + z * z);
        check(Math.Abs(Best(0) - Math.PI) < .01, "#705 whoever can flee to the houses does");
        check(Math.Cos(Best(Math.PI / 2)) < -.3, "#705 from one that comes from the side they run away from it and towards the houses");
        check(Math.Cos(Best(Math.PI)) is > -.7 and < .99, "#705 when it stands between them and the houses they do not run straight away from everybody");
        check(Course.Worth(20, 100) == Course.Worth(20, 1000) && Course.Worth(20, 100) > Course.Worth(12, 100), "#705 far away from everybody only the distance to it counts");

        // #705. Open land to the east, and to the west a yard with a fence around it. Somebody stands between them, and what they run from comes from the north.
        var ways = new Dictionary<Cell, int>();
        for (int x = 0; x <= 30; x++) for (int z = -30; z <= 30; z++) ways[new Cell(x, 3, z)] = Math.Abs(x) + Math.Abs(z);
        for (int x = -10; x < -1; x++) for (int z = 0; z <= 9; z++) ways[new Cell(x, 3, z)] = Math.Abs(x) + Math.Abs(z);
        var from = (X: 0.5, Z: -9.5);
        check(Course.LeadsOn(ways, new Cell(13, 3, 13), from) && Course.LeadsOn(ways, new Cell(1, 3, 12), from) &&
            !Course.LeadsOn(ways, new Cell(-8, 3, 8), from) && !Course.LeadsOn(ways, new Cell(-5, 3, 9), from) && !Course.LeadsOn(ways, new Cell(-40, 3, 0), from),
            "#705 whoever flees does not choose the end of a yard when they could run on elsewhere");

        // #944: replanned open workshop goods markers survive JSON serialization across restarts and consume once per replan.
        var givenWorkshops = new Dictionary<string, int> { ["smithy"] = 1, ["bakehouse"] = 0 };
        check(CampTools.ShouldRecordMovedWorkshop("smithy", pattern: null, givenWorkshops),
            "#944 open workshop with given goods records a moved marker on replan");
        check(!CampTools.ShouldRecordMovedWorkshop("smithy", pattern: "pattern-smithy", givenWorkshops),
            "#944 pattern-book closed workshop does not record a moved marker even when sharing a workshop plan name");
        check(!CampTools.ShouldRecordMovedWorkshop(null, pattern: null, givenWorkshops) &&
            !CampTools.ShouldRecordMovedWorkshop("   ", pattern: null, givenWorkshops),
            "#944 null or blank plan never records a moved marker");
        check(!CampTools.ShouldRecordMovedWorkshop("pottery", pattern: null, givenWorkshops) &&
            !CampTools.ShouldRecordMovedWorkshop("bakehouse", pattern: null, givenWorkshops) &&
            !CampTools.ShouldRecordMovedWorkshop("smithy", pattern: null, null),
            "#944 missing, zero, or null given counts never record a moved marker");
        var movedList = CampTools.RecordMovedWorkshop(null, "smithy");
        movedList = CampTools.RecordMovedWorkshop(movedList, "bakehouse");
        var reopened = System.Text.Json.JsonSerializer.Deserialize<string[]>(System.Text.Json.JsonSerializer.Serialize(movedList));
        check(CampTools.ConsumeMovedWorkshop(reopened, "smithy", out var afterSmithy) &&
            afterSmithy is { Length: 1 } && afterSmithy[0] == "bakehouse",
            "#944 persisted moved workshop suppresses duplicate goods after restart while preserving other replanned workshops");
        check(!CampTools.ConsumeMovedWorkshop(afterSmithy, "smithy", out var stillBakehouse) &&
            stillBakehouse is { Length: 1 } && stillBakehouse[0] == "bakehouse",
            "#944 second Bring for smithy is not suppressed after single replan credit is consumed");
        check(CampTools.ConsumeMovedWorkshop(afterSmithy, "bakehouse", out var emptyMoved) && emptyMoved == null,
            "#944 consuming the last moved workshop normalizes persisted array to null");
    }
}
