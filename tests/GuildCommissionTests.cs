using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

static class GuildCommissionTests
{
    static CreatureSighting Sighting(
        string species = "sovereignwyrm",
        bool juvenile = false,
        float scale = 2.4f,
        string sizeTier = "Elder",
        double distance = 38.0,
        string witness = "Mira",
        double hour = 12.0) =>
        new(
            species,
            "aetherkin:" + species,
            juvenile,
            scale,
            sizeTier,
            "Aether Predator",
            "Circling Ridge",
            distance,
            10.0,
            64.0,
            20.0,
            0,
            witness,
            hour);

    internal static void Run(Action<bool, string> check)
    {
        // 1. Species display formatting.
        check(GuildCommissions.FormatSpecies("sovereignwyrm") == "Sovereign Wyrm", "formats known compound species sovereignwyrm");
        check(GuildCommissions.FormatSpecies("aetherkin:galewingmanta") == "Galewing Manta", "strips domain prefix for known species");
        check(GuildCommissions.FormatSpecies("frost_stalker-alpha") == "Frost Stalker Alpha", "splits hyphen/underscore fallback species");
        check(GuildCommissions.FormatSpecies("") == "Wild Creature", "handles empty species name");

        // 2. Apex classification.
        check(GuildCommissions.IsApex(Sighting("sovereignwyrm", false, 2.4f, "Elder")), "elder sovereignwyrm is apex");
        check(GuildCommissions.IsApex(Sighting("canopystag", false, 1.9f, "Mature")), "large scaled non-juvenile is apex");
        check(GuildCommissions.IsApex(Sighting("canopystag", false, 1.1f, "Crown")), "crown tier non-juvenile is apex");
        check(!GuildCommissions.IsApex(Sighting("sovereignwyrm", true, 2.5f, "Elder")), "juvenile is never apex even if scaled");
        check(!GuildCommissions.IsApex(Sighting("canopystag", false, 1.0f, "Mature")), "normal mature canopy stag is not apex");
        check(!GuildCommissions.IsApex(null), "null sighting is not apex");

        // 3. Chronicle detail strings respect the 48-char Label() cap.
        string longName = new string('a', 60) + "_wyrm";
        string sightDetail = GuildCommissions.FormatSightingDetail(Sighting("sovereignwyrm", false, 2.4f, "Elder", 38.4));
        string longSightDetail = GuildCommissions.FormatSightingDetail(Sighting(longName, false, 2.4f, "Colossal", 120.0));
        string commDetail = GuildCommissions.FormatCommissionDetail(Sighting("sovereignwyrm", false, 2.4f, "Elder"));
        string longCommDetail = GuildCommissions.FormatCommissionDetail(Sighting(longName, false, 2.4f, "Colossal"));
        check(sightDetail == "Elder Sovereign Wyrm (38m)" && sightDetail.Length <= 48, "sighting detail formatted cleanly under 48 chars");
        check(longSightDetail.Length <= 48 && longSightDetail.EndsWith("(120m)"), "long sighting detail clamps cleanly keeping distance suffix");
        check(commDetail == "Hunt: Elder Sovereign Wyrm" && commDetail.Length <= 48, "commission detail formatted cleanly under 48 chars");
        check(longCommDetail.Length <= 48 && longCommDetail.StartsWith("Hunt: "), "long commission detail clamps under 48 chars");

        // 4. Witness reaction message.
        string reactionWithComm = GuildCommissions.FormatWitnessReaction("Brackenford", Sighting("sovereignwyrm", false, 2.4f, "Elder", 38.0, "Mira"), true);
        string reactionNoComm = GuildCommissions.FormatWitnessReaction("Brackenford", Sighting("canopystag", true, 0.6f, "Juvenile", 22.0, "Arne"), false);
        check(reactionWithComm.Contains("Mira sighted an Elder Sovereign Wyrm") && reactionWithComm.Contains("Brackenford") && reactionWithComm.Contains("guild board posted a hunt commission"),
            "apex witness reaction includes article, species, village, and guild notice");
        check(reactionNoComm.Contains("Arne sighted a Juvenile Canopy Stag") && !reactionNoComm.Contains("guild board"),
            "non-apex witness reaction omits guild board notice");

        // 5. Fang & Forge trade codes for draconic vs non-draconic apex.
        var dragonBoosts = GuildCommissions.CommissionGearBoosts(Sighting("sovereignwyrm", false, 2.4f, "Elder"));
        var groundBoosts = GuildCommissions.CommissionGearBoosts(Sighting("ironboar", false, 1.85f, "Crown"));
        check(dragonBoosts["fangforge:harpoonbolt-steel"] == 4
            && dragonBoosts["fangforge:harpoonbolt-piercing"] == 2
            && dragonBoosts["fangforge:bomb-barrel"] == 2
            && dragonBoosts["fangforge:snaretrap"] == 1
            && dragonBoosts["fangforge:armorsphere-marrow"] == 2,
            "draconic apex boosts exact Fang & Forge trade item codes");
        check(groundBoosts["fangforge:snaretrap"] == 2
            && groundBoosts["fangforge:bola-iron"] == 2
            && groundBoosts["fangforge:bait-sedative"] == 2
            && groundBoosts["fangforge:harpoonbolt-iron"] == 4
            && groundBoosts["fangforge:armorsphere-bone"] == 2,
            "standard apex boosts exact Fang & Forge trade item codes");

        // 6. AppendEntry cooldown dedupe, distinct kind allowance, and 64-entry cap.
        var e1 = new VillageLedgerEntry("s1", 10.0, GuildCommissions.SightingKind, "Elder Sovereign Wyrm (38m)", "id1", "Mira", "sovereignwyrm", true, 34.0);
        var eDup = new VillageLedgerEntry("s2", 11.0, GuildCommissions.SightingKind, "Elder Sovereign Wyrm (40m)", "id1", "Mira", "sovereignwyrm", true, 35.0);
        var eComm = new VillageLedgerEntry("c1", 10.0, GuildCommissions.CommissionKind, "Hunt: Elder Sovereign Wyrm", "", "", "sovereignwyrm", true, 34.0, dragonBoosts);
        var eLater = new VillageLedgerEntry("s3", 12.0, GuildCommissions.SightingKind, "Elder Sovereign Wyrm (30m)", "id1", "Mira", "sovereignwyrm", true, 36.0);

        var (list, added1) = GuildCommissions.AppendEntry(Array.Empty<VillageLedgerEntry>(), e1);
        var (listDup, addedDup) = GuildCommissions.AppendEntry(list, eDup);
        var (listComm, addedComm) = GuildCommissions.AppendEntry(listDup, eComm);
        var (listLater, addedLater) = GuildCommissions.AppendEntry(listComm, eLater);
        check(added1 && !addedDup && addedComm && addedLater && listLater.Length == 3,
            "AppendEntry deduplicates same kind+species inside cooldown while allowing distinct kind and post-cooldown entries");

        var capped = Array.Empty<VillageLedgerEntry>();
        for (int i = 0; i < 80; i++)
        {
            var item = new VillageLedgerEntry($"k-{i:00}", i * 2.0, GuildCommissions.SightingKind, $"Entry {i}", "", "", $"sp-{i}", false, i * 2.0 + 24.0);
            (capped, _) = GuildCommissions.AppendEntry(capped, item);
        }
        check(capped.Length == GuildCommissions.MaxLedgerEntries && capped[0].Key == "k-79" && capped[^1].Key == "k-16",
            "AppendEntry enforces 64-entry cap keeping newest entries");

        // 7. ActiveCommissions expiry and future filtering.
        var expired = new VillageLedgerEntry("c-old", 1.0, GuildCommissions.CommissionKind, "Old Hunt", "", "", "aurelung", true, 25.0, dragonBoosts);
        var future = new VillageLedgerEntry("c-fut", 50.0, GuildCommissions.CommissionKind, "Future Hunt", "", "", "prismwyvern", true, 74.0, dragonBoosts);
        var active = GuildCommissions.ActiveCommissions(new[] { eComm, expired, future }, 30.0);
        check(active.Length == 1 && active[0].Species == "sovereignwyrm", "ActiveCommissions filters expired and future entries");

        // 8. EffectiveKeep boosting, clamping, resting-mod isolation, and unrelated-code immunity.
        var demand = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["aetherkin:resonanceprism-brass"] = 3,
            ["aetherkin:skyharness"] = 50
        };
        var boosts = GuildCommissions.AggregateBoosts(active);
        check(GuildCommissions.EffectiveKeep("aetherkin:resonanceprism-brass", 2, demand, boosts, true, true) == 5,
            "EffectiveKeep boosts aetherkin item when active");
        check(GuildCommissions.EffectiveKeep("aetherkin:skyharness", 2, demand, boosts, true, true) == 2 + GuildCommissions.MaxDemandBoost,
            "EffectiveKeep clamps aetherkin boost to MaxDemandBoost");
        check(GuildCommissions.EffectiveKeep("aetherkin:resonanceprism-brass", 2, demand, boosts, false, true) == 2,
            "EffectiveKeep ignores aetherkin demand when resting");
        check(GuildCommissions.EffectiveKeep("fangforge:harpoonbolt-steel", 4, demand, boosts, true, true) == 8,
            "EffectiveKeep boosts fangforge item from active commission when active");
        check(GuildCommissions.EffectiveKeep("fangforge:harpoonbolt-steel", 4, demand, boosts, true, false) == 4,
            "EffectiveKeep ignores fangforge commission boost when resting");
        check(GuildCommissions.EffectiveKeep("fangforge:harpoonbolt-steel", TradeFile.Most - 1, demand, boosts, true, true) == TradeFile.Most,
            "EffectiveKeep clamps final target to TradeFile.Most");
        check(GuildCommissions.EffectiveKeep("game:torch", 4, demand, boosts, true, true) == 4 &&
              GuildCommissions.EffectiveKeep("ropewerks:coil-flax", 4, demand, boosts, true, true) == 4,
            "EffectiveKeep never boosts unrelated vanilla or other-mod items");

