using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #581. A village builds a glasshouse only when it has a glassmaker and real glass (never with wall blocks in its panes).
    internal static class Glasshouse
    {
        internal const string Plan = "greenhouse";

        internal static bool Is(string plan) => string.Equals(plan, Plan, StringComparison.OrdinalIgnoreCase);

        internal static bool MayPlan(bool hasGlassmaker, int glassCount, bool hasFurnaceAndQuartz, bool alreadyExists) =>
            !alreadyExists && hasGlassmaker && (glassCount > 0 || hasFurnaceAndQuartz);

        internal static bool Stands(string role, string code, bool keepGlass) =>
            keepGlass && Material.Pane(role) ? Material.Fits("window", code) : Material.Stands(role, code);

        internal static int CountGlass(IEnumerable<Stock> stocks) =>
            stocks?.Where(s => s.Code != null && Material.Fits("window", Codes.Short(s.Code))).Sum(s => s.Count) ?? 0;

        internal static bool AllowsBlock(bool isSolidAll, bool isGlassMaterial, string plainCode, string role, bool keepGlass) =>
            keepGlass && Material.Pane(role) ? isSolidAll && (isGlassMaterial || Stands(role, plainCode ?? "", true)) : Stands(role, plainCode ?? "", false);

        internal static bool CancelUnpacked(string plan, bool land, bool razes) => !land && !razes && !Is(plan);

        internal static bool Gathers(string plan, bool land) => land || Is(plan);
    }
}
