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
        check(StationClear.Owned(Note("glass", "collect")) == null, "glass collect without drops owns no station");
        check(StationClear.Owned(Note("arborist", "fell")) == null, "arborist fell without drops owns no station");

        var logDrops = new[] { new Fallen(101, "game:log-placed-pine-ud", 4), new Fallen(101, "game:log-placed-pine-ud", 4), new Fallen(0, "", 0) };
        var glassDrops = new[] { new Fallen(201, "game:glass-plain", 2), new Fallen(202, "game:burnedbrick-fire", 6) };
        var arborWithDrops = Note("arborist", "collect") with { Drops = logDrops };
        var glassWithDrops = Note("glass", "collect") with { Drops = glassDrops };
        check(StationClear.Owned(Note("arborist", "fell") with { Drops = logDrops }) == new OwnedWork("tree", "drops", false), "arborist fell with drops owns ground drops");
        check(StationClear.Owned(arborWithDrops) == new OwnedWork("tree", "drops", false), "arborist collect with drops owns ground drops");
        var secondTreePlaces = new Dictionary<string, Site>(places) { ["next"] = new Site(512070, 3, 512014, 0) };
        var secondTreeNote = new OrderNote("arborist", "0123456789abcdef0123456789abcdef", "collect", secondTreePlaces, new Dictionary<string, int>()) { Drops = logDrops };
        check(StationClear.Owned(secondTreeNote) == new OwnedWork("next", "drops", false), "multi-tree arborist abort uses next tree site when present");
        check(StationClear.Owned(glassWithDrops) == new OwnedWork("bloomery", "drops", false), "glass collect with drops owns bloomery ground drops");
        check(StationClear.TrackedDrops(arborWithDrops).SequenceEqual(new[] { 101L }), "TrackedDrops deduplicates IDs and filters zero");
        check(StationClear.TrackedDrops(glassWithDrops).SequenceEqual(new[] { 201L, 202L }), "TrackedDrops keeps glass and firebrick entity IDs");
        check(StationClear.Deferred(new("tree", "drops", false), false), "unloaded ground drops defer cleanly instead of waiting to cool");

        check(StationClear.Owned(Note("cook", "cook", house: "house-1")) == null, "house work owns no trade station");
        check(StationClear.Owned(Note("cook", "cook", carries: new[] { new Parcel("game:firewood", 1, "firewood") })) == null, "side job owns no trade station");

        check(!StationClear.Deferred(new("firepit", "firepit", false), false), "active cook waits for short firepit cool-down");
        check(StationClear.Deferred(new("firepit", "firepit", false), true), "ended agreement defers hot firepit");
        check(StationClear.Deferred(new("pit", "pitkiln", true), false), "long-burning pitkiln defers cleanup");

        check(StationClear.ClayRefund(2, 0) == 2 && StationClear.ClayRefund(2, 1) == 1 && StationClear.ClayRefund(1, 2) == 0,
            "clay refund conserves total clay");

        var saved = StationClear.Save(new[] { new PendingClear("potter", "pitkiln", fire, 7, 2) });
        var loaded = StationClear.Load(saved);
        check(loaded.Length == 1 && loaded[0].Kind == "pitkiln" && loaded[0].At == fire && loaded[0].DropIds == null && StationClear.Save(Array.Empty<PendingClear>()) == null,
            "pending clears round-trip cleanly without DropIds");

        var savedDrops = StationClear.Save(new[] { new PendingClear("glass", "drops", fire, 0, 0, null, new[] { 201L, 202L }) });
        var loadedDrops = StationClear.Load(savedDrops);
        check(loadedDrops.Length == 1 && loadedDrops[0].Kind == "drops" && loadedDrops[0].DropIds != null &&
            loadedDrops[0].DropIds.SequenceEqual(new[] { 201L, 202L }),
            "pending drop clears round-trip DropIds cleanly");
    }
}
