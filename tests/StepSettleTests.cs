using System;
using VillageSample;

static class StepSettleTests
{
    internal static void Run(Action<bool, string> check)
    {
        check(!StepSettle.ShouldWait(true, 0) && !StepSettle.ShouldWait(true, 2),
            "standing villagers never defer route checks to settle");
        check(StepSettle.ShouldWait(false, 0) && StepSettle.ShouldWait(false, 1) && StepSettle.ShouldWait(false, 2),
            "mid-step villagers wait up to three times before failing");
        check(!StepSettle.ShouldWait(false, StepSettle.MaxWaits) && !StepSettle.ShouldWait(false, StepSettle.MaxWaits + 1),
            "mid-step settle gives up cleanly after MaxWaits");
        check(StepSettle.DeferObstruct(false, false, false, 0) &&
            !StepSettle.DeferObstruct(true, false, false, 0) &&
            !StepSettle.DeferObstruct(false, true, false, 0) &&
            !StepSettle.DeferObstruct(false, false, true, 0),
            "ObstructWalk defers settle only when mid-step, unmeasured, and outside an active crossing gate");
        check(!StepSettle.DeferObstruct(false, false, false, StepSettle.MaxWaits),
            "ObstructWalk stops deferring once settle retries are exhausted");
    }
}
