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
            ClosedIn(check);
        }

        // #885. A home from a world where this happened. One corner below the roof was left out, because somebody stood in the way, and the others laid the roof around it.
        static void ClosedIn(Action<bool, string> check)
        {
            var plan = Plan.Read("""{"name":"house","signs":{"#":"wall.corner","o":"wall.base","D":"wall","b":"window","c":"door west",">":"wall.frame","<":"wall.gable","|":"hip east","A":"valley east","B":"roof east","C":"ridge north","E":"roof west","F":"valley south","G":"hip south","H":"ridge east","I":"hip north","J":"valley north","K":"valley west","L":"hip west","M":"roof south","N":"roof north","O":"firepit","P":"bed north","Q":"bed south"},"levels":[[".........","..#ooo#..","..o.\"\"o..","..o.PPo..","..o...o..","..o...o..","..o...o..",".##o.o##.",".o....Oo.",".c.....o.",".o.....o.",".##o.o##.","..oQ..o..","..o\"..o..","..o...o..","..o...o..","..o...o..","..#ooo#..","........."],[".........","..#bDb#..","..b...b..","..b...b..","..D...D..","..D...D..","..b...b..",".##D.D##.",".b.....b.",".\".....D.",".b.....b.",".##D.D##.","..b...b..","..b...b..","..D...D..","..D...D..","..b...b..","..#bDb#..","........."],[".|MMMMMG.",".B#DDD#E.",".BD...DE.",".BD...DE.",".BD...DE.",".BD...DE.","|A>...>FG","B##DDD##E","BD.....DE",".D.....DE","BD.....DE","B##DDD##E","IJ>...>KL",".BD...DE.",".BD...DE.",".BD...DE.",".BD...DE.",".B#DDD#E.",".INNNNNL."],[".........","..|MMMG..","..B...E..","..B...E..","..B...E..","..B...E..","..B...E..",".|A<<<FG.",".B.....E.",".B.....E.",".B.....E.",".IJ<<<KL.","..B...E..","..B...E..","..B...E..","..B...E..","..B...E..","..INNNL..","........."],[".........",".........","...|MG...","...B.E...","...B.E...","...B.E...","...B.E...","...B<E...","..|A.FG..","..B...E..","..IJ.KL..","...B<E...","...B.E...","...B.E...","...B.E...","...B.E...","...INL...",".........","........."],[".........",".........",".........","....C....","....C....","....C....","....C....","....C....","....C....","...HHH...","....C....","....C....","....C....","....C....","....C....","....C....",".........",".........","........."]],"ground":[".........","..#####..","..#===#..","..#===#..","..#===#..","..#===#..","..#===#..",".###=###.",".#===oo#.",".====oo#.",".#=====#.",".###=###.","..#===#..","..#===#..","..#===#..","..#===#..","..#===#..","..#####..","........."],"exit":[1,0,9],"from":[-1,-7]}""");
            var order = new[] { 44, 51, 42, 50, 40, 49, 38, 45, 48, 43, 47, 41, 39, 46, 36, 33, 34, 32, 35, 31, 30, 28, 29, 27, 23, 25, 19, 20, 18, 21, 17, 22, 15, 16, 13, 14, 11, 12, 7, 10, 5, 6, 2, 1, 3, 0, 4, 63, 64, 61, 62, 65, 66, 69, 70, 54, 59, 60, 53, 55, 57, 58, 80, 81, 76, 77, 79, 82, 68, 71, 73, 74, 75, 87, 86, 88, 89, 90, 91, 84, 85, 96, 92, 93, 95, 97, 67, 78, 52, 56, 72, 83, 98, 94, 191, 198, 197, 199, 192, 196, 195, 194, 193, 183, 184, 186, 182, 178, 174, 170, 188, 165, 164, 155, 158, 151, 152, 145, 144, 135, 157, 148, 129, 126, 125, 130, 121, 117, 113, 106, 99, 100, 108, 101, 102, 103, 104, 114, 115, 105, 112, 116, 120, 124, 128, 133, 134, 143, 147, 146, 150, 140, 154, 163, 169, 132, 161, 141, 172, 173, 168, 177, 181, 185, 160, 153, 110, 138, 137, 139, 159, 149, 127, 122, 123, 118, 119, 131, 109, 171, 175, 176, 179, 180, 166, 167, 189, 190, -149652, 142, 162, -149652, -151179, 187, -151179, -132620, -132748, -149132, 136, 107, 111, 156, 213, 215, 217, 218, 222, 219, 224, 226, 229, 228, 230, 231, 232, 216, 221, 223, 225, 227, 233, 234, 220, 214, 212, 210, 208, 206, 204, 203, 202, 201, 200, 205, 207, 209, 211, 237, 238, 239, 240, 241, 242, 235, 236, 243, 244, 247, 246, 248, 245, 249, 261, 265, 264, 268, 270, 271, 262, 275, 263, 266, 267, 269, 273, 272, 274, 276, 259, 260, 257, 258, 255, 256, 253, 254, 250, 251, 252, 277, 278, 279, 280, 281, 282, 283, 284, 285, 286, 287, 298, 299, 300, 301, 302, 297, 295, 293, 294, 296, 292, 291, 290, 289, 288, -149132, -132748, -132620, 313, 315, 317, 318, 310, 312, 314, 321, 307, 309, 311, 327, 304, 306, 308, 326, 328, 332, 303, 305, 331, 333, 316, 322, 329, 320, 325, 335, 330, 334, 319, 323, 324, 337, 340, 338, 341, 339, 343, 342, 344, 336, 346, 345, 347, 349, 348, 350, 37, 24, 26, 8, 9 };
            var corner = plan.Pieces.Single(p => p.At == new Cell(1, 2, 11)); var exit = plan.Front[1];
            Fill Flat(Cell c) => c.Y < 0 ? new(false, 1) : new(true, float.NaN);
            foreach (bool careful in new[] { false, true })
            {
                var up = new HashSet<Piece>(); var built = new Dictionary<Cell, Fill>(); var steps = new HashSet<Cell>();
                Fill World(Cell c) => built.TryGetValue(c, out var f) ? f : Flat(c);
                Ways From(Func<Cell, Fill> f, IEnumerable<Piece> more, Cell from) => Construction.Around(plan, f, plan.Pieces.Where(p => p.Opens && up.Contains(p)).Concat(more), from);
                void Put(Piece p) { up.Add(p); foreach (var c in p.Takes()) built[c] = Construction.Put(p); }
                foreach (int n in order.TakeWhile(n => n < 0 || plan.Pieces[n] != corner))
                    if (n >= 0) Put(plan.Pieces[n]); else if (Footholds.Place(plan, n) is var at && steps.Add(at)) built[at] = new(false, 1); else { steps.Remove(at); built.Remove(at); }
                var row = order.Where(n => n >= 0).Select(n => plan.Pieces[n]).ToArray();
                for (int turn = 0; turn < 60; turn++)
                {
                    var missing = row.Where(p => !up.Contains(p)).ToArray(); var work = new Construction(World, From);
                    var next = Together.Section(order, plan, missing, new[] { corner }).Where(p => p.Stage == 0).Take(12).Where(p => !careful || !work.Shuts(p, missing.TakeWhile(q => q != p), exit));
                    if (work.Next(exit, next, exit) is not { } move) break;
                    Put(move.What);
                }
                bool gets = new Construction(World, From).Gets(corner, exit);
                check(gets == careful, careful ? "nobody lays the roof around a corner that was left out for a moment" : "without that rule nobody gets to the corner any more");
                if (careful) continue;
                int[] Think(Piece[] stands, Func<Cell, Fill> land) { var mind = new Rehearsal(land, (p, f, more, from) => Construction.Around(p, f, more, from)); return mind.Build(plan, exit, out _, stands, steps) == null ? mind.Order : null; }
                var opened = Construction.Reopen(plan, order, row.Where(p => !up.Contains(p)).ToArray(), exit, World, From, Think);
                check(Think(up.ToArray(), World) == null && opened is { Off: { } off } && Material.Roof(off.Role) && Array.IndexOf(opened.Value.Order, Array.IndexOf(plan.Pieces, corner)) < Array.IndexOf(opened.Value.Order, Array.IndexOf(plan.Pieces, off)),
                    "then they take one part of the roof away, put the corner in, and lay that part again");
            }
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
