namespace VillageSample
{
    // #551. Someone standing halfway up a step or pushed briefly onto an edge settles under gravity
    // before abandoning a route or failing StoppedPosition checks.
    internal static class StepSettle
    {
        internal const int MaxWaits = 3;
        internal const float PauseSeconds = 1.0f;

        internal static bool ShouldWait(bool standing, int waits) => !standing && waits < MaxWaits;

        internal static bool DeferObstruct(bool standing, bool measured, bool hasCrossingGate, int waits) =>
            !standing && !measured && !hasCrossingGate && waits < MaxWaits;
    }
}
