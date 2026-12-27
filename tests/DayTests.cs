using System.Text.Json;
using VillageSample;

// Only this diagnostic supplies synthetic physical confirmations. All scheduling, actor
// state and checkpoint reconstruction come from the published Society Sim executable.
internal static class DayTests
{
    internal static async Task Run(Action<bool,string> check)
    {
        string Id() => Guid.NewGuid().ToString("N");
        await SmithTests.Run(check);
        var roster = Register.Found(Id(),"owner","Oak",new Site(0,4,0,0));
        DayResident Enroll(int x,int offset,string duty="mill")
        {
            var t = new Proposal(roster.World,roster.Id,roster.Revision,roster.Owner,Id(),duty,
                new Site(x,4,1,0),Id(),100,12,36);
            roster = roster.Confirm(new Endorsement(t,Id()+Id(),"endorse"),roster.Owner,t.Person,t.Ticket,1,12,true);
            var station = new Site(x,4,10,0);
            return new DayResident(roster.Active(t.Person,12),90,station,station,24,new[] {
                new DayWindow("mill",4+offset,20+offset),new DayWindow("rest",24+offset,56+offset),
                new DayWindow("mill",60+offset,84+offset) });
        }
        var a = Enroll(1,0);
        var b = Enroll(3,8);
        var housing = Enroll(5,0,"home");
        var plan = new DayPlan(roster.World,12,new[] {a,b});
        async Task Reject(Func<Task> action,string reason)
        {
            try { await action(); }
            catch (Exception e) when (e is InvalidDataException or IOException)
            { check(true,"rejected "+reason); return; }
            throw new Exception("Accepted "+reason);
        }
        await Reject(()=>Society.Day.Open(plan with {Residents=new[] {housing}},roster,12),"housing-only mill");
        await Reject(()=>Society.Day.Open(plan,roster with {World=Id()},12),"other save");
        var revoked = roster.Release(roster.Owner,a.Terms.Ticket);
        await Reject(()=>Society.Day.Open(plan,revoked,12),"revoked agreement");

        var day = await Society.Day.Open(plan,roster,12);
        var initial = day.Mark;
        var receipts = new List<DayIntent>();
        bool reopened=false, claimed=false;
        double hour=12;
        try
        {
            await Reject(()=>Society.Day.Open(plan,roster,12,initial),"second owner");
            for (int i=0;i<130 && receipts.Count<6;i++)
            {
                var waiting = day.Steps.Where(s=>s.Waiting).ToArray();
                foreach (var s in waiting)
                {
                    var r = plan.Residents.Single(p=>p.Terms.Person==s.Person);
                    if (s.Ticket!=r.Terms.Ticket || s.Destination!=r.Terms.Bed && s.Destination!=r.Station ||
                        s.Verb=="mill" && s.Destination!=r.Station || s.Verb=="rest" && s.Destination!=r.Terms.Bed)
                        throw new Exception("Wrong resident target");
                    Console.WriteLine($"tick {day.Mark.Tick} resident {r.Terms.Bed.X} {s.Verb} due {s.Due}");
                    if (s.Verb=="walk") continue;
                    if (s.Verb=="mill")
                    {
                        await Reject(()=>{ day.BeginMill(s,roster,36); return Task.CompletedTask; },"expired before effect");
                        await Reject(()=>{ day.BeginMill(s with { Person=Id() },roster,hour); return Task.CompletedTask; },"wrong actor");
                        day.BeginMill(s,roster,hour);
                        if (!claimed)
                        {
                            await Reject(()=>{ day.BeginMill(s,roster,hour); return Task.CompletedTask; },"second mill before settlement");
                            claimed=true;
                        }
                    }
                    receipts.Add(s);
                }
                await day.Advance(roster,hour,waiting.Select(s=>new DayResult(s,true)).ToArray());
                var before = day.Steps;
                if (!reopened && before.Count(s=>s.Verb=="rest" && !s.Waiting)==2)
                {
                    var mark=JsonSerializer.Deserialize<DayMark>(JsonSerializer.Serialize(day.Mark));
                    day.Dispose();
                    await Reject(()=>Society.Day.Open(plan,roster,hour,initial),"older game save with newer simulation");
                    await Reject(()=>Society.Day.Open(plan,roster,hour,mark with {Tick=0}),"tampered clock");
                    await Reject(()=>Society.Day.Open(plan with {Residents=new[]{a}},roster,hour,mark),"changed roster");
                    day=await Society.Day.Open(plan,roster,hour,mark);
                    check(before.SequenceEqual(day.Steps),"both resting intents survive overnight reconnect");
                    reopened=true;
                }
                if (!day.Steps.Any(s=>s.Waiting) && day.Mark.Tick==plan.Clock(hour)) hour+=0.25;
            }
            check(reopened && claimed && receipts.Select(s=>s.Token).Distinct().Count()==6,"six distinct receipts with overnight recovery");
            foreach (var person in plan.Residents)
            {
                var done=receipts.Where(s=>s.Person==person.Terms.Person).ToArray();
                check(done.Length==3 && done.Zip(person.Windows).All(p=>p.First.Verb==p.Second.Duty &&
                    p.First.Due>=p.Second.Start+(p.First.Verb=="rest"?person.SleepTicks:2) && p.First.Due<=p.Second.End),
                    "resident "+person.Terms.Bed.X+" completes own work, sleep, work windows");
            }
            check(receipts.Where(s=>s.Verb=="rest").Select(s=>s.Due).Distinct().Count()==2,"different wake times");
            await Reject(()=>day.Advance(roster,hour,new DayResult(receipts[0],true)),"replayed result");
        }
        finally { day.Dispose(); }

        // A disconnected host must not turn an ambiguous inventory mutation into
        // either a refusal (which might be retried) or an invented success.
        roster=Register.Found(Id(),"owner","Ash",new Site(0,4,0,0));
        var worker=Enroll(1,0);
        var single=new DayPlan(roster.World,12,new[]{worker});
        using var interrupted=await Society.Day.Open(single,roster,12);
        for(int i=0;i<16;i++)
        {
            var pending=interrupted.Steps.SingleOrDefault(s=>s.Waiting);
            if (pending?.Verb=="mill") break;
            await interrupted.Advance(roster,14,pending==null ? Array.Empty<DayResult>() :
                new[]{new DayResult(pending,true)});
        }
        var intent=interrupted.Steps.Single(s=>s.Waiting && s.Verb=="mill");
        var prior=interrupted.Mark;
        interrupted.BeginMill(intent,roster,14);
        await Reject(()=>interrupted.Advance(roster,14,new DayResult(intent,false)),"false refusal after effect began");
        interrupted.Dispose();
        await Reject(()=>Society.Day.Open(single,roster,14,prior),"ambiguous mill after process stop");

        roster=Register.Found(Id(),"owner","Elm",new Site(0,4,0,0));
        var guest=Enroll(1,0,"home");
        guest=guest with {Start=guest.Terms.Bed, Station=null, Windows=new[]{new DayWindow("rest",0,32)}};
        var lodging=new DayPlan(roster.World,12,new[]{guest});
        using var room=await Society.Day.Open(lodging,roster,12);
        await room.Advance(roster,18);
        var rest=room.Steps.Single(s=>s.Waiting && s.Verb=="rest");
        await room.Advance(roster,18,new DayResult(rest,false));
        check(room.Energy(guest.Terms.Person)==90,"refused bed did not restore energy or grant work");

        // #86. A physical observation can arrive before the due tick or while
        // the engine is waiting for the original receipt. Use the same door
        // twice across a reopen to challenge both isolation and map revisions.
        foreach (var mode in new[]{"early","waiting","active","forged","wrong floor","endpoint","conflict"})
        {
            roster=Register.Found(Id(),"owner","Oak",new Site(0,4,0,0));
            // Both millers start by their beds, with work due now, so each has a real walk to interrupt.
            DayResident AcrossRoom(DayResident resident) => resident with {
                Start=resident.Terms.Bed, Windows=new[] {new DayWindow("mill",0,20)}
            };
            var first=AcrossRoom(Enroll(1,0));
            var peer=AcrossRoom(Enroll(3,8));
            var pair=new DayPlan(roster.World,12,new[]{first,peer});
            var run=await Society.Day.Open(pair,roster,12);
            try
            {
                double now=mode=="waiting" ? 12.25 : 12;
                await run.Advance(roster,now);
                var one=run.Steps.Single(s=>s.Person==first.Terms.Person);
                var two=run.Steps.Single(s=>s.Person==peer.Terms.Person);
                check(one.Verb=="walk" && one.Waiting==(mode=="waiting"),mode+" observed pending walk");
                var door=new Site(2,4,6,0);
                var stop=new DayResult(one,false,door);
                if (mode!="active") roster=roster.Release(roster.Owner,first.Terms.Ticket);
                if (mode=="forged") stop=stop with {Step=one with {Token=two.Token}};
                if (mode=="wrong floor") stop=stop with {Stop=door with {Dimension=1}};
                if (mode=="endpoint") stop=stop with {Stop=one.Destination};
                if (mode=="conflict") stop=stop with {Success=true};
                if (mode!="early" && mode!="waiting")
                {
                    var original=run.Mark;
                    await Reject(()=>run.Advance(roster,now,stop),mode+" stop");
                    check(run.Mark==original,mode+" unchanged save");
                    continue;
                }
                await run.Advance(roster,now,stop);
                var mark=run.Mark;
                run.Dispose();
                run=await Society.Day.Open(pair,roster,now,mark);
                check(run.Steps.Single()==two && run.Energy(one.Person)==90 &&
                    !run.Permitted(first,roster,now),mode+" peer intact after stop and reopen");
                await Reject(()=>run.Advance(roster,now,stop),"duplicate stop after reconnect");
                run.Dispose();
                run=await Society.Day.Open(pair,roster,now,mark);
                roster=roster.Release(roster.Owner,peer.Terms.Ticket);
                await run.Advance(roster,now,new DayResult(two,false,door));
                mark=run.Mark;
                run.Dispose();
                run=await Society.Day.Open(pair,roster,now,mark);
                await run.Advance(roster,18);
                check(!run.Steps.Any() && run.Mark.Tick==24 && run.Energy(two.Person)==90,
                    mode+" two stops in one doorway remain settled");
            }
            finally { run.Dispose(); }
        }

        // #63. Disabling one agreement must not discard the surviving clock or
        // credit an interrupted step, even across the deadline and reconnect.
        foreach (var mode in new[]{"expiry","sleep","mill","settled"})
        {
            roster=Register.Found(Id(),"owner","Fir",new Site(0,4,0,0));
            var first=Enroll(1,0);
            if (mode=="expiry")
            {
                var shorter=first.Grant with {Terms=first.Terms with {Ends=20}};
                roster=roster with {History=new[]{shorter}};
                first=first with {Grant=shorter,Windows=first.Windows.Take(1).ToArray()};
            }
            var peer=Enroll(3,8);
            var pair=new DayPlan(roster.World,12,new[]{first,peer});
            var run=await Society.Day.Open(pair,roster,12);
            try
            {
                int reloads=0;
                bool ended=false;
                var done=new List<DayIntent>();
                for (int i=0;i<=96;i++)
                {
                    var now=12+i/4.0;
                    for(int j=0;j<8;j++)
                    {
                        var own=run.Steps.SingleOrDefault(s=>s.Person==first.Terms.Person);
                        if (!ended && (mode=="expiry" ? now>=20 :
                            mode=="sleep" ? own is {Verb:"rest",Waiting:false} :
                            own is {Verb:"mill",Waiting:true}))
                        {
                            if (mode=="settled") run.BeginMill(own,roster,now);
                            if (mode!="expiry") roster=roster.Release(roster.Owner,first.Terms.Ticket);
                            ended=true;
                            if (own is {Verb:"mill"} && mode!="settled")
                                await Reject(()=>{run.BeginMill(own,roster,now);return Task.CompletedTask;},"withdrawn mill");
                        }
                        var responses=new List<DayResult>();
                        foreach(var s in run.Steps.Where(s=>s.Waiting))
                        {
                            if (ended && s.Person==first.Terms.Person)
                            {
                                // Simulate a confirmed physical effect just before release.
                                // Only the already claimed operation may settle.
                                if (mode!="settled" || s.Verb!="mill" || done.Any(x=>x.Person==s.Person)) continue;
                            }
                            else if (s.Verb=="mill") run.BeginMill(s,roster,now);
                            responses.Add(new DayResult(s,true));
                            if (s.Verb!="walk") done.Add(s);
                        }
                        await run.Advance(roster,now,responses.ToArray());
                        if (ended && reloads<2 && (reloads==0 || i>=56))
                        {
                            var mark=run.Mark;
                            run.Dispose();
                            if (reloads==0)
                            {
                                var changed=roster with { History=roster.History.Select(g=>
                                    g.Terms.Person==first.Terms.Person ? g with {Evidence=Id()+Id()} : g).ToArray() };
                                await Reject(()=>Society.Day.Open(pair,changed,now,mark),"changed original receipt after withdrawal");
                            }
                            run=await Society.Day.Open(pair,roster,now,mark);
                            check(!run.Permitted(first,roster,12),"retired ticket stays inactive after rewind");
                            reloads++;
                        }
                        if (!run.Steps.Any(s=>s.Waiting) && run.Mark.Tick==i) break;
                    }
                }
                check(ended && reloads==2 && run.Mark.Tick==96 &&
                    done.Count(s=>s.Person==first.Terms.Person)==(mode=="mill" ? 0 : 1) &&
                    done.Where(s=>s.Person==peer.Terms.Person).Select(s=>s.Verb).SequenceEqual(new[]{"mill","rest","mill"}) &&
                    run.Energy(peer.Terms.Person)==92 && run.Energy(first.Terms.Person)==(mode=="mill" ? 90 : 82),
                    mode+" preserves peer shift, no unauthorized benefit, two reloads");
            }
            finally {run.Dispose();}
        }
    }
}
