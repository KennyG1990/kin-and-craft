using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

// #283, #285. The rules for couples and children.
static class FamilyTests
{
    // A child has no trade and does no work. It still gets a bed and lives in the village like everybody else.
    internal static async System.Threading.Tasks.Task Homes(Action<bool, string> check)
    {
        string Key() => Guid.NewGuid().ToString("N");
        var bed = new Site(4, 5, 6, 0);
        var v = Register.Found(Key(), "owner", "Oak", bed);
        foreach (int hour in new[] { 9, 23, 24 * 40 + 9 })
        {
            var t = new Proposal(v.World, v.Id, v.Revision, v.Owner, Key(), "home", bed, Key(), 100, hour, Proposal.Never);
            var said = await t.Consider(null, 100);
            check(said.Answer == "endorse", $"a child that is born at hour {hour} gets a home: {said.Answer}");
            int energy = await Society.ResidentClock.Confirm(said);
            check(energy == 100, $"and a child spends nothing on it: {energy}");
            // Years later they have a trade, and live and work there from then on.
            var work = t with { Ticket = Key(), Duty = "smith", Starts = hour + 24 * 27 };
            said = await work.Consider("smith", 100);
            check(said.Answer == "endorse", $"the same person joins as a smith once they are grown up: {said.Answer}");
            energy = await Society.ResidentClock.Confirm(said);
            check(energy == 92, $"like anybody who begins to work: {energy}");
            string other = "";
            try { await (work with { Ticket = Key(), Duty = "baker" }).Consider("baker", 100); } catch (System.IO.InvalidDataException e) { other = e.Message; }
            check(other == "Changed enrollment.", "and nobody changes the trade that they have: " + other);
        }
    }

    // #459. What they say before a child is on its way.
    static void Wishes(Action<bool, string> check)
    {
        string Id(int wish) => Enumerable.Range(0, 500).Select(n => "wish" + n).First(i => Family.Wishes(i) == wish);
        string Says(int mine, int theirs, int has, double hour, string lacks = null) => Family.Wish(new(Id(mine), Id(theirs) is var o && o == Id(mine) ? o + "x" : o, 0, 0, has > 0 ? 1 : 0, has), Id(mine), "Arne", hour, 24, 27, lacks) ?? "";
        const double Later = 24 * 400;
        check(Says(0, 3, 0, Later) == "I do not want to have children.", "whoever wants none says so");
        check(Says(3, 0, 0, Later) == "I would like to have a child, but Arne does not want any.", "and the other one says that it is not up to them: " + Says(3, 0, 0, Later));
        check(Says(3, 4, 0, 1) == "We want to have a child, but not just yet.", "at first they wait: " + Says(3, 4, 0, 1));
        check(Says(3, 4, 0, Later).EndsWith("I would like to have a child now."), "then they want one: " + Says(3, 4, 0, Later));
        check(Says(3, 4, 0, Later, "we have no bed for it").EndsWith("no bed for it."), "and say what is missing: " + Says(3, 4, 0, Later, "we have no bed for it"));
        check(Says(3, 4, 1, Later).EndsWith("another child now."), "after the first one it is another: " + Says(3, 4, 1, Later));
        check(Says(1, 4, 1, Later) == "", "whoever has as many as they want says nothing");
    }

