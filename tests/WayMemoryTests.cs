using System;
using System.Collections.Generic;
using VillageSample;

internal static class WayMemoryTests
{
    internal static void Run(Action<bool, string> check)
    {
        var mem = new WayMemory();
        check(mem.CurrentDelay == 0f, "current delay is zero initially");
        check(mem.Fail(1000, 10, 3, 20) == 5f && mem.Failures == 1 && mem.CurrentDelay == 5f, "first failure backs off 5s");
        check(mem.Fail(6000, 11, 3, 20) == 8f && mem.Failures == 2 && mem.CurrentDelay == 8f, "second failure within 1 block escalates to 8s");
        check(mem.Fail(14000, 10, 4, 21) == 12f && mem.Failures == 3 && mem.CurrentDelay == 12f, "third failure escalates to 12s");
        check(mem.Fail(26000, 10, 3, 20) == 15f && mem.Failures == 4 && mem.CurrentDelay == 15f, "fourth failure reaches 15s cap");
        check(mem.Fail(41000, 10, 3, 20) == 15f && mem.Failures == 5 && mem.CurrentDelay == 15f, "fifth failure stays capped at 15s");
        check(Math.Abs(mem.RemainingDelay(46000) - 10f) < 0.01f && mem.RemainingDelay(70000) == 0f, "remaining delay tracks elapsed wait without extending");

        mem.NoteMoved(11, 3, 21);
        check(mem.Failures == 5, "small 1-block jitter inside pen preserves backoff");

        var dirty = new Dictionary<(int, int, int), long>
        {
            [(0, 0, 0)] = 42000L,
            [(5, 0, 5)] = 99000L
        };
        check(WayMemory.NearChunk(10, 3, 20, 0, 0, 0), "same chunk is within wake reach");
        check(WayMemory.NearChunk(1, 3, 20, -1, 0, 0), "chunk border within 16 blocks wakes villager");
        check(!WayMemory.NearChunk(20, 3, 20, -1, 0, 0), "far chunk > 16 blocks away does not wake villager");
        check(WayMemory.LatestNearbyDirty(10, 3, 20, dirty) == 42000L, "ignores unrelated distant dirty chunk");

        check(mem.TryWake(42100L, 42000L) && mem.Failures == 5,
            "nearby dirty chunk newer than last fail wakes immediately while keeping failure tier");
        check(!mem.TryWake(42500L, 42400L), "debounces rapid repeat wakes within 1000ms");
        check(mem.Fail(42600L, 10, 3, 20) == 15f, "still-trapped villager after wake returns to 15s cap");
        check(mem.TryWake(43700L, 43000L), "wakes again after debounce window elapses");

        mem.NoteMoved(15, 3, 20);
        check(mem.Failures == 0 && mem.LastFailTick == 0, "moving > 1 block clears failure backoff");

        check(mem.Fail(50000L, 15, 3, 20) == 5f && mem.Failures == 1, "fresh trap after escaping restarts at 5s");
        mem.Reset();
        check(mem.Failures == 0 && mem.CurrentDelay == 0f && !mem.TryWake(60000L, 70000L), "reset clears current delay and stops future wake triggers");
    }
}
