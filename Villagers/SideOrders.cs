using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            // #187. From the store of somebody else to their own chest. It is part of every trade.
            static readonly (string verb,string result,string site)[] FetchOps = { ("fetch","deposit","from") };
            // #189. Logs out of the store, split beside the axe, and back as firewood.
            static readonly (string verb,string result,string site)[] SplitOps = { ("take_logs","split","logs"), ("split","deposit","tools") };

            // #202. They look at an empty room, and bring the things for their trade there. The rest of the load goes back.
            static readonly (string verb,string result,string site)[] FurnishOps = {
                ("look","gather","site"), ("gather","furnish","supply"), ("furnish","deposit","site")
            };

            internal static Job FurnishJob(string duty,string order) => new(order,duty,"furnishing","look",FurnishOps);
            internal static Job FetchJob(string duty,string order) => new(order,duty,"fetching","fetch",FetchOps);
            internal static Job SplitJob(string order) => new(order,"arborist","splitting","take_logs",SplitOps);
            internal static string[] SitesOf(Job job) => job.Operations.Select(o=>o.site).Append("store").Distinct().ToArray();
            internal Task<Step> NextOf(Job job,string stage) => NextSpecialist(job,stage);
        }
    }

    internal sealed partial record OrderNote
    {
        // What the simulation knows this order as.
        internal bool Furnishes => House!=null && Duty!="builder";
        internal bool Aside => Carries!=null || Furnishes; // No order of the trade itself.
        internal Job Job => Furnishes ? Society.Actions.FurnishJob(Duty,Ticket) : Carries==null ? Society.Actions.JobOf(Duty,Ticket,More) :
            Places.ContainsKey("from") ? Society.Actions.FetchJob(Duty,Ticket) : Society.Actions.SplitJob(Ticket);
    }
}
