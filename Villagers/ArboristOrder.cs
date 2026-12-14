using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    // Compare with the last accepted command, even after it settles. A delayed
    // retry must never harvest another tree. Permission remains a separate check.
    internal static class ArboristRequest
    {
        internal static bool Matches(string current, string previous) =>
            current == "" ? previous == null :
                Guid.TryParseExact(current, "N", out _) && current == previous;
    }

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            // Operation inputs are custody and timber states. Only a verified game result advances one.
            static readonly (string verb, string result, string site)[] ArboristOps = {
                ("equip", "fell", "tools"),
                ("fell", "collect", "tree"),
                ("collect", "stow_tool", "tree"),
                ("stow_tool", "deposit", "tools")
            };
            internal static string ArboristOutput(string stage) =>
                stage == "deposit" ? stage : ArboristOps.Single(o => o.verb == stage).result;

            int arboristRevision;
            internal async Task<Step> NextArborist(string order, string stage)
            {
                if (failed || pending != null || !Guid.TryParseExact(order, "N", out _))
                    throw new InvalidOperationException("Invalid arborist ticket.");
                cancel.CancelAfter(TimeSpan.FromSeconds(12));
                try
                {
                    var places = ArboristOps.Select(o => o.site).Distinct().Append("store").ToArray();
                    if (millOrder == null)
                    {
                        if (stage != "equip" || engine != null) throw new InvalidDataException("Inspect unfinished timber.");
                        await PrepareWork(order, "start", places);
                        await engine.Call("defineProcedure", new { id = "forestry", version = 1,
                            operations = ArboristOps.Select(o => new { id = o.verb, input = o.verb, output = o.result, duration = 1, tool = o.site }) });
                        await engine.Call("openOrder", new { orderId = order, actorId = actor, subjectId = subject, quantity = 1,
                            procedureId = "forestry", version = 1, condition = stage, final = "deposit", destination = "store",
                            authority = "agreement", source = "server", deadline = 2000, importance = 20 });
                    }
                    if (order != millOrder) throw new InvalidDataException("Wrong arborist order.");
                    ++arboristRevision;
                    foreach (string siteId in places.Append("start"))
                        await engine.Call("reportFacility", new { actorId = actor, siteId, source = "server", revision = arboristRevision,
                            tick, access = true, accepting = siteId == "store",
                            tools = siteId is "store" or "start" ? Array.Empty<string>() : new[] { siteId } });
                    string site = stage == "deposit" ? "store" : ArboristOps.Single(o => o.verb == stage).site;
                    return await RequestWork(order, stage, site, 1, "forestry", ArboristOutput, false);
                }
                catch { failed = true; throw; }
                finally { cancel.CancelAfter(System.Threading.Timeout.Infinite); }
            }
        }
    }
}