        // 9. AggregateBoosts caps stacked commissions at MaxDemandBoost.
        var many = Enumerable.Range(0, 5)
            .Select(i => new GuildCommission($"wyrm{i}", "Apex", "Hunt", 10.0, 34.0, dragonBoosts))
            .ToArray();
        var agg = GuildCommissions.AggregateBoosts(many);
        check(agg["fangforge:harpoonbolt-steel"] == GuildCommissions.MaxDemandBoost,
            "AggregateBoosts caps stacked commission boosts at MaxDemandBoost");

        // 10. Crafters.Short dynamic target overload preserves backward compatibility.
        var trade = TradeFile.Read("""
            {
              "trade": "guildhunter",
              "name": "guild hunter",
              "makes": [
                { "code": "harpoonbolt-steel", "keep": 4 },
                { "code": "snaretrap", "keep": 2 }
              ]
            }
            """, "fangforge", _ => { });
        Crafters.Take(new[] { trade }, _ => false);
        int Stock(string code) => code == "fangforge:harpoonbolt-steel" ? 4 : 2;
        var baseShort = Crafters.Short("guildhunter", Stock);
        var boostedShort = Crafters.Short("guildhunter", Stock, (code, keep) =>
            GuildCommissions.EffectiveKeep(code, keep, demand, boosts, true, true));
        check(baseShort.Length == 0
            && boostedShort.Length == 2
            && boostedShort[0].Code == "fangforge:harpoonbolt-steel" && boostedShort[0].Lacks == 4
            && boostedShort[1].Code == "fangforge:snaretrap" && boostedShort[1].Lacks == 1,
            "Crafters.Short supports dynamic target boosts and orders proportionally");

        // 11. StatusSummary singular/plural and empty null.
        check(GuildCommissions.StatusSummary(0, 0) == null, "StatusSummary returns null when idle");
        check(GuildCommissions.StatusSummary(1, 1) == "Guild board active (1 open commission, 1 creature sighting)",
            "StatusSummary uses singular wording");
        check(GuildCommissions.StatusSummary(2, 3) == "Guild board active (2 open commissions, 3 creature sightings)",
            "StatusSummary uses plural wording");
    }
}
