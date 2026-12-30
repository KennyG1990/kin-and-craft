using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #193. What the player can say to a villager about living and working in the village.
    internal static class TalkReplies
    {
        // May: which rights the player has in the village. Duty: what this villager does here, or null if they do not live here.
        // Building: a house that this builder has not finished. Later: nobody asked for that one, so it waits when somebody asks for another (#892). Moves: they have a place to work, and could look for another one. Grows: there is one that can have another room. Wolf: they have one to give.
        internal static IEnumerable<string> For(string trade, bool test, bool village, Func<Right, bool> may, string duty, bool joining, bool building, bool grows = false, bool wolf = false, bool moves = false, bool later = false)
        {
            string training = Duties.Training(trade);
            bool works = training != null && Duties.CanOffer(trade, training, test) && Duties.Stay(training);
            if (joining || trade == "Child") yield break; // #285. A child has its home, and no work.
            if (!village) yield return works ? "begin" : "beginhome";
            else if (duty == null)
            {
                if (!may(Right.Hire)) yield break;
                if (works) yield return "work";
                yield return "home";
            }
            else
            {
                if (Order(duty) != null && may(Right.Orders)) yield return "order";
                if (duty == "builder" && may(Right.Build))
                {
                    if (!building || later) yield return "house";
                    if (grows && (!building || later)) yield return "room";
                    if (building) { yield return "progress"; yield return "stophouse"; }
                }
                if (wolf && duty == "breeder" && may(Right.Wolves)) yield return "wolf";
                if (moves && may(Right.Places)) yield return "workplace";
                if (may(Right.Dismiss)) yield return "leave";
            }
        }

        // The duty that is offered with one of these, or null.
        internal static string Offered(string reply, string trade) => reply switch
        {
            "begin" or "work" => Duties.Training(trade), "beginhome" or "home" => "home", _ => null
        };

        // What the trade is asked for in a command. A builder is asked for a house.
        internal static string Order(string duty) => duty switch
        {
            "smith" => "hammer", "arborist" => "timber", "potter" or "glass" or "cook" or "baker" => duty, _ => null
        };

        // The answer to an offer, in their own words.
        internal static string Terms(string duty, string bed) =>
            (duty == "home" ? "Yes, I would like to live here." : $"Yes. I would live here and work as your {Duties.Role(duty)}.") +
            $" I would sleep in the bed {bed}. You do not have to feed or pay me, and you can end it at any time.";

        internal static string Declined(string answer, string option) => answer switch
        {
            "counter" when option == "home" => "I would live here, but I do not want to work now.",
            "counter" => $"I would rather work as your {Duties.Role(option) ?? option}.",
            "defer" => "I cannot decide that now. Ask me again later.",
            _ => "No, thank you."
        };

        // Where something is, seen from the player.
        internal static string Side(double x, double z)
        {
            double far = Math.Sqrt(x * x + z * z);
            if (far < 2) return "right here";
            string side = Math.Abs(x) > Math.Abs(z) ? (x < 0 ? "west" : "east") : (z < 0 ? "north" : "south");
            return $"{Math.Round(far)} blocks {side} of you";
        }

        static readonly string[] First = { "Oak", "Elm", "Ash", "Hazel", "Alder", "Fern", "Stone", "Fox", "Heron", "Moss", "Thorn", "Linden", "Maple", "Willow" };
        static readonly string[] Second = { "ford", "wick", "stead", "brook", "field", "dale", "hollow", "mere", "bridge", "gate" };

        // The same world always gets the same name.
        internal static string Name(string world)
        {
            uint sum = 2166136261;
            foreach (char c in world ?? "") sum = (sum ^ c) * 16777619;
            return First[sum % (uint)First.Length] + Second[sum / (uint)First.Length % (uint)Second.Length];
        }
    }
}
