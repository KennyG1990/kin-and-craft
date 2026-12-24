using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #283. A woman and a man who belong together. Since: the hour in which that began. Due: when their next child comes, or 0.
    // Last: when the last one came. Children: how many they had.
    internal sealed record Couple(string Mother, string Father, double Since, double Due = 0, double Last = 0, int Children = 0, string Names = "")
    {
        internal bool Has(string id) => Mother == id || Father == id;
    }

    // #285. Somebody who was born in the village. Age: which body they have now. Duty: what they do in the village, and Settled when
    // they are like everybody else who works there. They stay on the list because of their parents.
    internal sealed record Kid(string Id, string Name, bool Girl, string Mother, string Father, double Born, int Age = 0, string Duty = "home", bool Settled = false);

    internal sealed record Households(Couple[] Couples, Kid[] Kids)
    {
        internal static readonly Households None = new(Array.Empty<Couple>(), Array.Empty<Kid>());
        internal Kid Of(string id) => id == "" ? null : Kids.FirstOrDefault(k => k.Id == id);
        internal Couple With(string id) => id == "" ? null : Couples.FirstOrDefault(c => c.Has(id));
        internal Households Now(Couple c) => this with { Couples = Couples.Where(o => o.Mother != c.Mother).Append(c).ToArray() };
        internal Households Now(Kid k) => this with { Kids = Kids.Where(o => o.Id != k.Id).Append(k).ToArray() };
        // What was saved, without anything that makes no sense.
        internal static Households Usable(Households saved) => saved == null ? None : new(
            (saved.Couples ?? Array.Empty<Couple>()).Where(c => !string.IsNullOrEmpty(c?.Mother) && !string.IsNullOrEmpty(c.Father) && double.IsFinite(c.Since + c.Due + c.Last)).ToArray(),
            (saved.Kids ?? Array.Empty<Kid>()).Where(k => !string.IsNullOrEmpty(k?.Id) && k.Mother != null && k.Father != null && k.Duty != null && double.IsFinite(k.Born)).ToArray());
    }

    // What the rules need to know about somebody who lives in a village.
    internal sealed record Soul(string Id, bool Woman, bool Child, double Since, string Mother = "", string Father = "", string Faith = "", bool Gruff = false)
    {
        // Parents, children, brothers and sisters.
        internal bool Kin(Soul other) => Mother == other.Id || Father == other.Id || other.Mother == Id || other.Father == Id ||
            Mother != "" && Mother == other.Mother || Father != "" && Father == other.Father;
    }

    // Who becomes a couple, when they have a child, and what becomes of it. KennyG1990/society-sim#412 will decide the wishes one day.
    // The lengths are in days of the world.
    internal static class Family
    {
        internal const double Together = 4; // So long two people live in the same village first.
        internal const int Baby = 0, Small = 1, Older = 2, Grown = 3;

        static int Draw(string what, string id, int of) => TraitList.Draw(id, "family-" + what).Next(of);
        static string Both(string a, string b) => string.CompareOrdinal(a, b) < 0 ? a + b : b + a;

        // How well they get on, from 0 to 99. Whoever believes the same finds it easier, and two gruff people do not.
        internal static int Likes(Soul a, Soul b) => Math.Clamp(Draw("likes", Both(a.Id, b.Id), 80) + (a.Faith != "" && a.Faith == b.Faith ? 20 : 0) - (a.Gruff && b.Gruff ? 25 : 0), 0, 99);
        internal const int Enough = 30;

        // How many children somebody wants. A few want none.
        internal static int Wishes(string id) => new[] { 0, 1, 1, 2, 2, 2, 2, 3, 3, 4 }[Draw("wishes", id, 10)];

        // Both have to want one more.
        internal static int Wishes(Couple c) => Math.Min(Wishes(c.Mother), Wishes(c.Father));

        // The next two who belong together, those who like each other best first.
        internal static Couple Pair(IEnumerable<Soul> people, IEnumerable<Couple> couples, double hour, double day)
        {
            var free = people.Where(p => !p.Child && hour - p.Since >= Together * day && couples.All(c => !c.Has(p.Id))).ToArray();
            return free.Where(p => p.Woman).SelectMany(w => free.Where(m => !m.Woman && !m.Kin(w)).Select(m => (w, m, Likes: Likes(w, m)))).Where(p => p.Likes >= Enough)
                .OrderByDescending(p => p.Likes).ThenBy(p => p.w.Id, StringComparer.Ordinal).ThenBy(p => p.m.Id, StringComparer.Ordinal).Select(p => new Couple(p.w.Id, p.m.Id, hour)).FirstOrDefault();
        }

        // Whether they want a child now. Both have to. After one of them they wait until it can walk well.
        internal static bool Wants(Couple c, double hour, double day, double growing) => c.Due == 0 && c.Children < Wishes(c) &&
            hour >= (c.Children == 0 ? c.Since + (2 + Draw("when", c.Mother, 5)) * day : c.Last + growing * day / 2);

        // How far a child is that came so many days ago.
        internal static int Age(double days, double growing) => days < 0 || growing <= 0 ? Baby : days < growing / 4 ? Baby : days < growing / 2 ? Small : days < growing ? Older : Grown;

        // Something of both parents, and something of its own. It has learned nothing yet.
        internal static Sheet Child(string id, Sheet mother, Sheet father)
        {
            var own = Sheet.Draw(id, null);
            var gifts = Sheet.Fields.ToDictionary(f => f, f => Draw("gift-" + f, id, 5) switch { 0 or 1 => mother?.Gift(f), 2 or 3 => father?.Gift(f), _ => null } ?? own.Gift(f));
            string Best(bool most, string not = null) => Sheet.Fields.Where(f => f != not).OrderByDescending(f => most ? gifts[f] : -gifts[f]).ThenBy(f => Draw("order-" + f, id, 1000)).First();
            string likes = Best(true);
            return new((Draw("wits", id, 3) switch { 0 => mother?.Wits, 1 => father?.Wits, _ => null }) ?? own.Wits, 0, gifts, likes, Best(false, likes),
                (Draw("faith", id, 2) == 0 ? mother : father)?.Faith ?? own.Faith);
        }

        // The trade that somebody takes up: what they can and like, what they watched as a child, and what the village lacks.
        // Watched: how often they stood beside each kind of work.
        internal static string Trade(Sheet sheet, IReadOnlyDictionary<string, int> watched, IEnumerable<string> duties)
        {
            var there = duties.ToArray(); int all = Math.Max(1, watched.Values.Sum());
            double Worth(string duty) => Sheet.Field(duty) is var f && sheet.Gift(f) == Sheet.Never ? -100 : sheet.Gift(f) * 1.5 + (sheet.Likes == f ? 1.5 : 0) - (sheet.Hates == f ? 3 : 0) +
                3.0 * watched.GetValueOrDefault(f) / all + (there.Contains(duty) ? 0 : 2) - there.Count(d => d == duty);
            return Arrivals.Trades.OrderByDescending(Worth).First();
        }
    }
}