    // #459. One of them asks, and the other one answers.
    static void Talks(Action<bool, string> check)
    {
        const double Day = 24;
        string Id(int wish, int skip = 0) => Enumerable.Range(0, 900).Select(n => "talk" + n).Where(i => Family.Wishes(i) == wish).Skip(skip).First();
        var two = new Couple(Id(2), Id(3), 0);
        double ready = 8 * Day + 18;
        check(Family.Asks(two) == two.Father && Family.Asks(two with { Father = Id(1) }) == two.Mother, "whoever wants more children asks");
        check(!Family.Evening(17) && Family.Evening(18) && !Family.Evening(22), "they talk in the evening");
        check(!Family.Talks(two, 1, Day, 27) && Family.Talks(two, ready, Day, 27), "not before they want a child");
        check(Family.NotYet(two, true, false).Contains("hurt") && Family.NotYet(two, false, true).Contains("house"), "a reason that everybody can see comes first");
        var later = two with { Talked = ready, Later = 1 };
        check(!Family.Talks(later, ready + Day, Day, 27) && Family.Talks(later, ready + 3 * Day, Day, 27), "after a no they wait for two or three days, and ask in the evening again");
        check(Family.NotYet(two with { Later = 2 }, true, true) == null, "the third time they say yes");
        var pairs = Enumerable.Range(0, 400).Select(n => new Couple("she" + n, "he" + n, 0)).Where(c => Family.Wishes(c) > 0).ToArray();
        int no = pairs.Count(c => Family.NotYet(c, false, false) != null);
        check(no > pairs.Length / 5 && no < pairs.Length / 2, $"{no} of {pairs.Length} couples want to think about it at first");
        int most = 0;
        foreach (var pair in pairs)
        {
            var c = pair; int evenings = 0;
            for (double hour = 18; evenings < 60; hour += Day, evenings++)
            {
                if (!Family.Talks(c, hour, Day, 27)) continue;
                if (Family.NotYet(c, true, true) == null) break;
                c = c with { Talked = hour, Later = c.Later + 1 };
            }
            most = Math.Max(most, evenings);
        }
        check(most is > 5 and < 15, $"whatever is the matter, everybody who wants a child agrees within {most} evenings");
        check(System.Text.Json.JsonSerializer.Deserialize<Couple>("{\"Mother\":\"a\",\"Father\":\"b\",\"Since\":5}") is { Later: 0, Talked: 0, Since: 5 }, "couples from before this are read as they were");
    }

    // #459. The mother is at home when it is born.
    static void Births(Action<bool, string> check)
    {
        check(!Care.Stays(0, 500) && !Care.Comes(0, 500, true), "without a child on its way nobody stays at home");
        check(!Care.Careful(0, 500, 27, 24) && !Care.Careful(1000, 1000 - 73, 27, 24) && Care.Careful(1000, 1000 - 71, 27, 24), "in the last three days she does no heavy work");
        check(!Care.Careful(1000, 1000 - 25, 3, 24) && Care.Careful(1000, 1000 - 23, 3, 24), "where it takes three days that is the last of them");
        check(!Care.Stays(100, 97) && Care.Stays(100, 98.5) && Care.Stays(100, 103), "she goes home two hours before, and waits");
        check(!Care.Comes(100, 99.9, true) && Care.Comes(100, 100, true), "with her at home it comes in time");
        check(!Care.Comes(100, 105, false) && Care.Comes(100, 106, false), "without her it waits six hours, and then it comes all the same");
    }

