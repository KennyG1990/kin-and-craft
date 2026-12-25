using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #315. Who sleeps where. House: which one, or 0 without a roof.
    internal sealed record Sleeper(string Id, int House, bool Child = false);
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
                int Kids(int house) => people.Count(p => p.Child && p.House == house && families.Of(p.Id) is { } k && (c.Has(k.Mother) || c.Has(k.Father)));
                if (new[] { (Move: To(c.Father, hers), House: hers), (Move: To(c.Mother, his), House: his) }.Where(m => m.Move != null)
                    .OrderByDescending(m => Kids(m.House)).ThenBy(m => m.Move.Swap != null).FirstOrDefault().Move is { } move) return move;
            }
            foreach (var p in people.Where(p => p.Child && p.House != 0).OrderBy(p => p.Id, StringComparer.Ordinal))
            {
                if (families.Of(p.Id) is not { } kid) continue;
                var homes = new[] { kid.Mother, kid.Father }.Select(id => at.GetValueOrDefault(id)).Where(h => h != 0).Distinct().ToArray();
                if (homes.Length == 0 || homes.Contains(p.House)) continue;
                if (homes.Select(h => To(p.Id, h)).FirstOrDefault(m => m != null) is { } move) return move;
            }
            return null;
        }

        // The first couple that sleeps in two houses.
        internal static Couple Apart(IReadOnlyCollection<Sleeper> people, Households families)
        {
            var at = people.ToDictionary(p => p.Id, p => p.House);
            return families.Couples.FirstOrDefault(c => at.GetValueOrDefault(c.Mother) is > 0 and var hers && at.GetValueOrDefault(c.Father) is > 0 and var his && hers != his);
        }
    }
}
