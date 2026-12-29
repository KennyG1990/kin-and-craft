using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    internal readonly record struct ToolSlot(string Code, int Count, int Durability);

    // #442. A shared chest's firestarter or tool may be worn by someone else or placed in another slot before gather.
    internal static class ToolRefresh
    {
        internal static bool Ready(ToolSlot slot, string code, int minDurability) =>
            slot.Count == 1 && slot.Code == code && slot.Durability >= minDurability;

        internal static (int Slot, int Durability)? Pick(IReadOnlyList<ToolSlot> chest, int[] slots, int good, string code, int minDurability)
        {
            if (good < 0 || good >= slots.Length) return null;
            int current = slots[good];
            if (current >= 0 && current < chest.Count && Ready(chest[current], code, minDurability))
                return (current, chest[current].Durability);
            for (int n = 0; n < chest.Count; n++)
            {
                if (!Ready(chest[n], code, minDurability)) continue;
                bool taken = false;
                for (int i = 0; i < slots.Length; i++)
                    if (i != good && slots[i] == n) { taken = true; break; }
                if (!taken) return (n, chest[n].Durability);
            }
            return null;
        }

        internal static int SlotIndex(int[] slots, int good, int count) =>
            slots != null && good >= 0 && good < slots.Length && slots[good] >= 0 && slots[good] < count ? slots[good] : -1;

        internal static int FreeSlot(int[] slots, int good, IReadOnlyList<bool> empty)
        {
            if (slots == null || empty == null || good < 0 || good >= slots.Length) return -1;
            int current = slots[good];
            if (current >= 0 && current < empty.Count && empty[current]) return -1;
            for (int n = 0; n < empty.Count; n++)
            {
                if (!empty[n]) continue;
                bool reserved = false;
                for (int i = 0; i < slots.Length; i++)
                    if (i != good && slots[i] == n) { reserved = true; break; }
                if (!reserved) return n;
            }
            return -1;
        }
    }
}
