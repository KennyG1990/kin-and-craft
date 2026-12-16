using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    // Compare with the last accepted order so a delayed replay cannot start another batch.
    internal static class PotterRequest
    {
        internal static bool Matches(string current, string previous) =>
            current == "" ? previous == null :
                Guid.TryParseExact(current, "N", out _) && current == previous;
    }

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            static readonly (string verb, string result, string site)[] PotterOps = {
                ("gather", "form", "supply"),
                ("form", "build_kiln", "bench"),
                ("build_kiln", "fire", "kiln"),
                ("fire", "retrieve", "kiln"),
                ("retrieve", "stow_tool", "kiln"),
                ("stow_tool", "deposit", "supply")
            };

            internal static string PotterOutput(string stage) =>
                stage == "deposit" ? stage : PotterOps.Single(o => o.verb == stage).result;

            internal Task<Step> NextPotter(string order,string stage) =>
                NextSpecialist(order,stage,"potter","pottery","gather",PotterOps);

            internal static string[] PotterSitesForOrder() =>
                PotterOps.Select(o=>o.site).Distinct().Append("store").ToArray();
        }
    }
}
