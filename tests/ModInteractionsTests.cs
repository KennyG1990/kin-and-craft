using System;
using System.Linq;
using System.Text.Json;
using VillageSample;

static class ModInteractionsTests
{
    internal static void Run(Action<bool, string> check)
    {
        // 1. All 8 Moshine mods are recognized and carry non-empty interaction metadata.
        string[] known = { "aethelbough", "aetherkin", "fangforge", "atlasphysics", "heavyworld", "ropewerks", "bridgewerks", "horizonshulls" };
        foreach (string id in known)
        {
            check(ModInteractions.IsKnown(id) && ModInteractions.IsKnown(id.ToUpperInvariant()), $"recognizes known mod {id}");
            check(!string.IsNullOrWhiteSpace(ModInteractions.DefaultAbout(id)), $"has summary for {id}");
            check(ModInteractions.DefaultInteractions(id).Length >= 1, $"has interactions for {id}");
        }
        check(ModInteractions.IsExcluded("kinandcraft") && ModInteractions.IsExcluded("villagersample") && !ModInteractions.IsKnown("thirdparty"), "excludes self and foreign mods");

        // 2. villagerlink.json parsing supports legacy and extended interaction lists, plus comments/trailing commas.
        check(ModInteractions.ParseLinkJson("""{ "about": "Ropes that hold.", }""", out string about1, out var int1, out string err1)
            && about1 == "Ropes that hold." && int1.Length == 0 && err1 == null, "parses legacy villagerlink.json");
        check(ModInteractions.ParseLinkJson("""
            // comment
            {
              "about": "Fantasy creatures.",
              "interactions": ["Prism Wright trade", "Creature Society Sim lifecycle", ],
              "extraField": 123
            }
            """, out string about2, out var int2, out string err2)
            && about2 == "Fantasy creatures."
            && int2.SequenceEqual(new[] { "Prism Wright trade", "Creature Society Sim lifecycle" })
            && err2 == null, "parses extended villagerlink.json with interactions array");
        check(!ModInteractions.ParseLinkJson("{ bad", out _, out _, out string err3) && !string.IsNullOrEmpty(err3), "reports malformed villagerlink.json");

        // 3. BuildInteractions merges declared vs preset vs synthetic trade/goods copy.
        var builtKnown = ModInteractions.BuildInteractions("bridgewerks", Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(), false, null);
        check(builtKnown.Any(s => s.Contains("RopeWerks", StringComparison.Ordinal))
            && builtKnown.Any(s => s.Contains("Atlas Core", StringComparison.Ordinal))
            && builtKnown.Any(s => s.Contains("no separate villagerlink.json switch", StringComparison.Ordinal)),
            "preset interactions accurately describe BridgeWerks synergy and switch status");

        var builtFang = ModInteractions.BuildInteractions("fangforge", Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(), true, null);
        check(builtFang.Any(s => s.Contains("Crown capture", StringComparison.Ordinal))
            && builtFang.Any(s => s.Contains("wildlife tracking", StringComparison.Ordinal))
            && !builtFang.Any(s => s.Contains("carv", StringComparison.OrdinalIgnoreCase)),
            "preset interactions accurately describe Fang & Forge Crown-notice and ecology links without overclaiming carving pauses");

        var builtFuture = ModInteractions.BuildInteractions("newmoshinemod", Array.Empty<string>(), new[] { "clockmaker" }, new[] { "newmoshinemod:gear" }, true, "Atlas Core");
        check(builtFuture.Any(s => s.Contains("clockmaker")) && builtFuture.Any(s => s.Contains("Atlas Core")), "synthesizes clear copy for future Moshine mods");

        // 4. Hover text and LinkedMod JSON round-trip.
        var mod = new LinkedMod(
            "aetherkin",
            "Aetherkin",
            "0.2.0",
            true,
            true,
            true,
            true,
            true,
            ModInteractions.DefaultAbout("aetherkin"),
            new[] { "prismwright" },
            new[] { "aetherkin:resonanceprism-copper" },
            null,
            null,
            ModInteractions.DefaultInteractions("aetherkin"),
            "Society Sim ecology active (3 tracked creatures, 2 directives, 1 ecological respawns)");

        string json = JsonSerializer.Serialize(mod);
        var roundTrip = JsonSerializer.Deserialize<LinkedMod>(json);
        check(roundTrip?.Interactions?.SequenceEqual(mod.Interactions) == true && roundTrip.LiveStatus == mod.LiveStatus,
            "LinkedMod preserves Interactions and LiveStatus across JSON serialization");

        string hover = ModInteractions.HoverText(roundTrip, "On", new[] { "Prism wright" }, new[] { "Copper resonance prism" });
        check(hover.Contains("Aetherkin 0.2.0 - On")
            && hover.Contains("What Kin & Craft gains:")
            && hover.Contains("• Adds the Prism Wright villager trade")
            && hover.Contains("Trades: Prism wright")
            && hover.Contains("Villagers craft: Copper resonance prism")
            && hover.Contains("Live: Society Sim ecology active"),
            "HoverText includes status, gains bullets, trades, goods, and live status");

        check(ModInteractions.EscapeVtml("Horizons & Hulls <test>") == "Horizons & Hulls &lt;test&gt;",
            "EscapeVtml preserves ampersand while escaping angle brackets for VS VtmlParser");
    }
}
