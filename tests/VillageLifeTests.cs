using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using VillageSample;

internal static class VillageLifeTests
{
    internal static Task Run(Action<bool, string> check)
    {
        var centre = new Site(100, 10, 200, 0);
        var land = Estate.Read(centre, null);
        check(SettlementLogic.InBounds(land, 0, 148, 34, 248), "in-bounds perimeter inclusive");
        check(!SettlementLogic.InBounds(land, 0, land.Edge.East + 1, 10, 200) && SettlementLogic.InBounds(land, 0, land.Edge.East + 1, 10, 200, 1), "out-of-bounds X rejected");
        check(!SettlementLogic.InBounds(land, 0, 100, 35, 200), "out-of-bounds Y rejected");
        check(!SettlementLogic.InBounds(land, 1, 100, 10, 200), "wrong dimension rejected");

        check(SettlementLogic.ClassifyBlockCode("game:bed-wood-head-north") == VillageFeatureKind.Bed, "bed head classified");
        check(SettlementLogic.ClassifyBlockCode("game:bed-wood-feet-north") == null, "bed foot ignored to avoid double count");
        check(SettlementLogic.ClassifyBlockCode("game:chest-east") == VillageFeatureKind.Chest, "chest classified");
        check(SettlementLogic.ClassifyBlockCode("game:stationarybasket-north") == VillageFeatureKind.Basket, "basket classified");
        check(SettlementLogic.ClassifyBlockCode("game:quern-granite") == VillageFeatureKind.Quern, "quern classified");
        check(SettlementLogic.ClassifyBlockCode("game:forge") == VillageFeatureKind.Forge, "forge classified");
        check(SettlementLogic.ClassifyBlockCode("game:anvil-copper") == VillageFeatureKind.Anvil, "anvil classified");
        check(SettlementLogic.ClassifyBlockCode("game:clayoven-south") == VillageFeatureKind.Oven, "oven classified");
        check(SettlementLogic.ClassifyBlockCode("game:firepit-cold") == VillageFeatureKind.Firepit, "firepit classified");
        check(SettlementLogic.ClassifyBlockCode("game:bloomery-west") == VillageFeatureKind.Bloomery, "bloomery classified");
        check(SettlementLogic.ClassifyBlockCode("game:pitkiln") == VillageFeatureKind.Kiln, "pit kiln classified");
        check(SettlementLogic.ClassifyBlockCode("game:cobblestone-granite") == null &&
              SettlementLogic.ClassifyBlockCode("") == null, "non-station block ignored");

        var snap = new SettlementSnapshot(0, 100, 10, 200, 1, new[]
        {
            new VillageFeature(VillageFeatureKind.Quern, 0, 110, 10, 200, "game:quern-granite", true),
            new VillageFeature(VillageFeatureKind.Chest, 0, 114, 10, 202, "game:chest-east", true),
            new VillageFeature(VillageFeatureKind.Shelter, 0, 104, 10, 204, "shelter", true),
            new VillageFeature(VillageFeatureKind.Shelter, 0, 108, 10, 204, "shelter", true),
        });
        check(snap.Count(VillageFeatureKind.Quern) == 1 && snap.Count(VillageFeatureKind.Shelter) == 2, "snapshot feature counts");

        var shelterDest = SettlementLogic.ChooseAmbientDestination(
            snap, preferShelter: true, selfX: 120, selfY: 10, selfZ: 200, seed: 0, (108, 10, 204));
        check(shelterDest == (104, 10, 204), "shelter selection avoids peer-occupied cell");

        var alreadySheltered = SettlementLogic.ChooseAmbientDestination(
            snap, preferShelter: true, selfX: 105, selfY: 10, selfZ: 204, seed: 0);
        check(alreadySheltered == null, "resident already in shelter stays put");

        var visitPeer = SettlementLogic.ChooseAmbientDestination(
            snap, preferShelter: false, selfX: 100, selfY: 10, selfZ: 200, seed: 4, (112, 10, 200));
        check(visitPeer == (112, 10, 200), "fair daytime peer visit trigger");

        var fairDest = SettlementLogic.ChooseAmbientDestination(
            snap, preferShelter: false, selfX: 100, selfY: 10, selfZ: 200, seed: 1);
        check(fairDest != null && fairDest != (100, 10, 200), "fair daytime selects village feature");

        check(SettlementLogic.ChooseAmbientDestination(null, false, 0, 0, 0, 0) == null, "null snapshot safe");
        // #402. From outside somebody walks back, whatever the hour and the weather.
        check(Enumerable.Range(0, 20).All(n => SettlementLogic.ChooseAmbientDestination(snap, false, 185, 10, 200, n * 7919) is { } home && home.X <= 114), "from 85 blocks away somebody walks back to the village");
        check(SettlementLogic.Outside(snap, 185, 10, 200) && !SettlementLogic.Outside(snap, 145, 10, 200), "and only then they are outside");

        check(SettlementLogic.ResolveAnimation("smith", "shape", "Smithing copper", "balanced-greet", true, true) == ("balanced-lie", false),
            "sleep pose overrides walk and greet");
        check(SettlementLogic.ResolveAnimation("smith", "walk", "Walking", "", false, true) == ("balanced-walk", false),
            "walk maps to balanced-walk");
        check(SettlementLogic.ResolveAnimation("smith", "shape", "Smithing copper", "", false, false) == ("balanced-hammer-forge", true),
            "smith anvil maps to additive hammer forge");
        check(SettlementLogic.ResolveAnimation("mill", "mill", "Milling", "", false, false) == ("balanced-mortar-grindstandtable", true),
            "miller maps to additive grind anim");
        check(SettlementLogic.ResolveAnimation("cook", "", "Cooking meal", "", false, false) == ("balanced-pot-stir", true),
            "cook maps to additive pot stir");
        check(SettlementLogic.ResolveAnimation("arborist", "chop", "Felling tree", "", false, false) == ("balanced-melee-attack", true),
            "arborist chop maps to melee attack");
        check(SettlementLogic.ResolveAnimation("garden", "plant", "Planting oak", "", false, false) == ("balanced-hoe-till", true),
            "gardener maps to hoe till");
        check(SettlementLogic.ResolveAnimation("weave", "spin", "Spinning flax", "", false, false) == ("balanced-spindle-spinsit", true),
            "weaver maps to spindle spin");
        check(SettlementLogic.ResolveAnimation("potter", "craft", "Shaping clay", "", false, false) == ("balanced-tinkering-table", true),
            "craft job maps to tinkering table");
        check(SettlementLogic.ResolveAnimation("", "rest", "Resting", "", false, false) == ("balanced-idleyawn", false),
            "standing rest maps to idleyawn");
        check(SettlementLogic.ResolveAnimation("", "", "On break", "", false, false) == ("", false),
            "paused resident stays quiet");
        check(SettlementLogic.ResolveAnimation("", "", "Greeting a visitor", "balanced-greet", false, false) == ("balanced-greet", false),
            "ambient greet maps cleanly");
        // #319.
        foreach (var (job,step,says,moves) in new[] {
            ("arborist","gather","Cutting dry grass","balanced-knife-cutgrass"), ("potter","gather","Digging clay","balanced-mattock-till"),
            ("smith","gather","Picking up ore","balanced-tinkering-floor"), ("builder","gather","Picking up stones","balanced-tinkering-floor"),
            ("potter","deposit","Storing 16 blue clay","balanced-chest-idlestand"), ("smith","gather","Collecting firewood, charcoal and copper","balanced-chest-idlestand"),
            ("arborist","split","Splitting logs","balanced-melee-attack"), ("builder","make","Making hay","balanced-tinkering-floor"),
            ("builder","build","Building the house","balanced-hammer-forge"), ("builder","build","Levelling the ground for the house","balanced-mattock-till") })
            check(SettlementLogic.ResolveAnimation(job,step,says,"",false,false)==(moves,true),$"{says} looks like {moves}");
        check(SettlementLogic.ResolveAnimation("", "", "Available", "", false, false) == ("", false),
            "plain idle leaves default animation alone");

        string world = Guid.NewGuid().ToString("N");
        var reg = Register.Found(world, "owner", "Oak", centre);
        check(!reg.Living && reg.Revision == 1, "founded village defaults living off without bumping revision");
        var livingOn = reg.SetLiving(true);
        check(livingOn.Living && livingOn.Revision == 1, "living toggle preserves agreement revision");
        var roundtrip = Register.Decode(JsonSerializer.SerializeToUtf8Bytes(livingOn), world);
        check(roundtrip.Living && roundtrip.Revision == 1, "living flag roundtrips cleanly");

        var legacyJson = JsonSerializer.SerializeToUtf8Bytes(new
        {
            reg.Schema,
            reg.World,
            reg.Id,
            reg.Name,
            reg.Owner,
            reg.Centre,
            reg.Revision,
            reg.History
        });
        var legacyDecoded = Register.Decode(legacyJson, world);
        check(!legacyDecoded.Living && legacyDecoded.Name == "Oak", "legacy register JSON without Living defaults to false");

        Console.WriteLine("PASS VillageLifeTests: settlement discovery, ambient routing, animation mapping, living persistence");
        return Task.CompletedTask;
    }
}
