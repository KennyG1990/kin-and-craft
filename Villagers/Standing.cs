using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #549. What somebody has done for the place where they live. Jobs: finished orders. Foes: attackers that they killed. Saved: those of them that had just hurt somebody else.
    internal sealed record Merit(string Person,string Name,double Days,int Jobs=0,int Homes=0,int Foes=0,int Saved=0,int Raised=0);

    // How the others see somebody. It comes with the days they have lived there and with what they did, and never by order. It gives no rights, no better food and no better bed.
    // Whom somebody trusts themselves is up to the simulation.
    internal static class Esteem
    {
        // From the newest to the oldest. The words for it are in the language file.
        internal static readonly string[] Steps={"new","settled","trusted","respected","elder"};
        static readonly (double Days,int Points)[] From={(0,0),(4,6),(14,40),(36,120),(90,320)};

        // No trade is ahead because its jobs are short: three in a day count at most. Whoever saves somebody gains as much as by three days of work.
        internal static int Points(Merit m) => (int)Math.Min(m.Jobs,Math.Ceiling(Math.Max(0,m.Days)*3))+5*m.Homes+3*m.Foes+9*m.Saved+20*m.Raised;
        internal static int Step(Merit m)
        {
            int points=Points(m);
            return Math.Max(0,Array.FindLastIndex(From,f=>m.Days>=f.Days && points>=f.Points));
        }
        internal static string Of(Merit m) => Steps[Step(m)];
        internal static string Told(string step) => step switch { "settled" => "at home", "elder" => "one of the elders", _ => step };

        // Whom newcomers ask, and who is asked first when a house stands free. Of two who are level, the one who has been there longer.
        internal static Merit[] Order(IEnumerable<Merit> all) => all.OrderByDescending(Step).ThenByDescending(Points).ThenByDescending(m=>m.Days).ThenBy(m=>m.Person,StringComparer.Ordinal).ToArray();
        // Somebody whom the others listen to. In the first days nobody is.
        internal static Merit First(IEnumerable<Merit> all) => Order(all).FirstOrDefault(m=>Step(m)>=1);
    }
}
