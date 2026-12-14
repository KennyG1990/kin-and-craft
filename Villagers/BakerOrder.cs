using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    // Compare with the last accepted order so a delayed replay cannot start another batch.
    internal static class BakerRequest
    {
        internal static bool Matches(string current, string previous) =>
            current == "" ? previous == null :
                Guid.TryParseExact(current, "N", out _) && current == previous;
    }

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            static readonly (string verb, string result, string site)[] BakerOps = {
                ("gather", "mix_dough", "supply"),
                ("mix_dough", "preheat", "supply"),
                ("preheat", "wait_heat", "oven"),
                ("wait_heat", "load_dough", "oven"),
                ("load_dough", "bake", "oven"),
                ("bake", "stow_tool", "oven"),
                ("stow_tool", "deposit", "supply")
            };

            internal static string BakerOutput(string stage) =>
                stage == "deposit" ? stage : BakerOps.Single(o => o.verb == stage).result;

            int bakerRevision;
            internal async Task<Step> NextBaker(string order, string stage)
            {
                if (failed || pending != null || !Guid.TryParseExact(order, "N", out _))
                    throw new InvalidOperationException("Invalid baker ticket.");
                cancel.CancelAfter(TimeSpan.FromSeconds(12));
                try
                {
                    var places = new[] { "supply", "oven", "store" };
                    if (millOrder == null)
                    {
                        if (stage != "gather" || engine != null) throw new InvalidDataException("Inspect unfinished baking.");
                        await PrepareWork(order, "start", places);
                        await engine.Call("defineProcedure", new { id = "baking", version = 1,
                            operations = BakerOps.Select(o => new { id = o.verb, input = o.verb, output = o.result, duration = 1, tool = o.site }) });
                        await engine.Call("openOrder", new { orderId = order, actorId = actor, subjectId = subject, quantity = 1,
                            procedureId = "baking", version = 1, condition = stage, final = "deposit", destination = "store",
                            authority = "agreement", source = "server", deadline = 2000, importance = 20 });
                    }
                    if (order != millOrder) throw new InvalidDataException("Wrong baker order.");
                    ++bakerRevision;
                    foreach (string siteId in places.Append("start"))
                        await engine.Call("reportFacility", new { actorId = actor, siteId, source = "server", revision = bakerRevision,
                            tick, access = true, accepting = siteId == "store",
                            tools = siteId is "store" or "start" ? Array.Empty<string>() : new[] { siteId } });
                    string site = stage == "deposit" ? "store" : BakerOps.Single(o => o.verb == stage).site;
                    return await RequestWork(order, stage, site, 1, "baking", BakerOutput, false);
                }
                catch { failed = true; throw; }
                finally { cancel.CancelAfter(System.Threading.Timeout.Infinite); }
            }
        }
    }
}