    // #462. Who takes a child in when both parents are dead.
    static void Taken(Action<bool, string> check)
    {
        Guardian G(string id, bool kin = false, int room = 0, int small = 0, bool couple = false, bool gruff = false, bool bed = false) => new(id, kin, room, small, couple, gruff, bed);
        check(Orphans.Takes(new[] { G("tala", room: 2, couple: true, bed: true), G("bram", kin: true) }, "kid", 0).Id == "bram", "a grown brother comes before a couple that wants a child");
        check(Orphans.Takes(new[] { G("tala", room: 2, couple: true, bed: true), G("otto") }, "kid", 0).Id == "tala", "a couple that wants another child and has a bed for it takes it on the first day");
        var busy = new[] { G("pia", small: 2, couple: true), G("arne", gruff: true) };
        check(Orphans.Takes(busy, "kid", 0) == null, "whoever has two small ones already does not say yes at once");
        check(Enumerable.Range(0, 300).All(n => Orphans.Takes(new[] { G("pia" + n, small: 2, gruff: true) }, "kid", 6) != null), "but nobody leaves a child alone for a week");
        check(Orphans.Takes(Array.Empty<Guardian>(), "kid", 99) == null, "where nobody lives nobody does");
        int first = Enumerable.Range(0, 400).Count(n => Orphans.Takes(Enumerable.Range(0, 3).Select(k => G($"p{n}.{k}", room: Family.Wishes($"p{n}.{k}"), couple: k < 2)), "kid" + n, 0) != null);
        check(first > 300, $"with three grown-ups {first} of 400 children have somebody on the same day");
        // Who comes to it from then on, and where it sleeps.
        var kid = new Kid("kid", "Ada", true, "she", "he", 0, Family.Small, Of: "She and He");
        var two = new Households(new[] { new Couple("tala", "otto", 0) }, new[] { kid });
        check(Orphans.Carers(kid, two).SequenceEqual(new[] { "she", "he" }) && !Orphans.Theirs(kid, two.Couples[0]), "a child belongs to its parents");
        var taken = two.Now(kid with { Alone = 5, By = "otto", Then = "Otto" });
        check(Orphans.Carers(taken.Kids[0], taken).SequenceEqual(new[] { "otto", "tala" }) && Orphans.Theirs(taken.Kids[0], two.Couples[0]), "and then to whoever took it in, and to their partner");
        var beds = new[] { new Sleeper("tala", 1), new Sleeper("otto", 1), new Sleeper("kid", 2, true) };
        check(VillageSample.OneHouse.Next(beds, new Dictionary<int, int> { [1] = 1 }, taken) == new Move("kid", 1), "it moves into their house when there is a bed");
        check(VillageSample.OneHouse.Next(beds.Select(b => b with { Stays = b.Child }).ToArray(), new Dictionary<int, int> { [1] = 1 }, taken) == null, "a baby stays in its bed until it can walk");
        Soul grown = new("kid", true, false, 0, "she", "he", "", false, "otto", "tala"), son = new("son", false, false, 0, "tala", "otto");
        check(grown.Kin(son) && son.Kin(grown) && grown.Kin(new("otto", false, false, 0)) && !grown.Kin(new("bram", false, false, 0)), "whoever grew up together never becomes a couple");
        check(grown.Kin(new("tala", true, false, 0)), "nor with the partner of whoever took them in");
        check(System.Text.Json.JsonSerializer.Deserialize<Kid>("{\"Id\":\"k\",\"Name\":\"K\",\"Mother\":\"a\",\"Father\":\"b\",\"Born\":5}") is { By: "", Of: "", Alone: 0 }, "children from before this are read as they were");
    }

    // #460. How often somebody comes to a child, and whose turn it is.
    static void Cares(Action<bool, string> check)
    {
        var both = new[] { ("mother", true), ("father", true) };
        string Who(double late, params (string, bool)[] order) => string.Join(",", Care.Called(order.Length > 0 ? order : both, late));
        check(Care.Late(Family.Baby, 2.4) < 0 && Care.Late(Family.Baby, 2.6) > 0, "somebody comes to a baby every two and a half hours");
        check(Care.Late(Family.Small, 5.9) < 0 && Care.Late(Family.Small, 6.1) > 0, "and to a small child every six");
        check(double.IsNegativeInfinity(Care.Late(Family.Older, 1000)), "an older child looks after itself");
        check(Who(-1) == "" && Who(0) == "mother" && Who(.7) == "mother", "the mother has the first turn: " + Who(0));
        check(Who(.8) == "mother,father" && Who(50) == "mother,father", "when she does not come the father goes too: " + Who(.8));
        check(Who(0, ("mother", false), ("father", true)) == "father", "when she is dead he goes at once");
        check(Who(9, ("mother", false), ("father", false)) == "", "when both are dead nobody has a turn");
        // Until they get up, somebody slept in the same house.
        double cared = 7; int visits = 0;
        for (double hour = 7; hour < 21; hour += .1) if (Care.Called(both, Care.Late(Family.Baby, hour - cared)).Length > 0) { visits++; cared = hour + .3; }
        check(visits >= 4, $"a baby is visited {visits} times between seven and nine");
    }

    // #452. Which beds they take along when they have moved into a house.
    static string Here([System.Runtime.CompilerServices.CallerFilePath] string file = "") => System.IO.Path.GetDirectoryName(file);

