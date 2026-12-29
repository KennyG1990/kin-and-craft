using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    internal enum VillageFeatureKind
    {
        Bed,
        Chest,
        Basket,
        Quern,
        Forge,
        Anvil,
        Oven,
        Firepit,
        Bloomery,
        Kiln,
        Shelter
    }

    internal sealed record VillageFeature(VillageFeatureKind Kind, int Dimension, int X, int Y, int Z, string Code, bool Usable);

    internal sealed record SettlementSnapshot(int Dimension, int CentreX, int CentreY, int CentreZ, long ComputedAtMs, VillageFeature[] Features)
    {
        internal int Count(VillageFeatureKind kind) => Features.Count(f => f.Kind == kind);
        internal IEnumerable<VillageFeature> OfKind(VillageFeatureKind kind) => Features.Where(f => f.Kind == kind);
    }

    internal static class SettlementLogic
    {
        internal const int HorizontalRadius = 48;
        internal const int VerticalRadius = 24;

        internal static readonly IReadOnlyList<string> AmbientIdleAnimations = new[]
        {
            "balanced-idlelook",
            "balanced-idlescratchhead",
            "balanced-watching",
            "balanced-idleyawn"
        };

        /// <summary>Checks whether block coordinates lie within the founded village perimeter.</summary>
        // More: how far outside of the border it may be.
        internal static bool InBounds(Site centre, int dimension, int x, int y, int z, int more = 0) =>
            centre != null && dimension == centre.Dimension &&
            Math.Abs(x - centre.X) <= HorizontalRadius + more &&
            Math.Abs(z - centre.Z) <= HorizontalRadius + more &&
            Math.Abs(y - centre.Y) <= VerticalRadius;

        /// <summary>Maps a Vintage Story block code to a known settlement feature kind.</summary>
        internal static VillageFeatureKind? ClassifyBlockCode(string blockCode)
        {
            if (string.IsNullOrWhiteSpace(blockCode)) return null;
            int colon = blockCode.IndexOf(':');
            string path = colon >= 0 ? blockCode[(colon + 1)..] : blockCode;
            if (path.StartsWith("bed-", StringComparison.Ordinal))
                return path.Contains("-feet-", StringComparison.Ordinal) ? null : VillageFeatureKind.Bed;
            if (path.StartsWith("chest-", StringComparison.Ordinal)) return VillageFeatureKind.Chest;
            if (path.StartsWith("stationarybasket-", StringComparison.Ordinal)) return VillageFeatureKind.Basket;
            if (path == "quern" || path.StartsWith("quern-", StringComparison.Ordinal)) return VillageFeatureKind.Quern;
            if (path == "forge" || path.StartsWith("forge-", StringComparison.Ordinal)) return VillageFeatureKind.Forge;
            if (path == "anvil" || path.StartsWith("anvil-", StringComparison.Ordinal)) return VillageFeatureKind.Anvil;
            if (path.StartsWith("clayoven-", StringComparison.Ordinal)) return VillageFeatureKind.Oven;
            if (path.StartsWith("firepit-", StringComparison.Ordinal)) return VillageFeatureKind.Firepit;
            if (path.StartsWith("bloomery-", StringComparison.Ordinal)) return VillageFeatureKind.Bloomery;
            if (path == "pitkiln" || path.StartsWith("pitkiln-", StringComparison.Ordinal)) return VillageFeatureKind.Kiln;
            return null;
        }

        /// <summary>Selects a deterministic ambient destination within the village snapshot.</summary>
        // So far away that they see nothing of the village.
        internal static bool Outside(SettlementSnapshot snapshot, int x, int y, int z) => snapshot?.Features?.Where(f => f.Usable && f.Dimension == snapshot.Dimension)
            .Select(f => Math.Pow(f.X - x, 2) + Math.Pow(f.Y - y, 2) + Math.Pow(f.Z - z, 2)).DefaultIfEmpty(0).Min() > 1600;

        internal static (int X, int Y, int Z)? ChooseAmbientDestination(
            SettlementSnapshot snapshot,
            bool preferShelter,
            int selfX,
            int selfY,
            int selfZ,
            int seed,
            params (int X, int Y, int Z)[] peerPositions)
        {
            if (snapshot == null || snapshot.Features == null) return null;
            static int DistSq((int X, int Y, int Z) a, int bx, int by, int bz)
            {
                int dx = a.X - bx, dy = a.Y - by, dz = a.Z - bz;
                return dx * dx + dy * dy + dz * dz;
            }

            if (preferShelter)
            {
                var shelters = snapshot.Features
                    .Where(f => f.Kind == VillageFeatureKind.Shelter && f.Usable && f.Dimension == snapshot.Dimension)
                    .OrderBy(f => Math.Abs(f.Y - selfY))
                    .ThenBy(f => DistSq((f.X, f.Y, f.Z), selfX, selfY, selfZ))
                    .ThenBy(f => f.X).ThenBy(f => f.Z)
                    .ToArray();
                if (shelters.Any(f => f.Y == selfY && DistSq((f.X, f.Y, f.Z), selfX, selfY, selfZ) <= 4))
                    return null;
                if (shelters.Length > 0)
                {
                    var free = shelters.Where(s => peerPositions == null ||
                        !peerPositions.Any(p => p.X == s.X && p.Y == s.Y && p.Z == s.Z)).ToArray();
                    var pool = free.Length > 0 ? free : shelters;
                    var pick = pool[Math.Abs(seed) % Math.Min(pool.Length, 4)];
                    return (pick.X, pick.Y, pick.Z);
                }
            }

            if (peerPositions != null && peerPositions.Length > 0 && (Math.Abs(seed) & 3) == 0)
            {
                var peer = peerPositions
                    .Where(p => { int d = DistSq(p, selfX, selfY, selfZ); return d >= 9 && d <= 900; })
                    .OrderBy(p => DistSq(p, selfX, selfY, selfZ))
                    .FirstOrDefault();
                if (peer != default) return peer;
            }

            var spots = snapshot.Features
                .Where(f => f.Usable && f.Dimension == snapshot.Dimension &&
                    DistSq((f.X, f.Y, f.Z), selfX, selfY, selfZ) is >= 9 and <= 1600)
                .OrderBy(f => f.Kind == VillageFeatureKind.Shelter ? 1 : 0)
                .ThenBy(f => f.X).ThenBy(f => f.Y).ThenBy(f => f.Z)
                .ToArray();
            // #402. From farther away they come back. Before, they stood there until the night or the rain.
            if (spots.Length == 0)
                spots = snapshot.Features.Where(f => f.Usable && f.Dimension == snapshot.Dimension && Outside(snapshot, selfX, selfY, selfZ))
                    .OrderBy(f => DistSq((f.X, f.Y, f.Z), selfX, selfY, selfZ)).ThenBy(f => f.X).ThenBy(f => f.Y).ThenBy(f => f.Z).Take(4).ToArray();
            if (spots.Length == 0) return null;
            var chosen = spots[Math.Abs(seed) % spots.Length];
            return (chosen.X, chosen.Y, chosen.Z);
        }

        /// <summary>Maps resident server state onto a verified stock villager rig animation code.</summary>
        // #319. What they do with their hands, by the step of their work and what they say about it. Null where the step says nothing.
        static string AtWork(string job,string step,string says)
        {
            if (Find.All.FirstOrDefault(f=>f.Doing==says) is { } find) return find.Moves;
            if (says.StartsWith("Levelling ",StringComparison.Ordinal) || says.StartsWith("Digging in",StringComparison.Ordinal)) return "balanced-mattock-till";
            if (says.StartsWith("Taking ",StringComparison.Ordinal) || says.StartsWith("Putting ",StringComparison.Ordinal) || says.StartsWith("Storing ",StringComparison.Ordinal)) return Chest;
            return step switch
            {
                "fetch" or "take_logs" or "take_goods" or "take_bricks" or "deposit" or "equip" or "stow_tool"=>Chest,
                "split"=>"balanced-melee-attack",
                "fish"=>"balanced-hoe-till",
                "make" or "collect"=>"balanced-tinkering-floor",
                "gather" when job!=""=>Chest, // Out of the chest at their workplace.
                "build"=>"balanced-hammer-forge",
                _=>null
            };
        }
        const string Chest="balanced-chest-idlestand";

        internal static (string Anim, bool Additive) ResolveAnimation(
            string job,
            string decision,
            string activity,
            string ambientAnim,
            bool sleeping,
            bool walking)
        {
            if (sleeping) return ("balanced-lie", false);
            if (walking || decision == "walk") return ("balanced-walk", false);

            string j = job ?? "";
            string d = decision ?? "";
            string a = activity ?? "";

            if (j == "smith" && (d == "shape" || a.StartsWith("Smithing copper", StringComparison.Ordinal)))
                return ("balanced-hammer-forge", true);
            if (j == "mill" && (d == "mill" || a == "Milling"))
                return ("balanced-mortar-grindstandtable", true);
            if (j == "cook" && (d is "cook" or "light" || a.StartsWith("Cooking", StringComparison.Ordinal)))
                return ("balanced-pot-stir", true);
            if (j == "arborist" && (d is "chop" or "fell" || a.StartsWith("Felling", StringComparison.Ordinal) || a.StartsWith("Chopping", StringComparison.Ordinal)))
                return ("balanced-melee-attack", true);
            if (j == "garden" && (d is "plant" or "check" || a.StartsWith("Planting", StringComparison.Ordinal)))
                return ("balanced-hoe-till", true);
            if (j == "weave" && (d is "spin" or "weave" || a.StartsWith("Spinning", StringComparison.Ordinal) || a.StartsWith("Weaving", StringComparison.Ordinal)))
                return ("balanced-spindle-spinsit", true);
            if (AtWork(j,d,a) is { } moves) return (moves, true);
            if (j is "workshop" or "carpentry" or "potter" or "glass" or "baker" or "builder" &&
                d != "" && d != "rest" && d != "eat")
                return ("balanced-tinkering-table", true);
            if (d == "rest" || a.StartsWith("Resting", StringComparison.Ordinal))
                return ("balanced-idleyawn", false);
            if (!string.IsNullOrEmpty(ambientAnim))
                return (ambientAnim, false);
            return ("", false);
        }
    }
}
