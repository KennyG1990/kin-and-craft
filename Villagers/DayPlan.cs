using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace VillageSample
{
    // Relative to the observed start hour. A tick is a quarter of a calendar hour.
    internal sealed record DayWindow(string Duty, int Start, int End);
    internal sealed record DayResident(Grant Grant, int Energy, Site Start, Site Station,
        int SleepTicks, DayWindow[] Windows)
    {
        internal Proposal Terms => Grant.Terms;
    }
    internal sealed record DayPlan(string World, double StartHour, DayResident[] Residents)
    {
        internal long Clock(double hour)
        {
            if (!double.IsFinite(hour) || !double.IsFinite(StartHour) || hour < StartHour)
                throw new InvalidDataException("Invalid day clock.");
            return checked((long)Math.Floor((hour - StartHour) * 4));
        }

        internal void Check(Register roster, double hour, bool opening=false)
        {
            Clock(hour);
            if (string.IsNullOrWhiteSpace(World) || roster == null || roster.World != World ||
                Residents == null || Residents.Length is < 1 or > 30)
                throw new InvalidDataException("Wrong day roster.");
            var sites = new HashSet<Site>();
            var ids = new HashSet<string>();
            foreach (var person in Residents)
            {
                // #63. The original signed record must still match. Ending the
                // ticket withdraws its use without invalidating the other records.
                if (person?.Grant?.Terms is not { Valid:true } t || t.World != World ||
                    t.Owner != roster.Owner || t.VillageId != roster.Id ||
                    !ids.Add(t.Person) || !person.Grant.Current(StartHour) ||
                    roster.History.SingleOrDefault(g=>g.Terms.Ticket==t.Ticket) is not { } saved ||
                    saved != (person.Grant with { Released=saved.Released }) ||
                    opening && person.Grant != roster.Active(t.Person,hour) ||
                    person.Energy is < 0 or > 100 || !sites.Add(t.Bed) ||
                    person.SleepTicks is < 1 or > 96 || person.Windows == null || person.Windows.Length is < 1 or > 32 ||
                    (person.Station != null && (!sites.Add(person.Station) ||
                     person.Station.Dimension != t.Bed.Dimension || t.Duty != "mill")) ||
                    person.Start == null || person.Start != t.Bed && person.Start != person.Station)
                    throw new InvalidDataException("Stale or ambiguous day assignment.");
                int end = 0;
                foreach (var w in person.Windows.OrderBy(w => w.Start))
                {
                    if (w.Start < end || w.End > 96 || w.End - w.Start < (w.Duty == "rest" ? person.SleepTicks : 2) ||
                        StartHour + w.End / 4.0 > t.Ends ||
                        w.Duty != "rest" && (w.Duty != "mill" || person.Station == null))
                        throw new InvalidDataException("Window outside agreement.");
                    end = w.End;
                }
            }
        }
    }

    internal sealed partial class Society
    {
        internal sealed partial class Day
        {
            string Actor(DayResident r) => "npc/" + Alias(world + "/" + r.Terms.Person);
            static string Tag(DayResident r) => "grant/" + Alias(r.Terms.Ticket);
            static string Target(DayResident r, string verb) => verb + "/" + Alias(r.Terms.Ticket);
            static string Place(Site s) => Alias(JsonSerializer.Serialize(s));

            object Window(DayResident r, DayWindow w, bool active)
            {
                var id=Target(r,w.Duty);
                return new { actorId=Actor(r), goalId="window/"+w.Start, authority=Tag(r),
                    revision=active ? 1 : 2, active, actionId=id, targetId=id, start=w.Start, end=w.End,
                    importance=80, urgency=20, interruptible=true };
            }

            async Task Withdraw(DayResident r)
            {
                foreach (var w in r.Windows)
                {
                    var result=await engine.Call("setCommitment",Window(r,w,false));
                    Require(result.GetProperty("applied").GetBoolean());
                }
                // Only this grant uses these two private endpoints. Withdrawing
                // access also prevents a return trip to a former assignment.
                if (r.Station==null) return;
                var bed=Place(r.Terms.Bed);
                var mill=Place(r.Station);
                foreach (var route in new[]{(bed,mill),(mill,bed)})
                {
                    var result=await engine.Call("setPassage",new {from=route.Item1,to=route.Item2,open=false,revision=1});
                    Require(result.GetProperty("applied").GetBoolean());
                }
            }

            async Task Configure()
            {
                foreach (var need in new[] { new Need("energy",0,3), new Need("task",0) })
                    await engine.Call("defineNeed", new { needId=need.Id, capacity=100, decay=0, weight=need.Weight });
                var sites = new List<object>();
                foreach (var r in plan.Residents)
                {
                    string actorId = Actor(r);
                    await engine.Call("bindActor", new { actorId, hostKey="resident/"+r.Terms.Person,
                        kind="villager", tags=new[] {Tag(r)}, capabilities=new[] {"witness"} });
                    await engine.Call("addNeed", new { actorId, needId="energy", level=r.Energy });
                    // A zero need triggers emergency work before the shift and spends a reserved mill use.
                    await engine.Call("addNeed", new { actorId, needId="task", level=100 });
                    foreach (string verb in new[] {"rest","mill"})
                    {
                        var site = verb=="rest" ? r.Terms.Bed : r.Station;
                        if (site==null) continue;
                        var other = verb=="rest" ? r.Station : r.Terms.Bed;
                        // Only disclose the routes between this resident's two authorized endpoints.
                        var id = Target(r,verb);
                        int capacity = r.Windows.Count(w => w.Duty==verb);
                        sites.Add(new { siteId=Place(site), neighbors=other==null ? Array.Empty<string>() : new[] {Place(other)},
                            targets=capacity==0 ? Array.Empty<string>() : new[] {id} });
                        if (capacity==0) continue;
                        // Units are attempts authorized by the schedule. Never copy physical stock.
                        await engine.Call("defineResource", new { resourceId=id, capacity });
                        var effects = verb=="rest" ? new[] {new Effect("energy",40)} :
                            new[] { new Effect("energy",-8), new Effect("task",100) };
                        await engine.Call("defineAction",new { actionId=id, version=1, resourceId=id, units=1,
                            requiredTag=Tag(r), duration=verb=="rest" ? r.SleepTicks : 2,
                            effects=effects.Select(e=>new { needId=e.NeedId, delta=e.Delta }) });
                        await engine.Call("supplyTarget", new { targetId=id, resourceId=id, revision=1, units=capacity });
                    }
                }
                await engine.Call("setupAutonomy", new { execution="host", sites });
                foreach (var r in plan.Residents)
                {
                    string actorId = Actor(r);
                    await engine.Call("enrollActor", new { actorId, home=Place(r.Start) });
                    foreach (var w in r.Windows)
                    {
                        string id = Target(r,w.Duty);
                        var result = await engine.Call("setCommitment",Window(r,w,true));
                        if (!result.GetProperty("applied").GetBoolean()) throw new InvalidDataException("Missing commitment.");
                        // The owner points out this resident's assigned destination. Only the game
                        // can subsequently confirm the walk, bed occupancy or physical production.
                        var site = w.Duty=="rest" ? r.Terms.Bed : r.Station;
                        var lead = await engine.Call("reportDirection", new { actorId, goalId="window/"+w.Start,
                            goalRevision=1, revision=1, tick=0, until=w.End, siteId=Place(site), targetId=id,
                            source=Tag(r), basis="reported" });
                        Require(lead.GetProperty("applied").GetBoolean());
                    }
                }
            }
        }
    }
}
