using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #451. What changes when people have moved. It knows nothing about the game.
    internal static class Moved
    {
        // #454. A house in which nobody sleeps. Empty: for how many days.
        internal readonly record struct Vacant(string Id,int Beds,double Empty);
        internal const int Keeps=4; // So many free beds are enough for those who may come.
        // Which of them comes down, or null. Free: the beds that nobody has and that are not meant for a child to come either. Crowded: a family found no ground for a larger house, so an old one makes room for it.
        // Otherwise a house stands for some days first, and it stays as long as somebody may come who needs it.
        internal static string Down(IReadOnlyCollection<Vacant> houses,int free,bool expects,bool crowded)
        {
            const double Soon=.5, Late=6;
            var old=houses.Where(h=>h.Empty>=(crowded ? Soon : Late) && free-h.Beds>=(crowded || !expects ? 0 : Keeps)).OrderBy(h=>h.Beds).ThenByDescending(h=>h.Empty).ThenBy(h=>h.Id,StringComparer.Ordinal);
            return old.Select(h=>h.Id).FirstOrDefault();
        }

        // The beds that nobody needs any more. While somebody has no roof, or is on the way and has no bed, all of them stay.
        internal static Site[] Behind(IEnumerable<Site> laid,IEnumerable<Site> sleeps,int without,Func<Site,bool> outside)
        {
            if (without>0) return Array.Empty<Site>();
            var now=sleeps.ToHashSet();
            return laid.Distinct().Where(p=>!now.Contains(p) && outside(p)).ToArray();
        }
    }
}
