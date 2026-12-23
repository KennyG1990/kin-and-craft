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
            // Operation inputs are custody states. Only a measured host result advances one.
            static readonly (string verb,string result,string site)[] SmithOps = {
                ("haft","deposit","bench"), ("gather","smelt","yard"), ("heat","shape","forge"),
                ("cast","equip","mold"), ("smelt","cast","fire"), ("shape","haft","anvil"),
                ("equip","heat","bench")
            };
            internal static string SmithOutput(string stage) =>
                stage=="deposit" ? stage : SmithOps.Single(o=>o.verb==stage).result;

            internal Task<Step> NextSmith(string order,string stage) =>
                NextSpecialist(JobOf("smith",order),stage);

            internal static string[] SmithSitesForOrder() =>
                SmithOps.Select(o=>o.site).Distinct().Append("store").ToArray();
        }
    }
}
