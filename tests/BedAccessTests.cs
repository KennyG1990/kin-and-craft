using VillageSample;

// #180. Villagers can reach and leave a bed even when only its foot is clear.
static class BedAccessTests
{
    internal static void Run(Action<bool, string> check)
    {
        // Three beds in a row against a north wall (z = -1 is wall; heads at z = 0; feet at z = 1; beds at x = 0, 1, 2).
        // Middle bed (x = 1) has wall at north, beds at east and west, and ONLY clear floor beside its foot at (1, 0, 2).
        Cell middleHead = new(1, 0, 0), middleFoot = new(1, 0, 1);
        var blocked = new HashSet<Cell>
        {
            new(0, 0, -1), new(1, 0, -1), new(2, 0, -1), // north wall behind heads
            new(0, 0, 0), new(0, 0, 1),                  // west bed
            middleHead, middleFoot,                       // middle bed
            new(2, 0, 0), new(2, 0, 1),                  // east bed
        };
        bool Clear(Cell c) => !blocked.Contains(c);

        var sides = BedAccess.Sides(middleHead, middleFoot, Clear);
        check(sides.SequenceEqual(new[] { new Cell(1, 0, 2) }),
            "middle bed against wall with neighbours is reachable only at its foot");

        check(BedAccess.Beside(new(1, 0, 2), middleHead, middleFoot) &&
              BedAccess.Beside(new(0, 0, 0), middleHead, middleFoot) &&
              !BedAccess.Beside(new(2, 0, 2), middleHead, middleFoot) &&
              !BedAccess.Beside(new(1, 0, 3), middleHead, middleFoot) &&
              !BedAccess.Beside(middleHead, middleHead, middleFoot) &&
              !BedAccess.Beside(middleFoot, middleHead, middleFoot),
            "Beside accepts foot/head perimeter geometry and rejects head/foot/diagonal/far cells");

        // Waking up on the bed head or adjacent bed steps onto the clear foot-adjacent block, not into wall or bed.
        check(BedAccess.WakeSpot(middleHead, middleHead, middleFoot, Clear) == new Cell(1, 0, 2) &&
              BedAccess.WakeSpot(new(0, 0, 0), middleHead, middleFoot, Clear) == new Cell(1, 0, 2) &&
              BedAccess.WakeSpot(new(1, 0, -1), middleHead, middleFoot, Clear) == new Cell(1, 0, 2),
            "waking from a foot-only bed places villager at clear cell beside foot");

        // Completely boxed-in bed has no valid sides or wake spot.
        check(BedAccess.Sides(middleHead, middleFoot, _ => false).Length == 0 &&
              BedAccess.WakeSpot(middleHead, middleHead, middleFoot, _ => false) == null,
            "completely blocked bed reports no usable side or wake spot");

        // Open bed exposes all 6 perimeter cells (3 around head, 3 around foot) and preserves valid beside spot.
        Cell openHead = new(10, 0, 10), openFoot = new(10, 0, 11);
        bool OpenClear(Cell c) => c != openHead && c != openFoot;
        var openSides = BedAccess.Sides(openHead, openFoot, OpenClear);
        check(openSides.Length == 6 &&
              !openSides.Contains(openHead) && !openSides.Contains(openFoot) &&
              BedAccess.WakeSpot(new(9, 0, 10), openHead, openFoot, OpenClear) == new Cell(9, 0, 10),
            "open bed exposes all six perimeter cells and keeps a clear standing spot");
    }
}
