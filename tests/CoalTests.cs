using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

// #638. Where the firewood, the fire and the earth of a charcoal pit go, and what comes next there.
static class CoalTests
{
    internal static void Run(Action<bool, string> check)
    {
        for (int turn = 0; turn < 4; turn++)
        {
            // The four pits, in the order that a plan has them in after it was turned.
            var pits = new[] { (3, 3), (4, 3), (3, 4), (4, 4) }.Select(p => turn switch { 0 => p, 1 => (7 - p.Item2, p.Item1), 2 => (7 - p.Item1, 7 - p.Item2), _ => (p.Item2, 7 - p.Item1) }).Select(p => new Cell(p.Item1, 9, p.Item2)).ToArray();
            var fire = Coal.Fire(pits);
            var walls = Coal.Walls(pits);
            check(walls.Length == 12 && walls.All(w => pits.Contains(new Cell(w.At.X + w.X, w.At.Y + w.Y, w.At.Z + w.Z)) && !pits.Contains(w.At)), $"turned {turn} times twelve blocks of ground touch the wood");
            var cover = Coal.Cover(pits);
            check(fire.Y == 10 && pits.Contains(fire with { Y = 9 }), $"turned {turn} times the fire stands on a pile");
            // Around everything that burns there is a pile, the fire, earth, or the ground.
            var burns = pits.Append(fire).ToHashSet();
            bool Ground(Cell c) => c.Y < 10 && !pits.Contains(c);
            var open = burns.SelectMany(c => Ways.Sides(c).Append(c with { Y = c.Y + 1 }).Append(c with { Y = c.Y - 1 })).Where(c => !burns.Contains(c) && !Ground(c) && !cover.Contains(c)).ToArray();
            check(open.Length == 0 && cover.Length == 6 && cover.Distinct().Count() == 6, $"and earth closes all of it: {string.Join(" ", open)}");
            check(cover[^1] == fire with { Y = 11 }, "the top comes last, because they light it from there");
            var front = Coal.Front(pits);
            check(cover.Contains(front) && Ways.Sides(front).Count(c => !cover.Contains(c) && !burns.Contains(c)) == 3, "and three places are free to stand in front of it");
        }
        int[] full = { 32, 32, 32, 32 }, some = { 32, 7, 0, 0 }, none = { 0, 0, 0, 0 };
        check(Coal.After(none, null, false, false, false) == Coal.Next.Fill && Coal.After(some, null, false, false, false) == Coal.Next.Fill, "they fill it first");
        check(Coal.After(full, null, false, false, false) == Coal.Next.Lay && Coal.After(full, false, false, false, true) == Coal.Next.Lay, "then they lay the fire, and go on with it after a break");
        check(Coal.After(full, true, false, false, true) == Coal.Next.Lay, "a hole in the earth gets closed while it burns");
        check(Coal.After(full, true, true, false, true) == Coal.Next.Wait, "and then nobody touches it");
        check(Coal.After(some, true, true, false, true) == (some.Any(n => n == 0) ? Coal.Next.Open : Coal.Next.Wait) && Coal.After(new[] { 32, 0, 32, 32 }, true, true, false, true) == Coal.Next.Open, "with one pile gone it never becomes charcoal, so they put it out");
        check(Coal.After(full, true, true, false, true, false) == Coal.Next.Open && Coal.After(full, null, false, false, false, false) == Coal.Next.Lay, "nor with a hole in the ground");
        check(Coal.After(none, null, true, true, true) == Coal.Next.Open && Coal.After(none, null, false, true, false) == Coal.Next.Open && Coal.After(none, null, false, false, true) == Coal.Next.Open, "until charcoal lies there, or only the earth is left");
    }
}
