using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #460. How often somebody comes to a child, and whose turn it is. KennyG1990/society-sim#589 will decide that one day.
    // It knows nothing about the game.
    internal static class Care
    {
        internal const double Baby = 2.5, Small = 6; // Hours from one visit to the next.
        internal const double Patience = .75;      // Hours that the next one waits for whoever has the turn.
        internal const float Stay = 40; internal const double OnTheWay = 120; // Seconds beside it, and on the way there before somebody else goes.            // Seconds that they stay with it.

        // #459. In the last days she fells no trees, digs no stone and goes nowhere far for grass.
        internal static bool Careful(double due, double hour, double carrying, double day) => due > 0 && hour >= due - System.Math.Min(carrying / 3, 3) * day;
        // She stays at home for so many hours before the birth. When she cannot get there it comes anyway after a while.
        internal const double Before = 2, Without = 6;
        internal static bool Stays(double due, double hour) => due > 0 && hour >= due - Before;
        internal static bool Comes(double due, double hour, bool home) => due > 0 && hour >= due + (home ? 0 : Without);

        // Hours since a visit is due, or less than nothing. An older child comes to them by itself.
        internal static double Late(int age, double since) => since - (age switch { Family.Baby => Baby, Family.Small => Small, _ => double.PositiveInfinity });

        // Who begins no other work now. The mother first. Whoever is not there has no turn, and when somebody does not come for long the next one goes too.
        internal static string[] Called(IEnumerable<(string Id, bool There)> order, double late) =>
            late < 0 ? System.Array.Empty<string>() : order.Where(c => c.There).Select(c => c.Id).Distinct().Take(1 + (int)(late / Patience)).ToArray();
    }
}
