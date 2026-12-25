using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #207. What a guard decides. It knows nothing about the game.
    internal static class Watch
    {
        internal const int Sees=24, Leaves=40;     // From where they go for something, and from where they let it run.
        internal const int Close=8;                // Outside the village they let everything run, but not what is so close to one of them (#339).
        internal const double Weak=.35, Each=26;   // With less of their own health they run too, and what one of them takes on.
        internal const double Ready=.6;            // #362. With less than this nobody begins a fight. A wolf bites twice before it is dead.
        internal static float Through(float bite) => Math.Max(0,bite-.6f)*.4f; // What sewn leather lets through in the game.
        internal const double Late=10;             // Hours. Who has the night goes to bed so much later than others.
        const int Corners=12, Beyond=4;
        const double Least=8, Most=42;

        internal static bool Fit(double health,double most,bool fights=true) => health>=most*(fights ? Weak : Ready);
        // Whether they kill it before it kills them, when it goes on as it did so far. Whoever turns round then is bitten from behind.
        internal static bool Wins(double own,double foe,double given,double taken) => given>0 && own*given>foe*taken*1.2;
        // Several of them take on what one alone runs from.
        internal static bool Dares(double foe,int guards) => foe<=Each*guards;
        // #359. An animal runs from the noise of two people, and a bear from that of three.
        internal static int Takes(double foe) => foe<=Each ? 2 : 3;
        internal static bool Scares(double foe,int people) => people>=Takes(foe);
        // #450. How many who are no guards go together for what no noise drives away, or 0 when it is too strong for them. They have an axe
        // or their fists, no spear and no leather.
        internal static int Joins(double foe) => foe>20 ? 0 : Math.Max(2,(int)Math.Ceiling(foe/6));
        // Whether those who are left go on. The more it has lost already, the fewer it takes.
        internal static bool Holds(double foe,int people) => people>0 && foe<=6*people;
        // ms that each of them waits, so that they get there together. The way of each of them in blocks, and how fast they are.
        internal static long[] Starts(IReadOnlyList<(double Off,double Pace)> people)
        {
            const double Steps=3.5; // Blocks a second.
            double Takes((double Off,double Pace) p) => p.Off/(Steps*p.Pace)*1000;
            double last=people.Count==0 ? 0 : people.Max(Takes);
            return people.Select(p=>(long)Math.Round(last-Takes(p))).ToArray();
        }
        // ms until they try again when they came home without having beaten it. It may stand where nobody gets to.
        internal static long Pause(int tries) => tries<=0 ? 0 : Math.Min(20,3<<Math.Min(tries-1,4))*60000L;
        // Which way it runs to get away from all of them, and not from one to the other. They are where it sees them.
        internal static (double X,double Z) Away(IReadOnlyCollection<(double X,double Z)> people)
        {
            const int far=24;
            double Near((double X,double Z) to,int at) => people.Count==0 ? 0 : people.Min(p=>Math.Sqrt(Math.Pow(p.X-to.X*at,2)+Math.Pow(p.Z-to.Z*at,2)));
            return Enumerable.Range(0,16).Select(n=>(X:Math.Sin(n*Math.PI/8),Z:Math.Cos(n*Math.PI/8))).MaxBy(d=>Near(d,far)+Near(d,far/2)/2);
        }

        // Half of them watch at night, and rather those who go to bed late anyway. A single one is woken when something comes.
        internal static HashSet<string> Nights(IEnumerable<(string Person,double Bedtime)> guards)
        {
            var all=guards.OrderByDescending(g=>g.Bedtime).ThenBy(g=>g.Person,StringComparer.Ordinal).ToArray();
            return all.Take(all.Length/2).Select(g=>g.Person).ToHashSet();
        }

        // The corners of a round that has every house, bed and fire inside.
        internal static (int X,int Z)[] Round((int X,int Z) middle,IReadOnlyCollection<(int X,int Z)> things) => Enumerable.Range(0,Corners).Select(n=>
        {
            double way=n*2*Math.PI/Corners, x=Math.Cos(way), z=Math.Sin(way);
            double far=things.Select(t=>(t.X-middle.X)*x+(t.Z-middle.Z)*z).DefaultIfEmpty(0).Max()+Beyond;
            far=Math.Clamp(far,Least,Most);
            return (middle.X+(int)Math.Round(x*far),middle.Z+(int)Math.Round(z*far));
        }).ToArray();
    }
}
