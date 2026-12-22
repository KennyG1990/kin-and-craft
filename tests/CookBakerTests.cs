using VillageSample;

internal static class CookBakerTests
{
    internal static async Task Run(Action<bool, string> check)
    {
        string Id() => Guid.NewGuid().ToString("N");

        // Cook request matching and full Society Sim cooking timeline
        string cookTicket = Id();
        string cookNext = Id();
        check(CookRequest.Matches("", null), "first cook order");
        check(!CookRequest.Matches("", cookTicket), "no predecessor on a new cook");
        check(!CookRequest.Matches(cookTicket, null), "initial cook command replay");
        check(CookRequest.Matches(cookTicket, cookTicket), "explicit next cook batch");
        check(!CookRequest.Matches(cookNext, cookTicket), "stale second cook request after settlement");
        check(!CookRequest.Matches("bad", "bad"), "broken saved cook ticket");

        using (var sim = await SpecialistTests.Hire("cook",cookTicket))
        {
            foreach (var pair in new[] { "gather/supply", "load/firepit", "cook/firepit", "stow_tool/supply", "deposit/store" })
            {
                var fields = pair.Split('/');
                var verbs = fields[0] == "cook" ? new[] { fields[0] } : new[] { "walk", fields[0] };
                foreach (var verb in verbs)
                {
                    var s = await sim.NextCook(cookTicket, fields[0]);
                    check(s.Offer.Verb == verb && s.Target == fields[1], "cook " + pair + " " + verb);
                    check(await sim.Settle(s, true, 4) == "completed", "cook receipt " + verb);
                }
            }
        }

        string fullCookOrder = Id();
        using (var fullCook = await SpecialistTests.Hire("cook",fullCookOrder))
        {
            foreach (var pair in new[] { "gather/supply", "load/firepit", "cook/firepit", "stow_tool/supply" })
            {
                var fields = pair.Split('/');
                var verbs = fields[0] == "cook" ? new[] { fields[0] } : new[] { "walk", fields[0] };
                foreach (var verb in verbs)
                {
                    var s = await fullCook.NextCook(fullCookOrder, fields[0]);
                    check(await fullCook.Settle(s, true, 4) == "completed", "cook prep " + verb);
                }
            }
            var walkStore = await fullCook.NextCook(fullCookOrder, "deposit");
            check(walkStore.Offer.Verb == "walk" && walkStore.Target == "store", "cook walk store");
            check(await fullCook.Settle(walkStore, true, 4) == "completed", "cook arrived store");
            var deposit = await fullCook.NextCook(fullCookOrder, "deposit");
            fullCook.DestinationFull = true;
            check(await fullCook.Settle(deposit, false, 2) == "declined", "cook full store declined");
        }

        // Baker request matching and full Society Sim baking timeline
        string bakerTicket = Id();
        string bakerNext = Id();
        check(BakerRequest.Matches("", null), "first baker order");
        check(!BakerRequest.Matches("", bakerTicket), "no predecessor on a new baker");
        check(!BakerRequest.Matches(bakerTicket, null), "initial baker command replay");
        check(BakerRequest.Matches(bakerTicket, bakerTicket), "explicit next baker batch");
        check(!BakerRequest.Matches(bakerNext, bakerTicket), "stale second baker request after settlement");
        check(!BakerRequest.Matches("bad", "bad"), "broken saved baker ticket");

        using (var sim = await SpecialistTests.Hire("baker",bakerTicket))
        {
            foreach (var pair in new[] {
                "gather/supply", "mix_dough/supply", "preheat/oven", "wait_heat/oven",
                "load_dough/oven", "bake/oven", "stow_tool/supply", "deposit/store" })
            {
                var fields = pair.Split('/');
                var verbs = fields[0] is "mix_dough" or "wait_heat" or "load_dough" or "bake"
                    ? new[] { fields[0] } : new[] { "walk", fields[0] };
                foreach (var verb in verbs)
                {
                    var s = await sim.NextBaker(bakerTicket, fields[0]);
                    check(s.Offer.Verb == verb && s.Target == fields[1], "baker " + pair + " " + verb);
                    check(await sim.Settle(s, true, 4) == "completed", "baker receipt " + verb);
                }
            }
            var terms = sim.Survey.Grant.Terms;
            using var next = new Society.Actions(terms.World, terms.Person, bakerNext) { Survey = sim.Survey };
            int energy = sim.ConfirmedEnergy ?? throw new Exception("Missing first bake energy");
            string stage = "refill";
            foreach (var verb in new[] { "walk", "refill", "gather", "mix_dough", "walk", "preheat", "wait_heat",
                                        "load_dough", "bake", "walk", "stow_tool", "walk", "deposit" })
            {
                if (verb is not ("walk" or "deposit")) energy -= 2;
                var step = await next.NextBaker(bakerNext, stage, true);
                check(step.Offer.Verb == verb && (verb != "refill" || step.Target == "supply"),
                    "second baker order " + verb);
                check(await next.Settle(step, true, 4) == "completed", "second baker receipt " + verb);
                check(next.ConfirmedEnergy == energy, "second bake keeps fatigue " + verb);
                if (verb != "walk") stage = Society.Actions.BakerOutput(verb);
            }
        }

        string changed = Id();
        using (var refused = await SpecialistTests.Hire("baker", changed))
        {
            var walk = await refused.NextBaker(changed, "refill", true);
            check(walk.Offer.Verb == "walk" && walk.Target == "supply", "refill requires arrival");
            check(await refused.Settle(walk, true, 4) == "completed", "at water supply");
            var energy = refused.ConfirmedEnergy;
            var refill = await refused.NextBaker(changed, "refill", true);
            check(refill.Offer.Verb == "refill" && await refused.Settle(refill, false, 0) == "declined",
                "a changed reserve returns a negative receipt");
            check(energy.HasValue && energy == refused.ConfirmedEnergy, "no charge for a refused refill");
        }

        string fullBakerOrder = Id();
        using (var fullBaker = await SpecialistTests.Hire("baker",fullBakerOrder))
        {
            foreach (var pair in new[] {
                "gather/supply", "mix_dough/supply", "preheat/oven", "wait_heat/oven",
                "load_dough/oven", "bake/oven", "stow_tool/supply" })
            {
                var fields = pair.Split('/');
                var verbs = fields[0] is "mix_dough" or "wait_heat" or "load_dough" or "bake"
                    ? new[] { fields[0] } : new[] { "walk", fields[0] };
                foreach (var verb in verbs)
                {
                    var s = await fullBaker.NextBaker(fullBakerOrder, fields[0]);
                    check(await fullBaker.Settle(s, true, 4) == "completed", "baker prep " + verb);
                }
            }
            var walkStore = await fullBaker.NextBaker(fullBakerOrder, "deposit");
            check(walkStore.Offer.Verb == "walk" && walkStore.Target == "store", "baker walk store");
            check(await fullBaker.Settle(walkStore, true, 4) == "completed", "baker arrived store");
            var deposit = await fullBaker.NextBaker(fullBakerOrder, "deposit");
            fullBaker.DestinationFull = true;
            check(await fullBaker.Settle(deposit, false, 2) == "declined", "baker full store declined");
        }
    }
}
