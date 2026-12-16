using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    // Compare with the last accepted order so a delayed replay cannot start another batch.
    internal static class GlassRequest
    {
        internal static bool Matches(string current, string previous) =>
            current == "" ? previous == null :
                Guid.TryParseExact(current, "N", out _) && current == previous;
    }

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            static readonly (string verb, string result, string site)[] GlassOps = {
                ("gather", "load", "supply"),
                ("load", "fire", "bloomery"),
                ("fire", "break_bloomery", "bloomery"),
                ("break_bloomery", "collect", "bloomery"),
                ("collect", "stow_tool", "bloomery"),
                ("stow_tool", "deposit", "supply")
            };

            internal static string GlassOutput(string stage) =>
                stage == "deposit" ? stage : GlassOps.Single(o => o.verb == stage).result;

            internal Task<Step> NextGlass(string order,string stage) =>
                NextSpecialist(order,stage,"glass","glassmaking","gather",GlassOps);

            internal static string[] GlassSitesForOrder() =>
                GlassOps.Select(o=>o.site).Distinct().Append("store").ToArray();
        }
    }
}
