using VillageSample;

internal static class ArboristTests
{
    internal static async Task Run(Action<bool, string> check)
    {
        string Id() => Guid.NewGuid().ToString("N");
        string ticket = Id();
        string next = Id();
        check(ArboristRequest.Matches("", null), "first arborist order");
        check(!ArboristRequest.Matches("", ticket), "no predecessor on a new arborist");
        check(!ArboristRequest.Matches(ticket, null), "initial arborist command replay");
        check(ArboristRequest.Matches(ticket, ticket), "explicit next arborist batch");
        check(!ArboristRequest.Matches(next, ticket), "stale second arborist request after settlement");
        check(!ArboristRequest.Matches("bad", "bad"), "broken saved arborist ticket");

        using var sim = new Society.Actions(Id(), Id(), "arborist-" + ticket,
            new Need("energy", 90, 3), new Need("order", 0));
        foreach (var pair in new[] { "equip/tools", "fell/tree", "collect/tree", "stow_tool/tools", "deposit/store" })
        {
            var fields = pair.Split('/');
            var verbs = fields[0] is "collect" ? new[] { fields[0] } : new[] { "walk", fields[0] };
            foreach (var verb in verbs)
            {
                var s = await sim.NextArborist(ticket, fields[0]);
                check(s.Offer.Verb == verb && s.Target == fields[1], "arborist " + pair + " " + verb);
                check(await sim.Settle(s, true, 4) == "completed", "arborist receipt " + verb);
            }
        }

        string fullOrder = Id();
        using var full = new Society.Actions(Id(), Id(), "arborist-" + fullOrder,
            new Need("energy", 90, 3), new Need("order", 0));
        foreach (var pair in new[] { "equip/tools", "fell/tree", "collect/tree", "stow_tool/tools" })
        {
            var fields = pair.Split('/');
            var verbs = fields[0] is "collect" ? new[] { fields[0] } : new[] { "walk", fields[0] };
            foreach (var verb in verbs)
            {
                var s = await full.NextArborist(fullOrder, fields[0]);
                check(await full.Settle(s, true, 4) == "completed", "arborist prep " + verb);
            }
        }
        var walkStore = await full.NextArborist(fullOrder, "deposit");
        check(walkStore.Offer.Verb == "walk" && walkStore.Target == "store", "arborist walk store");
        check(await full.Settle(walkStore, true, 4) == "completed", "arborist arrived store");
        var deposit = await full.NextArborist(fullOrder, "deposit");
        full.DestinationFull = true;
        check(await full.Settle(deposit, false, 2) == "declined", "arborist full store declined");
    }
}
