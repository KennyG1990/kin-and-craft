using System;
using System.Linq;
using VillageSample;

static class PenClearanceTests
{
    internal static void Run(Action<bool, string> check)
    {
        check(PenClearance.HighStepAnimal("game:goat-ibex-adult-male") && PenClearance.HighStepAnimal("deer-fallow-baby-female"),
            "goats and deer are recognized as 3-block steppers");
        check(!PenClearance.HighStepAnimal("game:sheep-bighorn-adult-female") && !PenClearance.HighStepAnimal("chicken-hen") && !PenClearance.HighStepAnimal("pig-wild-male"),
            "sheep, pigs, and chickens do not step up three blocks");
        check(PenClearance.NeedsClearance(Array.Empty<string>()) && PenClearance.NeedsClearance(new[] { "sheep-bighorn-female", "goat-ibex-male" }),
            "empty pens and goat/deer pens require clearance");
        check(!PenClearance.NeedsClearance(new[] { "sheep-bighorn-female", "pig-wild-male" }),
            "sheep/pig-only pens do not restrict adjacent roof placement");

        // 3x3 pen interior centered around (10..12, 0, 10..12), fence at x=13, so free blocks outside fence at x=14..15.
        var pen = (from x in Enumerable.Range(10, 3) from z in Enumerable.Range(10, 3) select new Cell(x, 0, z)).ToArray();
        var pens = new[] { pen };

        // 3-high barn wall (y=0..2) with roof eave at y=3 (Chebyshev distances: x=14 -> 2, x=15 -> 3, x=16 -> 4).
        var lowBarn = new TestPlanBuilder(3).Plan;
        check(PenClearance.TooClose(lowBarn.Moved(new(14, 0, 10)), pens), "building right beside goat fence (0 free blocks) is rejected");
        check(PenClearance.TooClose(lowBarn.Moved(new(15, 0, 10)), pens), "building 1 free block from goat fence is rejected");
        check(!PenClearance.TooClose(lowBarn.Moved(new(16, 0, 10)), pens), "building keeping 2 free blocks outside goat fence is allowed");

        var tallBarn = new TestPlanBuilder(4).Plan;
        check(!PenClearance.TooClose(tallBarn.Moved(new(14, 0, 10)), pens), "4-block sheer wall with roof at y=4 is out of goat reach");

        var fenceOnly = Plan.Read("""{"name":"fence","signs":{"f":"fence","D":"door south"},"ground":["###","###","###"],"levels":[["f.f","f.f","fDf"],["...","...",".\"."]]}""");
        check(!PenClearance.TooClose(fenceOnly.Moved(new(14, 0, 10)), pens), "fence-only structure next to goat pen is allowed");

        // Plots.Find avoids candidate plots inside 2 free blocks of a goat pen while choosing the clear site.
        var barn = new TestPlanBuilder(3).Plan;
        var nearPen = new[] { (from x in Enumerable.Range(-1, 3) from z in Enumerable.Range(-1, 3) select new Cell(x, 0, z)).ToArray() };
        var found = Plots.Find(barn, (0, 0), 8, (_, _) => 0, Array.Empty<(int, int)>(), most: 12, pens: nearPen);
        check(found.Count > 0 && found.All(p => !PenClearance.TooClose(barn.Turned(p.Turn).Moved(p.Corner), nearPen)),
            "Plots.Find picks only sites with >= 2 free blocks from goat/deer pens");
    }

    sealed class TestPlanBuilder
    {
        internal Plan Plan { get; }
        internal TestPlanBuilder(int wallHigh)
        {
            var lvls = new System.Collections.Generic.List<string>
            {
                "[\"###\",\"#.#\",\"#D#\"]",
                "[\"###\",\"#.#\",\"#\\\"#\"]"
            };
            for (int y = 2; y < wallHigh; y++)
                lvls.Add("[\"###\",\"#.#\",\"###\"]");
            lvls.Add("[\"rrr\",\"rrr\",\"rrr\"]");
            Plan = Plan.Read("""{"name":"b","signs":{"#":"wall","D":"door south","r":"roof east"},"ground":["###","###","###"],"levels":[""" +
                string.Join(",", lvls) + """]}""");
        }
    }
}
