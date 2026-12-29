using VillageSample;

internal static class DoorSpanTests
{
    internal static void Run(Action<bool, string> check)
    {
        foreach (var good in new[] { "door-solid-oak", "door-sleek-windowed-pine", "door-1x3gate-oak", "door-2x2gate-oak", "door-2x3gate-birch", "door-2x4gate-redwood" })
            check(DoorSpan.AllowedDoorPath(good), "allows wooden door or gate " + good);
        foreach (var bad in new[] { null, "", "door-crude", "door-ruined-rough1", "door-ruined-windowed2", "door-metal-iron", "door-kiln", "pumpdoor1" })
            check(!DoorSpan.AllowedDoorPath(bad), "rejects non-village door " + (bad ?? "null"));

        var left = new Site(512063, 3, 512019, 0);
        var right = new Site(512064, 3, 512019, 0);
        check(DoorSpan.CanonicalAnchor(new[] { right, left }) == left &&
              DoorSpan.CanonicalAnchor(new[] { left, right }) == left &&
              DoorSpan.CanonicalAnchor(new[] { right }) == right,
            "canonical anchor matches regardless of half order");

        var span = DoorSpan.BottomSpan(new[]
        {
            new Cell(10, 3, 20), new Cell(10, 4, 20), new Cell(10, 5, 20),
            new Cell(11, 3, 20), new Cell(11, 4, 20), new Cell(11, 5, 20),
            new Cell(10, 3, 20)
        }, 3);
        check(span.SequenceEqual(new[] { new Cell(10, 3, 20), new Cell(11, 3, 20) }),
            "bottom span keeps unique base cells in order");

        // #670: Single-door centered step-back across all four cardinal axes (+Z, -Z, +X, -X) and slab height preservation.
        const double halfW = 0.3;
        var single = new[] { new Cell(10, 3, 20) };
        var sbPlusZ = DoorSpan.StepBackTarget(10.5, 19.8, halfW, true, 1, single[0], single, new Cell(10, 3, 19),
            c => c == new Cell(10, 3, 19) ? 3.5 : null);
        check(sbPlusZ is { } pZ && Math.Abs(pZ.X - 10.5) < 1e-6 && Math.Abs(pZ.Y - 3.5) < 1e-6 && Math.Abs(pZ.Z - 19.4) < 1e-6,
            "#670 single door +Z step-back preserves slab height and moves before to 1.1");

        var sbMinusZ = DoorSpan.StepBackTarget(10.5, 21.2, halfW, true, -1, single[0], single, new Cell(10, 3, 21),
            c => c == new Cell(10, 3, 21) ? 3.0 : null);
        check(sbMinusZ is { } mZ && Math.Abs(mZ.X - 10.5) < 1e-6 && Math.Abs(mZ.Y - 3.0) < 1e-6 && Math.Abs(mZ.Z - 21.6) < 1e-6,
            "#670 single door -Z step-back targets 21.6");

        var sbPlusX = DoorSpan.StepBackTarget(9.8, 20.5, halfW, false, 1, single[0], single, new Cell(9, 3, 20),
            c => c == new Cell(9, 3, 20) ? 3.0 : null);
        check(sbPlusX is { } pX && Math.Abs(pX.X - 9.4) < 1e-6 && Math.Abs(pX.Y - 3.0) < 1e-6 && Math.Abs(pX.Z - 20.5) < 1e-6,
            "#670 single door +X step-back targets 9.4");

        var sbMinusX = DoorSpan.StepBackTarget(11.2, 20.5, halfW, false, -1, single[0], single, new Cell(11, 3, 20),
            c => c == new Cell(11, 3, 20) ? 3.0 : null);
        check(sbMinusX is { } mX && Math.Abs(mX.X - 11.6) < 1e-6 && Math.Abs(mX.Y - 3.0) < 1e-6 && Math.Abs(mX.Z - 20.5) < 1e-6,
            "#670 single door -X step-back targets 11.6");

        // #670: Multi-block 2-wide door/gate measures against second leaf (11,3,20) even when fallbackAt is (10,3,20).
        var sbWideLeaf2 = DoorSpan.StepBackTarget(11.4, 19.8, halfW, true, 1, new Cell(10, 3, 20), span, new Cell(10, 3, 19),
            c => c == new Cell(11, 3, 19) ? 3.0 : null);
        check(sbWideLeaf2 is { } w2 && Math.Abs(w2.X - 11.4) < 1e-6 && Math.Abs(w2.Y - 3.0) < 1e-6 && Math.Abs(w2.Z - 19.4) < 1e-6,
            "#670 steps back from second leaf of 2-wide gate");

        // #670: Lateral jamb counterexample (0.5 < beside <= 0.5 + halfWidth, e.g. posX = 11.15 beside single door 10).
        var sbJambBlockedFallsCenter = DoorSpan.StepBackTarget(11.15, 19.8, halfW, true, 1, single[0], single, new Cell(10, 3, 19),
            c => c == new Cell(10, 3, 19) ? 3.0 : null);
        check(sbJambBlockedFallsCenter is { } jfc && Math.Abs(jfc.X - 10.75) < 1e-6 && Math.Abs(jfc.Y - 3.0) < 1e-6 && Math.Abs(jfc.Z - 19.4) < 1e-6,
            "#670 blocked adjacent lateral column falls back to clamped doorway-front column");

        var sbBothBlocked = DoorSpan.StepBackTarget(11.15, 19.8, halfW, true, 1, single[0], single, new Cell(10, 3, 19),
            _ => null);
        check(sbBothBlocked == null, "#670 returns null when both lateral and center retreat columns are unsafe");

        var sbJambSafe = DoorSpan.StepBackTarget(11.15, 19.8, halfW, true, 1, single[0], single, new Cell(10, 3, 19),
            c => c == new Cell(11, 3, 19) ? 3.0 : null);
        check(sbJambSafe is { } js && Math.Abs(js.X - 11.15) < 1e-6 && Math.Abs(js.Y - 3.0) < 1e-6 && Math.Abs(js.Z - 19.4) < 1e-6,
            "#670 walkable permitted adjacent lateral column preserves straight step-back X");

        // #670: Corner, far, past-center, and invalid-way guards.
        check(DoorSpan.StepBackTarget(11.35, 19.8, halfW, true, 1, single[0], single, new Cell(10, 3, 19), _ => 3.0) == null,
            "#670 rejects corner actor with beside > 0.5 + halfWidth");
        check(DoorSpan.StepBackTarget(10.5, 19.6, halfW, true, 1, single[0], single, new Cell(10, 3, 19), _ => 3.0) == null,
            "#670 rejects far actor with before > 0.55 + halfWidth");
        check(DoorSpan.StepBackTarget(10.5, 20.6, halfW, true, 1, single[0], single, new Cell(10, 3, 19), _ => 3.0) == null,
            "#670 rejects past-midpoint actor with before < 0");
        check(DoorSpan.StepBackTarget(10.5, 19.8, halfW, true, 0, single[0], single, new Cell(10, 3, 19), _ => 3.0) == null,
            "#670 rejects invalid way == 0");

        // #670: Simultaneous-threshold yield matrix.
        check(DoorSpan.ShouldYieldToHolder(selfInside: false, peerHoldsDoor: true, peerCrossing: false, canStepBack: false),
            "#670 outside actor always yields to door holder");
        check(DoorSpan.ShouldYieldToHolder(selfInside: false, peerHoldsDoor: true, peerCrossing: true, canStepBack: true),
            "#670 outside actor yields when crossing peer holds door");
        check(DoorSpan.ShouldYieldToHolder(selfInside: true, peerHoldsDoor: true, peerCrossing: true, canStepBack: false),
            "#670 simultaneous inside actor yields when peer is crossing");
        check(DoorSpan.ShouldYieldToHolder(selfInside: true, peerHoldsDoor: true, peerCrossing: false, canStepBack: true),
            "#670 simultaneous inside actor yields and steps back when retreat is safe");
        check(!DoorSpan.ShouldYieldToHolder(selfInside: true, peerHoldsDoor: true, peerCrossing: false, canStepBack: false),
            "#670 simultaneous inside actor avoids deadlock when peer not crossing and retreat blocked");
        check(!DoorSpan.ShouldYieldToHolder(selfInside: false, peerHoldsDoor: false, peerCrossing: false, canStepBack: true),
            "#670 never yields when no peer holds door");
    }
}
