using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    // #349. Several people build one house.
    static class HelpingTests
    {
        internal static void Run(Action<bool, string> check)
        {
            string house = Guid.NewGuid().ToString("N");
            var (chest, front) = (new Site(7, 4, 1, 0), new Site(4, 4, 8, 0));
            var note = new OrderNote("cook", Guid.NewGuid().ToString("N"), "build", new() { ["supply"] = chest, ["site"] = front, ["store"] = chest }, new() { ["part"] = 3 })
                { Slots = Array.Empty<int>(), House = house, Helps = true };
            check(note.Aside && !note.Furnishes && note.Job.Procedure == "helping" && note.Job.First == "gather", "a cook who helps does no order of a cook, and furnishes nothing");
            check(OrderNote.Load(note.Save()) is { Helps: true, Aside: true } again && again.House == house && again.Job.Procedure == "helping" && again.Home(4, "game:planks-oak-ud") == ("supply", -1),
                "helping goes on after the game was closed, and the rest goes back into the chest");
            check(OrderNote.Load((note with { Places = new() { ["site"] = front } }).Save()) == null, "a broken note does not");
            check(!(note with { Helps = false, Duty = "builder" }).Aside, "the builder does the order of a builder");

            Piece Wall(int x) => new(new(x, 0, 0), "wall");
            var used = new Dictionary<string, string> { ["wall"] = "planks-oak-ud" };
            var walls = Enumerable.Range(0, 5).Select(Wall).ToArray();
            var pack = new Dictionary<string, int> { ["planks-oak-ud"] = 2 };
            check(Together.Open(walls, pack, used).SequenceEqual(walls.Skip(2)), "nobody brings what somebody else has with them already");
            check(Together.Open(walls, new Dictionary<string, int>(), used).Length == 5, "with empty hands nobody brings anything");
            check(!Together.Usable(walls, _ => true, _ => false, pack, used).Take(1).Any(p => p == walls[0]), "they leave to the others what those have with them");

            // #858. At a house the builder levels the ground alone, and at a wall everybody digs.
            Piece Dig(int x) => new(new(x, -1, 0), "dig");
            var ditch = Enumerable.Range(0, 6).Select(Dig).ToArray();
            // #445. A new room is there but for its last part, and somebody is on the way with that. The old wall behind it stays until it is in its place.
            var room = new[] { walls[0], walls[1] }.Concat(Enumerable.Range(10, 3).Select(x => new Piece(new(x, 0, 0), Growth.Role))).ToArray();
            check(Together.Section(null, null, room, new[] { walls[0], walls[1] }).Length == 0, "nobody opens the old house while somebody still carries the last part of the new room");
            check(Together.Section(null, null, room, new[] { walls[0] }).SequenceEqual(new[] { walls[1] }) && Together.Section(null, null, room[2..], Array.Empty<Piece>()).Length == 3, "the rest of the room comes first, and then the old wall goes");
            check(Together.Welcome(Ringwork.WallPiece, ditch, () => 0) && Together.Welcome(Ringwork.WallGate, ditch, () => 0), "whoever has nothing to do digs the ditch of a wall, with nothing in their pack");
            check(!Together.Welcome(Ringwork.WallPiece, ditch[..5], () => 5), "for less than six parts nobody walks there");
            check(Together.Welcome(Ringwork.WallPiece, walls, () => 6), "they bring the trunks as before");
            check(!Together.Welcome("home", ditch.Concat(walls).ToArray(), () => 48) && Together.Welcome("home", walls, () => 6), "at a house they wait until the ground is level");

            // #559. Solid foothold cells already standing do not cause fetching un-placeable step blocks when roof parts are missing.
            var roofPlan = Plan.Read("""{"name":"roofstep","signs":{"#":"wall","r":"roof east","D":"door south"},"ground":["###","###","###"],"levels":[["###","#.#","#D#"],["###","#.#","#\"#"],["rrr","rrr","rrr"]]}""");
            var stepAt = new Cell(1, 0, 1);
            int stepId = Footholds.Number(roofPlan, stepAt);
            int roofIdx = Array.FindIndex(roofPlan.Pieces, p => p.Role == "roof");
            var orderWithStep = new[] { stepId, roofIdx };
            var missingRoof = new[] { roofPlan.Pieces[roofIdx] };
            var building = new Building(house, "roofstep", Guid.NewGuid().ToString("N"), new(0, 0, 0, 0), 0, new()) { Order = orderWithStep };
            var chestWithCobble = new Dictionary<string, int> { ["cobblestone-granite"] = 4 };
            var holdsSolid = new Func<Cell, Fill>(c => c == stepAt ? new(false, 1) : new(true, float.NaN));
            var oldLoad = Together.Take(building, roofPlan, missingRoof, Array.Empty<KeyValuePair<string, int>>(), 0, chestWithCobble, _ => 64, null, null, int.MaxValue, lead: true);
            int effectiveStanding = Together.EffectiveStanding(orderWithStep, roofPlan, missingRoof, Array.Empty<Cell>(), holdsSolid);
            var fixedLoad = Together.Take(building, roofPlan, missingRoof, Array.Empty<KeyValuePair<string, int>>(), effectiveStanding, chestWithCobble, _ => 64, null, null, int.MaxValue, lead: true);
            check(effectiveStanding == 1 && oldLoad.Goods.GetValueOrDefault("cobblestone-granite") == 1 && !Together.Actionable(building, roofPlan, missingRoof, Array.Empty<Cell>(), holdsSolid, oldLoad.Goods, oldLoad.Used),
                "old standing=0 loads phantom step cobblestone that Actionable catches as un-placeable");
            check(fixedLoad.Goods.Count == 0 && fixedLoad.Lacks.GetValueOrDefault("roof") == 1,
                "solid foothold counts as standing so builder reports missing roof instead of carrying cobblestone");
            var digAndRoof = new[] { new Piece(new(0, 0, 0), "dig"), roofPlan.Pieces[roofIdx] };
            check(!Together.Actionable(building with { Order = null }, roofPlan, digAndRoof, new[] { stepAt }, holdsSolid, chestWithCobble, new Dictionary<string, string>()),
                "Actionable rejects non-matching pack even when a spare foothold or dig piece is present");

            var swappedMissing = new[] { new Piece(new(0, 2, 1), "roof", "east") };
            string sigA = Together.SiteSignature(missingRoof, Array.Empty<Cell>());
            string sigB = Together.SiteSignature(swappedMissing, Array.Empty<Cell>());
            string sigStep = Together.SiteSignature(missingRoof, new[] { stepAt });
            check(sigA != sigB && sigA != sigStep, "SiteSignature distinguishes equal-count part swaps and step changes");
            check(!Together.StaleLoadFault(0, 0, false, false, false, 1, false, 0, sigA, sigB) &&
                Together.StaleLoadFault(0, 0, false, false, false, 1, false, 0, sigA, sigA),
                "StaleLoadFault rejects equal-count swaps and fires only on unchanged site+steps");
        }

        // In Society Sim: somebody else is at the same house with an order of their own trade open.
        internal static async Task Simulated(Action<bool, string> check)
        {
            string order = Guid.NewGuid().ToString("N");
            using var sim = await SpecialistTests.Hire("cook", order);
            var terms = sim.Survey.Grant.Terms;
            var chest = new Site(7, 4, 1, 0);
            var view = sim.Survey with { Sites = new[] { new WorkSite("site", new Site(4, 4, 8, 0), 6, true, false), new WorkSite("supply", chest, 2, true, false),
                new WorkSite("store", chest, 2, true, true), sim.Survey.Sites.Single(s => s.Name == "bed") } };
            var job = Society.Actions.HelpJob("cook", order);
            string stage = job.First;
            var seen = new List<string>();
            using var work = new Society.Actions(terms.World, terms.Person, "cook-" + order) { Survey = view };
            while (true)
            {
                var s = await work.NextOf(job, stage);
                check(await work.Settle(s, true, 4) == "completed", s.Offer.Verb + " at " + s.Target);
                seen.Add(s.Offer.Verb + "/" + s.Target);
                if (s.Offer.Verb == "deposit") break;
                if (s.Offer.Verb != "walk") stage = Society.Actions.OutputOf(job, stage);
            }
            check(string.Join(" ", seen) is var way && way.EndsWith("gather/supply walk/site build/site walk/store deposit/store"), way);
        }
    }
}
