using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

// #703. When somebody goes to the gate of the pond, when they come home, and whether the pond bears it. Without the game.
static class NettingTests
{
    internal static void Run(Action<bool, string> check)
    {
        check(Netting.Is("kinandcraft:dipnet") && Netting.Is("game:bugnet-copper") && !Netting.Is("game:stick") && !Netting.Is(null), "a dip net and the net for insects both do");
        double gather = Enumerable.Range(0, 400).Select(i => i * .1).First(Tide.Gather), slack = Enumerable.Range(0, 400).Select(i => i * .1).First(h => !Tide.Gather(h) && !Tide.Gather(h + .5) && !Tide.Gather(h + 1));
        var rates = new PondRates();
        PondLife Full(double count) { var l = new PondLife { At = 100, Warmth = 18 }; l.Shoals.Add(new() { Kind = PondLifeTests.Kinds[0], Count = count, Mass = 1 }); return l; }
        check(Netting.Goes("farmer", new[] { "builder", "cook" }) && !Netting.Goes("builder", new[] { "arborist", "guard" }) && !Netting.Goes("arborist", new[] { "builder", "cook" }) && !Netting.Goes("guard", Array.Empty<string>()),
            "a builder and an arborist leave the fishing to others, and a guard never goes");
        check(Netting.Goes("arborist", new[] { "builder" }) && !Netting.Goes("builder", new[] { "arborist" }) && Netting.Goes("builder", new[] { "guard" }) && Netting.Goes("builder", Array.Empty<string>()),
            "in a camp without anybody else the arborist goes, or the builder");
        bool Goes(PondLife l, double h) => Netting.Worth(l.Hope(h, Netting.Soon, true, rates), l.Grown);
        check(Goes(Full(60), gather) && !Goes(Full(60), slack), "they set out when the tide runs, and not between the tides");
        check(!Goes(Full(Netting.Least), gather) && !Goes(new PondLife(), gather), "and never for the last fish of the pond");
        double before = Enumerable.Range(0, 400).Select(i => i * .1).First(h => !Tide.Gather(h) && Tide.Gather(h + .8));
        check(Goes(Full(60), before), "whoever sets out shortly before it comes in time for it");
        check(Full(60).Hope(slack, Netting.Soon, false, rates) >= Netting.Good, "without a tide they can go at any hour");
        check(Netting.Enough(Netting.Fish, 6, 20, .9, .9, 50) && Netting.Enough(0, Netting.Dips, 60, .9, .9, 50) && !Netting.Enough(1, 3, 10, .9, .9, 50), "they stop with enough fish, or after enough tries");
        check(!Netting.Enough(0, 0, 10, .1, .9, 50) && Netting.Enough(0, 0, Netting.Wait + 1, .1, .9, 50) && Netting.Enough(2, 5, 10, .1, .1, 50), "they wait for a tide that is close, but not for long, and go when it is over");

        // Two years with a village that goes at every tide of the day.
        var pond = new PondShape(675, 225, 3, 3, 13, 1); const double month = 9 * 24, year = 12 * month;
        foreach (var (what, mean, swing) in new[] { ("temperate", 10.0, 12.0), ("cold", 4.0, 14.0) })
        {
            var life = new PondLife { At = 0 }; var luck = new Random(3); int walks = 0, caught = 0, none = 0; double least = double.MaxValue; long turn = -1;
            for (double h = 0; h < 3 * year; h++)
            {
                double at = -Math.Cos(h / year * 2 * Math.PI), day = -Math.Cos((h / 24 - .12) * 2 * Math.PI), sun = Math.Sin((h % 24 - 6) / 12 * Math.PI);
                life.Step(pond, new(Tide.Flow(h, month), (float)(mean + swing * at + 4 * day), (float)(mean + swing * .45 * at), (float)Math.Max(0, sun)), PondLifeTests.Kinds, 1, rates);
                life.Clog = Math.Min(life.Clog, .4f);
                if (h < year || h % 24 is < 7 or > 17 || turn == Tide.Turn(h) || !Goes(life, h)) continue;
                turn = Tide.Turn(h);
                walks++; int got = 0, dips = 0; double now = h; float seconds = 0;
                while (!Netting.Enough(got, dips, seconds, life.Hope(now, 0, true, rates), life.Hope(now, Netting.Soon, true, rates), life.Grown) && seconds < 600)
                {
                    seconds += Netting.Each; now += Netting.Each / 120;
                    if (life.Hope(now, 0, true, rates) < Netting.Poor) continue;
                    dips++;
                    if (life.Harvest(now, true, luck.NextDouble(), rates, luck.NextDouble()) != null) got++;
                }
                caught += got; if (got == 0) none++; least = Math.Min(least, life.Grown);
            }
            check(walks > 20 && none < walks / 4 && least >= Netting.Least - 1, $"in a {what} sea {walks} walks in two years bring {caught} fish, {none} of them nothing, and at least {least:0.0} grown fish stay");
        }

        // What kind of work it is, also after it was saved.
        var places = new[] { "tools", "patch", "store" }.ToDictionary(p => p, _ => new Site(1, 2, 3, 0));
        var note = new OrderNote("farmer", Guid.NewGuid().ToString("N"), "fish", places, new()) { Carries = new[] { new Parcel("game:fish-raw", 5, "fish"), new Parcel(Netting.Net, 1, "dip net") }, Whose = Shelf.Pond };
        var again = OrderNote.Load(note.Save());
        check(again is { Fishes: true, Stalks: false, Mines: false, Catches: false } && again.Job.Procedure == "fishing" && again.Home(0, Netting.Net) == ("tools", -1) && again.Home(1, "game:fish-raw") == ("store", -1), "they know after a restart that they fish, and where net and fish belong");
        check(OrderNote.Load((note with { Carries = Array.Empty<Parcel>(), Stage = "deposit" }).Save()) != null, "also when they come home with nothing");
        check(Meat.Raw("fish-raw") && Meat.Over("fish-raw") == "fish-cooked" && Meat.Called("game:fish-raw", 7) == "7 pieces of raw fish" && Stew.Takes("fish-raw") && Meat.Worth("fish-raw") < Meat.Worth("redmeat-raw"), "fish goes into the pot or over the fire, and counts for less than meat");
        var net = Handwork.Plan(new[] { KeyValuePair.Create(Netting.Net, 1) }, new Dictionary<string, int> { ["stick"] = 4, ["cattailtops"] = 6 });
        string first = (net.Now ?? net.Little)?.Work.Makes;
        check(first != null && net.Raw.Count == 0, $"with sticks and reeds they make the net themselves, first {first}");
    }
}
