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

        // #586. Society Sim accepts a declined stow_tool and keeps the order open until room opens.
        string fullToolsOrder = Id();
        using var fullTools = await SpecialistTests.Hire("arborist", fullToolsOrder);
        foreach (var pair in new[] { "equip/tools", "fell/tree", "collect/tree" })
        {
            var fields = pair.Split('/');
            var verbs = fields[0] is "collect" ? new[] { fields[0] } : new[] { "walk", fields[0] };
            foreach (var verb in verbs)
            {
                var s = await fullTools.NextArborist(fullToolsOrder, fields[0]);
                check(await fullTools.Settle(s, true, 4) == "completed", "arborist tools-full prep " + verb);
            }
        }
        var walkTools = await fullTools.NextArborist(fullToolsOrder, "stow_tool");
        check(walkTools.Offer.Verb == "walk" && walkTools.Target == "tools", "arborist walk tools");
        check(await fullTools.Settle(walkTools, true, 4) == "completed", "arborist arrived tools");
        var stow = await fullTools.NextArborist(fullToolsOrder, "stow_tool");
        check(stow.Offer.Verb == "stow_tool" && stow.Target == "tools", "arborist stow_tool");
        check(await fullTools.Settle(stow, false, 4) == "declined", "arborist stow_tool declined when full");
        var resume = await fullTools.NextArborist(fullToolsOrder, "stow_tool");
        while (resume.Offer.Verb == "walk")
        {
            check(await fullTools.Settle(resume, true, 4) == "completed", "arborist walk tools retry");
            resume = await fullTools.NextArborist(fullToolsOrder, "stow_tool");
        }
        check(resume.Offer.Verb == "stow_tool" && await fullTools.Settle(resume, true, 4) == "completed", "arborist stow_tool completes after room opens");
        var walkDeposit = await fullTools.NextArborist(fullToolsOrder, "deposit");
        check(walkDeposit.Offer.Verb == "walk" && walkDeposit.Target == "store", "arborist walk store after tools full");
        check(await fullTools.Settle(walkDeposit, true, 4) == "completed", "arborist arrived store after tools full");
        var finishDeposit = await fullTools.NextArborist(fullToolsOrder, "deposit");
        check(finishDeposit.Offer.Verb == "deposit" && await fullTools.Settle(finishDeposit, true, 4) == "completed", "arborist deposit completes after tools full");
    }
}
