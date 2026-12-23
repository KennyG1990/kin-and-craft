using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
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

            internal Task<Step> NextCook(string order,string stage) =>
                NextSpecialist(JobOf("cook",order),stage);

            internal static string[] CookSitesForOrder() =>
                CookOps.Select(o=>o.site).Distinct().Append("store").ToArray();
        }
    }
}
