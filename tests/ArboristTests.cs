using VillageSample;

internal static class ArboristTests
{
    internal static async Task Run(Action<bool, string> check)
    {
        // #691. Another tree on the same walk.
        bool Another(int carried, int logs, int left = 300, int pack = 5, int store = 10, int things = 1) => Trade.Another(carried, logs, left, pack, store, things, 32);
        check(Another(7, 6) && Another(26, 6) && !Another(27, 6) && !Another(7, 0), "somebody goes on to the next tree until they carry a load");
        check(Another(7, 6, left: 15) && !Another(7, 6, left: 14), "not with an axe that is nearly worn out");
        check(Another(7, 6, pack: 2) && !Another(7, 6, pack: 1) && !Another(7, 20, pack: 2), "not without room in the pack for its wood and for twigs and seeds");
        check(Another(12, 4, store: 3) && !Another(12, 5, store: 3), "and not when the chest at home has no room for all of it");
        check(Another(7, 6, store: 5, things: 3) && !Another(7, 6, store: 4, things: 3), "where other wood, twigs and seeds take places of their own");
        check(Trade.Felled(1, 7, "A", "B") == "I felled marked timber (7 logs) at A and delivered it to B." && Trade.Felled(4, 27, "A", "B") == "I felled 4 trees (27 logs), the last one at A, and delivered the wood to B.", "they tell how many trees it was");
        string Id() => Guid.NewGuid().ToString("N");
        string ticket = Id();

        using var sim = await SpecialistTests.Hire("arborist",ticket);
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
        using var full = await SpecialistTests.Hire("arborist",fullOrder);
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
