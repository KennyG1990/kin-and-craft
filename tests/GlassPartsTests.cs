using System;
using System.Collections.Generic;
using VillageSample;

// #674. Reuses saved or already-placed bloomery base/chimney parts on rebuild instead of requiring 12 loose firebricks.
internal static class GlassPartsTests
{
    internal static void Run(Action<bool, string> check)
    {
        var shortChest = new[] { new Stock(GlassParts.BrickCode, 4) };
        var shortPlan = GlassParts.Plan(shortChest, basePlaced: false);
        check(!shortPlan.Ready && shortPlan.BricksNeeded == 12 && shortPlan.Missing == "12 firebricks",
            "short chest without finished parts requires 12 firebricks");

        var baseAndFour = new[] { new Stock(GlassParts.BaseCode, 1), new Stock(GlassParts.BrickCode, 4) };
        var basePlan = GlassParts.Plan(baseAndFour, basePlaced: false);
        check(basePlan.Ready && basePlan.HaveBase && !basePlan.HaveChimney && basePlan.BaseSlot == 0 && basePlan.BricksNeeded == 4,
            "finished bloomery base in supply reduces rebuild bricks to 4");

        var chimneyAndEight = new[] { new Stock(GlassParts.ChimneyCode, 1), new Stock(GlassParts.BrickCode, 8) };
        var chimneyPlan = GlassParts.Plan(chimneyAndEight, basePlaced: false);
        check(chimneyPlan.Ready && !chimneyPlan.HaveBase && chimneyPlan.HaveChimney && chimneyPlan.ChimneySlot == 0 && chimneyPlan.BricksNeeded == 8,
            "finished bloomery chimney in supply reduces rebuild bricks to 8");

        var bothParts = new[] { new Stock(GlassParts.BaseCode, 1), new Stock(GlassParts.ChimneyCode, 1) };
        var bothPlan = GlassParts.Plan(bothParts, basePlaced: false);
        check(bothPlan.Ready && bothPlan.HaveBase && bothPlan.HaveChimney && bothPlan.BricksNeeded == 0,
            "both finished bloomery parts in supply require zero loose bricks");

        var chimneyOnly = new[] { new Stock(GlassParts.ChimneyCode, 1) };
        var placedWithChimney = GlassParts.Plan(chimneyOnly, basePlaced: true);
        check(placedWithChimney.Ready && placedWithChimney.BasePlaced && !placedWithChimney.HaveBase &&
              placedWithChimney.HaveChimney && placedWithChimney.BricksNeeded == 0,
            "placed base plus finished chimney in supply requires zero bricks");

        var placedWithBricks = GlassParts.Plan(new[] { new Stock(GlassParts.BrickCode, 4) }, basePlaced: true);
        check(placedWithBricks.Ready && placedWithBricks.BasePlaced && placedWithBricks.BricksNeeded == 4,
            "placed base plus four bricks in supply is ready");

        var placedShort = GlassParts.Plan(new[] { new Stock(GlassParts.BrickCode, 2) }, basePlaced: true);
        check(!placedShort.Ready && placedShort.BricksNeeded == 4 && placedShort.Missing == "4 firebricks or a bloomery chimney",
            "placed base with only two bricks reports missing 4 firebricks or chimney");

        var bestReady = GlassParts.BestBricksNeeded(new[] { shortChest, baseAndFour }, basePlaced: false);
        check(bestReady == 4, "BestBricksNeeded prefers ready chest with finished parts over short chest");

        var bestFallback = GlassParts.BestBricksNeeded(new[] { shortChest }, basePlaced: false);
        check(bestFallback == 12, "BestBricksNeeded keeps 12 when no chest is ready");
    }
}
