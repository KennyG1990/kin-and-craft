using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // What the rule needs to know about a grown-up who could take a child in. Kin: a grown brother or sister, or a grandparent.
    // Room: how many more children they want. Small: children of their own who still need somebody. Bed: there is one in their house.
    internal sealed record Guardian(string Id, bool Kin, int Room, int Small, bool Couple, bool Gruff, bool Bed);

    // #462. When both parents are dead somebody of the village takes the child in. KennyG1990/society-sim#589 will decide one day who does.
    internal static class Orphans
    {
        // How much somebody is for it. Two people who are alike do not always think the same.
        internal static int For(Guardian g, string child) => (g.Kin ? 4 : 0) + Math.Min(g.Room, 2) + (g.Couple ? 1 : 0) + (g.Bed ? 1 : 0) - g.Small - (g.Gruff ? 1 : 0) + Family.Draw("takes" + child, g.Id, 2);
        // Those who are closest are asked first. With each day that the child is alone they need fewer reasons.
        internal static Guardian Takes(IEnumerable<Guardian> all, string child, double days) =>
            all.OrderByDescending(g => g.Kin).ThenByDescending(g => For(g, child)).ThenBy(g => g.Id, StringComparer.Ordinal).FirstOrDefault(g => For(g, child) >= 3 - (int)Math.Max(0, days));

        // Who has to be there for a child, the first one first.
        internal static string[] Carers(Kid kid, Households families) => string.IsNullOrEmpty(kid.By) ? new[] { kid.Mother, kid.Father }.Where(i => !string.IsNullOrEmpty(i)).ToArray() :
            new[] { kid.By, families.With(kid.By) is { } c ? c.Mother == kid.By ? c.Father : c.Mother : kid.And }.Where(i => !string.IsNullOrEmpty(i)).ToArray();
        // True when a child belongs to this couple, or was taken in by one of them.
        internal static bool Theirs(Kid kid, Couple c) => string.IsNullOrEmpty(kid.By) ? c.Has(kid.Mother) || c.Has(kid.Father) : c.Has(kid.By) || !string.IsNullOrEmpty(kid.And) && c.Has(kid.And);
    }
}
