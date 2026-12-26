using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #315. Who sleeps where. House: which one, or 0 without a roof. Stays: a baby, that nobody carries to another bed.
    internal sealed record Sleeper(string Id, int House, bool Child = false, bool Stays = false);
    // Who moves to which house. Swap: whoever gives up a bed there and takes theirs, or null when one is free.
    internal sealed record Move(string Who, int House, string Swap = null);

    internal static class OneHouse
    {
        // The next one who has to move so that a family sleeps in one house: the couples first, then their children.
        // Nobody who belongs together is ever parted for that, so it comes to an end.
        internal static Move Next(IReadOnlyCollection<Sleeper> people, IReadOnlyDictionary<int, int> free, Households families)
        {
            var at = people.ToDictionary(p => p.Id, p => p.House);
            Move To(string who, int house)
            {
                if (free.GetValueOrDefault(house) > 0) return new(who, house);
                var other = people.Where(p => p.House == house && !p.Child && p.Id != who && families.With(p.Id) == null).Select(p => p.Id).Order(StringComparer.Ordinal).FirstOrDefault();
                return other == null ? null : new(who, house, other);
            }
            foreach (var c in families.Couples.OrderBy(c => c.Since).ThenBy(c => c.Mother, StringComparer.Ordinal))
            {
                int hers = at.GetValueOrDefault(c.Mother), his = at.GetValueOrDefault(c.Father);
                if (hers == 0 || his == 0 || hers == his) continue;
                // Where more of their children are, and rather where nobody else has to move.
                int Kids(int house) => people.Count(p => p.Child && p.House == house && families.Of(p.Id) is { } k && Orphans.Theirs(k, c));
                if (new[] { (Move: To(c.Father, hers), House: hers), (Move: To(c.Mother, his), House: his) }.Where(m => m.Move != null)
                    .OrderByDescending(m => Kids(m.House)).ThenBy(m => m.Move.Swap != null).FirstOrDefault().Move is { } move) return move;
            }
            foreach (var p in people.Where(p => p.Child && !p.Stays && p.House != 0).OrderBy(p => p.Id, StringComparer.Ordinal))
            {
                if (families.Of(p.Id) is not { } kid) continue;
                var homes = Orphans.Carers(kid, families).Select(id => at.GetValueOrDefault(id)).Where(h => h != 0).Distinct().ToArray();
                if (homes.Length == 0 || homes.Contains(p.House)) continue;
                if (homes.Select(h => To(p.Id, h)).FirstOrDefault(m => m != null) is { } move) return move;
            }
            return null;
        }

        // #453. A house belongs to the couple that sleeps in it, and to their children. Several people can move for that at once, all of them
        // to the same house. Needs: a couple for which one more bed has to be there. Stays: who cannot move now.
        // First a family without enough beds goes to an empty house that is large enough. Then whoever is no part of a family leaves its
        // house for a bed where no couple lives, a grown child only when its bed is needed. In the end each move leaves fewer people who
        // are in the wrong house, so nobody moves back and forth.
        internal static Move[] Settle(IReadOnlyCollection<Sleeper> people, IReadOnlyDictionary<int, int> free, Households families, Func<Couple, bool> needs, Func<string, bool> stays)
        {
            var none = Array.Empty<Move>();
            if (people.Any(p => p.House == 0)) return none; // A roof comes first.
            var at = people.ToDictionary(p => p.Id, p => p.House);
            var lived = at.Values.ToHashSet();
            var couples = families.Couples.Where(c => at.ContainsKey(c.Mother) && at.ContainsKey(c.Father)).OrderBy(c => c.Since).ThenBy(c => c.Mother, StringComparer.Ordinal).ToArray();
            string[] Own(Couple c) => OneHouse.Own(people, families, c);
            int Empty(int beds) => free.Where(f => f.Value >= beds && !lived.Contains(f.Key)).OrderBy(f => f.Value).ThenBy(f => f.Key).Select(f => f.Key).FirstOrDefault();
            Move[] All(string[] own, int house) => own.Where(p => at[p] != house).Select(p => new Move(p, house)).ToArray();
            foreach (var c in couples)
            {
                var own = Own(c); int home = at[c.Mother], more = needs(c) ? 1 : 0;
                if (own.Any(stays) || own.All(p => at[p] == home) && (more == 0 || free.GetValueOrDefault(home) > 0)) continue;
                if (Empty(own.Length + more) is > 0 and var to || own.Any(p => at[p] != home) && (to = Empty(own.Length)) > 0) return All(own, to);
            }
            // Where a bed is free and no couple lives. Rather with others, so that an empty house stays there for a family.
            int Single() => free.Where(f => f.Value > 0 && couples.All(k => at[k.Mother] != f.Key && at[k.Father] != f.Key)).OrderByDescending(f => lived.Contains(f.Key)).ThenBy(f => f.Value).ThenBy(f => f.Key).Select(f => f.Key).FirstOrDefault();
            for (int n = 0; n < couples.Length; n++)
            {
                var c = couples[n]; int home = at[c.Mother];
                if (at[c.Father] != home) continue;
                // Whoever was a couple first keeps the house.
                foreach (var later in couples.Skip(n + 1).Where(k => at[k.Mother] == home && at[k.Father] == home))
                    if (Own(later) is var own && !own.Any(stays) && Empty(own.Length) is > 0 and var to) return All(own, to);
                foreach (var p in people.Where(p => p.House == home && !p.Child && families.With(p.Id) == null && !stays(p.Id)).OrderBy(p => p.Id, StringComparer.Ordinal))
                {
                    bool kin = families.Of(p.Id) is { } k && couples.Any(o => at[o.Mother] == home && (o.Has(k.Mother) || o.Has(k.Father)));
                    if (kin && !(needs(c) && free.GetValueOrDefault(home) == 0)) continue;
                    if (Single() is > 0 and var to) return new[] { new Move(p.Id, to) };
                }
            }
            return none;
        }

        // A couple and those of its children who are not grown up.
        internal static string[] Own(IReadOnlyCollection<Sleeper> people, Households families, Couple c) =>
            people.Where(p => c.Has(p.Id) || p.Child && families.Of(p.Id) is { } k && Orphans.Theirs(k, c)).Select(p => p.Id).Order(StringComparer.Ordinal).ToArray();

        // The first couple that sleeps in two houses.
        internal static Couple Apart(IReadOnlyCollection<Sleeper> people, Households families)
        {
            var at = people.ToDictionary(p => p.Id, p => p.House);
            return families.Couples.FirstOrDefault(c => at.GetValueOrDefault(c.Mother) is > 0 and var hers && at.GetValueOrDefault(c.Father) is > 0 and var his && hers != his);
        }
    }
}
