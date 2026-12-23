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
            // Operation inputs are custody and timber states. Only a verified game result advances one.
            static readonly (string verb, string result, string site)[] ArboristOps = {
                ("equip", "fell", "tools"),
                ("fell", "collect", "tree"),
                ("collect", "stow_tool", "tree"),
                ("stow_tool", "deposit", "tools")
            };
            internal static string ArboristOutput(string stage) =>
                stage == "deposit" ? stage : ArboristOps.Single(o => o.verb == stage).result;

            internal Task<Step> NextArborist(string order,string stage) =>
                NextSpecialist(JobOf("arborist",order),stage);

            internal static string[] ArboristSitesForOrder() =>
                ArboristOps.Select(o=>o.site).Distinct().Append("store").ToArray();
        }
    }
}
