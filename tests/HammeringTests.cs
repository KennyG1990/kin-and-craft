using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

// #429. From the ingot on the anvil to the shape, blow by blow. The trial smithy asks the anvil of the game for the same.
static class HammeringTests
{
    internal static void Run(Action<bool, string> check)
    {
        byte[,,] Ingot()
        {
            var metal = new byte[16, 6, 16];
            for (int x = 0; x < 7; x++) for (int y = 0; y < 2; y++) for (int z = 0; z < 3; z++) metal[4 + x, y, 6 + z] = 1;
            return metal;
        }
        bool[,,] Shape(params string[][] layers)
        {
            var shape = new bool[16, 6, 16];
            for (int y = 0; y < layers.Length; y++)
                for (int z = 0; z < layers[y].Length; z++)
                    for (int x = 0; x < layers[y][z].Length; x++)
                        if (layers[y][z][x] == '#') shape[(16 - layers[y][z].Length) / 2 + x, y, (16 - layers[y].Length) / 2 + z] = true;
            return shape;
        }
        void Forged(string name, bool[,,] shape, int most)
        {
            var metal = Ingot(); var blows = Hammering.Plan(metal, shape);
            check(blows != null && metal.Cast<byte>().SequenceEqual(Ingot().Cast<byte>()), $"{name}: there is a way, and thinking of it moves nothing");
            int pieces = 42;
            foreach (var b in blows)
            {
                check(Hammering.Hit(metal, b), $"{name}: {b} moves something");
                if (b.Splits) pieces--;
                check(metal.Cast<byte>().Count(v => v == 1) == pieces, $"{name}: no metal comes or goes at {b}");
            }
            check(shape.Cast<bool>().SequenceEqual(metal.Cast<byte>().Select(v => v == 1)), $"{name}: that is the shape");
            check(blows.Count <= most, $"{name}: {blows.Count} blows");
            // Whoever had to leave in the middle goes on from what lies there.
            var half = Ingot();
            foreach (var b in blows.Take(blows.Count / 2)) Hammering.Hit(half, b);
            check(Hammering.Plan(half, shape) is { } rest && rest.Count <= blows.Count, $"{name}: they can go on in the middle");
        }
        Forged("hammer", Shape(new[] { "#####", "#####", "#####", "#####" }, new[] { "#####", "#####", "#####", "#####" }), Forging.All[0].Uses);
        Forged("axe", Shape(new[] { "#####____", "#########", "#########", "#########", "#####____" }), Forging.Of("axe-felling-copper").Uses);
        Forged("pickaxe", Shape(new[] { "_____####_____", "__##########__", "#####____#####" }), Forging.Of("pickaxe-copper").Uses);
        Forged("saw", Shape(new[] { "###############", "#_#_#_#_#_#_#__" }), Forging.Of("saw-copper").Uses);
        // What sticks out needs metal below it until the end.
        Forged("something that sticks out", Shape(new[] { "###", "###" }, new[] { "#####", "#####" }), 60);
        check(Hammering.Plan(Ingot(), Shape(new[] { "#########", "#########", "#########", "#########", "#########" })) == null, "nobody makes 45 pieces out of 42");
        check(Hammering.Plan(Ingot(), Shape(new[] { "#######", "#######", "#######" }, new[] { "#######", "#######", "#######" }))?.Count == 0, "an ingot is an ingot already");

        // Which tool comes next.
        Forging Next(params (string Code, int Left)[] all) => Forging.Next(c => all.Where(t => t.Code == c).Select(t => t.Left).DefaultIfEmpty(0).Max());
        check(Next().Tool == "hammer-copper", "without a hammer there is no other tool");
        check(Next(("hammer-copper", 500)).Tool == "axe-felling-copper", "then an axe");
        check(Next(("hammer-copper", 500), ("axe-felling-copper", 3), ("saw-copper", 200), ("pickaxe-copper", 200)).Tool == "axe-felling-copper", "a worn-out one counts as gone");
        check(Next(("hammer-copper", 100), ("axe-felling-copper", 200), ("saw-copper", 200), ("pickaxe-copper", 200)).Tool == "hammer-copper", "a new hammer while the old one can still make it");
        check(Next(("hammer-copper", 500), ("axe-felling-copper", 200), ("saw-copper", 200), ("pickaxe-copper", 200)) == null, "and nothing when all of them are there");
        var axe = Forging.Of("axe-felling-copper").From(Trade.All["smith"]);
        check(axe.Makes.SequenceEqual(new[] { "axe-felling-copper" }) && axe.Goods.Length == Trade.All["smith"].Goods.Length && axe.Goods.Single(g => g.Code == "hammer-copper").Uses >= 40, "an axe takes the same goods, and a hammer that lasts for it");
    }
}
