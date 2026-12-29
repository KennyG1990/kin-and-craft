using System;
using System.Linq;
using VillageSample;

// #203, #477. What somebody hunts, what becomes of the meat, and what they need for it.
static class MeatTests
{
    internal static void Run(Action<bool, string> check)
    {
        check(new[] { "deer-fallow-adult-male", "hare-european-adult-female", "sheep-bighorn-adult-female", "chicken-rooster", "gazelle-adult-male" }.All(Meat.Game), "they hunt deer, hares, sheep, chickens and gazelles");
        check(!new[] { "wolf-eurasian-adult-male", "bear-brown-adult-male", "hare-european-baby-male", "drifter-normal", "tamewolf-adult-male", "fox-red-adult-male" }.Any(Meat.Game), "and no wolves, bears, monsters or young ones");
        var deer = new[] { "deer-fallow-adult-male", "deer-fallow-adult-female", "deer-fallow-adult-female" };
        check(!Meat.Spared(deer[0], deer) && Meat.Spared(deer[0], deer.Take(2)) && Meat.Spared(deer[0], new[] { deer[0], "deer-red-adult-female", "hare-european-adult-male" }), "the last two of a kind stay");
        check(!Meat.Spared("hare-european-adult-male", new[] { "hare-european-adult-male", "hare-european-adult-female" }) && Meat.Spared("chicken-hen", new[] { "chicken-hen" }), "and the last one of the small ones");
        check(Meat.Raw("redmeat-raw") && Meat.Raw("poultry-raw") && !Meat.Raw("redmeat-cooked") && !Meat.Raw("redmeat-vintage") && !Meat.Raw("fish-raw-x") && !Meat.Raw(null) && Meat.Over("bushmeat-raw") == "bushmeat-cooked" && Meat.Roasted("bushmeat-cooked"),
            "raw meat gets roasted, and nothing else");
        check(Meat.Wood(6, 24) == 9 && Meat.Wood(1, 24) == 3 && Meat.Wood(6, 0) > 0, "nine logs of firewood roast six pieces");
        check(Meat.Pieces(8, 24) == 5 && Meat.Pieces(0, 24) == 0 && Enumerable.Range(1, 6).All(n => Meat.Pieces(Meat.Wood(n, 24), 24) >= n), "and with less wood they roast fewer at one time");
        check(Meat.Called("game:redmeat-raw", 8) == "8 pieces of raw meat" && Meat.Called("game:poultry-cooked", 1) == "1 piece of roasted poultry" && Meat.Called("game:hide-raw-large", 2) == "2 large hides" &&
            Meat.Called("game:fat", 1) == "1 lump of fat" && Meat.Called("game:stick", 2) == null && Meat.Called(null, 1) == null && new Parcel("game:redmeat-raw", 7, "raw meat").ToString() == "7 pieces of raw meat", "they say what they carry in plain words");
        // #482, #483
        check(Pottery.Of(Pottery.Pot) == "claypot-blue" && Pottery.Of(Trade.All["potter"]) == "bowl-blue" && Pottery.Pot.Goods[0].Count == 4 && Pottery.Pot.Goods.Length == Trade.All["potter"].Goods.Length, "a pot is made like a bowl, with more clay");
        check(Pottery.Clay(161) == 4 && Pottery.Clay(64) == 1 && Pottery.Clay(65) == 1 && Pottery.Clay(90) == 2 && Pottery.Clay(10) == 1, "how much clay something takes that the game forms out of small pieces");
        check(Stew.Pot("claypot-blue-fired") && !Stew.Pot("claypot-blue-raw") && Stew.Full("claypot-blue-cooked") && Stew.Bowl("bowl-blue-fired") && Stew.Meal("bowl-red-meal") && !Stew.Bowl(null) && !Stew.Pot("dirtyclaypot-blue-empty"), "which vessels are which");
        check(Stew.Takes("redmeat-raw") && Stew.Takes("poultry-raw") && !Stew.Takes("bushmeat-raw") && !Stew.Takes("redmeat-cooked") && !Stew.Takes(null), "what the game takes for a stew");
        check(Stew.Servings(5, 12) == 3 && Stew.Servings(5, 4) == 2 && Stew.Servings(1, 12) == 1 && Stew.Servings(12, 40) == 6 && Stew.Servings(5, 1) == 0, "as many servings as they eat on two evenings, as far as the meat goes");
        // #620. Porridge of grain.
        check(Stew.Takes("grain-spelt") && Stew.Grain("grain-flax") && !Stew.Grain("flour-spelt") && !Stew.Grain(null) && Stew.Cooks("porridge") && Stew.Cooks("meatystew") && !Stew.Cooks(null), "grain goes into the pot, too");
        check(Stew.Servings(5, 100, Stew.Mash) == 5 && Stew.Servings(12, 100, Stew.Mash) == 6 && Stew.Servings(5, 4, Stew.Mash) == 2 && Stew.Servings(5, 1, Stew.Mash) == 0, "a pot of it for two evenings, as far as the grain goes");
        check(Stew.Enough(5, 5) && Stew.Enough(5, 2) && !Stew.Enough(5, 1) && !Stew.Enough(5, 0) && Stew.Enough(12, 6) && Stew.Enough(5, 3, Stew.Mash/2) && !Stew.Enough(12, 5, Stew.Mash/2), "nobody lights a fire for a porridge that feeds two of five");
        check(Stew.Wood(3, false, 24) * 24 >= 60 + 60 && Stew.Wood(6, true, 24) * 24 >= 160 + 60 && Stew.Wood(1, false, 24) <= 5, "enough firewood until it is done");
        check(Stew.Portions(3, 840) == 10 && Stew.Portions(0, 840) == 0 && Stew.Portions(1, 0) == 0 && Stew.Portions(.2, 840) == 0 && Stew.Portions(.25, 840) == 1, "how many eat from a pot");
        double left = 3; int fed = 0;
        for (; fed < 99 && Stew.Portions(left, 840) > 0; fed++) left -= Stew.Share(left, 840, 40);
        check(left == 0 && fed is >= 14 and <= 18, $"in the end the pot is empty, after {fed} people");
        var dice = new Random(4); int stuck = 0, most = 0;
        for (int pot = 0; pot < 2000; pot++)
        {
            double each = pot % 2 == 0 ? 840 : 980, rest = 1 + pot % 6;
            for (int n = 0; n < 99 && Stew.Portions(rest, each) > 0; n++) { double takes = Stew.Share(rest, each, dice.Next(0, 95)); if (takes > rest || takes <= 0) stuck++; most = Math.Max(most, (int)(takes * 100)); rest -= takes; }
            if (rest != 0) stuck++;
        }
        check(stuck == 0 && most <= 125, $"of 2,000 pots none keeps a rest that nobody gets, and nobody takes more than {most} hundredths of a serving");
        check(Meat.Called("game:claypot-blue-cooked", 1) == "a pot of food" && Meat.Called("game:bowl-blue-meal", 1) == "a bowl of food" && Meat.Called("game:claypot-blue-fired", 1) == null, "what they call it");
        check(Meat.Lacks(2400, 5) == 1000 && Meat.Lacks(2400, 9) < 0, "meat that still has to be roasted counts, so nobody hunts for more");
        // The spear: a stone struck into shape, and a stick.
        var have = new System.Collections.Generic.Dictionary<string, int> { ["flint"] = 2, ["stick"] = 3 };
        var want = new[] { System.Collections.Generic.KeyValuePair.Create("spear-generic-flint", 1) };
        var first = Handwork.Plan(want, have);
        have["spearhead-flint"] = 1;
        var then = Handwork.Plan(want, have);
        check((first.Now ?? first.Little)?.Work is { Makes: "spearhead-flint", Knaps: true } && first.Raw.Count == 0 && (then.Now ?? then.Little)?.Work.Makes == "spear-generic-flint", "first the head of flint, and then the spear");
        check(Handwork.Plan(want, new System.Collections.Generic.Dictionary<string, int>()).Raw.Keys.ToHashSet().SetEquals(new[] { "flint", "stick" }), "without flint and a stick nobody can make one");
        // The note about a hunt says what kind of work it is, also after it was saved.
        var places = new[] { "tools", "patch", "store" }.ToDictionary(p => p, _ => new Site(1, 2, 3, 0));
        var note = new OrderNote("cook", Guid.NewGuid().ToString("N"), "hunt", places, new()) { Carries = new[] { new Parcel("game:deer-fallow-adult-male", 1, "deer"), new Parcel("game:spear-generic-flint", 1, "spear") }, Whose = Shelf.Game };
        var again = OrderNote.Load(note.Save());
        check(again is { Stalks: true, Mines: false, Catches: false } && again.Job.Procedure == "hunting" && again.Home(0, "game:spear-generic-flint") == ("tools", -1) && again.Home(1, "game:redmeat-raw") == ("store", -1), "they know after a restart that they were hunting, and where spear and meat belong");
        check(OrderNote.Load((note with { Carries = Array.Empty<Parcel>(), Stage = "deposit" }).Save()) != null, "also when they come home with nothing");
        // #205. The same for an animal out of the pen. It is done with a knife.
        var cut = OrderNote.Load((note with { Duty = "butcher", Carries = new[] { new Parcel("game:sheep-bighorn-adult-male", 1, "sheep"), new Parcel("game:knife-generic-copper", 1, "knife") }, Whose = Shelf.Stock }).Save());
        check(cut is { Stalks: true, Slaughters: true, Mines: false, Catches: false } && !again.Slaughters && cut.Job.Procedure == "slaughtering" && cut.Home(0, "game:knife-generic-copper") == ("tools", -1) && cut.Home(1, "game:fat") == ("store", -1), "and that they were slaughtering, with a knife");
    }
}
