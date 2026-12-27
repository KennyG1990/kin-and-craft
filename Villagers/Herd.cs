using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #366. What the animals of a village get to eat. An animal breeder has a trough, and a chest with hay close to it.
    internal static class Fodder
    {
        internal const int Portion=8, Full=64; // How much dry grass makes one level of a trough, and how much fits in it.
        internal static int Load(int there,int stock) => Math.Max(0,Math.Min(Full-there,stock)/Portion*Portion);
    }

    // #365. A herd begins with young animals from around the village. An animal breeder walks up to one with a crate, carries it
    // home, and lets it out beside the trough. Whether it can be caught, and how often that works, is what the game says about its large trap.
    internal static class Herd
    {
        internal const int Females=2, Males=1; // From then on there are young ones in the pen itself.
        // So many live in one pen. The game itself has no limit. An animal that gets no hay from the trough has no young, and it does not starve.
        internal const int Most=10;
        // One kind lives in a pen, because others would have no young together.
        internal static string Kind(string path) => string.Join('-',path.Split('-').TakeWhile(w=>w is not ("baby" or "adult" or "male" or "female" or "hen" or "rooster" or "pup")).DefaultIfEmpty(path));
        internal static bool? Female(string path) => path.Split('-') is var words && words.Any(w=>w is "female" or "hen") ? true : words.Any(w=>w is "male" or "rooster") ? false : null;

        // Whether this one would be of use for the animals that are in the pen.
        internal static bool Wants(IReadOnlyCollection<string> pen,string path)
        {
            if (Female(path) is not { } female) return false;
            if (pen.Count>0 && pen.All(p=>Kind(p)!=Kind(path))) return false;
            var own=pen.Where(p=>Kind(p)==Kind(path)).ToArray();
            return own.Count(p=>Female(p)==female)<(female ? Females : Males);
        }

        // #205. One of the animals in a pen. Kept: it stays in any case.
        internal readonly record struct Head(string Path,bool Kept,double Weight);
        static bool Grown(string path) => !path.Contains("-baby",StringComparison.Ordinal);
        // Whether a butcher may take this one. A male and two females stay for good, so that there are always young ones.
        internal static bool Spares(IReadOnlyList<Head> pen,int one) => one>=0 && pen[one] is { Kept: false } head && Meat.Game(head.Path) && Female(head.Path) is { } female &&
            pen.Count(h=>Grown(h.Path) && Kind(h.Path)==Kind(head.Path) && Female(h.Path)==female)>(female ? Females : Males);
        // The one that they take, or -1. With enough to eat they wait until the pen is full, because then no more young ones come. Males first.
        internal static int Spare(IReadOnlyList<Head> pen,bool hungry) => !hungry && pen.Count<Most ? -1 :
            Enumerable.Range(0,pen.Count).Where(n=>Spares(pen,n)).OrderBy(n=>Female(pen[n].Path)).ThenByDescending(n=>pen[n].Weight).DefaultIfEmpty(-1).First();
    }

    // #368. Tame wolves guard the village together with its guards. They begin as pups that an animal breeder takes home. Nobody trusts
    // one that grew up in the wild.
    internal static class Pack
    {
        internal const double Weak=.35, Well=.8; // With less of its health it leaves the fighting to others, until it has this much again.
        internal static bool Hurt(double health,bool was) => health<(was ? Well : Weak);
        internal const double Heals=12;    // Hours until even the worst wound has healed.
        internal const int Lone=24;        // A pup is only taken when no grown wolf is so close to it.
        internal static bool Pup(string code) => code!=null && code.Contains("wolf-",StringComparison.Ordinal) && code.Contains("-baby-",StringComparison.Ordinal);
        // They take in a pair. The rest are born here.
        internal static bool Wants(int guards,IReadOnlyCollection<string> own,string path) => guards>0 && Pup(path) && Herd.Female(path) is { } female && own.All(p=>Herd.Female(p)!=female);
        // One for each guard and each home that would like one, and one more, so that there is always one that grows up.
        const int Enough=8;
        internal static int Most(int guards,int homes=0) => guards==0 ? 0 : Math.Max(guards+1,Math.Clamp(guards+homes+1,3,Enough));
        // Which of the grown ones can go, or -1. A pair stays.
        internal static int Spare(int guards,IReadOnlyList<string> grown)
        {
            if (grown.Count<=Math.Max(2,guards)) return -1;
            var most=grown.GroupBy(p=>Herd.Female(p)).OrderByDescending(g=>g.Count()).First().Key;
            return Enumerable.Range(0,grown.Count).Last(n=>Herd.Female(grown[n])==most);
        }
        // Whom it goes with: a guard who has none, then somebody at home who would like one (#369), then the guard with the fewest.
        internal static string Leader(IReadOnlyCollection<string> guards,IEnumerable<string> homes,IReadOnlyCollection<string> led)
        {
            var next=guards.OrderBy(g=>led.Count(l=>l==g)).ThenBy(g=>g,StringComparer.Ordinal).FirstOrDefault();
            return next!=null && !led.Contains(next) ? next : homes.FirstOrDefault(h=>!led.Contains(h)) ?? next;
        }
        // #369. Who has one for company, in the order in which they get it: families with children first, then those who are good with
        // animals. One for each home, and none where somebody cannot bear animals. A single person has to like them.
        internal static string[] Homes(IEnumerable<(string Id,string Home,bool Likes,bool Hates,int Gift,int Children)> people) => people.GroupBy(p=>p.Home)
            .Where(h=>h.All(p=>!p.Hates) && (h.Count()>1 || h.First().Likes || h.First().Gift>=Sheet.Good))
            .OrderByDescending(h=>h.Max(p=>p.Children)).ThenByDescending(h=>h.Max(p=>p.Gift)).ThenBy(h=>h.Key,StringComparer.Ordinal)
            .Select(h=>h.OrderByDescending(p=>p.Gift).ThenBy(p=>p.Id,StringComparer.Ordinal).First().Id).ToArray();
        static readonly string[] names={"Ash","Bramble","Fern","Flint","Moss","Thistle","Sorrel","Birch","Rook","Hazel","Tansy","Burr","Nettle","Cinder","Bracken","Wren","Sedge","Juniper","Slate","Rowan"};
        internal static string Name(IReadOnlyCollection<string> taken,Random random) => names.Except(taken).ToArray() is { Length: >0 } free ? free[random.Next(free.Length)] : names[random.Next(names.Length)];
    }

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            static readonly (string verb,string result,string site)[] CatchOps = { ("catch","deposit","patch") };
            internal static Job CatchJob(string duty,string order) => new(order,duty,"catching","catch",CatchOps);
        }
    }

    internal sealed partial record OrderNote
    {
        internal bool Catches => Gathers && Whose==Shelf.Wild;
    }
}
