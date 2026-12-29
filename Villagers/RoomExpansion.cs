using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample.Library;

namespace VillageSample
{
    // #600. Pure house-extension priority and fire-safety rules for family bedrooms, pantries, and workshops.
    internal enum ExtensionKind { None, Bedroom, Pantry, Workshop }

    internal sealed record ExtensionChoice(ExtensionKind Kind, string Trade = null);

    internal static class RoomExpansion
    {
        internal const int FullThreshold = 2;

        internal static bool IsHotTrade(string trade) => trade is "smith" or "potter" or "glass";

        internal static bool IsWorkshopTrade(string trade) =>
            trade is "smith" or "baker" or "glass" or "cook" or "potter" or "builder" or "arborist";

        internal static bool IsStrawRoofCode(string blockCode) =>
            !string.IsNullOrEmpty(blockCode) && (
                blockCode.Contains("thatch", StringComparison.OrdinalIgnoreCase) ||
                blockCode.Contains("straw", StringComparison.OrdinalIgnoreCase) ||
                blockCode.Contains("reed", StringComparison.OrdinalIgnoreCase));

        internal static bool CanAttachWorkshop(string trade, bool strawRoof) =>
            IsWorkshopTrade(trade) && !(IsHotTrade(trade) && strawRoof);

        internal static bool TouchesBed(IEnumerable<(int X, int Z)> addedGround, IEnumerable<(int X, int Z)> bedGround)
        {
            if (addedGround == null || bedGround == null) return false;
            var beds = bedGround as HashSet<(int X, int Z)> ?? bedGround.ToHashSet();
            if (beds.Count == 0) return false;
            foreach (var (x, z) in addedGround)
                if (beds.Contains((x, z)) || beds.Contains((x + 1, z)) || beds.Contains((x - 1, z)) ||
                    beds.Contains((x, z + 1)) || beds.Contains((x, z - 1)))
                    return true;
            return false;
        }

        // Priority (#600): beds for a growing family first, then food storage (first hut without chests or repeated full food chests), then trade workshop.
        internal static ExtensionChoice Choose(
            bool needsBedroom,
            bool canAddBedroom,
            bool hasFoodStorage,
            int foodChestFullCount,
            bool hasPantry,
            string residentTrade,
            bool workplaceFarOrOpen,
            bool hasWorkshop,
            bool strawRoof)
        {
            if (needsBedroom && canAddBedroom) return new(ExtensionKind.Bedroom);
            if (!hasPantry && (!hasFoodStorage || foodChestFullCount >= FullThreshold)) return new(ExtensionKind.Pantry);
            if (!hasWorkshop && workplaceFarOrOpen && CanAttachWorkshop(residentTrade, strawRoof))
                return new(ExtensionKind.Workshop, residentTrade);
            return new(ExtensionKind.None);
        }

        internal static bool PlanHasStrawRoof(Plan plan, IReadOnlyDictionary<string, string> used = null, Func<string, bool> styleIsStraw = null)
        {
            if (used != null && used.TryGetValue("roof", out string builtRoof) && IsStrawRoofCode(builtRoof)) return true;
            if (used != null && used.TryGetValue("flatroof", out string builtFlat) && IsStrawRoofCode(builtFlat)) return true;
            if (plan == null) return false;
            if (plan.Pieces.Any(p => p.Role == "roof") && plan.Style.TryGetValue("roof", out var roofs) && roofs.Any(IsStrawRoofCode)) return true;
            if (plan.Pieces.Any(p => p.Role == "flatroof") && plan.Style.TryGetValue("flatroof", out var flats) && flats.Any(IsStrawRoofCode)) return true;
            if (plan.Rooms.Length > 0 && styleIsStraw != null) return styleIsStraw(plan.Rooms[0]);
            if (plan.Pieces.Any(p => p.Role == "roof") && (used == null || !used.ContainsKey("roof")) && plan.Rooms.Length > 0 &&
                plan.Rooms[0].StartsWith("thatch-cobble ", StringComparison.Ordinal)) return true;
            return false;
        }

        internal static bool CanExtendFor(Plan plan, IReadOnlyDictionary<string, string> used, Library.Use use, int maxBeds = 8, Func<string, bool> styleIsStraw = null)
        {
            if (plan == null || plan.Rooms.Length < 3) return false;
            if (use == null || use.Of("bed") > 0) return plan.Pieces.Count(p => p.Role == "bed") + 2 <= maxBeds;
            bool hasPantry = false, hasWorkshop = false, hasNonBedMeeting = false;
            foreach (string line in plan.Rooms.Skip(1))
            {
                var w = line.Split(' ');
                if (w.Length != 7) continue;
                string uName = w[5].Replace('_', ' ');
                bool hasBed = w[6] != "-" && w[6].Split(',').Any(n => n.StartsWith("bed", StringComparison.Ordinal));
                if (uName is "pantry" or "cellar") hasPantry = true;
                else if (uName.EndsWith(" workshop", StringComparison.Ordinal)) hasWorkshop = true;
                else if (!hasBed && uName is not ("stairs" or "landing")) hasNonBedMeeting = true;
            }
            if (use.Stores) return !hasPantry;
            if (use.IsWorkshop)
            {
                if (hasWorkshop) return false;
                if (use.HotFire && (PlanHasStrawRoof(plan, used, styleIsStraw) || !hasNonBedMeeting)) return false;
            }
            return true;
        }
    }
}
