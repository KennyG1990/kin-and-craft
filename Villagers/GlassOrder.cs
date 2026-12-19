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

            // A spent site and an intact furnace have different prerequisites.
            // Society Sim issues the work and travel steps for both.
            static readonly (string verb,string result,string site)[] ReplacementOps = new[]
            {
                ("take_bricks","craft_base","supply"),
                ("craft_base","craft_chimney","supply"),
                ("craft_chimney","place_base","supply"),
                ("place_base","place_chimney","bloomery"),
                ("place_chimney","gather","bloomery")
            }.Concat(GlassOps).ToArray();

            internal static string GlassOutput(string stage) =>
                stage == "deposit" ? stage : ReplacementOps.Single(o => o.verb == stage).result;

            internal Task<Step> NextGlass(string order,string stage,bool replacement=false) =>
                replacement
                    ? NextSpecialist(order,stage,"glass","glassmaking-rebuild","take_bricks",ReplacementOps)
                    : NextSpecialist(order,stage,"glass","glassmaking","gather",GlassOps);

            internal static string[] GlassSitesForOrder() =>
                GlassOps.Select(o=>o.site).Distinct().Append("store").ToArray();
        }
    }
}
