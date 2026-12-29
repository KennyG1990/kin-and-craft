using System;
using System.Linq;
using VillageSample;

// Profession needs summary, serialization, mod trades, VTML escaping, and spoken replies.
static class TradeNeedsTests
{
    internal static void Run(Action<bool, string> check)
    {
        // Every built-in trade produces a complete, non-empty needs catalog.
        var expectedByDuty = new (string Duty, string Expect)[]
        {
            ("smith", "Anvil"),
            ("arborist", "copper felling axe"),
            ("potter", "Kiln pit"),
            ("glass", "Bloomery"),
            ("cook", "Firepit"),
            ("baker", "Clay oven"),
            ("breeder", "Trough"),
            ("builder", "1 solid door"),
            ("mill", "Quern"),
            ("garden", "Hoe"),
            ("carpentry", "Saw"),
            ("weave", "16 flax fibers"),
            ("guard", "Spear"),
            ("home", "Bed")
        };

        foreach (var (duty, expect) in expectedByDuty)
        {
            var snap = TradeNeeds.Catalog(duty);
            string vtml = TradeNeeds.FormatVtml(snap);
            check(snap.Duty == duty && snap.Living.Any(l => l.Label == "Bed"), $"needs catalog covers {duty}");
            check(vtml.Contains(expect, StringComparison.OrdinalIgnoreCase), $"needs catalog for {duty} names {expect}");
        }

        // Builder catalog never stops at vague "building materials" alone.
        var builderCatalog = TradeNeeds.Catalog("Builder", home: "3, 4, 5");
        check(!builderCatalog.MissingNow.Any(m => m.Equals("building materials", StringComparison.OrdinalIgnoreCase)),
            "builder catalog avoids bare building materials placeholder");
        check(builderCatalog.Supplies.Any(s => s.Label.Contains("Wall blocks", StringComparison.OrdinalIgnoreCase)) &&
              builderCatalog.Note.Contains("build a house", StringComparison.OrdinalIgnoreCase),
            "builder catalog explains concrete materials and active plan note");

        // Active Builder snapshot preserves exact project BOM counts and JSON round-trips cleanly.
        var activeBuilder = TradeNeeds.Finalize(
            "builder",
            "Builder",
            new[] { new TradeNeeds.NeedLine("Bed", "ok", "10, 3, 20") },
            new[] { new TradeNeeds.NeedLine("Building site", "ok", "12, 3, 24") },
            new[] { new TradeNeeds.NeedLine("Supply chest", "missing", "Place a chest") },
            new[]
            {
                new TradeNeeds.NeedLine("48 wall blocks (Cobblestone)", "missing", "Need 48"),
                new TradeNeeds.NeedLine("1 solid door", "missing", "Need 1")
            },
            project: "small house (0/92 blocks placed)");
        string raw = TradeNeeds.Serialize(activeBuilder);
        var roundTrip = TradeNeeds.Parse(raw);
        check(roundTrip != null && roundTrip.Project == activeBuilder.Project && roundTrip.MissingNow.Contains("48 wall blocks (Cobblestone)"),
            "active builder snapshot round-trips through JSON");
        check(TradeNeeds.Parse("{bad json") == null && TradeNeeds.Parse("") == null,
            "invalid or empty needs JSON returns null safely");

        // Spoken answer uses active missing items.
        string spoken = TradeNeeds.Spoken("Builder", raw);
        check(spoken.Contains("48 wall blocks (Cobblestone)") && spoken.Contains("1 solid door"),
            "spoken needs answer names exact missing builder materials");

        // VTML escapes special characters and keeps state markers.
        var unsafeSnap = TradeNeeds.Finalize(
            "smith",
            "Smith <Test & Guild>",
            new[] { new TradeNeeds.NeedLine("Bed", "ok", "A & B <home>") },
            new[] { new TradeNeeds.NeedLine("Anvil", "missing", "Need <anvil>") },
            Array.Empty<TradeNeeds.NeedLine>(),
            new[] { new TradeNeeds.NeedLine("1 crucible", "carried", "In pack") });
        string formatted = TradeNeeds.FormatVtml(unsafeSnap);
        check(formatted.Contains("Smith &lt;Test &amp; Guild&gt;") &&
              formatted.Contains("Need &lt;anvil&gt;") &&
              formatted.Contains("[OK]") &&
              formatted.Contains("[MISSING]") &&
              formatted.Contains("[CARRIED]"),
            "VTML formatting escapes entities and renders clear state tags");

        // Mod-added trade via Crafters / Handwork surfaces in needs catalog.
        var savedTrades = Crafters.Known.ToArray();
        try
        {
            var modTrade = TradeFile.Read(
                """{"trade":"sailmaker","name":"sailmaker","skill":"cloth","makes":[{"code":"sailcloth","keep":2}]}""",
                "horizons",
                _ => { });
            Crafters.Take(new[] { modTrade }, Duties.Own);
            Trade.Add(Crafters.Known);
            Handwork.Learn(new[] { new Craft("horizons:sailcloth", 1, new[] { "knife" }, 1, new Craft.Part(4, "game:linen")) });
            var modSnap = TradeNeeds.Catalog("sailmaker");
            string modVtml = TradeNeeds.FormatVtml(modSnap);
            check(modSnap.Duty == "sailmaker" &&
                  modSnap.Chests.Any(c => c.Label == "Work chest") &&
                  modSnap.ModWork.Any(m => m.Label.Contains("sailcloth", StringComparison.OrdinalIgnoreCase) && m.Detail.Contains("knife")),
                "mod-added trades surface work chest, mod crafts, tools, and ingredients");
            check(modVtml.Contains("Mod Crafts", StringComparison.Ordinal), "mod craft section renders in VTML");
        }
        finally
        {
            Crafters.Take(savedTrades, Duties.Own);
            Handwork.Learn(Array.Empty<Craft>());
            Trade.Add(Crafters.Known);
        }
    }
}
