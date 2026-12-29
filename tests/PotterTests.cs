using VillageSample;

internal static class PotterTests
{
    internal static async Task Run(Action<bool, string> check)
    {
        string Id() => Guid.NewGuid().ToString("N");
        string ticket = Id();

        using var sim = await SpecialistTests.Hire("potter",ticket);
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
        using var full = await SpecialistTests.Hire("potter",fullOrder);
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

        // #672. Firebrick pit-kiln sequence skips clayforming (form/bench).
        string brickOrder = Id();
        using var bricks = await SpecialistTests.Hire("potter", brickOrder);
        foreach (var pair in new[] { "gather/supply", "build_kiln/kiln", "fire/kiln", "retrieve/kiln", "stow_tool/supply", "deposit/store" })
        {
            var fields = pair.Split('/');
            var verbs = fields[0] is "fire" or "retrieve" ? new[] { fields[0] } : new[] { "walk", fields[0] };
            foreach (var verb in verbs)
            {
                var s = await bricks.NextPotter(brickOrder, fields[0], bricks: true);
                check(s.Offer.Verb == verb && s.Target == fields[1], "potter bricks " + pair + " " + verb);
                check(await bricks.Settle(s, true, 4) == "completed", "potter bricks receipt " + verb);
            }
        }
    }
}
