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

            internal Task<Step> NextCook(string order,string stage) =>
                NextSpecialist(order,stage,"cook","cooking","gather",CookOps);

            internal static string[] CookSitesForOrder() =>
                CookOps.Select(o=>o.site).Distinct().Append("store").ToArray();
        }
    }
}
