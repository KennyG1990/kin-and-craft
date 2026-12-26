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
    }
}
