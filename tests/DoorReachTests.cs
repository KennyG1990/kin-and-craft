using System;
using VillageSample;

// #485. Ensures invalid door approach heights and out-of-range positions cannot trigger a door turn.
internal static class DoorReachTests
{
    internal static void Run(Action<bool, string> check)
    {
        var single = new[] { new Cell(512327, 118, 511446) };
        double actorX = 512324.52, actorY = 118, actorZ = 511440.58;
        check(!DoorReach.PointValid(float.NaN), "NaN ground height at door target is rejected");
        check(!DoorReach.Arrived(false, actorX, actorY, actorZ, 512327.5, double.NaN, 511445.5),
            "NaN target Y never counts as arrived at the door");
        check(!DoorReach.WithinDoorReach(actorX, actorY, actorZ, single),
            "actor ~6 blocks away cannot open or shut the door");

        var door = new[] { new Cell(10, 118, 20) };
        check(DoorReach.Arrived(false, 10.5, 118, 19.5, 10.5, 118, 19.5) &&
              DoorReach.WithinDoorReach(10.5, 118, 19.5, door),
            "actor standing at the door entry arrives and is within reach");
        check(!DoorReach.WithinDoorReach(10.5, 118, 17.9, door),
            "actor 2.6 blocks from door center is outside two-block reach");

        var wide = new[] { new Cell(10, 118, 20), new Cell(11, 118, 20) };
        check(DoorReach.WithinDoorReach(11.5, 118, 19.0, wide) &&
              !DoorReach.WithinDoorReach(11.5, 118, 17.5, wide),
            "multi-cell doorway reach checks distance to every cell in the span");

        check(!DoorReach.WithinDoorReach(10.5, 121, 19.5, door),
            "vertical separation beyond two blocks is outside door reach");
    }
}
