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

    // #452. Which beds they take along when they have moved into a house.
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
