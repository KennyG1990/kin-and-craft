using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #555. Protects wood cutter stores from dirt, stones, and non-timber clutter while letting
    // dedicated camp stores and house chests hold general finds.
    internal static class CampStorage
    {
        internal const int TimberReserve = 4;

        internal static bool IsTimber(string code) => code != null &&
            (Handwork.Star(code, Handwork.Logs) != null ||
             code is "stick" or "firewood" or Handwork.Grass ||
             code.StartsWith("treeseed-", StringComparison.Ordinal));

        internal static int FreeFor(int emptySlots, bool isTimberStore, bool itemIsTimber, int reserve = TimberReserve) =>
            isTimberStore && !itemIsTimber ? Math.Max(0, emptySlots - reserve) : Math.Max(0, emptySlots);

        internal static bool AcceptsNonTimber(int emptySlots, bool canMergeIntoExisting, bool isTimberStore, int reserve = TimberReserve) =>
            isTimberStore
                ? (canMergeIntoExisting ? emptySlots >= reserve : emptySlots > reserve)
                : (emptySlots > 0 || canMergeIntoExisting);

        // Prefer dedicated non-timber storehouse chests before falling back to any arborist timber chest.
        internal static Site[] OrderPiles(IEnumerable<Site> barnChests, Site fallbackHeap, IReadOnlyCollection<Site> timberStores)
        {
            var seen = new HashSet<Site>();
            var list = new List<Site>();
            if (barnChests != null)
                foreach (var c in barnChests)
                    if (c != null && seen.Add(c)) list.Add(c);
            if (fallbackHeap != null && seen.Add(fallbackHeap))
                list.Add(fallbackHeap);
            if (timberStores == null || timberStores.Count == 0) return list.ToArray();
            return list.OrderBy(c => timberStores.Contains(c)).ToArray();
        }
    }
}
