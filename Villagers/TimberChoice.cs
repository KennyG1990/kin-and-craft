namespace VillageSample
{
    // #448. Keeps a wood cutter inside the village when nearby trees are only temporarily avoided after a scare.
    internal static class TimberChoice
    {
        internal const string WaitNearby = "It is not safe by the trees near the village right now.";

        internal static bool ShouldWaitForNearby(bool nearFound, bool nearShunned) =>
            !nearFound && nearShunned;
    }
}
