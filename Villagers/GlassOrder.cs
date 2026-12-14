using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    // Compare with the last accepted order so a delayed replay cannot start another batch.
    internal static class GlassRequest
    {
        internal static bool Matches(string current, string previous) =>
            current == "" ? previous == null :
                Guid.TryParseExact(current, "N", out _) && current == previous;
    }

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            static readonly (string verb, string result, string site)[] GlassOps = {
                ("gather", "load", "supply"),
                ("load", "fire", "bloomery"),
                ("fire", "break_bloomery", "bloomery"),
                ("break_bloomery", "collect", "bloomery"),
                ("collect", "stow_tool", "bloomery"),
                ("stow_tool", "deposit", "supply")
            };

            internal static string GlassOutput(string stage) =>
                stage == "deposit" ? stage : GlassOps.Single(o => o.verb == stage).result;

            int glassRevision;
            internal async Task<Step> NextGlass(string order, string stage)
            {
                if (failed || pending != null || !Guid.TryParseExact(order, "N", out _))
                    throw new InvalidOperationException("Invalid glassmaker ticket.");
                cancel.CancelAfter(TimeSpan.FromSeconds(12));
                try
                {
                    var places = new[] { "supply", "bloomery", "store" };
                    if (millOrder == null)
                    {
                        if (stage != "gather" || engine != null) throw new InvalidDataException("Inspect unfinished glassmaking.");
                        await PrepareWork(order, "start", places);
                        await engine.Call("defineProcedure", new { id = "glassmaking", version = 1,
                            operations = GlassOps.Select(o => new { id = o.verb, input = o.verb, output = o.result, duration = 1, tool = o.site }) });
                        await engine.Call("openOrder", new { orderId = order, actorId = actor, subjectId = subject, quantity = 1,
                            procedureId = "glassmaking", version = 1, condition = stage, final = "deposit", destination = "store",
                            authority = "agreement", source = "server", deadline = 2000, importance = 20 });
                    }
                    if (order != millOrder) throw new InvalidDataException("Wrong glassmaker order.");
                    ++glassRevision;
                    foreach (string siteId in places.Append("start"))
                        await engine.Call("reportFacility", new { actorId = actor, siteId, source = "server", revision = glassRevision,
                            tick, access = true, accepting = siteId == "store",
                            tools = siteId is "store" or "start" ? Array.Empty<string>() : new[] { siteId } });
                    string site = stage == "deposit" ? "store" : GlassOps.Single(o => o.verb == stage).site;
                    return await RequestWork(order, stage, site, 1, "glassmaking", GlassOutput, false);
                }
                catch { failed = true; throw; }
                finally { cancel.CancelAfter(System.Threading.Timeout.Infinite); }
            }
        }
    }
}
