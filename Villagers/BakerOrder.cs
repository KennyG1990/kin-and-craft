using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    // Compare with the last accepted order so a delayed replay cannot start another batch.
    internal static class BakerRequest
    {
        internal static bool Matches(string current, string previous) =>
            current == "" ? previous == null :
                Guid.TryParseExact(current, "N", out _) && current == previous;
    }

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            static readonly (string verb, string result, string site)[] BakerOps = {
                ("gather", "mix_dough", "supply"),
                ("mix_dough", "preheat", "supply"),
                ("preheat", "wait_heat", "oven"),
                ("wait_heat", "load_dough", "oven"),
                ("load_dough", "bake", "oven"),
                ("bake", "stow_tool", "oven"),
                ("stow_tool", "deposit", "supply")
            };

            static readonly (string verb, string result, string site)[] RefillOps =
                new[] { ("refill", "gather", "supply") }.Concat(BakerOps).ToArray();

            internal static string BakerOutput(string stage) =>
                stage == "deposit" ? stage : RefillOps.Single(o => o.verb == stage).result;

            internal Task<Step> NextBaker(string order,string stage,bool refill=false) =>
                refill
                    ? NextSpecialist(order,stage,"baker","baking-refill","refill",RefillOps)
                    : NextSpecialist(order,stage,"baker","baking","gather",BakerOps);

            internal static string[] BakerSitesForOrder() =>
                BakerOps.Select(o=>o.site).Distinct().Append("store").ToArray();
        }
    }
}
