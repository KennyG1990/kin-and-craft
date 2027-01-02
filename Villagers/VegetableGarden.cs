using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #620. Beds that belong together: the vegetable garden of a camp, the field of its farmer, or what a player has dug.
    internal sealed record Beds<T>(string Plan,T[] All);

    // #486. What a camp has to think about for its vegetables: what still gets ripe, and what comes into which bed. It does not know the game.
    internal static class Garden
    {
        internal const string Name="garden", Work="farmland", Tool="hoe-flint"; // The plan of it, what they make when they work in it, and what they dig with.
        internal const string Field="field", Flax="flax"; // #620
        static readonly string[] kitchen={"turnip","carrot","onion","parsnip","cabbage"}, corn={"spelt","rye","rice","amaranth","sunflower"};
        internal static readonly string[] Known=kitchen.Concat(corn).Concat(new[] {Flax,"fennel","peanut"}).ToArray();
        // What grows where. In the beds of a player it is whatever they have seeds for.
        internal static bool Fits(string plan,string kind) => plan==Name ? kitchen.Contains(kind) : plan!=Field || kind==Flax || corn.Contains(kind);
        internal const int Acre=16, Sack=14; // The fewest beds of a field, and how many seeds of each kind they have for it.
        internal const int Beds=8, Seeds=9; // The fewest that are worth a fence, and how many of each kind a camp has with it.
        internal const float Medium=50; // What common soil has of each of the three things that plants live from.
        internal const double Wet=.82, Luck=1.1; // Nobody waters the beds, so they are half wet most of the time. And no two plants are equally quick.
        const int Longest=120; // Days.
        internal const float Mild=5; // Nobody digs on a colder day. What stands frost may still be in the ground then.

        // Feeds: which of the three things in the soil it lives from. Days: from the seed until it is ripe, when all goes well. Takes: how much of it.
        internal sealed record Crop(string Kind,int Feeds,double Days,float Cold,float Heat,float Takes=30);

        // How quickly it grows in soil that has so much of what it lives from. These are the steps of the game.
        internal static double Pace(double has) => has>75 ? 1.1 : has>50 ? 1 : has>35 ? .9 : has>20 ? .6 : has>5 ? .3 : .1;
        // How much longer it takes in this soil, which has less with each week.
        internal static double Slowed(Crop crop,double has) => Enumerable.Range(0,50).Average(n=>1/Pace(has-crop.Takes*(n+.5)/50));

        // Whether it gets ripe when somebody sows it on this day. Weather: the coldest and the warmest hour of a day.
        // Soil: what the bed has of what it lives from. Below ten degrees it grows less with each degree, and in frost not at all.
        internal static bool Ripens(Crop crop,double day,Func<int,(float Low,float High)> weather,double soil=Medium) => Ripe(crop,day,weather,soil)!=null;
        // The day on which it is ripe then, or null.
        internal static int? Ripe(Crop crop,double day,Func<int,(float Low,float High)> weather,double soil=Medium)
        {
            if (weather((int)Math.Floor(day)).High<Mild) return null;
            double left=crop.Days*Slowed(crop,soil)*Luck/Wet;
            int d=(int)Math.Floor(day);
            for (;left>0;d++)
            {
                var (low,high)=weather(d);
                if (d>day+Longest || low<crop.Cold+2 || high>crop.Heat-1) return null;
                left-=(Math.Clamp(low/10,0,1)+Math.Clamp(high/10,0,1))/2;
            }
            return d;
        }
        // #930. The longest time between two harvests of a field, in days, when they sow it again as soon as something in it can get ripe. 0 where that never happens.
        internal static int Lean(Crop crop,int year,Func<int,(float Low,float High)> weather)
        {
            int longest=0, last=-1;
            for (int d=0;d<3*year;)
                if (Ripe(crop,d,weather) is { } ripe)
                {
                    if (last>=0) longest=Math.Max(longest,ripe-last);
                    d=last=ripe;
                }
                else d++;
            return longest;
        }
        // Some seeds stay in the chest, for when something goes wrong with all the others.
        internal static int Spares(int seeds) => seeds-Math.Min(2,seeds/3);

        // Which seeds a camp has with it for a garden that it begins now: two kinds that want something else from the soil, those first that
        // are ripe soon. Nothing when it is too late or too early in the year. The fence takes them a day or two.
        internal const int Building=2;
        internal static Crop[] Brings(IEnumerable<Crop> all,double day,Func<int,(float Low,float High)> weather)
        {
            var good=all.Where(c=>Ripens(c,day,weather) && Ripens(c,day+Building,weather)).OrderBy(c=>c.Days).ThenBy(c=>c.Kind,StringComparer.Ordinal).ToArray();
            return good.Take(1).Concat(good.Where(c=>c.Feeds!=good[0].Feeds).Take(1)).ToArray();
        }

        // #620. For a field it is one kind of grain, not the same one in every village, and flax. That one leaves the soil what the grain needs.
        internal static Crop[] Sacks(IEnumerable<Crop> all,double day,Func<int,(float Low,float High)> weather,int village)
        {
            var good=all.Where(c=>Fits(Field,c.Kind) && Ripens(c,day,weather) && Ripens(c,day+Building,weather)).OrderBy(c=>c.Kind,StringComparer.Ordinal).ToArray();
            var grain=good.Where(c=>c.Kind!=Flax).ToArray();
            return grain.Length==0 ? Array.Empty<Crop>() : good.Where(c=>c.Kind==Flax).Prepend(grain[(int)((uint)village%grain.Length)]).ToArray();
        }

        // What comes into each bed: of what gets ripe now the one that finds most in this soil, and otherwise the one of which there is most.
        // Soil: what a bed still has of each of the three. Null where no seed is left, or nothing gets ripe in that soil.
        internal static Crop[] Sow(IEnumerable<float[]> soil,IEnumerable<(Crop Crop,int Seeds)> seeds,Func<Crop,float,bool> ripens=null)
        {
            var left=seeds.Where(s=>s.Seeds>0).ToDictionary(s=>s.Crop,s=>s.Seeds);
            return soil.Select(s=>
            {
                var one=left.Where(l=>l.Value>0 && ripens?.Invoke(l.Key,s[l.Key.Feeds])!=false).OrderByDescending(l=>(int)(s[l.Key.Feeds]/5)).ThenByDescending(l=>l.Value).ThenBy(l=>l.Key.Kind,StringComparer.Ordinal).Select(l=>l.Key).FirstOrDefault();
                if (one!=null) left[one]--;
                return one;
            }).ToArray();
        }
        // #718. Explains why no open bed in a player field could be sown without blaming weather for depleted soil.
        internal static string Refusal(bool creative,bool weatherAllows,bool anyGrows,bool hasSeeds,bool anySeedInWeather,bool anySeedGrows,string chestWhere)
        {
            if (creative)
                return !weatherAllows ? "No crop can ripen here before the weather turns"
                    : !anyGrows ? "The soil in this field is too depleted for any crop to ripen"
                    : "I cannot sow any of the open beds in this field";
            if (!hasSeeds) return $"I need seeds in the chest at {chestWhere}";
            if (!anySeedGrows)
                return anySeedInWeather
                    ? "The soil in this field is too depleted for our seeds to ripen"
                    : "None of our seeds gets ripe before the weather turns";
            return null;
        }

        // #720. Bounds seed parcels by actual inventory stack slots so multi-stack crops (>64 beds) never crowd out the hoe.
        internal static (string Kind,int Count)[] PackSeeds(IEnumerable<Crop> sowing,int freeSlots,Func<string,int> maxStack)
        {
            var packed=new List<(string Kind,int Count)>();
            int slotsLeft=Math.Max(0,freeSlots);
            foreach (var g in sowing.Where(c=>c!=null).GroupBy(c=>c.Kind).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.Ordinal))
            {
                if (slotsLeft<=0) break;
                int stack=Math.Max(1,maxStack(g.Key));
                int take=Math.Min(g.Count(),slotsLeft*stack);
                if (take<=0) continue;
                slotsLeft-=(take+stack-1)/stack;
                packed.Add((g.Key,take));
            }
            return packed.ToArray();
        }
    }
}
