using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            // #163. One order is one load: out of the chest, into the building, and what is left goes back.
            static readonly (string verb,string result,string site)[] BuilderOps = {
                ("gather","build","supply"), ("build","deposit","site")
            };

            internal static string BuilderOutput(string stage) =>
                stage=="deposit" ? stage : BuilderOps.Single(o=>o.verb==stage).result;

            internal Task<Step> NextBuilder(string order,string stage) => NextSpecialist(JobOf("builder",order),stage);

            internal static string[] BuilderSitesForOrder() => BuilderOps.Select(o=>o.site).Append("store").ToArray();
        }
    }
}
