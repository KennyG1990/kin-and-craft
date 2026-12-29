using VillageSample;

internal static class StationClearTests
{
    internal static void Run(Action<bool, string> check)
    {
        var fire = new Site(512074, 3, 512014, 0);
        var places = new Dictionary<string, Site> { ["firepit"] = fire, ["supply"] = fire, ["store"] = fire, ["fire"] = fire, ["mold"] = fire, ["forge"] = fire, ["anvil"] = fire, ["oven"] = fire, ["bench"] = fire, ["pit"] = fire, ["bloomery"] = fire };
        OrderNote Note(string duty, string stage, int part = 0, string house = null, Parcel[] carries = null) =>
            new(duty, "0123456789abcdef0123456789abcdef", stage, places, new Dictionary<string, int> { ["part"] = part, ["clay"] = 2, ["recipe"] = 7 })
            { House = house, Carries = carries };

        check(StationClear.Owned(null) == null, "null note owns no station");
        check(StationClear.Owned(Note("cook", "load")) == null, "cook load has not filled firepit yet");
        check(StationClear.Owned(Note("cook", "cook")) == new OwnedWork("firepit", "firepit", false), "cook owns firepit during cook");
        check(StationClear.Owned(Note("cook", "deposit")) == null, "cook deposit owns no station");

        check(StationClear.Owned(Note("baker", "preheat")) == null, "baker preheat has empty oven");
        check(StationClear.Owned(Note("baker", "wait_heat")) == new OwnedWork("oven", "oven", false), "baker wait_heat owns oven");
        check(StationClear.Owned(Note("baker", "load_dough")) == new OwnedWork("oven", "oven", false), "baker load_dough owns oven");
        check(StationClear.Owned(Note("baker", "bake")) == new OwnedWork("oven", "oven", false), "baker bake owns oven");

        check(StationClear.Owned(Note("smith", "smelt", part: 0)) == null, "smith smelt part 0 has not loaded firepit");
        check(StationClear.Owned(Note("smith", "smelt", part: 1)) == new OwnedWork("fire", "firepit", false), "smith smelt part 1 owns firepit");
        check(StationClear.Owned(Note("smith", "cast", part: 1)) == new OwnedWork("mold", "mold", false), "smith cast part 1 owns mold");
        check(StationClear.Owned(Note("smith", "heat", part: 1)) == new OwnedWork("forge", "forge", false), "smith heat part 1 owns forge");
        check(StationClear.Owned(Note("smith", "shape", part: 1)) == new OwnedWork("anvil", "anvil", false), "smith shape part 1 owns anvil");

        check(StationClear.Owned(Note("potter", "form")) == new OwnedWork("bench", "clayform", false), "potter form owns bench");
        check(StationClear.Owned(Note("potter", "fire")) == new OwnedWork("pit", "pitkiln", true), "potter fire owns long-burning pitkiln");
        check(StationClear.Owned(Note("potter", "retrieve")) == new OwnedWork("pit", "pitkiln", true), "potter retrieve owns pitkiln");

        check(StationClear.Owned(Note("glass", "fire")) == new OwnedWork("bloomery", "bloomery", true), "glass fire owns long-burning bloomery");
        check(StationClear.Owned(Note("glass", "break_bloomery")) == new OwnedWork("bloomery", "bloomery", true), "glass break_bloomery owns bloomery");
        check(StationClear.Owned(Note("glass", "collect")) == null, "glass collect already broke bloomery");

        check(StationClear.Owned(Note("arborist", "fell")) == null, "arborist owns no station");
        check(StationClear.Owned(Note("cook", "cook", house: "house-1")) == null, "house work owns no trade station");
        check(StationClear.Owned(Note("cook", "cook", carries: new[] { new Parcel("game:firewood", 1, "firewood") })) == null, "side job owns no trade station");

        check(!StationClear.Deferred(new("firepit", "firepit", false), false), "active cook waits for short firepit cool-down");
        check(StationClear.Deferred(new("firepit", "firepit", false), true), "ended agreement defers hot firepit");
        check(StationClear.Deferred(new("pit", "pitkiln", true), false), "long-burning pitkiln defers cleanup");

        check(StationClear.ClayRefund(2, 0) == 2 && StationClear.ClayRefund(2, 1) == 1 && StationClear.ClayRefund(1, 2) == 0,
            "clay refund conserves total clay");

        var saved = StationClear.Save(new[] { new PendingClear("potter", "pitkiln", fire, 7, 2) });
        var loaded = StationClear.Load(saved);
        check(loaded.Length == 1 && loaded[0].Kind == "pitkiln" && loaded[0].At == fire && StationClear.Save(Array.Empty<PendingClear>()) == null,
            "pending clears round-trip cleanly");
    }
}
