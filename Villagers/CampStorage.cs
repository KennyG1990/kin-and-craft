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

        // #853. How many more of these a chest takes when everything has arrived that is on its way there. Slots: what lies in each, or no code.
        // Kept: so many empty slots stay free for something else.
        internal static int Room(IReadOnlyCollection<(string Code, int Count)> slots, string code, System.Func<string, int> stack,
            IReadOnlyDictionary<string, int> coming = null, int kept = 0)
        {
            int Beside(string what) => slots.Where(s => s.Code == what).Sum(s => Math.Max(0, stack(what) - s.Count));
            int empty = slots.Count(s => s.Code == null) - kept;
            foreach (var (what, count) in coming ?? new Dictionary<string, int>())
                if (what != code) empty -= (Math.Max(0, count - Beside(what)) + stack(what) - 1) / stack(what);
            return Math.Max(0, Beside(code) + Math.Max(0, empty) * stack(code) - (coming?.GetValueOrDefault(code) ?? 0));
        }

        // #853, #880. Whether this is for the next part of the house, or something that they make it of. First: that part, which may be "wall.base". Earth comes as it is.
        internal static bool Serves(string first, string code, IEnumerable<string> raw) => first?.Split('.')[0] is not { } next || Material.Fits(next, code) ||
            next != "earth" && raw.Any(r => code.StartsWith(r, StringComparison.Ordinal));

        // #856. The village waits for a tree, and the chest of the wood cutter has no room for it. Says of one stack after the other whether it goes: first dry grass,
        // all but one stack, and without any to spare logs. So many logs stay that nobody fells a tree only to replace them. Needed: the wood that a building waits for.
        internal static System.Func<string, int, bool> Sheds(IReadOnlyCollection<(string Code, int Count)> stacks, string needed = null, int keep = 96)
        {
            int hay = stacks.Count(s => s.Code == Handwork.Grass) - 1;
            if (hay > 0) return (code, _) => code == Handwork.Grass && hay-- > 0;
            int logs = stacks.Where(s => Handwork.Star(s.Code, Handwork.Logs) != null).Sum(s => s.Count);
            return (code, count) =>
            {
                if (Handwork.Star(code, Handwork.Logs) is not { } wood || wood == needed || logs - count < keep) return false;
                logs -= count;
                return true;
            };
        }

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
