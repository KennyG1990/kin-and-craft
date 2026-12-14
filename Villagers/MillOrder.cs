using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            // The subject is the worker's ticket. Only the server can attest actual custody.
            string millOrder, subject, input, output;
            long batch;
            internal int? ConfirmedEnergy { get; private set; }
            internal int MeasuredTrips { get; private set; }
            internal bool AlreadyAtTarget { get; init; }
            internal bool DestinationFull { get; set; }

            static string Place(string stage) => stage switch {
                "fetch" => "supply", "load" or "grind" or "collect" => "mill", "deposit" => "store",
                _ => throw new InvalidDataException("Unknown physical stage.")
            };

            async Task PrepareWork(string order, string origin, string[] places)
            {
                await Start();
                millOrder = order;
                subject = "ticket/" + order;
                await engine.Call("defineResource", new { resourceId="pause", capacity=1 });
                await engine.Call("defineAction", new { actionId="rest", version=1, resourceId="pause", units=1,
                    duration=40, effects=new[] { new { needId="energy", delta=40 } } });
                await engine.Call("supplyTarget", new { targetId="pause", resourceId="pause", revision=1, units=1 });
                // Logical destinations are candidates. Traversal still has to succeed in the actual world.
                await engine.Call("setupAutonomy", new { execution="host", retention=512,
                    sites=places.Append("start").Select(siteId => new { siteId,
                        neighbors=places.Where(p => p != siteId), targets=siteId==origin ? new[] { "pause" } : Array.Empty<string>() }) });
                await engine.Call("enrollActor", new { actorId=actor, home=origin });
                await engine.Call("setRouteLearning", new { actorId=actor, revision=1, context="onfoot" });
            }

            async Task OpenMill(string order, string stage, int duration)
            {
                if (!Guid.TryParseExact(order, "N", out _) || duration < 1 || duration > 32 || engine != null)
                    throw new InvalidDataException("Invalid mill ticket.");
                await PrepareWork(order,AlreadyAtTarget ? Place(stage) : "start",new[] { "supply","mill","store" });
                var places = new[] { "supply", "mill", "store" };
                // Unordered recipe transitions. No local queue or next-action scoring.
                await engine.Call("defineProcedure", new { id="milling", version=1, operations=new object[] {
                    new { id="collect", input="collect", output="deposit", duration=1, tool="quern" },
                    new { id="fetch", input="fetch", output="load", duration=1, tool="stock" },
                    new { id="grind", input="grind", output="collect", duration, tool="quern",
                        effects=new[] { new { needId="energy", delta=-8 } } },
                    new { id="load", input="load", output="grind", duration=1, tool="quern" }
                }});
                await engine.Call("openOrder", new { orderId=order, actorId=actor, subjectId=subject, quantity=1,
                    procedureId="milling", version=1, condition=stage, final="deposit", destination="store",
                    authority="agreement", source="server", deadline=500, importance=20 });
                foreach (string siteId in places.Append("start"))
                {
                    var tools = siteId switch {
                        "supply" when stage=="fetch" => new[] { "stock" },
                        "mill" when stage!="deposit" => new[] { "quern" },
                        _ => Array.Empty<string>()
                    };
                    await engine.Call("reportFacility", new { actorId=actor, siteId, source="server", revision=1,
                        tick=0, access=true, accepting=siteId=="store", tools });
                }
            }

            async Task Advance(long until)
            {
                if (until <= tick) return;
                var page = await engine.Call("advanceAutonomy", new { batch=++batch, until, budget=32 });
                if (!page.GetProperty("caughtUp").GetBoolean()) throw new InvalidDataException("Incomplete advance.");
                tick = until;
            }

            internal async Task<Step> NextMill(string order, string stage, int duration)
            {
                if (failed || pending != null) throw new InvalidOperationException("Unsettled work.");
                cancel.CancelAfter(TimeSpan.FromSeconds(12));
                try
                {
                    string site = Place(stage);
                    if (millOrder == null) await OpenMill(order, stage, duration);
                    if (order != millOrder) throw new InvalidDataException("Wrong order.");
                    if (resurvey)
                    {
                        if (stage!="grind") throw new InvalidDataException("Interrupted batch changed.");
                        await engine.Call("reportFacility", new { actorId=actor, siteId="mill", source="server",
                            revision=++millRevision, tick, access=true, accepting=false, tools=new[] { "quern" } });
                        resurvey=false;
                    }
                    return await RequestWork(order, stage, site, duration, "milling",
                        s => s switch { "fetch" => "load", "load" => "grind", "grind" => "collect", _ => "deposit" }, true);
                }
                catch { failed=true; throw; }
                finally { cancel.CancelAfter(System.Threading.Timeout.Infinite); }
            }

            async Task<Step> RequestWork(string order, string stage, string site, int duration, string procedureId, Func<string, string> nextOutput, bool allowRest)
            {
                long start = tick;
                await Advance(start + 1);
                var status = await engine.Call("autonomyStatus", new { actorId=actor });
                var person = status.GetProperty("actor");
                if (person.GetProperty("profile").GetProperty("actorId").GetString()!=actor ||
                    !person.TryGetProperty("step", out var s)) throw new InvalidDataException("No authorized step.");
                var purpose = s.GetProperty("purpose").GetString();
                string destination = s.GetProperty("destination").GetString();
                var token = s.GetProperty("token").GetString();
                long due = s.GetProperty("dueTick").GetInt64();
                string verb;
                input = output = null;
                if (allowRest && purpose=="act" && destination==person.GetProperty("place").GetString() &&
                    s.GetProperty("actionId").GetString()=="rest" && s.GetProperty("targetId").GetString()=="pause")
                    verb = "rest";
                else if (purpose=="seek" && destination==site && !s.TryGetProperty("work",out _))
                    verb = "walk";
                else
                {
                    var w = s.GetProperty("work");
                    input = w.GetProperty("input").GetString();
                    output = w.GetProperty("output").GetString();
                    verb = purpose=="deliver" ? "deposit" : w.GetProperty("operation").GetString();
                    if (destination!=site || person.GetProperty("place").GetString()!=site ||
                        w.GetProperty("orderId").GetString()!=order || w.GetProperty("subjectId").GetString()!=subject ||
                        w.GetProperty("quantity").GetInt32()!=1 || w.GetProperty("source").GetString()!="server" ||
                        w.GetProperty("procedureId").GetString()!=procedureId || w.GetProperty("version").GetInt32()!=1 ||
                        purpose!=(stage=="deposit" ? "deliver" : "operate") || input!=stage || verb!=stage ||
                        output!=nextOutput(stage))
                        throw new InvalidDataException("Unverified work request.");
                }
                int length = verb=="rest" ? 40 : verb=="grind" ? duration : 1;
                if (string.IsNullOrEmpty(token) || due!=start+length) throw new InvalidDataException("Invalid work timing.");
                return pending = new Step(actor,context,++turn,token,destination,new Offer(verb,destination,length,0),due,0);
            }

            async Task<string> ConfirmMillStep(Step step, bool success, long elapsed)
            {
                var verb = step.Offer.Verb;
                if (success && elapsed < step.Offer.Duration) throw new InvalidDataException("Premature confirmation.");
                // NextMill advanced the first tick to obtain the intent.
                await Advance(tick + Math.Max(0,elapsed-1));
                object data = new { actorId=actor, token=step.Token, success };
                if (verb=="walk" && success)
                    data = new { actorId=actor, token=step.Token, success, elapsed };
                if (input!=null)
                {
                    object work = success ?
                        new { orderId=millOrder, subjectId=subject, quantity=1, siteId=step.Target, source="server", condition=output } :
                        new { orderId=millOrder, subjectId=subject, quantity=1, siteId=step.Target, source="server",
                            condition=input, failure=verb=="deposit" && DestinationFull ? "destinationFull" : "interrupted" };
                    data = new { actorId=actor, token=step.Token, success, work };
                }
                var result = await engine.Call("respondAutonomy",data);
                string kind = result.GetProperty("kind").GetString();
                if (result.GetProperty("actorId").GetString()!=actor ||
                    result.GetProperty("step").GetProperty("token").GetString()!=step.Token ||
                    (success ? kind!=(verb switch { "walk"=>"arrived", "deposit"=>"delivered", "rest"=>"completed", _=>"processed" })
                        : kind is not ("refused" or "declined" or "blocked")))
                    throw new InvalidDataException("Conflicting work receipt.");
                if (success && verb=="walk")
                {
                    var route = await engine.Call("routeStatus",new { actorId=actor, siteId=step.Target });
                    MeasuredTrips=route.GetProperty("history").GetArrayLength();
                }
                if (verb is "rest" or "grind")
                {
                    var state = await engine.Call("behaviorStatus",new { actorId=actor, targetId="pause" });
                    ConfirmedEnergy=state.GetProperty("levels").EnumerateArray()
                        .Single(n => n.GetProperty("needId").GetString()=="energy").GetProperty("level").GetInt32();
                }
                await engine.Call("save", new { });
                pending=null;
                return success ? "completed" : "declined";
            }
        }
    }
}
