using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed record DayIntent(string Person, string Ticket, string Token, string Verb,
        Site Destination, long Due, bool Waiting);
    internal sealed record DayResult(DayIntent Step, bool Success, Site Stop=null);
    internal sealed record DayMark(string Context, string Contract, long Batch, long Tick, string Digest);

    internal sealed partial class Society
    {
        // Single writer, one CLI and one batch counter. The host owns physical checks and
        // stores the returned mark with its save before exposing another physical step.
        internal sealed partial class Day : IDisposable
        {
            readonly CancellationTokenSource cancel = new();
            readonly DayPlan plan;
            readonly string world, root;
            readonly FileStream lease;
            Society engine;
            DayIntent[] steps = Array.Empty<DayIntent>();
            internal DayIntent[] Steps => steps.ToArray();
            readonly System.Collections.Generic.Dictionary<string,int> levels = new();
            readonly System.Collections.Generic.HashSet<string> withdrawn = new();
            int mapRevision;
            internal bool Permitted(DayResident r, Register roster, double hour) =>
                !withdrawn.Contains(r.Terms.Ticket) && roster.Active(r.Terms.Person,hour)==r.Grant;

            internal bool Changed(Register roster,double hour) => plan.Residents.Any(r=>
                !withdrawn.Contains(r.Terms.Ticket) && !Permitted(r,roster,hour));
            internal int Energy(string person) => levels[person];
            internal DayMark Mark { get; private set; }
            int busy;
            bool failed;

            static void Require(bool ok)
            {
                if (!ok) throw new InvalidDataException("Day timeline mismatch. Review the paired save.");
            }

            Day(DayPlan source)
            {
                plan = JsonSerializer.Deserialize<DayPlan>(JsonSerializer.Serialize(source));
                world = Alias(plan.World);
                root = Path.Combine(Home,"days",world);
                Directory.CreateDirectory(root);
                lease = new FileStream(Path.Combine(root,"writer"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            }

            internal static async Task<Day> Open(DayPlan plan, Register roster, double hour, DayMark previous=null)
            {
                Require(Installed);
                plan.Check(roster,hour,opening:previous==null);
                var day = new Day(plan);
                try
                {
                    day.cancel.CancelAfter(TimeSpan.FromSeconds(20));
                    await day.Start(previous);
                    Require(day.Mark.Tick<=plan.Clock(hour));
                    day.cancel.CancelAfter(Timeout.Infinite);
                    return day;
                }
                catch { day.Dispose(); throw; }
            }

            bool disposed;
            public void Dispose()
            {
                if (disposed) return;
                disposed=true;
                failed = true;
                cancel.Cancel();
                try { engine?.Dispose(); }
                finally { lease.Dispose(); cancel.Dispose(); }
            }

            async Task Observe()
            {
                var pending = new System.Collections.Generic.List<DayIntent>();
                int latestStop=0;
                foreach (var r in plan.Residents)
                {
                    var view = await engine.Call("autonomyStatus",new { actorId=Actor(r) });
                    Require(view.GetProperty("tick").GetInt64()==Mark.Tick &&
                        view.GetProperty("batch").GetInt64()==Mark.Batch &&
                        view.GetProperty("population").GetInt32()==plan.Residents.Length);
                    var actor = view.GetProperty("actor");
                    Require(actor.GetProperty("profile").GetProperty("actorId").GetString()==Actor(r));
                    // Read revocation back from the same checkpoint as the needs
                    // and pending steps. Never infer fresh rights from a rewind.
                    var goals=actor.GetProperty("goals").EnumerateArray().Select(g=>g.GetProperty("rule")).ToArray();
                    Require(goals.Length==r.Windows.Length);
                    bool active=goals[0].GetProperty("active").GetBoolean();
                    foreach (var window in r.Windows)
                    {
                        var goal=goals.Single(g=>g.GetProperty("goalId").GetString()=="window/"+window.Start);
                        Require(goal.GetProperty("authority").GetString()==Tag(r) &&
                            goal.GetProperty("active").GetBoolean()==active &&
                            goal.GetProperty("revision").GetInt32()==(active ? 1 : 2));
                    }
                    if (!active) withdrawn.Add(r.Terms.Ticket);
                    else Require(!withdrawn.Contains(r.Terms.Ticket));
                    // This day only revises terrain for confirmed final stops. Recover the
                    // revision from the engine checkpoint, including after a writer change.
                    if (actor.TryGetProperty("lastStop",out var stop))
                    {
                        Require(!active && !actor.TryGetProperty("step",out _) &&
                            stop.GetProperty("actorId").GetString()==Actor(r) &&
                            stop.GetProperty("siteId").GetString()==actor.GetProperty("place").GetString());
                        latestStop=Math.Max(latestStop,stop.GetProperty("mapRevision").GetInt32());
                    }
                    var state = await engine.Call("behaviorStatus",new { actorId=Actor(r),
                        targetId=Target(r,r.Windows[0].Duty) });
                    levels[r.Terms.Person] = state.GetProperty("levels").EnumerateArray()
                        .Single(x=>x.GetProperty("needId").GetString()=="energy").GetProperty("level").GetInt32();
                    if (!actor.TryGetProperty("step",out var step)) continue;
                    var dest = step.GetProperty("destination").GetString();
                    var site = dest==Place(r.Terms.Bed) ? r.Terms.Bed :
                        r.Station!=null && dest==Place(r.Station) ? r.Station : null;
                    Require(site!=null);
                    string verb = "walk";
                    if (step.TryGetProperty("actionId",out var action))
                    {
                        verb = site==r.Terms.Bed ? "rest" : "mill";
                        Require(step.GetProperty("purpose").GetString()=="act" &&
                            action.GetString()==Target(r,verb) && step.GetProperty("targetId").GetString()==Target(r,verb)
                            && actor.GetProperty("place").GetString()==dest);
                    }
                    else Require(step.GetProperty("contextId").GetString()==Mark.Context &&
                        step.GetProperty("purpose").GetString() is "seek" or "explore" or "return");
                    var token = step.GetProperty("token").GetString();
                    Require(token?.Length==64 && token.All(Uri.IsHexDigit));
                    pending.Add(new DayIntent(r.Terms.Person,r.Terms.Ticket,token,verb,site,
                        step.GetProperty("dueTick").GetInt64(),actor.GetProperty("waiting").GetBoolean()));
                }
                Require(mapRevision==0 || mapRevision==latestStop);
                mapRevision=latestStop;
                steps = pending.ToArray();
            }

            async Task StopJourney(DayResident r, DayResult result)
            {
                var s=result.Step;
                string origin=Place(s.Destination==r.Station ? r.Terms.Bed : r.Station);
                string destination=Place(s.Destination);
                // Endpoints are private to a grant. Sharing this waypoint across
                // grants would introduce a route into another person's workplace.
                string siteId="door/"+Alias(r.Terms.Ticket)+"/"+Place(result.Stop);
                async Task Apply(string op, object data)
                {
                    var reply=await engine.Call(op,data);
                    Require(reply.GetProperty("applied").GetBoolean());
                }
                await Apply("reviseHabitat",new {revision=++mapRevision,kind="add",siteId});
                foreach (var (from,to) in new[]{(origin,siteId),(siteId,destination)})
                {
                    await Apply("reviseHabitat",new {revision=++mapRevision,kind="connect",siteId=from,other=to,cost=1});
                    await Apply("setPassage",new {from,to,open=false,revision=1});
                }
                await Apply("stopJourney",new {world,eventId="stop/"+s.Token,actorId=Actor(r),revision=0,
                    token=s.Token,origin,destination,siteId,tick=Mark.Tick,mapRevision,reason="accessEnded"});
            }

            // Synchronous on the server thread. Reserve the right to perform one irreversible
            // effect before touching inventory. A crash after this point requires reconciliation.
            internal void BeginMill(DayIntent step, Register roster, double hour)
            {
                plan.Check(roster,hour);
                Require(!failed && Volatile.Read(ref busy)==0 && step is { Verb:"mill", Waiting:true } &&
                    plan.Residents.Any(r=>r.Terms.Person==step.Person && r.Terms.Ticket==step.Ticket &&
                        r.Station==step.Destination && Permitted(r,roster,hour)) &&
                    steps.Contains(step) && step.Due<=plan.Clock(hour) && Mark.Tick<=plan.Clock(hour) &&
                    JsonSerializer.Deserialize<DayMark>(File.ReadAllBytes(Latest))==Mark);
                using var claim = new FileStream(Claim(step),FileMode.CreateNew,FileAccess.Write);
                claim.Write(JsonSerializer.SerializeToUtf8Bytes(Mark));
                claim.Flush(true);
            }

            internal async Task Advance(Register roster, double hour, params DayResult[] outcomes)
            {
                Require(!failed && Interlocked.CompareExchange(ref busy,1,0)==0);
                try
                {
                    plan.Check(roster,hour);
                    long until = plan.Clock(hour);
                    var results = outcomes.ToList();
                    Require(until>=Mark.Tick && results.Select(x=>x.Step.Person).Distinct().Count()==results.Count);
                    foreach (var mill in steps.Where(s=>s.Verb=="mill" && File.Exists(Claim(s))))
                        Require(results.Any(r=>r.Success && r.Step==mill) &&
                            JsonSerializer.Deserialize<DayMark>(File.ReadAllBytes(Claim(mill)))==Mark);
                    foreach (var result in results)
                    {
                        var s = result.Step;
                        Require(steps.Contains(s));
                        if (result.Stop is { } stop)
                        {
                            var r=plan.Residents.Single(p=>p.Terms.Person==s.Person);
                            Require(!result.Success && s.Verb=="walk" && r.Station!=null &&
                                !withdrawn.Contains(s.Ticket) && !Permitted(r,roster,hour) &&
                                stop.Dimension==s.Destination.Dimension && stop!=r.Station && stop!=r.Terms.Bed);
                            continue;
                        }
                        Require(s.Waiting && s.Due<=until);
                        Require(!result.Success || s.Verb=="mill" ||
                            Permitted(plan.Residents.Single(r=>r.Terms.Person==s.Person),roster,hour));
                        if (s.Verb=="mill" && result.Success)
                            Require(File.Exists(Claim(s)));
                    }
                    cancel.CancelAfter(TimeSpan.FromSeconds(12));
                    foreach (var r in plan.Residents.Where(r=>!Permitted(r,roster,hour)))
                    {
                        // Never fabricate a receipt for unfinished work. A pending
                        // step can be refused only once the engine requests it.
                        var waiting=steps.SingleOrDefault(s=>s.Person==r.Terms.Person && s.Waiting);
                        if (waiting!=null && !results.Any(x=>x.Step==waiting))
                            results.Add(new DayResult(waiting,false));
                    }
                    foreach (var result in results)
                    {
                        var s = result.Step;
                        var resident=plan.Residents.Single(r=>r.Terms.Person==s.Person);
                        if (result.Stop!=null)
                        {
                            await StopJourney(resident,result);
                            continue;
                        }
                        var actorId = Actor(resident);
                        var receipt = await engine.Call("respondAutonomy",new { actorId,token=s.Token,success=result.Success });
                        string kind = receipt.GetProperty("kind").GetString();
                        Require(receipt.GetProperty("actorId").GetString()==actorId &&
                            receipt.GetProperty("step").GetProperty("token").GetString()==s.Token &&
                            (result.Success ? kind==(s.Verb=="walk" ? "arrived" : "completed") :
                                kind is "declined" or "blocked"));
                    }
                    foreach (var r in plan.Residents)
                        if (!withdrawn.Contains(r.Terms.Ticket) && !Permitted(r,roster,hour))
                            await Withdraw(r);
                    long batch = checked(Mark.Batch+1);
                    var page = await engine.Call("advanceAutonomy",new { batch, until, budget=128, contextId=Mark.Context });
                    long tick = page.GetProperty("tick").GetInt64();
                    Require(page.GetProperty("batch").GetInt64()==batch && tick>=Mark.Tick && tick<=until);
                    Mark = Mark with { Batch=batch, Tick=tick };
                    await Observe();
                    await Save();
                    cancel.CancelAfter(Timeout.Infinite);
                }
                catch { failed=true; throw; }
                finally { Volatile.Write(ref busy,0); }
            }
        }
    }
}
