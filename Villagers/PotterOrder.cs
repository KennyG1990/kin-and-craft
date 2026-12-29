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
            static readonly (string verb, string result, string site)[] PotterOps = {
                ("gather", "form", "supply"),
                ("form", "build_kiln", "bench"),
                ("build_kiln", "fire", "kiln"),
                ("fire", "retrieve", "kiln"),
                ("retrieve", "stow_tool", "kiln"),
                ("stow_tool", "deposit", "supply")
            };

            static readonly (string verb, string result, string site)[] BrickKilnOps = {
                ("gather", "build_kiln", "supply"),
                ("build_kiln", "fire", "kiln"),
                ("fire", "retrieve", "kiln"),
                ("retrieve", "stow_tool", "kiln"),
                ("stow_tool", "deposit", "supply")
            };

            internal static string PotterOutput(string stage, bool bricks = false) =>
                stage == "deposit" ? stage : (bricks ? BrickKilnOps : PotterOps).Single(o => o.verb == stage).result;

            internal Task<Step> NextPotter(string order,string stage,bool bricks = false) =>
                NextSpecialist(JobOf("potter",order,bricks),stage);

            internal static string[] PotterSitesForOrder(bool bricks = false) =>
                (bricks ? BrickKilnOps : PotterOps).Select(o=>o.site).Distinct().Append("store").ToArray();
        }
    }
}
