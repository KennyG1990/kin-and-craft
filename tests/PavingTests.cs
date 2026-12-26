using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

// #439. Which cells of a path get stones, and what somebody takes along for them.
static class PavingTests
{
    internal static void Run(Action<bool, string> check)
    {
        // A way from a door in the west to one in the east, with a branch to the south. Most people walk in the middle.
        var steps = new Dictionary<(int X, int Z), int>();
        for (int x = 0; x < 30; x++) steps[(x, 0)] = x is > 8 and < 22 ? 300 - Math.Abs(x - 15) : 90;
        for (int z = 1; z < 12; z++) steps[(15, z)] = z < 6 ? 30 : 12;
        var stone = new HashSet<(int X, int Z)>(); var closed = new HashSet<(int X, int Z)> { (4, 0) };
        (int X, int Z)? Next((int X, int Z)? from) => Paving.Next(steps, c => !stone.Contains(c) && !closed.Contains(c), stone.Contains, new[] { (0, 0), (29, 0) }, from);
        var first = Next(null);
        check(first is (0, 0) or (1, 0) or (28, 0) or (29, 0), $"a path begins at a front door ({first})");
        // Somebody goes on until nothing is left. Then the next one comes, and so on.
        int trips = 0, longest = 0;
        while (Next(null) is { } at && ++trips < 60)
        {
            bool joined = stone.Count == 0 || stone.Any(s => Math.Max(Math.Abs(s.X - at.X), Math.Abs(s.Z - at.Z)) == 1);
            (int X, int Z)? here = at; int laid = 0;
            for (; here is { } c && laid < Paving.Load; laid++)
            {
                if (!stone.Add(c)) { check(false, $"{c} twice"); return; }
                here = Next(c);
                if (here is { } to && Math.Max(Math.Abs(to.X - c.X), Math.Abs(to.Z - c.Z)) > 3) { check(false, $"from {c} to {to} is too far with stones in the arms"); return; }
            }
            longest = Math.Max(longest, laid);
            if (!joined && trips > 1 && !(at.X is 5 or 28 or 29 or 0 or 1 or 3)) { check(false, $"a new piece in the middle of nowhere at {at}"); return; }
        }
        check(stone.Count(s => s.Z == 0) == 29 && !stone.Contains((4, 0)) && stone.All(s => s.Z < 6), $"everything that is worn gets stones in {trips} trips, and nothing where nobody may dig or hardly anybody walks");
        check(Paving.Next(new Dictionary<(int, int), int> { [(0, 0)] = 45, [(1, 0)] = 25, [(2, 0)] = 25 }, c => c.X > 0, c => c.X == 0, new[] { (0, 0) }, (0, 0)) == (1, 0) && Paving.Next(new Dictionary<(int, int), int> { [(1, 0)] = 25 }, _ => true, _ => false, new[] { (0, 0) }) == null,
            "somebody who is there goes on where fewer walk, and nobody comes for that alone");
        check(Paving.Run(steps, c => c.Z == 0, _ => false, (8, 0)) == Paving.Load && Paving.Run(steps, c => c.X < 3 && c.Z == 0, _ => false, (0, 0)) == 3 && Paving.Run(steps, c => c == (15, 3), _ => false, (15, 3)) == 1,
            "they know beforehand how many cells they can lay from there");
        check(longest == Paving.Load && trips <= 8, $"nobody comes home with half of the stones on a long path ({trips} trips)");
        check(Next(null) == null && Paving.Next(new Dictionary<(int, int), int>(), _ => true, _ => true, Array.Empty<(int, int)>()) == null, "and then there is nothing left to do");

        var goods = Paving.Goods(new[] { ("stone-granite", 70), ("stone-chalk", 9), ("soil-medium-none", 20), ("flint", 30) }, 4);
        check(goods.SequenceEqual(new[] { ("stone-granite", 32), ("soil-medium-none", 8) }), "for eight cells 32 stones and 8 soil");
        goods = Paving.Goods(new[] { ("stone-granite", 23), ("stone-chalk", 23), ("soil-low-none", 3), ("soil-medium-none", 30) }, 4);
        check(goods.SequenceEqual(new[] { ("stone-chalk", 20), ("stone-granite", 8), ("soil-medium-none", 7) }), "of two kinds four each, because the recipe takes no mixture: " + string.Join(", ", goods));
        check(Paving.Goods(new[] { ("stone-granite", 31), ("soil-medium-none", 20) }, 4).Length == 0, "nobody walks for three cells, and sixteen stones stay there");
        check(Paving.Goods(new[] { ("stone-granite", 200) }, 4).Length == 0 && Paving.Goods(new[] { ("stone-granite", 200), ("soil-medium-none", 20) }, 2).Length == 0, "without soil or without a pocket for the earth nobody begins");
        check(Paving.Goods(Enumerable.Range(0, 9).Select(n => ("stone-" + n, 10)).Append(("soil-medium-none", 20)), 4) is { Length: 3 } two && two[0].Item2 == 8 && two[^1].Item2 == 4, "no more kinds than there are pockets");
    }
}
