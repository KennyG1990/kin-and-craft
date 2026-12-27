using System;
using System.Linq;
using VillageSample;

// #622. What a baker makes bread from, and how many loaves go into the oven at one time.
static class BreadTests
{
    internal static void Run(Action<bool, string> check)
    {
        check(new[] { "spelt", "rye", "flax", "rice", "cassava", "amaranth", "sunflower" }.All(g => Bread.Flour("flour-" + g) && Bread.Flour("game:flour-" + g) && Bread.Kind("dough-" + g) == g && Bread.Kind($"game:bread-{g}-perfect") == g),
            "they bake with every grain that the game has bread for");
        check(!new[] { null, "", "flour", "flour-bone", "flour-spelt-x", "grain-spelt", "bread-spelt", "bread-moss-perfect", "mymod:flour-spelt", "powder-flint" }.Any(c => Bread.Kind(c) != null), "and with nothing else");
        check(!Bread.Flour("dough-spelt") && !Bread.Flour("bread-spelt-perfect") && !Bread.Raw("flour-rye"), "dough is no flour, and flour no dough");
        check(Bread.Raw("game:dough-rye") && Bread.Raw("bread-rye-partbaked") && !Bread.Raw("bread-rye-perfect") && !Bread.Raw("bread-rye-charred"), "it stays in the oven until it is done");
        check(Bread.Done("game:bread-flax-perfect") && !Bread.Done("bread-flax-charred") && Bread.Burnt("bread-flax-charred") && !Bread.Burnt("bread-flax-perfect"), "done is not burnt");
        check(Bread.Loaves(20, 1000, 4) == 4 && Bread.Loaves(20, 1000, 9) == 4, "no more than four fit into the oven");
        check(Bread.Loaves(3, 1000, 4) == 3 && Bread.Loaves(20, 250, 4) == 2 && Bread.Loaves(20, 1000, 1) == 1, "and no more than there is flour and water for, or than somebody asked for");
        check(Bread.Loaves(1, 100, 0) == 1, "nobody lights the oven for nothing");
    }
}
