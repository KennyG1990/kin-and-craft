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
        internal static float Through(float bite) => Math.Max(0,bite-.6f)*.4f; // What sewn leather lets through in the game.
        internal const double Late=10;             // Hours. Who has the night goes to bed so much later than others.
        const int Corners=12, Beyond=4;
        const double Least=8, Most=42;

        internal static bool Fit(double health,double most) => health>=most*Weak;
        // Whether they kill it before it kills them, when it goes on as it did so far. Whoever turns round then is bitten from behind.
        internal static bool Wins(double own,double foe,double given,double taken) => given>0 && own*given>foe*taken*1.2;
        // Several of them take on what one alone runs from.
        internal static bool Dares(double foe,int guards) => foe<=Each*guards;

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
