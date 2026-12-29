using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #674. Reuses a finished bloomery base or chimney left in the supply chest (or already placed at the site) when rebuilding.
    internal static class GlassParts
    {
        internal const string BasePath = "bloomerybase-north", ChimneyPath = "bloomerychimney", BrickPath = "burnedbrick-fire";
        internal const string BaseCode = "game:" + BasePath, ChimneyCode = "game:" + ChimneyPath, BrickCode = "game:" + BrickPath;
        internal const int BaseBricks = 8, ChimneyBricks = 4, StartingFirebricks = 36;

        internal sealed record RebuildPlan(int BricksNeeded, int BaseSlot, int ChimneySlot, bool BasePlaced, bool Ready, string Missing)
        {
            internal bool HaveBase => BaseSlot >= 0;
            internal bool HaveChimney => ChimneySlot >= 0;
        }

        internal static bool CanRebuildFrom(IEnumerable<Stock[]> chests, bool basePlaced)
        {
            var list = (chests ?? Enumerable.Empty<Stock[]>()).Where(c => c != null).ToArray();
            if (list.Length == 0) return false;
            bool hasBase = basePlaced || list.Any(c => c.Any(s => s.Code == BaseCode && s.Count >= 1));
            bool hasChimney = list.Any(c => c.Any(s => s.Code == ChimneyCode && s.Count >= 1));
            int needed = (hasBase ? 0 : BaseBricks) + (hasChimney ? 0 : ChimneyBricks);
            if (needed == 0) return true;
            int bricks = list.Sum(c => c.Where(s => s.Code == BrickCode).Sum(s => s.Count));
            return bricks >= needed;
        }

        internal static RebuildPlan Plan(Stock[] chest, bool basePlaced)
        {
            chest ??= Array.Empty<Stock>();
            int baseSlot = basePlaced ? -1 : Array.FindIndex(chest, s => s.Code == BaseCode && s.Count >= 1);
            int chimneySlot = Array.FindIndex(chest, s => s.Code == ChimneyCode && s.Count >= 1);
            bool needBase = !basePlaced && baseSlot < 0;
            bool needChimney = chimneySlot < 0;
            int bricks = (needBase ? BaseBricks : 0) + (needChimney ? ChimneyBricks : 0);
            bool hasBricks = bricks == 0 || Array.FindIndex(chest, s => s.Code == BrickCode && s.Count >= bricks) >= 0;
            string missing = hasBricks ? null
                : bricks == BaseBricks + ChimneyBricks ? $"{bricks} firebricks"
                : bricks == BaseBricks ? $"{bricks} firebricks or a bloomery base"
                : $"{bricks} firebricks or a bloomery chimney";
            return new RebuildPlan(bricks, baseSlot, chimneySlot, basePlaced, hasBricks, missing);
        }

        internal static int BestBricksNeeded(IEnumerable<Stock[]> chests, bool basePlaced)
        {
            var plans = (chests ?? Enumerable.Empty<Stock[]>()).Select(c => Plan(c, basePlaced)).ToArray();
            if (plans.Any(p => p.Ready)) return plans.Where(p => p.Ready).Min(p => p.BricksNeeded);
            if (plans.Length > 0) return plans.Min(p => p.BricksNeeded);
            return basePlaced ? ChimneyBricks : BaseBricks + ChimneyBricks;
        }

        internal static Trade RebuildTrade(Trade glassTrade, int bricksNeeded) =>
            (bricksNeeded > 0 ? glassTrade.With(bricksNeeded, BrickPath) : glassTrade) with { Kind = "spent", Name = "place of the last bloomery" };
    }
}
