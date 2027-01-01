using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace VillageSample
{
    // Metadata, interaction catalog, and tooltip formatting for linked Moshine mods shown on the K-menu Mods page.
    internal static class ModInteractions
    {
        sealed record Entry(string About, string[] Interactions);

        static readonly IReadOnlyDictionary<string, Entry> Known = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase)
        {
            ["aethelbough"] = new(
                "Colossal World Trees, Darnassian Twilight Groves, living Moonleaf Elf enclaves, and Elven craftsmanship.",
                new[]
                {
                    "Drives Moonleaf Elf enclave citizens across 6 job castes through Society Sim with home-anchor attachment to their World Tree.",
                    "Keeps tree-bound Elvish architects, grovekeepers, artisans, sentinels, beastkeepers, and lorekeepers working inside and around their home tree while declining distant away errands.",
                    "Records enclave construction milestones and chronicles inside Society Sim's persistent world memory.",
                    "Adds Elven Craft trades so Kin & Craft village artisans can craft Moonwood bows and Moonstone relics into village chests."
                }),
            ["aetherkin"] = new(
                "Fantasy companions, sky-mounts, Prism Wright crafting, and Society Sim creature ecology.",
                new[]
                {
                    "Adds the Prism Wright villager trade to craft Resonance Prisms, Temporal Collars, and Sky-Harnesses.",
                    "Drives Aetherkin creatures through Society Sim directives (foraging, roosting, roaming, peak-coiling, patrols, and hearth visits).",
                    "Tracks regional wildlife habitats and naturally respawns climate-matched Aetherkin creatures when populations drop.",
                    "Keeps wild flyers and dragons clear of village roofs while welcoming bonded companions near village hearths.",
                    "Records nearby creature sightings in the Village Chronicle and scales Prism Wright crafting targets to live creature demand."
                }),
            ["fangforge"] = new(
                "Creature carving, Crown-size trophies, hunter weapons, ordnance, and armor sets.",
                new[]
                {
                    "Reads Kin & Craft's server switch to pause villager-linked Crown capture and record notices when switched off.",
                    "Pairs with wildlife tracking as hunted creatures leave ecological room for natural repopulation.",
                    "Posts village Guild Commissions in the Chronicle and boosts Guild Hunter, Monster Blacksmith, and Trophy Armorer targets when apex creatures are sighted nearby."
                }),
            ["atlasphysics"] = new(
                "Real weight, air, water, ropes, and hinges for block-built craft and structures.",
                new[]
                {
                    "Provides the shared physics core required by RopeWerks, Horizons & Hulls, Heavy World, and BridgeWerks.",
                    "Switching Atlas Core off automatically rests every linked mod that depends on it on the next server restart."
                }),
            ["heavyworld"] = new(
                "Structural support, falling trees, sliding soil, and volumetric water powered by Atlas Core.",
                new[]
                {
                    "Links realistic falling trees, structural support, and volumetric water to Kin & Craft's server-wide switch."
                }),
            ["ropewerks"] = new(
                "Ropes, chains, ladders, winches, and hinges with real weight and tension.",
                new[]
                {
                    "Adds the Rope Maker trade and expands Smiths to craft rope coils, ladders, winches, and hinges into village chests.",
                    "Supplies village rigging materials and records witnessed rope-making in villagers' Society Sim memories."
                }),
            ["bridgewerks"] = new(
                "Flexible sagging rope bridges, V-bridges, and suspension spans on Atlas Core and RopeWerks.",
                new[]
                {
                    "Shares village Rope Maker coils and ropes as craftable bridge materials alongside Atlas Core and RopeWerks.",
                    "Requires Atlas Core physics to initialize; carries no separate villagerlink.json switch of its own."
                }),
            ["horizonshulls"] = new(
                "Block-built boats and airships with hulls, sails, balloons, engines, and gears.",
                new[]
                {
                    "Adds Sailmaker and Shipwright trades and expands Smiths to craft hulls, sails, balloons, engines, and flight instruments.",
                    "Records witnessed shipbuilding and sailmaking work in villagers' Society Sim memories."
                })
        };

        static readonly HashSet<string> Excluded = new(StringComparer.OrdinalIgnoreCase)
        {
            "kinandcraft",
            "villagersample",
            "hullsharbour",
            "hullsrobot",
            "hullscrafting",
            "villagetestsite",
            "villagetesthost",
            "villagetestcountry"
        };

        internal static bool IsKnown(string modId) => !string.IsNullOrWhiteSpace(modId) && Known.ContainsKey(modId);

        internal static bool IsExcluded(string modId) => !string.IsNullOrWhiteSpace(modId) && Excluded.Contains(modId);

        internal static string DefaultAbout(string modId) =>
            modId != null && Known.TryGetValue(modId, out var entry) ? entry.About : null;

        internal static string[] DefaultInteractions(string modId) =>
            modId != null && Known.TryGetValue(modId, out var entry) ? entry.Interactions : Array.Empty<string>();

        internal static bool ParseLinkJson(string json, out string about, out string[] interactions, out string error)
        {
            about = null;
            interactions = Array.Empty<string>();
            error = null;
            if (string.IsNullOrWhiteSpace(json))
            {
                error = "is empty";
                return false;
            }
            try
            {
                using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    error = "must be a JSON object";
                    return false;
                }
                if (root.TryGetProperty("about", out var aboutEl) && aboutEl.ValueKind == JsonValueKind.String)
                {
                    string raw = (aboutEl.GetString() ?? "").Trim();
                    if (raw.Length > 0) about = raw.Length > 200 ? raw[..200] : raw;
                }
                var list = new List<string>();
                if (root.TryGetProperty("interactions", out var intEl) && intEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in intEl.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.String) continue;
                        string line = (item.GetString() ?? "").Trim();
                        if (line.Length == 0) continue;
                        list.Add(line.Length > 180 ? line[..180] : line);
                        if (list.Count >= 8) break;
                    }
                }
                if (list.Count == 0 && root.TryGetProperty("details", out var detEl) && detEl.ValueKind == JsonValueKind.String)
                {
                    string line = (detEl.GetString() ?? "").Trim();
                    if (line.Length > 0) list.Add(line.Length > 180 ? line[..180] : line);
                }
                interactions = list.ToArray();
                return true;
            }
            catch (JsonException e)
            {
                error = $"cannot be read: {e.Message.Split(" LineNumber")[0].TrimEnd('.')}";
                return false;
            }
        }

        internal static string[] BuildInteractions(
            string modId,
            string[] declaredInteractions,
            string[] trades,
            string[] goods,
            bool follows,
            string needs)
        {
            if (declaredInteractions is { Length: > 0 })
                return declaredInteractions;

            var preset = DefaultInteractions(modId);
            if (preset.Length > 0)
                return preset;

            var list = new List<string>();
            if (trades is { Length: > 0 })
                list.Add($"Enables villager work for: {string.Join(", ", trades)}.");
            if (goods is { Length: > 0 })
                list.Add($"Villagers can craft and stock {goods.Length} item type{(goods.Length == 1 ? "" : "s")} from this mod.");
            if (follows)
                list.Add("Follows Kin & Craft's server switch so mechanics and recipes stay synced with villages.");
            else
                list.Add("Runs alongside Kin & Craft whenever enabled on the server.");
            if (!string.IsNullOrEmpty(needs))
                list.Add($"Depends on {needs} and rests automatically whenever that mod is switched off.");
            return list.ToArray();
        }

        internal static string HoverText(LinkedMod m, string stateLabel, string[] tradeNames, string[] goodNames)
        {
            var sb = new StringBuilder();
            string title = string.IsNullOrEmpty(m.Version) ? m.Name : $"{m.Name} {m.Version}";
            sb.Append(title);
            if (!string.IsNullOrEmpty(stateLabel))
                sb.Append(" - ").Append(stateLabel);

            var interactions = m.Interactions is { Length: > 0 }
                ? m.Interactions
                : BuildInteractions(m.Id, null, tradeNames, goodNames, m.Follows, m.Needs);

            if (interactions.Length > 0)
            {
                sb.AppendLine().AppendLine().Append("What Kin & Craft gains:");
                foreach (string item in interactions)
                    sb.AppendLine().Append("• ").Append(item);
            }

            if (tradeNames is { Length: > 0 })
                sb.AppendLine().AppendLine().Append("Trades: ").Append(string.Join(", ", tradeNames));

            if (goodNames is { Length: > 0 })
            {
                const int maxShown = 8;
                string shown = string.Join(", ", goodNames.Take(maxShown));
                if (goodNames.Length > maxShown) shown += $" (+{goodNames.Length - maxShown} more)";
                sb.AppendLine().Append("Villagers craft: ").Append(shown);
            }

            if (!string.IsNullOrEmpty(m.LiveStatus))
                sb.AppendLine().AppendLine().Append("Live: ").Append(m.LiveStatus);
            else if (m.Here && !m.Works)
                sb.AppendLine().AppendLine().Append("Resting until switched on and the server restarts.");
            else if (!m.Here)
                sb.AppendLine().AppendLine().Append("Not currently installed on this server.");

            return sb.ToString();
        }

        internal static string EscapeVtml(string plain) =>
            string.IsNullOrEmpty(plain) ? "" : plain.Replace("<", "&lt;").Replace(">", "&gt;");
    }
}
