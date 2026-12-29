using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

// #800, #817, #672. Validated pottery paths, smith-mold cost & reload binding, and pure firebrick planning.
internal static class PotteryTests
{
    static bool ThrowsInvalidOp(Action action)
    {
        try
        {
            action();
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        var expected = new (string Vessel, string Raw, string Fired, string Called, string WorkKey, int Voxels, int Clay, bool Mold)[]
        {
            ("bowl-blue", "bowl-blue-raw", "bowl-blue-fired", "clay bowl", "blue-clay-bowl", 41, 1, false),
            ("claypot-blue", "claypot-blue-raw", "claypot-blue-fired", "cooking pot", "blue-clay-pot", 161, 4, false),
            ("crucible-blue", "crucible-blue-raw", "crucible-blue-fired", "crucible", "blue-clay-crucible", 113, 2, true),
            ("ingotmold-blue", "ingotmold-blue-raw", "ingotmold-blue-fired", "ingot mold", "blue-clay-ingot-mold", 93, 2, true),
            ("toolmold-blue-hammer", "toolmold-blue-raw-hammer", "toolmold-blue-fired-hammer", "hammer mold", "blue-clay-hammer-mold", 348, 12, true),
            ("toolmold-blue-pickaxe", "toolmold-blue-raw-pickaxe", "toolmold-blue-fired-pickaxe", "pickaxe mold", "blue-clay-pickaxe-mold", 362, 12, true),
            ("toolmold-blue-anvil", "toolmold-blue-raw-anvil", "toolmold-blue-fired-anvil", "anvil mold", "blue-clay-anvil-mold", 750, 28, true),
        };

        var catalog = expected
            .Select((v, i) => new Pottery.ClayRecipeInfo(100 + i, v.Raw, v.Voxels, 1, true))
            .Concat(new[]
            {
                new Pottery.ClayRecipeInfo(200, "bowl-blue-raw", 164, 4, true), // fourbowls multi-output ignored
                new Pottery.ClayRecipeInfo(201, "crucible-blue-raw", 388, 4, true), // fourcrucible ignored
                new Pottery.ClayRecipeInfo(202, "ingotmold-blue-raw", 186, 2, true), // twoingotmold ignored
                new Pottery.ClayRecipeInfo(203, "toolmold-red-raw-hammer", 348, 1, false),
            })
            .ToArray();

        foreach (var v in expected)
        {
            check(Pottery.Known(v.Vessel) && Pottery.IsSmithMold(v.Vessel) == v.Mold, "known vessel " + v.Vessel);
            check(Pottery.Raw(v.Vessel) == v.Raw && Pottery.Fired(v.Vessel) == v.Fired, "exact raw/fired paths for " + v.Vessel);
            check(Pottery.Called(v.Vessel) == v.Called && Pottery.WorkKey(v.Vessel) == v.WorkKey, "called & workKey for " + v.Vessel);
            check(Pottery.FromRaw(v.Raw) == v.Vessel && Pottery.FromFired(v.Fired) == v.Vessel, "round-trip FromRaw/FromFired for " + v.Vessel);
            check(Pottery.Clay(v.Voxels) == v.Clay, "VS 1.22.8 clay budget for " + v.Vessel);

            var trade = Trade.All["potter"].With(v.Clay, "clay-blue") with { Makes = new[] { v.Fired } };
            check(Pottery.Of(trade) == v.Vessel, "Pottery.Of resolves " + v.Fired);

            var resolved = Pottery.ResolveStart(catalog, v.Vessel, v.Clay);
            check(resolved.RawPath == v.Raw && resolved.OutputSize == 1 && resolved.MatchesBlueClay, "ResolveStart selects unique 1x blue recipe for " + v.Vessel);
        }

        // Reject bogus / non-canonical paths and trades rather than concatenating strings or falling back.
        foreach (string bad in new[] { null, "", "bowl-red", "toolmold-blue-axe", "toolmold-blue-hammer-raw", "game:bowl-blue", "bowl-blue-raw-extra" })
        {
            check(!Pottery.Known(bad) && Pottery.FromRaw(bad) == null && Pottery.FromFired(bad) == null, "reject unknown vessel/path " + (bad ?? "null"));
            check(ThrowsInvalidOp(() => Pottery.Raw(bad)) && ThrowsInvalidOp(() => Pottery.Fired(bad)) && ThrowsInvalidOp(() => Pottery.Called(bad)),
                "throw on unsupported vessel " + (bad ?? "null"));
        }
        check(ThrowsInvalidOp(() => Pottery.Of(null)) &&
              ThrowsInvalidOp(() => Pottery.Of(Trade.All["potter"] with { Makes = Array.Empty<string>() })) &&
              ThrowsInvalidOp(() => Pottery.Of(Trade.All["potter"] with { Makes = new[] { "bowl-red-fired" } })) &&
              ThrowsInvalidOp(() => Pottery.Of(Trade.All["potter"] with { Makes = new[] { "bowl-blue-fired", "claypot-blue-fired" } })),
            "Pottery.Of rejects null, empty, red, and multi-output trades");

        // Cost rules: exact equality for the 5 smith molds; <= preserved for bowl & pot.
        check(ThrowsInvalidOp(() => Pottery.ResolveStart(catalog, "toolmold-blue-hammer", 13)), "reject overpay on smith hammer mold");
        check(ThrowsInvalidOp(() => Pottery.ResolveStart(catalog, "toolmold-blue-hammer", 11)), "reject underpay on smith hammer mold");
        check(ThrowsInvalidOp(() => Pottery.ResolveStart(catalog, "crucible-blue", 3)), "reject overpay on smith crucible");
        check(ThrowsInvalidOp(() => Pottery.ResolveStart(catalog, "crucible-blue", 0)), "reject zero/negative clay budget");
        check(Pottery.ResolveStart(catalog, "bowl-blue", 4).RawPath == "bowl-blue-raw", "bowl keeps <= tolerance");
        check(ThrowsInvalidOp(() => Pottery.ResolveStart(catalog, "claypot-blue", 3)), "cooking pot rejects underpay");

        // Ambiguous recipes, duplicate recipe IDs, missing recipes.
        var dupOutput = catalog.Append(new Pottery.ClayRecipeInfo(999, "toolmold-blue-raw-hammer", 348, 1, true)).ToArray();
        check(ThrowsInvalidOp(() => Pottery.ResolveStart(dupOutput, "toolmold-blue-hammer", 12)), "reject duplicate matching output");
        var dupId = catalog.Append(new Pottery.ClayRecipeInfo(104, "toolmold-blue-raw-hoe", 100, 1, true)).ToArray();
        check(ThrowsInvalidOp(() => Pottery.ResolveStart(dupId, "toolmold-blue-hammer", 12)), "reject duplicate recipe ID across catalog");
        var redOnly = catalog.Where(c => c.RawPath != "toolmold-blue-raw-pickaxe")
            .Append(new Pottery.ClayRecipeInfo(300, "toolmold-blue-raw-pickaxe", 362, 1, false)).ToArray();
        check(ThrowsInvalidOp(() => Pottery.ResolveStart(redOnly, "toolmold-blue-pickaxe", 12)), "reject recipe failing blue-clay requirement");

        // Reload identity & numeric ID rebinding (#817).
        var shifted = expected
            .Select((v, i) => new Pottery.ClayRecipeInfo(500 + i * 10, v.Raw, v.Voxels, 1, true))
            .ToArray();
        var (reboundVessel, reboundRecipe) = Pottery.RebindReload(shifted, 104, "toolmold-blue-hammer", 12);
        check(reboundVessel == "toolmold-blue-hammer" && reboundRecipe.RecipeId == 540,
            "rebind reloads canonical hammer mold cleanly across numeric RecipeId shift");

        // Missing or wrong-cost on reload must throw and NEVER fall back to bowl-blue.
        var missingAnvil = shifted.Where(r => r.RawPath != "toolmold-blue-raw-anvil").ToArray();
        check(ThrowsInvalidOp(() => Pottery.RebindReload(missingAnvil, 106, "toolmold-blue-anvil", 28)),
            "missing anvil recipe on reload throws instead of resuming as bowl-blue");
        check(ThrowsInvalidOp(() => Pottery.RebindReload(shifted, 104, "toolmold-blue-hammer", 2)),
            "saved wrong clay cost on smith mold fails revalidation on reload");
        check(ThrowsInvalidOp(() => Pottery.RebindReload(shifted, 104, "bowl-red", 12)),
            "unsupported saved vessel throws on reload");

        // Legacy pre-patch save (Vessel == null) resolves by old RecipeId when valid, and throws when missing.
        var (legacyVessel, legacyRecipe) = Pottery.RebindReload(shifted, 510, null, 4);
        check(legacyVessel == "claypot-blue" && legacyRecipe.RecipeId == 510, "legacy null-vessel note resolves by live RecipeId");
        check(ThrowsInvalidOp(() => Pottery.RebindReload(shifted, 9999, null, 1)), "legacy null-vessel note with missing RecipeId throws instead of defaulting to bowl-blue");

        // OrderNote & PendingClear serialization keep Vessel and preserve potter Job routing (not SideOrders MakeJob).
        var notePlaces = new Dictionary<string, Site>
        {
            ["supply"] = new(1, 2, 3, 0),
            ["bench"] = new(2, 2, 3, 0),
            ["kiln"] = new(3, 2, 3, 0),
            ["pit"] = new(4, 2, 3, 0),
            ["stand"] = new(5, 2, 3, 0),
            ["store"] = new(6, 2, 3, 0),
        };
        var potterNote = new OrderNote("potter", Guid.NewGuid().ToString("N"), "form", notePlaces,
            new() { ["recipe"] = 104, ["clay"] = 12, ["firestarter"] = 8, ["strokes"] = 19 })
            { Vessel = "toolmold-blue-hammer" };
        var loadedNote = OrderNote.Load(potterNote.Save());
        check(loadedNote != null && loadedNote.Vessel == "toolmold-blue-hammer" && !loadedNote.Aside && loadedNote.Job.Procedure == "pottery",
            "OrderNote preserves Vessel cleanly and routes to pottery procedure");

        var legacySavedClear = StationClear.Save(new[] { new PendingClear("potter", "clayform", notePlaces["bench"], 104, 28, "toolmold-blue-anvil") });
        var loadedClear = StationClear.Load(legacySavedClear);
        check(loadedClear.Length == 1 && loadedClear[0].Vessel == "toolmold-blue-anvil",
            "PendingClear preserves Vessel across serialization");

        // #672 pure Firebricks planner checks.
        check(Firebricks.BatchSize(false, false, 0, true, 0, 0, 48, 0) == 12, "caps at maxFireable 12 rawbricks per kiln");
        check(Firebricks.BatchSize(false, false, 0, true, 20, 0, 48, 0) == 4, "fills only remaining deficit to threshold 24");
        check(Firebricks.BatchSize(false, false, 0, true, 16, 8, 48, 0) == 0, "stops when in-progress + stock reaches threshold 24");
        check(Firebricks.BatchSize(false, false, 0, true, 0, 0, 10, 3) == 5, "combines existing rawbricks and available fireclay/4");
        check(Firebricks.BatchSize(true, false, 0, true, 0, 0, 48, 0) == 0 &&
              Firebricks.BatchSize(false, true, 0, true, 0, 0, 48, 0) == 0 &&
              Firebricks.BatchSize(false, false, 1, true, 0, 0, 48, 0) == 0 &&
              Firebricks.BatchSize(false, false, 0, false, 0, 0, 48, 0) == 0,
            "prioritizes player orders, pots, bowls, and glass requirement before firebricks");
        check(Firebricks.RawToCraft(12, 5) == 7 && Firebricks.RawToCraft(4, 10) == 0, "RawToCraft subtracts existing rawbricks");
        check(Firebricks.NextSynthStep(false, false, 0, true, 0, 0, 0, 0, 8, 1, 1, 1, 2) == "craft_clay" &&
              Firebricks.NextSynthStep(false, false, 0, true, 0, 0, 0, 0, 8, 0, 1, 1, 2) == "grind_flint" &&
              Firebricks.NextSynthStep(false, false, 0, true, 0, 0, 0, 0, 8, 0, 0, 1, 2) == "calcine_flint" &&
              Firebricks.NextSynthStep(false, false, 0, true, 0, 0, 0, 0, 8, 0, 0, 1, 1) == null &&
              Firebricks.NextSynthStep(false, false, 0, true, 0, 0, 4, 0, 8, 1, 1, 1, 2) == null &&
              Firebricks.NextSynthStep(false, false, 0, true, 0, 0, 0, 1, 8, 1, 1, 1, 2) == null &&
              Firebricks.NextSynthStep(false, false, 0, true, 0, 0, 0, 0, 7, 1, 0, 0, 2) == null &&
              Firebricks.NextSynthStep(false, false, 0, true, 0, 0, 0, 0, 8, 0, 0, 1, 0) == null,
            "NextSynthStep orders craft_clay -> grind_flint -> calcine_flint and respects rawbricks, missing regular clay, or missing fuel");

        var brickTrade = Firebricks.KilnTrade(12);
        check(Firebricks.IsBrickTrade(brickTrade) && !Firebricks.IsBrickTrade(Trade.All["potter"]) &&
              brickTrade.Goods.Length == 5 && brickTrade.Goods[0].Code == Firebricks.RawBrick &&
              brickTrade.Goods[0].Count == 12 && brickTrade.Stations.Length == 0 &&
              Trade.All["potter"].Makes.SequenceEqual(new[] { "bowl-blue-fired" }),
            "KilnTrade builds 12-brick pit-kiln trade without altering default potter trade");
        check(Firebricks.KilnTrade(99).Goods[0].Count == 12 && Firebricks.KilnTrade(0).Goods[0].Count == 1,
            "KilnTrade clamps batch size to 1..12");
        check(Firebricks.CalcineFuel(0) == 0 && Firebricks.CalcineFuel(1) == 2 && Firebricks.CalcineFuel(2) == 3 && Firebricks.CalcineFuel(4) == 5,
            "CalcineFuel computes charcoal needed for flint calcining");
        check(Firebricks.CalcineBatch(10, 10, 12) == 4 && Firebricks.CalcineBatch(10, 3, 12) == 2 &&
              Firebricks.CalcineBatch(10, 1, 12) == 0 && Firebricks.CalcineBatch(10, 10, 4) == 2,
            "CalcineBatch bounds flint count by deficit, raw flint, and charcoal");
        check(Firebricks.PickRegularClay(8, 0) == "clay-blue" && Firebricks.PickRegularClay(7, 8) == "clay-red" &&
              Firebricks.PickRegularClay(7, 7) == null,
            "PickRegularClay selects blue or red clay with at least 8 pieces");
        check(Firebricks.SynthClayBatches(32, 4, 8) == 4 && Firebricks.SynthClayBatches(16, 4, 12) == 2 &&
              Firebricks.SynthClayBatches(32, 1, 12) == 1 && Firebricks.SynthClayBatches(7, 4, 12) == 0,
            "SynthClayBatches caps by deficit, clay/8, and powdered flint");

        var rawBrickWork = Handwork.Of(Firebricks.RawBrick, have: new Dictionary<string, int> { ["clay-blue"] = 64, ["clay-fire"] = 4 });
        check(rawBrickWork != null && rawBrickWork.Tool == null && rawBrickWork.Count == 1 &&
              rawBrickWork.From.SequenceEqual(new[] { (Firebricks.FireClay, 4) }),
            "Handwork rawbrick-fire strictly requires 4 clay-fire even when blue clay is abundant");
        var synthBlueWork = Handwork.Of(Firebricks.FireClay, have: new Dictionary<string, int> { ["clay-blue"] = 8, ["powder-flint"] = 1 });
        var synthRedWork = Handwork.Of(Firebricks.FireClay, have: new Dictionary<string, int> { ["clay-red"] = 8, ["powder-flint"] = 1 });
        check(synthBlueWork != null && synthBlueWork.Count == 8 && synthBlueWork.From.SequenceEqual(new[] { ("clay-blue", 8), (Firebricks.PowderFlint, 1) }) &&
              synthRedWork != null && synthRedWork.Count == 8 && synthRedWork.From.SequenceEqual(new[] { ("clay-red", 8), (Firebricks.PowderFlint, 1) }),
            "Handwork clay-fire uses blue or red clay + powder-flint -> 8 clay-fire");
        var cobblePlan = Handwork.Plan(new[] { KeyValuePair.Create("cobblestone-granite", 2) }, new Dictionary<string, int> { ["stone-granite"] = 8 });
        check(!cobblePlan.Raw.ContainsKey(Firebricks.PowderFlint) && cobblePlan.Raw.ContainsKey("clay-blue"),
            "cobblestone planning never pulls powder-flint through synthetic fire clay");

        var brickNote = new OrderNote("potter", Guid.NewGuid().ToString("N"), "fire",
            new() { ["supply"] = notePlaces["supply"], ["kiln"] = notePlaces["kiln"], ["pit"] = notePlaces["pit"], ["stand"] = notePlaces["stand"], ["store"] = notePlaces["store"] },
            new() { ["firestarter"] = 8, ["bricks"] = 12 }) { More = true, Slots = new[] { 2, 1, 3, 4, 5 } };
        var loadedBrickNote = OrderNote.Load(brickNote.Save());
        check(loadedBrickNote != null && loadedBrickNote.More && loadedBrickNote.Job.Procedure == "pottery-bricks" &&
              loadedBrickNote.Job.Operations.All(o => o.verb != "form") &&
              loadedBrickNote.Home(5, "game:" + Firebricks.RawBrick) == ("supply", 2) &&
              StationClear.Owned(loadedBrickNote) == new OwnedWork("pit", "pitkiln", true) &&
              StationClear.Owned(loadedBrickNote with { Stage = "retrieve" }) == new OwnedWork("pit", "pitkiln", true),
            "firebrick OrderNote round-trips, routes to pottery-bricks without form, maps rawbrick-fire home, and owns pitkiln");
    }
}
