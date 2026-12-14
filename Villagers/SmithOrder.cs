using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    // Compare with the last accepted command, even after it settles. A delayed
    // retry must never consume another batch. Permission remains a separate check.
    internal static class SmithRequest
    {
        internal static bool Matches(string current,string previous) =>
            current=="" ? previous==null :
                Guid.TryParseExact(current,"N",out _) && current==previous;
    }

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            // Operation inputs are custody states. Only a measured host result advances one.
            static readonly (string verb,string result,string site)[] SmithOps = {
                ("haft","deposit","bench"), ("gather","smelt","yard"), ("heat","shape","forge"),
                ("cast","equip","mold"), ("smelt","cast","fire"), ("shape","haft","anvil"),
                ("equip","heat","bench")
            };
            internal static string SmithOutput(string stage) =>
                stage=="deposit" ? stage : SmithOps.Single(o=>o.verb==stage).result;

            int smithRevision;
            internal async Task<Step> NextSmith(string order,string stage)
            {
                if (failed || pending!=null || !Guid.TryParseExact(order,"N",out _))
                    throw new InvalidOperationException("Invalid smith ticket.");
                cancel.CancelAfter(TimeSpan.FromSeconds(12));
                try
                {
                    var places=SmithOps.Select(o=>o.site).Distinct().Append("store").ToArray();
                    if (millOrder==null)
                    {
                        if (stage!="gather" || engine!=null) throw new InvalidDataException("Inspect unfinished goods.");
                        await PrepareWork(order,"start",places);
                        await engine.Call("defineProcedure",new { id="smithing",version=1,
                            operations=SmithOps.Select(o=>new { id=o.verb,input=o.verb,output=o.result,duration=1,tool=o.site }) });
                        await engine.Call("openOrder",new { orderId=order,actorId=actor,subjectId=subject,quantity=1,
                            procedureId="smithing",version=1,condition=stage,final="deposit",destination="store",
                            authority="agreement",source="server",deadline=4000,importance=20 });
                    }
                    if (order!=millOrder) throw new InvalidDataException("Wrong smith order.");
                    ++smithRevision;
                    foreach (string siteId in places.Append("start"))
                        await engine.Call("reportFacility",new { actorId=actor,siteId,source="server",revision=smithRevision,
                            tick,access=true,accepting=siteId=="store",
                            tools=siteId is "store" or "start" ? Array.Empty<string>() : new[]{siteId} });
                    string site=stage=="deposit" ? "store" : SmithOps.Single(o=>o.verb==stage).site;
                    return await RequestWork(order, stage, site, 1, "smithing", SmithOutput, false);
                }
                catch { failed=true; throw; }
                finally { cancel.CancelAfter(System.Threading.Timeout.Infinite); }
            }
        }
    }
}
