using VillageSample;

internal static class GlassTests
{
    internal static async Task Run(Action<bool, string> check)
    {
        string Id() => Guid.NewGuid().ToString("N");
        string ticket = Id();
        string next = Id();
        check(GlassRequest.Matches("", null), "first glass order");
        check(!GlassRequest.Matches("", ticket), "no predecessor on a new glassmaker");
        check(!GlassRequest.Matches(ticket, null), "initial glass command replay");
        check(GlassRequest.Matches(ticket, ticket), "explicit next glass batch");
        check(!GlassRequest.Matches(next, ticket), "stale second glass request after settlement");
        check(!GlassRequest.Matches("bad", "bad"), "broken saved glass ticket");

        using var sim = new Society.Actions(Id(), Id(), "glass-" + ticket,
            new Need("energy", 90, 3), new Need("order", 0));
        foreach (var pair in new[] { "gather/supply", "load/bloomery", "fire/bloomery", "break_bloomery/bloomery", "collect/bloomery", "stow_tool/supply", "deposit/store" })
        {
            var fields = pair.Split('/');
            var verbs = fields[0] is "fire" or "break_bloomery" or "collect" ? new[] { fields[0] } : new[] { "walk", fields[0] };
            foreach (var verb in verbs)
            {
                var s = await sim.NextGlass(ticket, fields[0]);
                check(s.Offer.Verb == verb && s.Target == fields[1], "glass " + pair + " " + verb);
                check(await sim.Settle(s, true, 4) == "completed", "glass receipt " + verb);
            }
        }

        string fullOrder = Id();
        using var full = new Society.Actions(Id(), Id(), "glass-" + fullOrder,
            new Need("energy", 90, 3), new Need("order", 0));
        foreach (var pair in new[] { "gather/supply", "load/bloomery", "fire/bloomery", "break_bloomery/bloomery", "collect/bloomery", "stow_tool/supply" })
        {
            var fields = pair.Split('/');
            var verbs = fields[0] is "fire" or "break_bloomery" or "collect" ? new[] { fields[0] } : new[] { "walk", fields[0] };
            foreach (var verb in verbs)
            {
                var s = await full.NextGlass(fullOrder, fields[0]);
                check(await full.Settle(s, true, 4) == "completed", "glass prep " + verb);
            }
        }
        var walkStore = await full.NextGlass(fullOrder, "deposit");
        check(walkStore.Offer.Verb == "walk" && walkStore.Target == "store", "glass walk store");
        check(await full.Settle(walkStore, true, 4) == "completed", "glass arrived store");
        var deposit = await full.NextGlass(fullOrder, "deposit");
        full.DestinationFull = true;
        check(await full.Settle(deposit, false, 2) == "declined", "glass full store declined");
    }
}
