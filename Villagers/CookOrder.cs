using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    // Compare with the last accepted order so a delayed replay cannot start another batch.
    internal static class CookRequest
    {
        internal static bool Matches(string current, string previous) =>
            current == "" ? previous == null :
                Guid.TryParseExact(current, "N", out _) && current == previous;
    }

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            static readonly (string verb, string result, string site)[] CookOps = {
                ("gather", "load", "supply"),
                ("load", "cook", "firepit"),
                ("cook", "stow_tool", "firepit"),
                ("stow_tool", "deposit", "supply")
            };

            internal static string CookOutput(string stage) =>
                stage == "deposit" ? stage : CookOps.Single(o => o.verb == stage).result;

            int cookRevision;
            internal async Task<Step> NextCook(string order, string stage)
            {
                if (failed || pending != null || !Guid.TryParseExact(order, "N", out _))
                    throw new InvalidOperationException("Invalid cook ticket.");
                cancel.CancelAfter(TimeSpan.FromSeconds(12));
                try
                {
                    var places = new[] { "supply", "firepit", "store" };
                    if (millOrder == null)
                    {
                        if (stage != "gather" || engine != null) throw new InvalidDataException("Inspect unfinished cooking.");
                        await PrepareWork(order, "start", places);
                        await engine.Call("defineProcedure", new { id = "cooking", version = 1,
                            operations = CookOps.Select(o => new { id = o.verb, input = o.verb, output = o.result, duration = 1, tool = o.site }) });
                        await engine.Call("openOrder", new { orderId = order, actorId = actor, subjectId = subject, quantity = 1,
                            procedureId = "cooking", version = 1, condition = stage, final = "deposit", destination = "store",
                            authority = "agreement", source = "server", deadline = 2000, importance = 20 });
                    }
                    if (order != millOrder) throw new InvalidDataException("Wrong cook order.");
                    ++cookRevision;
                    foreach (string siteId in places.Append("start"))
                        await engine.Call("reportFacility", new { actorId = actor, siteId, source = "server", revision = cookRevision,
                            tick, access = true, accepting = siteId == "store",
                            tools = siteId is "store" or "start" ? Array.Empty<string>() : new[] { siteId } });
                    string site = stage == "deposit" ? "store" : CookOps.Single(o => o.verb == stage).site;
                    return await RequestWork(order, stage, site, 1, "cooking", CookOutput, false);
                }
                catch { failed = true; throw; }
                finally { cancel.CancelAfter(System.Threading.Timeout.Infinite); }
            }
        }
    }
}
