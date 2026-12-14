using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    // Compare with the last accepted order so a delayed replay cannot start another batch.
    internal static class PotterRequest
    {
        internal static bool Matches(string current, string previous) =>
            current == "" ? previous == null :
                Guid.TryParseExact(current, "N", out _) && current == previous;
    }

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            static readonly (string verb, string result, string site)[] PotterOps = {
                ("gather", "form", "supply"),
                ("form", "build_kiln", "bench"),
                ("build_kiln", "fire", "kiln"),
                ("fire", "retrieve", "kiln"),
                ("retrieve", "stow_tool", "kiln"),
                ("stow_tool", "deposit", "supply")
            };

            internal static string PotterOutput(string stage) =>
                stage == "deposit" ? stage : PotterOps.Single(o => o.verb == stage).result;

            int potterRevision;
            internal async Task<Step> NextPotter(string order, string stage)
            {
                if (failed || pending != null || !Guid.TryParseExact(order, "N", out _))
                    throw new InvalidOperationException("Invalid potter ticket.");
                cancel.CancelAfter(TimeSpan.FromSeconds(12));
                try
                {
                    var places = new[] { "supply", "bench", "kiln", "store" };
                    if (millOrder == null)
                    {
                        if (stage != "gather" || engine != null) throw new InvalidDataException("Inspect unfinished pottery.");
                        await PrepareWork(order, "start", places);
                        await engine.Call("defineProcedure", new { id = "pottery", version = 1,
                            operations = PotterOps.Select(o => new { id = o.verb, input = o.verb, output = o.result, duration = 1, tool = o.site }) });
                        await engine.Call("openOrder", new { orderId = order, actorId = actor, subjectId = subject, quantity = 1,
                            procedureId = "pottery", version = 1, condition = stage, final = "deposit", destination = "store",
                            authority = "agreement", source = "server", deadline = 2000, importance = 20 });
                    }
                    if (order != millOrder) throw new InvalidDataException("Wrong potter order.");
                    ++potterRevision;
                    foreach (string siteId in places.Append("start"))
                        await engine.Call("reportFacility", new { actorId = actor, siteId, source = "server", revision = potterRevision,
                            tick, access = true, accepting = siteId == "store",
                            tools = siteId is "store" or "start" ? Array.Empty<string>() : new[] { siteId } });
                    string site = stage == "deposit" ? "store" : PotterOps.Single(o => o.verb == stage).site;
                    return await RequestWork(order, stage, site, 1, "pottery", PotterOutput, false);
                }
                catch { failed = true; throw; }
                finally { cancel.CancelAfter(System.Threading.Timeout.Infinite); }
            }
        }
    }
}
