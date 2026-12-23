using VillageSample;

internal static class SmithTests
{
    internal static async Task Run(Action<bool,string> check)
    {
        string Id()=>Guid.NewGuid().ToString("N");
        string ticket=Id();
        using var sim=await SpecialistTests.Hire("smith",ticket);
        foreach(var pair in new[]{"gather/yard","smelt/fire","cast/mold","equip/bench","heat/forge","shape/anvil","haft/bench","deposit/store"})
        {
            var fields=pair.Split('/');
            foreach (var verb in new[]{"walk",fields[0]})
            {
                var s=await sim.NextSmith(ticket,fields[0]);
                check(s.Offer.Verb==verb && s.Target==fields[1],"smith "+pair+" "+verb);
                check(await sim.Settle(s,true,verb=="smelt"?800:12)=="completed","smith receipt "+verb);
            }
        }
    }
}
