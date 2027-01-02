using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #745. Pure decisions for zero-stock camp tool provisioning and saw-gate feedback.
    internal static class CampTools
    {
        internal static Site PickAxeChest(Site tools, Site wornAxeChest, Site sawChest, Site emptyBenchChest, Func<Site, bool> isBench)
        {
            if (isBench == null) return null;
            foreach (var candidate in new[] { tools, wornAxeChest, sawChest, emptyBenchChest })
                if (candidate != null && isBench(candidate))
                    return candidate;
            return null;
        }

        internal static string MissingFlintAxeRaw(int axeHeads, int flints, int sticks, int incomingFlint = 0, int incomingSticks = 0)
        {
            if (axeHeads <= 0 && flints + incomingFlint <= 0) return "flint";
            if (sticks + incomingSticks <= 0) return "stick";
            return null;
        }

        internal static bool NeedsSawMessage(bool more, bool land, bool hasArborist, bool hasSaw, bool bare) =>
            !more && land && hasArborist && !hasSaw && !bare;

        // #941. What a building still lacks is a door or firewood, and nothing else but the handful of grass that belongs into the fireplace.
        internal static bool OnlyWood(IEnumerable<string> lacks) =>
            lacks.ToArray() is { Length: >0 } all && all.Any(kind => kind != "grass") && all.All(kind => kind.Split('.')[0] is "door" or "firewood" or "grass");

        internal static bool NeedsTimberTarget(bool rising, bool treeless) =>
            rising || treeless;

        internal static bool WaitsForBedsAfter(string plan, bool razes, bool hasBed) =>
            !razes && hasBed && !Ringwork.OfWall(plan);

        internal static bool ClearsCooldownOnNoPlace(bool hadOld, bool hadCraft, bool hadLarger) =>
            hadOld || hadCraft || hadLarger;

        // #657. Reserve firewood needed for hearths across all unfinished houses.
        internal static int FreeFirewood(int total, int reservedHearths, bool isTrunk) =>
            Math.Max(0, total - (isTrunk ? reservedHearths : 0));

        internal static Stock[] ReserveFirewood(Stock[] goods, int reservedHearths)
        {
            if (goods == null || goods.Length == 0 || reservedHearths <= 0) return goods;
            int keep = reservedHearths;
            var kept = new System.Collections.Generic.List<Stock>(goods.Length);
            foreach (var s in goods)
            {
                if (s.Code == "game:firewood" && keep > 0)
                {
                    int take = Math.Min(s.Count, keep);
                    keep -= take;
                    if (s.Count - take > 0) kept.Add(s with { Count = s.Count - take });
                }
                else kept.Add(s);
            }
            return kept.ToArray();
        }

        // #658. Only someone crafting out of the builder's chest blocks another crafter there.
        // Matches Resident.Grove ("sapling"), Resident.StonePath ("stonepath"), and Campfire.Order ("campfire").
        internal static bool IsMakingAtChest(string makes, Site goodsSite, Site trunk, bool mounted) =>
            !mounted && makes != null && goodsSite == trunk &&
            makes is not ("sapling" or "stonepath" or Garden.Work or "campfire" or Stew.Recipe) &&
            !Meat.Roasted(makes);

        // #660. During the first minute after start, incomplete terrain scans must not assume trees exist.
        internal static (bool Wooded, bool CacheLong) WoodedDecision(bool foundTree, bool cornersLoaded, bool grovesWhole, bool grovesHasTrees, long elapsedSinceStartMs)
        {
            if (foundTree || grovesHasTrees) return (true, true);
            if (cornersLoaded && grovesWhole) return (false, true);
            return elapsedSinceStartMs < 60000 ? (false, false) : (true, true);
        }

        // #685. A wood chest with at most 4 free slots counts as full enough to build ahead on collected timber/straw.
        internal static bool HasAheadStock(int logs, int grass, int maxEmptySlots, Func<bool> hasGrassPatch)
        {
            const int timber = 48, straw = 400, tight = 4;
            if (maxEmptySlots <= tight && (logs > 0 || grass > 0)) return true;
            return logs >= timber && (grass >= straw || hasGrassPatch?.Invoke() != true);
        }

        // #944. Persist replanned open workshops whose goods were already brought so a restart never provisions them twice.
        // Pattern-book closed workshops (pattern != null) provision in Furnish() instead of Bring(craft) and must not record moved markers.
        internal static bool ShouldRecordMovedWorkshop(string plan, string pattern, IReadOnlyDictionary<string, int> given) =>
            pattern == null && !string.IsNullOrWhiteSpace(plan) &&
            given != null && given.TryGetValue(plan, out int count) && count > 0;

        internal static string[] RecordMovedWorkshop(string[] moved, string plan)
        {
            if (string.IsNullOrWhiteSpace(plan)) return moved is { Length: > 0 } ? moved : null;
            return (moved ?? Array.Empty<string>()).Append(plan).ToArray();
        }

        internal static bool ConsumeMovedWorkshop(string[] moved, string plan, out string[] remaining)
        {
            if (moved == null || moved.Length == 0 || string.IsNullOrWhiteSpace(plan))
            {
                remaining = moved is { Length: > 0 } ? moved : null;
                return false;
            }
            int idx = Array.IndexOf(moved, plan);
            if (idx < 0)
            {
                remaining = moved;
                return false;
            }
            if (moved.Length == 1)
            {
                remaining = null;
                return true;
            }
            var next = new string[moved.Length - 1];
            if (idx > 0) Array.Copy(moved, 0, next, 0, idx);
            if (idx < moved.Length - 1) Array.Copy(moved, idx + 1, next, idx, moved.Length - idx - 1);
            remaining = next;
            return true;
        }
    }
}
