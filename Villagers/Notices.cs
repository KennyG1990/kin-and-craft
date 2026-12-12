namespace VillageSample
{
    // The simulation decides what residents want. These reports cover observed obstacles only.
    internal static class Notices
    {
        internal static bool Allowed(Register roster, string listener, string save, string person,
            string ticket, double hour, bool delivery)
        {
            if (roster == null || roster.World != save || string.IsNullOrWhiteSpace(listener) ||
                listener != roster.Owner || !double.IsFinite(hour)) return false;
            var grant = roster.Active(person,hour);
            return grant != null && grant.Terms.Ticket == ticket &&
                (!delivery || roster.Allows(listener,person,"mill",hour,ticket));
        }

        // A clean observation may resolve only the same incident we reported.
        internal static int Change(string previous, string incident, bool blocked) =>
            blocked ? (previous == incident ? 0 : 1) : (previous == incident ? -1 : 0);
    }
}
