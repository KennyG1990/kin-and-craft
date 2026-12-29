using VillageSample;

internal static class ToolRefreshTests
{
    internal static void Run(Action<bool, string> check)
    {
        var fire = new ToolSlot("game:firestarter", 1, 8);
        var worn = new ToolSlot("game:firestarter", 1, 5);
        var spent = new ToolSlot("game:firestarter", 1, 1);
        var wood = new ToolSlot("game:firewood", 4, 0);

        check(ToolRefresh.Pick(new[] { wood, fire }, new[] { 0, 1 }, 1, "game:firestarter", 2) == (1, 8),
            "unchanged firestarter slot and durability kept");
        check(ToolRefresh.Pick(new[] { wood, worn }, new[] { 0, 1 }, 1, "game:firestarter", 2) == (1, 5),
            "shared firestarter worn in same slot refreshes durability");
        check(ToolRefresh.Pick(new[] { wood, default, default, worn }, new[] { 0, 1 }, 1, "game:firestarter", 2) == (3, 5),
            "shared firestarter moved to another slot updates slot and durability");
        check(ToolRefresh.Pick(new[] { wood, worn }, new[] { 0, 1 }, 1, "game:firestarter", 2) is var same &&
            same == (1, 5) &&
            ToolRefresh.Pick(new[] { fire, worn }, new[] { 0, 1 }, 1, "game:firestarter", 2) == (1, 5),
            "keeps own slot when multiple tools fit");
        check(ToolRefresh.Pick(new[] { worn, fire }, new[] { 0, 1 }, 1, "game:firestarter", 2) is { Slot: 1 } &&
            ToolRefresh.Pick(new[] { wood, spent }, new[] { 0, 1 }, 1, "game:firestarter", 2) == null,
            "rejects firestarter worn below minimum durability");
        check(ToolRefresh.Pick(new[] { wood, spent, fire }, new[] { 0, 1 }, 1, "game:firestarter", 2) == (2, 8),
            "skips nearly spent firestarter and picks usable one in another slot");
        check(ToolRefresh.Pick(new[] { wood, fire }, new[] { 1, 0 }, 1, "game:firestarter", 2) == null,
            "never steals a slot reserved for another good");

        // #776 Core follow-up: chest slot-bounds and 8-slot reed-chest remap safety.
        check(ToolRefresh.SlotIndex(new[] { 3, 12 }, 0, 8) == 3, "valid slot index within 8-slot reed chest");
        check(ToolRefresh.SlotIndex(new[] { 3, 12 }, 1, 8) == -1, "16-slot index out of range on 8-slot reed chest");
        check(ToolRefresh.SlotIndex(new[] { -1, 2 }, 0, 8) == -1, "negative slot index rejected");
        check(ToolRefresh.SlotIndex(null, 0, 8) == -1 && ToolRefresh.SlotIndex(new[] { 0 }, 2, 8) == -1,
            "null array or out-of-range good rejected");

        bool[] halfFull = { false, false, true, false, true, false, false, false };
        check(ToolRefresh.FreeSlot(new[] { 2, 4 }, 0, halfFull) == -1,
            "in-range empty slot keeps original slot");
        check(ToolRefresh.FreeSlot(new[] { 0, 2 }, 0, halfFull) == 4,
            "occupied slot remaps to first unreserved empty slot");
        check(ToolRefresh.FreeSlot(new[] { 12, 2 }, 0, halfFull) == 4,
            "out-of-range 16-slot index on 8-slot reed chest safely remaps to free unreserved slot");
        check(ToolRefresh.FreeSlot(new[] { 12, 2 }, 0, Enumerable.Repeat(false, 8).ToArray()) == -1,
            "out-of-range slot returns -1 cleanly when all 8 slots are full");
    }
}
