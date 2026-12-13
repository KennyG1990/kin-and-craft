using VillageSample;

internal static class SmithTests
{
    internal static async Task Run(Action<bool,string> check)
    {
        string Id()=>Guid.NewGuid().ToString("N");
        string ticket=Id();
        string next=Id();
        check(SmithRequest.Matches("",null),"first smith order");
        check(!SmithRequest.Matches("",ticket),"no predecessor on a new smith");
        check(!SmithRequest.Matches(ticket,null),"initial command replay");
        check(SmithRequest.Matches(ticket,ticket),"explicit next smith batch");
        check(!SmithRequest.Matches(next,ticket),"stale second request after settlement");
        check(!SmithRequest.Matches("bad","bad"),"broken saved ticket");
        using var sim=new Society.Actions(Id(),Id(),"smith-"+ticket,new Need("energy",90,3),new Need("order",0));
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
