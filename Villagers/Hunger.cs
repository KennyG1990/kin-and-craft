using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #386. How somebody is fed, from 0 to 100, and what they take from the store. The game counts food in satiety: a berry has 80,
    // a loaf of bread about 300.
    internal static class Hunger
    {
        internal const double Meal=240; // This much fills somebody who had nothing at all.
        internal const double Low=35;   // Below this it shows, and they do not wait for the evening.
        internal const double Begins=17.5, Ends=20.5; // In these hours a camp eats together.
        internal const int Most=5, Days=3; // Pieces at one meal, and for how many days they lay food by.
        internal const double Daily=160; // Satiety for one person and day, so that they stay as they are.

        internal static double After(double fed,double hours,bool asleep) => Math.Clamp(fed-hours*(asleep ? 1.5 : 3),0,100);
        internal static double Fed(double fed,double satiety) => Math.Clamp(fed+satiety*100/Meal,0,100);
        // Nobody starves of it. They are slower, by a fifth at most.
        internal static double Pace(double fed) => fed>=Low ? 1 : .8+.2*Math.Max(0,fed)/Low;

        // Hour: of the day. Since: hours since they ate last.
        internal static bool Due(double hour,double since,double fed) => fed<95 && (hour is >=Begins and <Ends && since>8 || fed<Low && since>3);

        // What spoils first goes first. Eaters: how many still wait for theirs, so that the first one does not take it all.
        internal static (Food What,int Count)? Pick(IReadOnlyList<Food> store,double fed,int eaters)
        {
            // A stew comes first. The pot is free for the next one then.
            var good=store.Where(f=>f.Count>0 && f.Satiety>0).OrderByDescending(f=>Stew.Full(f.Code.Split(':')[^1])).ThenBy(f=>f.Fresh).ThenBy(f=>f.Code,StringComparer.Ordinal).ToArray();
            if (good.Length==0) return null;
            var one=good[0];
            int wants=Math.Clamp((int)Math.Ceiling((100-fed)*Meal/100/one.Satiety),1,Most);
            int share=Math.Max(1,good.Sum(f=>f.Count)/Math.Max(1,eaters));
            return (one,Math.Min(Math.Min(wants,share),one.Count));
        }

        // #529. So many people live from any land. A larger community only grows while enough lies there for all of them, and for whoever comes, for so many days.
        internal const int AnyLand=12;
        internal const double Secure=2;
        internal static bool Enough(IEnumerable<Food> store,double cooked,int people) => people<=AnyLand || Lacks(store,people,Secure)<=cooked;
        // One garden and one field for each twelve of them.
        internal static int Beds(int people) => 1+Math.Max(0,people-1)/AnyLand;
        // #930. Grain is what keeps until the next harvest, so there are as many fields as it takes to live from them for half of that time. The other half comes
        // from the pen, the pond, the forest and the garden. Lean: the longest time between two harvests, in days.
        const double Bread=.5, Harvest=120; // Harvest: for how many days one person lives from the grain of one field. Half of its beds have flax.
        internal static int Fields(int people,int lean) => Math.Clamp((int)Math.Ceiling(Bread*people*lean/Harvest),Beds(people),3*Beds(people));
        internal static double Lacks(IEnumerable<Food> store,int people,double days=Days) => people*Daily*days-store.Sum(f=>f.Count*f.Satiety);
    }

    // Fresh: for how many hours it stays good.
    internal sealed record Food(Site Chest,string Code,int Count,double Satiety,double Fresh);
}
