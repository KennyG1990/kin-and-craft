using System;
using System.Linq;
using VillageSample;

static class CampStorageTests
{
    internal static void Run(Action<bool, string> check)
    {
        check(CampStorage.IsTimber("log-placed-pine-ud") && CampStorage.IsTimber("stick") && CampStorage.IsTimber("firewood") &&
            CampStorage.IsTimber("drygrass") && CampStorage.IsTimber("treeseed-pine"),
            "logs, sticks, firewood, dry grass, and tree seeds belong in timber storage");
        check(!CampStorage.IsTimber("soil-medium-none") && !CampStorage.IsTimber("stone-granite") &&
            !CampStorage.IsTimber("flint") && !CampStorage.IsTimber("gravel-granite"),
            "soil, gravel, flint, and stone are non-timber items");

        check(CampStorage.FreeFor(emptySlots: 6, isTimberStore: true, itemIsTimber: false) == 2 &&
            CampStorage.FreeFor(emptySlots: 4, isTimberStore: true, itemIsTimber: false) == 0 &&
            CampStorage.FreeFor(emptySlots: 4, isTimberStore: true, itemIsTimber: true) == 4 &&
            CampStorage.FreeFor(emptySlots: 4, isTimberStore: false, itemIsTimber: false) == 4,
            "timber stores always reserve 4 empty slots against non-timber deposits");

        check(!CampStorage.AcceptsNonTimber(emptySlots: 4, canMergeIntoExisting: false, isTimberStore: true) &&
            !CampStorage.AcceptsNonTimber(emptySlots: 3, canMergeIntoExisting: true, isTimberStore: true) &&
            CampStorage.AcceptsNonTimber(emptySlots: 4, canMergeIntoExisting: true, isTimberStore: true) &&
            CampStorage.AcceptsNonTimber(emptySlots: 5, canMergeIntoExisting: false, isTimberStore: true),
            "AcceptsNonTimber rejects deposits or merges that would leave fewer than 4 empty slots in an arborist store");
        check(CampStorage.AcceptsNonTimber(emptySlots: 1, canMergeIntoExisting: false, isTimberStore: false) &&
            CampStorage.AcceptsNonTimber(emptySlots: 0, canMergeIntoExisting: true, isTimberStore: false),
            "ordinary storehouse chests accept non-timber down to the last slot or merge");

        // #853. A chest of four slots: 60 logs in two of them, dirt in the third, and one is free.
        var slots = new (string, int)[] { ("log", 32), ("log", 28), ("dirt", 64), (null, 0) };
        int Stack(string code) => code == "log" ? 32 : 64;
        int Room(string code, int kept, params (string Code, int Count)[] coming) => CampStorage.Room(slots, code, Stack, coming.ToDictionary(c => c.Code, c => c.Count), kept);
        check(Room("log", 0) == 36 && Room("grass", 0) == 64 && Room("dirt", 0) == 64, "a chest takes what fits beside its own kind and into free slots");
        check(Room("log", 1) == 4 && Room("grass", 1) == 0, "one slot stays free for what comes first");
        check(Room("log", 0, ("grass", 10)) == 4 && Room("grass", 0, ("grass", 10)) == 54 && Room("grass", 0, ("log", 4)) == 64 && Room("grass", 0, ("log", 5)) == 0 &&
            Room("log", 0, ("grass", 65)) == 4, "what is on its way there counts, also when it takes no slot of its own");

        // #880. The part has a name with two halves. With one free slot left a village waited for ever for the cob that this slot was kept for.
        string[] raw = { "log-", "stick", "drygrass", "soil-" };
        bool For(string first, string code) => CampStorage.Serves(first, code, raw);
        check(new[] { "wall", "wall.base", "wall.corner", "wall.gable" }.All(w => For(w, "cob-none") && For(w, "planks-birch-ud") && For(w, "drygrass") && !For(w, "door-solid-birch") && !For(w, "bed-hay-head-north")),
            "what a wall is made of is for its base, its corners and its gable as well");
        check(For("earth", "soil-medium-none") && !For("earth", "drygrass") && !For("earth", "cob-none") && For(null, "torch-basic-lit-up"), "for the ground only earth will do, and with nothing missing anything may go in");

        // #856. A tree has to fit in. 152 logs, and more dry grass than anybody needs.
        string Shed(string needed, params (string Code, int Count)[] stacks)
        {
            var goes = CampStorage.Sheds(stacks, needed);
            return string.Join(" ", stacks.Where(s => goes(s.Code, s.Count)).Select(s => s.Code + ":" + s.Count));
        }
        var birch = Enumerable.Repeat(("log-placed-birch-ud", 16), 9).Append(("log-placed-birch-ud", 8)).ToArray();
        check(Shed(null, birch.Concat(new[] { ("drygrass", 64), ("drygrass", 64), ("stick", 1), ("drygrass", 8) }).ToArray()) == "drygrass:64 drygrass:64", "dry grass goes first, all but one stack");
        check(Shed(null, birch.Append(("drygrass", 64)).ToArray()) == "log-placed-birch-ud:16 log-placed-birch-ud:16 log-placed-birch-ud:16 log-placed-birch-ud:8", "then logs, and 96 of them stay");
        check(Shed("birch", birch) == "" && Shed("oak", birch) != "" && Shed(null, birch[..6]) == "", "the wood that a house waits for stays, and so does the last of any other");

        // Concurrent in-flight delivery reservation: 5 free slots minus 1 incoming leaves 4 -> must reject 2nd non-timber trip.
        check(!CampStorage.AcceptsNonTimber(emptySlots: 5 - 1, canMergeIntoExisting: false, isTimberStore: true),
            "concurrent incoming deliveries count against timber reserve");

        var heap = new Site(10, 3, 10, 0);
        var barn1 = new Site(20, 3, 20, 0);
        var barn2 = new Site(21, 3, 20, 0);
        var ordered = CampStorage.OrderPiles(new[] { barn1, barn2 }, heap, new[] { heap });
        check(ordered.SequenceEqual(new[] { barn1, barn2, heap }),
            "dedicated barn store chests come before the arborist heap once stores stand");
    }
}
