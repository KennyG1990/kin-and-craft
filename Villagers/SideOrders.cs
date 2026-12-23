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

            internal static Job FetchJob(string duty,string order) => new(order,duty,"fetching","fetch",FetchOps);
            internal static Job SplitJob(string order) => new(order,"arborist","splitting","take_logs",SplitOps);
            internal static string[] SitesOf(Job job) => job.Operations.Select(o=>o.site).Append("store").ToArray();
            internal Task<Step> NextOf(Job job,string stage) => NextSpecialist(job,stage);
        }
    }

    internal sealed partial record OrderNote
    {
        // What the simulation knows this order as.
        internal Job Job => Carries==null ? Society.Actions.JobOf(Duty,Ticket,More) :
            Places.ContainsKey("from") ? Society.Actions.FetchJob(Duty,Ticket) : Society.Actions.SplitJob(Ticket);
    }
}
