using VillageSample;

internal static class PotterTests
{
    internal static async Task Run(Action<bool, string> check)
    {
        string Id() => Guid.NewGuid().ToString("N");
        string ticket = Id();
        string next = Id();
        check(PotterRequest.Matches("", null), "first potter order");
        check(!PotterRequest.Matches("", ticket), "no predecessor on a new potter");
        check(!PotterRequest.Matches(ticket, null), "initial potter command replay");
        check(PotterRequest.Matches(ticket, ticket), "explicit next potter batch");
        check(!PotterRequest.Matches(next, ticket), "stale second potter request after settlement");
        check(!PotterRequest.Matches("bad", "bad"), "broken saved potter ticket");

        using var sim = new Society.Actions(Id(), Id(), "potter-" + ticket,
            new Need("energy", 90, 3), new Need("order", 0));
        foreach (var pair in new[] { "gather/supply", "form/bench", "build_kiln/kiln", "fire/kiln", "retrieve/kiln", "stow_tool/supply", "deposit/store" })
        {
            var fields = pair.Split('/');
            var verbs = fields[0] is "fire" or "retrieve" ? new[] { fields[0] } : new[] { "walk", fields[0] };
            foreach (var verb in verbs)
            {
                var s = await sim.NextPotter(ticket, fields[0]);
                check(s.Offer.Verb == verb && s.Target == fields[1], "potter " + pair + " " + verb);
                check(await sim.Settle(s, true, 4) == "completed", "potter receipt " + verb);
            }
        }

        string fullOrder = Id();
        using var full = new Society.Actions(Id(), Id(), "potter-" + fullOrder,
            new Need("energy", 90, 3), new Need("order", 0));
        foreach (var pair in new[] { "gather/supply", "form/bench", "build_kiln/kiln", "fire/kiln", "retrieve/kiln", "stow_tool/supply" })
        {
            var fields = pair.Split('/');
            var verbs = fields[0] is "fire" or "retrieve" ? new[] { fields[0] } : new[] { "walk", fields[0] };
            foreach (var verb in verbs)
            {
                var s = await full.NextPotter(fullOrder, fields[0]);
                check(await full.Settle(s, true, 4) == "completed", "potter prep " + verb);
            }
        }
        var walkStore = await full.NextPotter(fullOrder, "deposit");
        check(walkStore.Offer.Verb == "walk" && walkStore.Target == "store", "potter walk store");
        check(await full.Settle(walkStore, true, 4) == "completed", "potter arrived store");
        var deposit = await full.NextPotter(fullOrder, "deposit");
        full.DestinationFull = true;
        check(await full.Settle(deposit, false, 2) == "declined", "potter full store declined");
    }
}