    // #461, #463. What a child needs, and what its childhood leaves behind.
    static void Raised(Action<bool, string> check)
    {
        Needs Day(Needs n, Func<double, bool> near, Func<double, int> games, double visit = 0, int hours = 24)
        {
            for (double h = 0; h < hours; h += .05)
            {
                bool asleep = h % 24 >= 14 && h % 24 < 23; // It gets up at seven.
                n = n.After(.05, asleep, near(h), games(h));
                if (visit > 0 && Math.Floor(h / visit) < Math.Floor((h + .05) / visit)) n = n.Visited();
            }
            return n;
        }
        var alone = Day(Needs.Born, _ => false, _ => 0);
        check(alone.Lacks.Length == 3 && alone.All.All(l => l.Level is >= 0 and < 35), $"a child that nobody comes to for a day lacks everything ({alone.Save()})");
        var baby = Day(Needs.Born, h => h % 2.5 < .3, _ => 0, Care.Baby, 24 * 4);
        check(baby.Lacks.Length == 0, $"a baby that its mother comes to has enough of everything after four days ({baby.Save()})");
        var (one, two) = (new Needs(50, 50, 20).After(1, false, true, 1), new Needs(50, 50, 20).After(1, false, true, 2));
        check(one.Play > 20 && two.Play > one.Play, "two who play together gain more than one alone");
        check(new Needs(40, 90, 90).Wants == "food" && new Needs(90, 40, 90).Wants == "company" && new Needs(90, 90, 40).Wants == "play" && Needs.Born.Wants == null, "it sets off for what it lacks");
        check(new Needs(10, 5, 90).Lacks.SequenceEqual(new[] { "company", "food" }), "the worst first");
        check(Needs.Of(alone.Save()) is { } same && same.Save() == alone.Save() && Needs.Of("") == null && Needs.Of("1 2 NaN") == null && Needs.Of("1 2 300") == null, "saved and read again, and never something impossible");

        var list = TraitList.Read(System.IO.File.ReadAllText(System.IO.Path.Combine(Here(), "../Villagers/assets/villagersample/config/villagertraits.json")));
        Dictionary<string, int> Grown(Needs had, int from) => Enumerable.Range(from, 2000).SelectMany(i => { string id = i.ToString("x32"); return list.Of(new Childhood(0, 0, 0, 0).And(had, 400).Raise(list, list.Choose(id), id)).Traits.Select(t => t.Code); })
            .GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count());
        var (good, bad) = (Grown(new(95, 95, 90), 0), Grown(new(30, 15, 20), 0));
        check(list.All.All(t => good.GetValueOrDefault(t.Code) > 40 && bad.GetValueOrDefault(t.Code) > 40), "every trait still occurs, however somebody grew up");
        check(good["friendly"] > bad["friendly"] * 1.4 && bad["gruff"] > good["gruff"] * 1.4, $"company makes people friendlier: {good["friendly"]} against {bad["friendly"]} of 2000, and gruff are {good["gruff"]} against {bad["gruff"]}");
        check(Enumerable.Range(0, 2000).Select(i => i.ToString("x32")).All(id => list.Of(new Childhood(400, 60, 60, 60).Raise(list, list.Choose(id), id)).Traits is { Length: > 0 and <= TraitList.Most } own &&
            !(own.Any(t => t.Code == "friendly") && own.Any(t => t.Code == "gruff"))), "nobody has two opposites or too many");
        check(Childhood.None.Raise(list, "slow,gruff", "a") == "slow,gruff" && Childhood.None.Says(true, true) == "" && Childhood.Of("") == Childhood.None, "nothing changes for somebody of whom nobody knows");
        check(new Childhood(400, 100, 380, 380).Says(false, false) == "I grew up without my parents. There was often too little to eat.", "nobody was left, and nobody took them in");
        check(new Childhood(400, 380, 380, 380).Says(false, true) == "I grew up without my mother. I had a good childhood." && new Childhood(400, 380, 80, 380).Says(true, true) == "I was often alone as a child.", "they say how it was");
    }

    static void Behind(Action<bool, string> check)
    {
        Site a = new(1, 3, 1, 0), b = new(5, 3, 1, 0), c = new(9, 3, 1, 0), home = new(30, 3, 1, 0);
        var slept = new[] { a, b, a, c, home };
        check(Moved.Behind(slept, new[] { home }, 0, p => p != home).SequenceEqual(new[] { a, b, c }), "every old bed goes once nobody needs it");
        check(Moved.Behind(slept, new[] { home }, 1, p => p != home).Length == 0, "all of them stay while somebody has no roof or is on the way");
        check(Moved.Behind(slept, new[] { home, b }, 0, p => p != home).SequenceEqual(new[] { a, c }), "nobody takes a bed from under somebody else");
        check(Moved.Behind(slept, new[] { home }, 0, p => p == c).SequenceEqual(new[] { c }), "a bed in a house or one that is gone is not picked up");
        // #454. Which house comes down.
        Moved.Vacant Old(string id, int beds, double days) => new(id, beds, days);
        check(Moved.Down(new[] { Old("a", 2, 7), Old("b", 1, 9) }, 3, false, false) == "b", "when nobody is expected any more the smallest empty house comes down");
        check(Moved.Down(new[] { Old("a", 2, 5) }, 2, false, false) == null, "but not before it has been empty for some days");
        check(Moved.Down(new[] { Old("a", 2, 20) }, 5, true, false) == null && Moved.Down(new[] { Old("a", 2, 20) }, 6, true, false) == "a", "as long as people come there are always four free beds");
        check(Moved.Down(new[] { Old("a", 2, 1) }, 2, true, true) == "a" && Moved.Down(new[] { Old("a", 2, .2) }, 2, true, true) == null, "an old house makes room for a family that finds no ground for a larger one");
        check(Moved.Down(new[] { Old("a", 2, 9) }, 1, true, true) == null && Moved.Down(new[] { Old("a", 2, 9), Old("b", 1, 9) }, 1, true, true) == "b", "but never when a child that is on the way needs one of its beds");
        check(Moved.Down(Array.Empty<Moved.Vacant>(), 0, false, true) == null, "and where somebody lives nothing comes down");
        check(Find.For(Find.Bedding) == Find.Bed && Find.Of("bed-hay-head-east", Find.Bedding) == null, "nobody comes across a bed like something that lies in the land");
    }

    // #315. Couples and their children sleep in one house, whatever the beds are like.
    static void OneHouse(Action<bool, string> check)
    {
        Households Family_(params (string She, string He, string[] Kids)[] all) => new(all.Select((c, n) => new Couple(c.She, c.He, n)).ToArray(),
            all.SelectMany(c => c.Kids.Select(k => new Kid(k, k, true, c.She, c.He, 0, 1))).ToArray());
        Sleeper[] Beds(string text) => text.Split(' ').Select(s => s.Split(':')).Select(s => new Sleeper(s[0], int.Parse(s[1]), s[0].StartsWith("kid"))).ToArray();
        var none = new Dictionary<int, int>(); var no = Array.Empty<string>();
        var two = Family_(("ann", "bob", no));
        check(VillageSample.OneHouse.Next(Beds("ann:1 bob:1 cid:2"), new Dictionary<int, int> { [2] = 3 }, two) == null, "a couple in one house stays there");
        check(VillageSample.OneHouse.Next(Beds("ann:1 bob:2 cid:1"), new Dictionary<int, int> { [2] = 1 }, two) == new Move("ann", 2), "a free bed comes before a swap");
        check(VillageSample.OneHouse.Next(Beds("ann:1 bob:2 cid:1"), none, two) == new Move("bob", 1, "cid"), "without a free bed somebody who is alone swaps with one of them");
        check(VillageSample.OneHouse.Next(Beds("ann:1 bob:0 cid:1"), none, two) == null, "whoever has no roof yet moves in like everybody else");
        var full = Family_(("ann", "bob", no), ("eve", "dan", no), ("fay", "gus", no));
        check(VillageSample.OneHouse.Next(Beds("ann:1 bob:2 eve:1 dan:1 fay:2 gus:2"), none, full) == null && VillageSample.OneHouse.Apart(Beds("ann:1 bob:2 eve:1 dan:1 fay:2 gus:2"), full)?.Mother == "ann",
            "nobody parts other couples for that, and then this one needs another bed");
        // #453. Whose house it is.
        string Settled(string people, string free, Households families, string needs = "", string stays = "") => string.Join(" ", VillageSample.OneHouse.Settle(Beds(people),
            free == "" ? none : free.Split(' ').Select(f => f.Split(':')).ToDictionary(f => int.Parse(f[0]), f => int.Parse(f[1])), families, c => c.Mother == needs, p => p == stays).Select(m => $"{m.Who}>{m.House}"));
        check(Settled("ann:1 bob:1 cid:1", "2:2", two) == "cid>2", "whoever is alone leaves the house of a couple when there is a bed for them");
        check(Settled("ann:1 bob:1 cid:1 dan:3", "2:2 3:1", two) == "cid>3", "and rather goes to somebody else who is alone, so that the empty house stays free for a family");
        check(Settled("ann:1 bob:1 cid:1", "", two) == "" && Settled("ann:1 bob:1 cid:1", "2:2", two, "", "cid") == "", "without a bed they stay, and so does whoever cannot move now");
        check(Settled("ann:1 bob:2 cid:1 dan:2", "3:2", two) == "ann>3 bob>3", "a couple in two houses takes an empty one, and both old beds are free");
        check(Settled("ann:1 bob:2 cid:1 dan:2 eve:0", "3:2", two) == "", "whoever has no roof comes first");
        check(Settled("ann:1 bob:1", "2:3", two, "ann") == "ann>2 bob>2" && Settled("ann:1 bob:1", "2:2", two, "ann") == "" && Settled("ann:1 bob:1", "2:3", two) == "", "a couple goes to a larger house when it needs a bed for a child, and otherwise stays");
        var kin = Family_(("ann", "bob", new[] { "son", "kid1" }));
        check(Settled("ann:1 bob:1 son:1 kid1:1", "2:2", kin) == "" && Settled("ann:1 bob:1 son:1 kid1:1", "2:2", kin, "ann") == "son>2", "a grown child stays with the parents until they need the bed");
        check(Settled("ann:1 bob:1 kid1:2", "3:3 2:0", kin) == "ann>3 bob>3 kid1>3", "a child that sleeps elsewhere comes along to a house for all of them");
        var both = Family_(("ann", "bob", no), ("eve", "dan", no));
        check(Settled("ann:1 bob:1 eve:1 dan:1", "2:2", both) == "dan>2 eve>2", "of two couples in one house the second one takes the empty one");
        // Any village, until nobody moves any more.
        var random = new Random(315); int moves = 0, apart = 0, kidsApart = 0, settled = 0;
        for (int round = 0; round < 400; round++)
        {
            int houses = random.Next(2, 5), pairs = random.Next(1, 5), alone = random.Next(0, 5);
            var families = Family_(Enumerable.Range(0, pairs).Select(n => ($"she{n}", $"he{n}", Enumerable.Range(0, random.Next(0, 3)).Select(k => $"kid{n}{k}").ToArray())).ToArray());
            var people = families.Couples.SelectMany(c => new[] { c.Mother, c.Father }).Concat(families.Kids.Select(k => k.Id)).Concat(Enumerable.Range(0, alone).Select(n => $"one{n}"))
                .Select(id => new Sleeper(id, random.Next(1, houses + 1), id.StartsWith("kid"))).ToList();
            var free = Enumerable.Range(1, houses).ToDictionary(h => h, _ => random.Next(0, 3));
            int beds = free.Values.Sum() + people.Count, steps = 0;
            while (VillageSample.OneHouse.Next(people, free, families) is { } move)
            {
                if (++steps > 60) break;
                var who = people.Single(p => p.Id == move.Who);
                people.Remove(who); people.Add(who with { House = move.House });
                if (move.Swap == null) { free[move.House]--; free[who.House]++; }
                else { var other = people.Single(p => p.Id == move.Swap); if (other.House != move.House) steps = 99; people.Remove(other); people.Add(other with { House = who.House }); }
                if (free.Values.Any(n => n < 0) || free.Values.Sum() + people.Count != beds) steps = 99;
            }
            if (steps > 60) { check(false, $"round {round} never ends, or a bed has two people"); return; }
            moves += steps;
            int House(string id) => people.Single(p => p.Id == id).House;
            // #453. Then those who are in the way of a family, and families that need more beds.
            var grows = families.Couples.Where(_ => random.Next(3) == 0).Select(c => c.Mother).ToHashSet();
            for (int turn = 0; ; turn++)
            {
                if (turn > 60) { check(false, $"round {round} never settles"); return; }
                var next = VillageSample.OneHouse.Next(people, free, families) is { } one ? one.Swap == null ? new[] { one } : new[] { one, new Move(one.Swap, House(one.Who)) } :
                    VillageSample.OneHouse.Settle(people, free, families, c => grows.Contains(c.Mother), _ => false);
                if (next.Length == 0) break;
                settled += next.Length;
                foreach (var m in next) { var p = people.Single(x => x.Id == m.Who); free[p.House]++; free[m.House]--; people.Remove(p); people.Add(p with { House = m.House }); }
                if (free.Values.Any(n => n < 0) || free.Values.Sum() + people.Count != beds) { check(false, $"round {round}: two people in one bed"); return; }
            }
            foreach (var p in people.Where(p => p.Id.StartsWith("one") && families.Couples.Any(c => House(c.Mother) == p.House && House(c.Father) == p.House)))
                if (free.Any(f => f.Value > 0 && families.Couples.All(c => House(c.Mother) != f.Key && House(c.Father) != f.Key))) { check(false, $"round {round}: {p.Id} is in the way of a family"); return; }
            if (VillageSample.OneHouse.Apart(people, families) != null) apart++;
            else if (families.Kids.Any(k => House(k.Id) != House(k.Mother))) kidsApart++;
        }
        check(settled > 100, $"after that {settled} times somebody left the house of a family, or a family went to a larger one, and nobody goes back and forth");
        check(moves > 500 && apart < 100, $"in 400 villages people moved {moves} times until nobody wanted to any more. In {apart} of them a couple still needs another bed, and in {kidsApart} a child does");
    }

    internal static void Run(Action<bool, string> check)
    {
        Raised(check);
        const double day = 24;
        static string Id(int n) => new Guid(n, 7, 9, new byte[8]).ToString("N");
        Soul She(int n, double since = 0) => new(Id(n), true, false, since);
        Soul He(int n, double since = 0) => new(Id(n), false, false, since);
        var none = Array.Empty<Couple>();

        var many = Enumerable.Range(0, 40).Select(n => n % 2 == 0 ? She(n) : He(n)).ToArray();
        check(Family.Pair(many, none, 3 * day, day) == null, "nobody becomes a couple in the first days");
        var couples = new List<Couple>();
        while (Family.Pair(many, couples, 5 * day, day) is { } next) couples.Add(next);
        check(couples.Count is >= 12 and <= 20 && couples.SelectMany(c => new[] { c.Mother, c.Father }).Distinct().Count() == 2 * couples.Count, $"of 20 women and 20 men {couples.Count} couples find each other, and nobody is in two");
        check(couples.All(c => many.Single(p => p.Id == c.Mother).Woman && !many.Single(p => p.Id == c.Father).Woman), "a woman and a man");
        check(Enumerable.Range(0, 200).Count(n => Family.Pair(new[] { She(2 * n), He(2 * n + 1) }, none, 5 * day, day) != null) is > 100 and < 170, "not everybody likes everybody");

        var (a, b) = (She(1), He(2));
        foreach (var (kin, name) in new[] { (b with { Mother = a.Id }, "a mother and her son"), (b with { Mother = Id(9), Father = Id(8) }, "a brother and a sister") })
            check(Family.Pair(new[] { name.StartsWith("a b") ? a with { Mother = Id(9) } : a, kin }, none, 50 * day, day) == null, name + " do not become a couple");
        check(Family.Pair(new[] { a, b with { Child = true } }, none, 50 * day, day) == null, "nor does a child");

        var wishes = Enumerable.Range(0, 1000).Select(n => Family.Wishes(Id(n))).ToArray();
        check(wishes.Min() == 0 && wishes.Max() == 4 && wishes.Average() is > 1.6 and < 2.4, $"most people want one to three children, on average {wishes.Average():0.0}");
        var keen = Enumerable.Range(0, 1000).Where(n => wishes[n] >= 2).Select(Id).Take(2).ToArray(); string no = Id(Array.IndexOf(wishes, 0));
        var two = new Couple(keen[0], keen[1], 100);
        check(!Family.Wants(two, 100 + day, day, 27) && Family.Wants(two, 100 + 7 * day, day, 27), "they do not want a child on the first day, and within a week they do");
        check(!Family.Wants(two with { Father = no }, 1000 * day, day, 27), "both have to want it");
        check(!Family.Wants(two with { Due = 500 }, 1000 * day, day, 27), "one after the other");
        check(!Family.Wants(two with { Children = 1, Last = 100 * day }, 113 * day, day, 27) && Family.Wants(two with { Children = 1, Last = 100 * day }, 114 * day, day, 27), "the next one only when the first one is no small child any more");
        check(!Family.Wants(two with { Children = 4, Last = 0 }, 1000 * day, day, 27), "and not more than they wish for");

        OneHouse(check);
        Behind(check);
        Cares(check);
        Wishes(check);
        Births(check);
        Talks(check);
        Taken(check);
        check(string.Join("", new double[] { 0, 6.7, 6.8, 13.4, 13.6, 26.9, 27, 500 }.Select(d => Family.Age(d, 27))) == "00112233", "a baby, a small child, an older one and a grown-up, each in its time");

        Sheet mother = Sheet.Draw(Id(1), "potter"), father = Sheet.Draw(Id(2), "smith");
        var children = Enumerable.Range(100, 300).Select(n => Family.Child(Id(n), mother, father)).ToArray();
        check(children.All(c => c.Hand == 0 && c.Gifts.Count == Sheet.Fields.Length && c.Likes != c.Hates && c.Gift(c.Likes) == c.Gifts.Values.Max() && Sheet.Of(c.Save())?.Save() == c.Save()), "a child has a whole sheet of its own, likes what it is best at, and has learned nothing yet");
        check(children.All(c => c.Faith == mother.Faith || c.Faith == father.Faith), "it believes what one of its parents believes");
        int From(Sheet p) => children.Sum(c => Sheet.Fields.Count(f => c.Gift(f) == p.Gift(f)));
        int stranger = children.Sum(c => Sheet.Fields.Count(f => c.Gift(f) == Sheet.Draw(Id(5000), "cook").Gift(f)));
        check(Math.Min(From(mother), From(father)) > stranger * 1.2, "it takes after both of them more than after a stranger");
        check(children.Select(c => c.Save()).Distinct().Count() > 290, "brothers and sisters differ");
        check(Family.Child(Id(100), mother, father).Save() == children[0].Save() && Family.Child(Id(100), null, null).Hand == 0, "it is the same each time, also when nobody knows its parents");

        var nobody = new Dictionary<string, int>();
        var plain = children[0] with { Gifts = Sheet.Fields.ToDictionary(f => f, _ => Sheet.Average), Likes = null, Hates = null };
        check(Family.Trade(plain, nobody, new[] { "builder", "arborist" }) == "cook", "somebody without a wish of their own takes up what the village lacks");
        check(Family.Trade(plain, new Dictionary<string, int> { ["metal"] = 9, ["clay"] = 1 }, Arrivals.Trades) == "smith", "whoever watched the smith most becomes a smith");
        var cannot = plain with { Gifts = plain.Gifts.ToDictionary(g => g.Key, g => g.Key == "metal" ? Sheet.Never : g.Value) };
        check(Family.Trade(cannot, new Dictionary<string, int> { ["metal"] = 9 }, Arrivals.Trades.Where(t => t != "smith")) != "smith", "but not whoever can never learn it");
        check(children.Select(c => Family.Trade(c, nobody, new[] { "builder", "arborist", "cook" })).Distinct().Count() >= 4, "children of the same parents choose different trades");
    }
}
