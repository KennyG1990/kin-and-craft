using VillageSample;

static class OrderTests
{
    internal static async Task Run(Action<bool,string> check)
    {
        var id = Guid.NewGuid().ToString("N");
        var order = Guid.NewGuid().ToString("N");
        Society.Actions Fresh(int energy) => new Society.Actions("trial-"+id, id, order, new Need("energy",energy,3));
        using var a = Fresh(90);
        foreach (var (stage,verb) in new[] { ("fetch","walk"),("fetch","fetch"),("load","walk"),
            ("load","load"),("grind","grind"),("collect","collect"),("deposit","walk"),("deposit","deposit") })
        {
            var step = await a.NextMill(order,stage,23);
            check(step.Offer.Verb==verb, $"engine selected {verb} at {step.Target}");
            check(await a.Settle(step,true,verb=="walk" ? 9 : step.Offer.Duration)=="completed","receipt "+verb);
            try { await a.Settle(step,true,9); throw new Exception("stale receipt"); }
            catch (InvalidOperationException) { check(true,"rejected stale callback"); }
        }
        check(a.MeasuredTrips==3,"three observed journeys");
        check(a.ConfirmedEnergy==82,"one confirmed grind costs eight, stale receipts cost nothing");
        using var interrupted = new Society.Actions("trial-"+id,id,order,new Need("energy",90,3)) { AlreadyAtTarget=true };
        var refused = await interrupted.NextMill(order,"grind",23);
        check(refused.Offer.Verb=="grind","at the quern before refusal");
        check(await interrupted.Settle(refused,false,23)=="declined" && interrupted.ConfirmedEnergy==90,
            "refusal at deadline costs nothing");
        using var early = new Society.Actions("trial-"+id,id,order,new Need("energy",90,3)) { AlreadyAtTarget=true };
        var started = await early.NextMill(order,"grind",23);
        try
        {
            await early.Settle(started,false,1);
            throw new Exception("Unreviewed early cancellation behavior");
        }
        catch (System.IO.InvalidDataException e) when (e.Message=="Society Sim refused respondAutonomy")
        {
            check(early.ConfirmedEnergy==null,"early refusal remains unconfirmed on this runtime");
        }
        using var tired = Fresh(5);
        var rest = await tired.NextMill(order,"fetch",23);
        check(rest.Offer.Verb=="rest","simulation chose rest");
        await tired.Settle(rest,true,40);
        check(tired.ConfirmedEnergy==45,"simulation confirmed recovery");
        using var retry = Fresh(90);
        var trip = await retry.NextMill(order,"deposit",23);
        check(trip.Target=="store" && trip.Offer.Verb=="walk","already carrying flour");
        await retry.Settle(trip,true,12);
        var put = await retry.NextMill(order,"deposit",23);
        retry.DestinationFull=true;
        check(await retry.Settle(put,false,1)=="declined","refused destination");
        using var nearby = new Society.Actions("trial-"+id,id,order,new Need("energy",90,3)) { AlreadyAtTarget=true };
        var here = await nearby.NextMill(order,"deposit",23);
        check(here.Offer.Verb=="deposit" && nearby.MeasuredTrips==0,"no invented trip at destination");
        await nearby.Settle(here,true,1);
        using var denied = Fresh(90);
        var walk = await denied.NextMill(order,"fetch",23);
        check(await denied.Settle(walk,false,2)=="declined","refused movement");
    }
}
