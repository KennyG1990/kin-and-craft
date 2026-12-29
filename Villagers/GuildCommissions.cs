using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    internal sealed record CreatureSighting(
        string Species,
        string EntityCode,
        bool Juvenile,
        float Scale,
        string SizeTier,
        string Diet,
        string Activity,
        double Distance,
        double X,
        double Y,
        double Z,
        int Dimension,
        string WitnessName,
        double Hour);

    internal sealed record GuildCommission(
        string Species,
        string SizeTier,
        string Detail,
        double PostedHour,
        double ExpiresHour,
        Dictionary<string, int> GearBoosts);

    internal sealed record VillageLedgerEntry(
        string Key,
        double Hour,
        string Kind,
        string Detail,
        string WitnessId,
        string WitnessName,
        string Species,
        bool Apex,
        double ExpiresHour,
        Dictionary<string, int> GearBoosts = null);

    // Pure logic for zero-DLL Aetherkin creature sightings and Fang & Forge guild commissions (#815).
    internal static class GuildCommissions
    {
        internal const string SightingEvent = "aetherkin:village-sighting";
        internal const string DemandCacheKey = "aetherkin.society.demand";
        internal const string ActorsCacheKey = "aetherkin.society.actors";
        internal const string CommissionsCacheKey = "kinandcraft.guild.commissions";
        internal const string SightingKind = "sighting";
        internal const string CommissionKind = "commission";
        internal const int MaxLedgerEntries = 64;
        internal const int MaxDemandBoost = 12;
        internal const double SightingCooldownHours = 1.5;
        internal const double CommissionExpiryHours = 24.0;

        static readonly IReadOnlyDictionary<string, string> KnownSpecies =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["sovereignwyrm"] = "Sovereign Wyrm",
                ["aurelung"] = "Aurelung",
                ["prismwyvern"] = "Prism Wyvern",
                ["galewingmanta"] = "Galewing Manta",
                ["glacierstrigid"] = "Glacier Strigid",
                ["borealdragon"] = "Boreal Dragon",
                ["siroccodrake"] = "Sirocco Drake",
                ["tempestleviathan"] = "Tempest Leviathan",
                ["pyroclastwyvern"] = "Pyroclast Wyvern",
                ["canopystag"] = "Canopy Stag"
            };

        static readonly HashSet<string> ApexSpecies = new(StringComparer.OrdinalIgnoreCase)
        {
            "sovereignwyrm",
            "aurelung",
            "prismwyvern",
            "borealdragon",
            "siroccodrake",
            "tempestleviathan",
            "pyroclastwyvern"
        };

        static readonly HashSet<string> ApexTiers = new(StringComparer.OrdinalIgnoreCase)
        {
            "elder",
            "colossal",
            "apex",
            "crown"
        };

        static readonly string[] DraconicTokens =
        {
            "wyrm",
            "wyvern",
            "dragon",
            "drake",
            "leviathan",
            "aurelung"
        };

        internal static string FormatSpecies(string species)
        {
            string raw = (species ?? "").Trim();
            if (raw.Length == 0) return "Wild Creature";
            int colon = raw.IndexOf(':');
            if (colon >= 0 && colon + 1 < raw.Length) raw = raw[(colon + 1)..];
            if (KnownSpecies.TryGetValue(raw, out string known)) return known;
            var parts = raw.Split(new[] { '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "Wild Creature";
            return string.Join(" ", parts.Select(p => char.ToUpperInvariant(p[0]) + (p.Length > 1 ? p[1..].ToLowerInvariant() : "")));
        }

        internal static bool IsApex(CreatureSighting s)
        {
            if (s == null || s.Juvenile) return false;
            if (s.Scale >= 1.8f) return true;
            string tier = (s.SizeTier ?? "").Trim();
            if (tier.Length > 0 && ApexTiers.Contains(tier)) return true;
            string raw = (s.Species ?? "").Trim();
            int colon = raw.IndexOf(':');
            if (colon >= 0 && colon + 1 < raw.Length) raw = raw[(colon + 1)..];
            return ApexSpecies.Contains(raw);
        }

        static string SizePrefix(CreatureSighting s)
        {
            if (s == null) return "";
            if (s.Juvenile) return "Juvenile ";
            string tier = (s.SizeTier ?? "").Trim();
            if (tier.Length == 0 ||
                tier.Equals("mature", StringComparison.OrdinalIgnoreCase) ||
                tier.Equals("adult", StringComparison.OrdinalIgnoreCase))
                return "";
            return tier + " ";
        }

        static string Clamp48(string value)
        {
            string s = (value ?? "").Trim();
            if (s.Length <= 48) return s;
            int cut = s.LastIndexOf(' ', 48);
            return (cut > 12 ? s[..cut] : s[..48]).TrimEnd();
        }

        internal static string FormatSightingDetail(CreatureSighting s)
        {
            if (s == null) return "Wild Creature";
            int dist = (int)Math.Round(double.IsFinite(s.Distance) ? Math.Max(0, s.Distance) : 0);
            string suffix = $" ({dist}m)";
            string name = SizePrefix(s) + FormatSpecies(s.Species);
            string full = name + suffix;
            if (full.Length <= 48) return full;
            int room = Math.Max(8, 48 - suffix.Length);
            return (name.Length > room ? name[..room].TrimEnd() : name) + suffix;
        }

        internal static string FormatCommissionDetail(CreatureSighting s)
        {
            if (s == null) return "Hunt: Wild Creature";
            return Clamp48("Hunt: " + SizePrefix(s) + FormatSpecies(s.Species));
        }

        internal static string FormatWitnessReaction(string villageName, CreatureSighting s, bool postedCommission)
        {
            string witness = string.IsNullOrWhiteSpace(s?.WitnessName) ? "A villager" : s.WitnessName.Trim();
            string label = (SizePrefix(s) + FormatSpecies(s?.Species)).Trim();
            string article = label.Length > 0 && "aeiouAEIOU".Contains(label[0]) ? "an" : "a";
            int dist = (int)Math.Round(s != null && double.IsFinite(s.Distance) ? Math.Max(0, s.Distance) : 0);
            string village = string.IsNullOrWhiteSpace(villageName) ? "the village" : villageName.Trim();
            string line = $"{witness} sighted {article} {label} about {dist}m from {village}.";
            if (postedCommission) line += " The guild board posted a hunt commission.";
            return line;
        }

        internal static Dictionary<string, int> CommissionGearBoosts(CreatureSighting s)
        {
            string species = (s?.Species ?? "").ToLowerInvariant();
            bool draconic = (s?.Scale ?? 0f) >= 2.0f || DraconicTokens.Any(t => species.Contains(t, StringComparison.Ordinal));
            if (draconic)
            {
                return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                {
                    ["fangforge:harpoonbolt-steel"] = 4,
                    ["fangforge:harpoonbolt-piercing"] = 2,
                    ["fangforge:bomb-barrel"] = 2,
                    ["fangforge:snaretrap"] = 1,
                    ["fangforge:armorsphere-marrow"] = 2
                };
            }
            return new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["fangforge:snaretrap"] = 2,
                ["fangforge:bola-iron"] = 2,
                ["fangforge:bait-sedative"] = 2,
                ["fangforge:harpoonbolt-iron"] = 4,
                ["fangforge:armorsphere-bone"] = 2
            };
        }

        internal static (VillageLedgerEntry[] Entries, bool Added) AppendEntry(
            IEnumerable<VillageLedgerEntry> existing,
            VillageLedgerEntry entry,
            double cooldownHours = SightingCooldownHours)
        {
            var current = existing?.Where(e => e != null).ToArray() ?? Array.Empty<VillageLedgerEntry>();
            if (entry == null || string.IsNullOrWhiteSpace(entry.Kind) || string.IsNullOrWhiteSpace(entry.Species))
                return (current, false);
            bool duplicate = current.Any(e =>
                string.Equals(e.Kind, entry.Kind, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.Species, entry.Species, StringComparison.OrdinalIgnoreCase) &&
                Math.Abs(entry.Hour - e.Hour) < cooldownHours);
            if (duplicate) return (current, false);

            var updated = current
                .Append(entry)
                .OrderByDescending(e => e.Hour)
                .ThenBy(e => e.Key, StringComparer.Ordinal)
                .Take(MaxLedgerEntries)
                .ToArray();
            return (updated, true);
        }

        internal static GuildCommission[] ActiveCommissions(IEnumerable<VillageLedgerEntry> entries, double now)
        {
            if (entries == null) return Array.Empty<GuildCommission>();
            return entries
                .Where(e => e != null &&
                            string.Equals(e.Kind, CommissionKind, StringComparison.Ordinal) &&
                            e.Hour <= now &&
                            e.ExpiresHour > now)
                .OrderByDescending(e => e.Hour)
                .Select(e => new GuildCommission(
                    e.Species,
                    e.Apex ? "Apex" : "Standard",
                    e.Detail,
                    e.Hour,
                    e.ExpiresHour,
                    e.GearBoosts == null
                        ? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                        : new Dictionary<string, int>(e.GearBoosts, StringComparer.OrdinalIgnoreCase)))
                .ToArray();
        }

        internal static Dictionary<string, int> AggregateBoosts(IEnumerable<GuildCommission> active)
        {
            var totals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (active == null) return totals;
            foreach (var comm in active)
            {
                if (comm?.GearBoosts == null) continue;
                foreach (var kv in comm.GearBoosts)
                {
                    if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value <= 0) continue;
                    string key = kv.Key.ToLowerInvariant();
                    int sum = totals.GetValueOrDefault(key) + kv.Value;
                    totals[key] = Math.Min(sum, MaxDemandBoost);
                }
            }
            return totals;
        }

        internal static int EffectiveKeep(
            string code,
            int baseKeep,
            IReadOnlyDictionary<string, int> aetherDemand,
            IReadOnlyDictionary<string, int> commissionBoosts,
            bool aetherActive,
            bool fangActive)
        {
            int floor = Math.Clamp(baseKeep, 1, TradeFile.Most);
            if (string.IsNullOrWhiteSpace(code)) return floor;
            string normalized = code.ToLowerInvariant();
            int bonus = 0;

            if (aetherActive && aetherDemand != null && normalized.StartsWith("aetherkin:", StringComparison.OrdinalIgnoreCase))
            {
                if (TryGetIgnoreCase(aetherDemand, normalized, out int d) && d > 0)
                    bonus += Math.Min(d, MaxDemandBoost);
            }

            if (fangActive && commissionBoosts != null && normalized.StartsWith("fangforge:", StringComparison.OrdinalIgnoreCase))
            {
                if (TryGetIgnoreCase(commissionBoosts, normalized, out int b) && b > 0)
                    bonus += Math.Min(b, MaxDemandBoost);
            }

            return Math.Clamp(floor + Math.Min(bonus, MaxDemandBoost), floor, TradeFile.Most);
        }

        static bool TryGetIgnoreCase(IReadOnlyDictionary<string, int> map, string key, out int value)
        {
            if (map.TryGetValue(key, out value)) return true;
            foreach (var kv in map)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    value = kv.Value;
                    return true;
                }
            }
            value = 0;
            return false;
        }

        internal static string StatusSummary(int activeCommissions, int recentSightings)
        {
            if (activeCommissions <= 0 && recentSightings <= 0) return null;
            string Word(int n, string one, string many) => n == 1 ? $"{n} {one}" : $"{n} {many}";
            return $"Guild board active ({Word(activeCommissions, "open commission", "open commissions")}, {Word(recentSightings, "creature sighting", "creature sightings")})";
        }
    }
}
