using VillageSample;

// #155. An order can be interrupted at any moment. The villager must be able to finish it, or put it down and work again.
static class RecoveryTests
{
    static string Id() => Guid.NewGuid().ToString("N");
    static readonly Site Here=new(77,4,33,0);
    static Task<Step> Next(Society.Actions sim,Job job,string stage) => job.Duty switch {
        "smith"=>sim.NextSmith(job.Id,stage), "arborist"=>sim.NextArborist(job.Id,stage), "potter"=>sim.NextPotter(job.Id,stage),
        "glass"=>sim.NextGlass(job.Id,stage,job.First=="take_bricks"), "cook"=>sim.NextCook(job.Id,stage), "builder"=>sim.NextOf(job,stage),
        _=>sim.NextBaker(job.Id,stage,job.First=="refill") };

    internal static async Task Run(Action<bool,string> check,string duty,bool more,string part)
    {
        Job job=Society.Actions.JobOf(duty,Id(),more);
        using var hired=await SpecialistTests.Hire(duty,job.Id,100);
        var view=hired.Survey;
        var terms=view.Grant.Terms;
        int energy=92;
        // After an interruption the game always starts over, with nothing but its own note.
        Society.Actions Fresh(WorkSurvey now=null) => new(terms.World,terms.Person,job.Id) { Survey=now??view };
        Task<string> Interrupt(string stage,bool done=false) =>
            Society.ResidentClock.Reconcile(terms.World,terms.Person,job,stage,done,Here);
        async Task Expect(string state,string stage,string what,bool done=false)
        {
            var now=await Interrupt(stage,done);
            check(now==state,$"{duty} {stage} {what}: {now}");
        }
        async Task<Step> Arrive(string stage)
        {
            for (int i=0;i<4;i++)
            {
                using var sim=Fresh();
                var s=await Next(sim,job,stage);
                if (s.Offer.Verb!="walk") { await Interrupt(stage); return s; }
                if (await sim.Settle(s,true,4)!="completed") throw new Exception("Not there");
            }
            throw new Exception("Never arrives");
        }
        async Task Work(string stage)
        {
            using var sim=Fresh();
            var s=await Next(sim,job,stage);
            for (int i=0;i<4 && s.Offer.Verb=="walk";i++)
            {
                if (await sim.Settle(s,true,4)!="completed") throw new Exception("Not there");
                s=await Next(sim,job,stage);
            }
            if (s.Offer.Verb!=stage || await sim.Settle(s,true,4)!="completed") throw new Exception($"{stage} became {s.Offer.Verb}");
            energy-=SpecialistTests.Costs(stage);
            check(sim.ConfirmedEnergy==energy,$"{duty} {stage} costs its energy once");
        }

        var stages=new List<string> {job.First};
        while (stages[^1]!="deposit") stages.Add(Society.Actions.OutputOf(job,stages[^1]));
        check(stages.Count==job.Operations.Length+1,duty+" has "+stages.Count+" steps");
        if (part=="resume") await Resume();
        else await PutDown(part=="odd" ? 1 : 0);

        // One order, interrupted in every way at every step.
        async Task Resume()
        {
            await Expect(Reconciled.Unopened,job.First,"before the order was known");
            check(await Society.ResidentClock.Reconcile(terms.World,Id(),job,job.First,false,Here)==Reconciled.Unopened &&
                await Society.ResidentClock.Reconcile(terms.World,Id(),job,"deposit",true,Here)==Reconciled.Different,"someone the simulation never met");
            for (int i=0;i<stages.Count;i++)
            {
                string stage=stages[i], next=Society.Actions.OutputOf(job,stage);
                bool last=stage=="deposit";
                using (var sim=Fresh())
                {
                    var s=await Next(sim,job,stage);
                    if (s.Offer.Verb=="walk")
                    {
                        await Expect(Reconciled.Open,stage,"interrupted while walking");
                        try { await sim.Settle(s,true,4); throw new Exception("Late arrival accepted"); }
                        catch (InvalidDataException) { check(true,"an arrival after that is refused"); }
                    }
                    else await Interrupt(stage); // Two steps at the same station.
                }
                await Arrive(stage);
                // A kiln burns for hours. They look again and again, longer than one order normally takes.
                for (int look=0;look<14 && stage=="fire";look++)
                {
                    using var sim=Fresh();
                    var s=await Next(sim,job,stage);
                    check(s.Offer.Verb==stage && await sim.Settle(s,false,960)=="declined","still burning");
                }
                using (var sim=Fresh())
                {
                    var s=await Next(sim,job,stage);
                    check(s.Offer.Verb==stage,"at work on "+stage);
                    await Expect(Reconciled.Open,stage,"interrupted before it finished");
                    await Expect(Reconciled.Open,stage,"asking again changes nothing");
                    try { await sim.Settle(s,true,4); throw new Exception("Late result accepted"); }
                    catch (InvalidDataException) { check(true,"a result after that is refused"); }
                }
                using (var sim=Fresh())
                {
                    var s=await Next(sim,job,stage);
                    check(s.Offer.Verb==stage,"the same step again");
                    await Expect(last ? Reconciled.Delivered : Reconciled.Open,next,"interrupted after it finished",last);
                    energy-=SpecialistTests.Costs(stage);
                }
            }
            await Expect(Reconciled.Delivered,"deposit","still delivered when asked again",true);
            await Expect(Reconciled.Different,"deposit","a delivery that the game does not know");
            check(!await Society.ResidentClock.Return(terms.World,terms.Person,job),"a delivered order is not returned");

            // The game and the simulation can disagree, for example when one of them was restored from a copy.
            job=Society.Actions.JobOf(duty,Id(),more);
            await Expect(Reconciled.Different,"deposit","delivered, but never known here",true);
            await Arrive(stages[0]);
            using (var sim=Fresh()) await Next(sim,job,stages[0]);
            await Expect(Reconciled.Different,stages[2],"two steps ahead");
            await Expect(Reconciled.Open,stages[0],"that step was not confirmed");
            using (var sim=Fresh()) await Next(sim,job,stages[0]);
            await Expect(Reconciled.Different,"deposit","delivered long before",true);
            await Expect(Reconciled.Open,stages[0],"nothing was delivered");
            var open=job;
            using (var sim=Fresh()) await Next(sim,job,stages[0]);
            job=Society.Actions.JobOf(duty,Id(),more);
            await Expect(Reconciled.Different,stages[1],"another order is still open, and its step does not count");
            check(await Society.ResidentClock.Return(terms.World,terms.Person,job),"whatever is open is put down");
            job=open;
            await Expect(Reconciled.Different,stages[0],"the older order is closed");
            job=Society.Actions.JobOf(duty,Id(),more);
            await Arrive(stages[0]);
            await Work(stages[0]);
        }

        // Put down at every second step. The next order starts as if nothing had happened.
        async Task PutDown(int from)
        {
            for (int stop=from;stop<stages.Count;stop+=2)
            {
                job=Society.Actions.JobOf(duty,Id(),more);
                for (int i=0;i<stop;i++) await Work(stages[i]);
                string stage=stages[stop];
                using (var sim=Fresh()) await Next(sim,job,stage);
                try { await Society.ResidentClock.Return(terms.World,terms.Person,job); throw new Exception("Returned with an open step"); }
                catch (InvalidDataException) { check(true,"an open step comes first"); }
                await Expect(Reconciled.Open,stage,"before it is put down");
                check(await Society.ResidentClock.Return(terms.World,terms.Person,job),$"{duty} put down at {stage}");
                await Expect(Reconciled.Different,stage,"after it was put down");
                check(!await Society.ResidentClock.Return(terms.World,terms.Person,job),"only once");
                using var again=Fresh();
                try { await Next(again,job,stages[0]); throw new Exception("Opened again"); }
                catch (InvalidDataException) { check(true,"a returned order cannot start over"); }
                // One night, whether they need it or not. This is about orders.
                if (stop<from+2)
                {
                    job=Society.Actions.JobOf(duty,Id(),more);
                    using var night=Fresh(view with {Hour=21,Night=stop,WakeAt=30});
                    for (var s=await Next(night,job,stages[0]);;s=await Next(night,job,stages[0]))
                    {
                        if (s.Offer.Verb=="rest")
                        {
                            await Expect(Reconciled.Open,stages[0],"interrupted while asleep");
                            break;
                        }
                        if (s.Offer.Verb!="walk" || await night.Settle(s,true,4)!="completed") throw new Exception("No rest");
                    }
                    using var later=Fresh(view with {Hour=21,Night=stop,WakeAt=30});
                    var sleep=await Next(later,job,stages[0]);
                    check(sleep.Offer.Verb=="rest" && await later.Settle(sleep,true,4)=="completed","back to bed after that");
                    energy=Math.Min(100,energy+90);
                    check(later.ConfirmedEnergy==energy,"one night counts once");
                    await Society.ResidentClock.Return(terms.World,terms.Person,job);
                }
            }
            job=Society.Actions.JobOf(duty,Id(),more);
            foreach (var stage in stages) await Work(stage);
            check(true,duty+" finishes a whole order after all that");
        }
    }
}
