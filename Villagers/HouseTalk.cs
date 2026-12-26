using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #195. Asking a builder for a house, and showing them the place. The same rules as for the commands.
    internal sealed partial class Membership
    {
        const int Pointing = 24; // So far away the door can be from the player.

        // While the player shows the place, the builder may be anywhere in the village.
        static bool Shows(PactRequest request) => request.Action is "place" or "noplace" or "build";

        // What this builder has to finish, their own house first. They take over from somebody who does not live here any more.
        Building Unfinished(Register v, string person) => v.Buildings?.Where(b => !b.Done && !b.Quit && !b.Room && (b.Person == person || v.Active(b.Person, Hour) == null))
            .OrderBy(b => b.Person != person).FirstOrDefault();

        // Null if it is not about a house.
        (string State, string Text)? AskBuilder(IPlayer who, Resident person, PactRequest request, Register v, string[] replies)
        {
            if (request.Action == "noplace")
            {
                if (Manages(v,who)) Outline(who, null);
                return ("done", "");
            }
            if (!Shows(request) && request.Action is not ("house" or "ownhouse" or "room" or "progress" or "stophouse")) return null;
            Require(replies.Contains(Shows(request) || request.Action == "ownhouse" ? "house" : request.Action), "That is not possible now.");
            if (request.Action == "house") return ("plans", string.Join(";", Plans.OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value.Name)));
            if (request.Action == "ownhouse")
            {
                Require(int.TryParse(request.Ticket, out int people) && people is >= 1 and <= MostPeople, "I do not know what you mean.");
                ThinkOfHome(v, person, people);
                return ("done", "Give me a moment. I will tell you what I have in mind, and where it will stand.");
            }
            if (request.Action == "room")
            {
                if (string.IsNullOrEmpty(request.Ticket)) return ("homes", Homes(who, v));
                ThinkOfRoom(v, person, v.Buildings?.FirstOrDefault(b => b.Id == request.Ticket && Extends(b)) ?? throw new InvalidOperationException("Nobody can add a room to that house."));
                return ("done", "Give me a moment. I will look at the house, and at the ground beside it.");
            }
            if (Shows(request))
            {
                var house = Wished(who, v, request.Ticket) with { Person = request.Person };
                var plan = Standing(house);
                int[] order = null;
                string problem = Hindrance(v, As(who, v), plan, ref order);
                if (request.Action == "place")
                {
                    chosenHouse = null;
                    Outline(who, plan, problem == null);
                    return (problem == null ? "fits" : "hindered", problem ?? "");
                }
                Require(problem == null, problem);
                Outline(who, null);
                Store(v, v.Build(house with { Order = order }));
                return ("done", Begin(who, person));
            }
            var given = Unfinished(v, request.Person);
            if (request.Action == "stophouse")
            {
                Require(!Opened(given), "The old roof is open already. Let me finish the new room first.");
                return ("done", (given.Was == null ? "All right. What stands already is yours." : "All right. The house stays as it is now.") + (GiveUp(v, given) ? " I only take away what I stood on." : ""));
            }
            var drawn = Standing(given);
            // Of a new room only what was not there before.
            var had = given.Was == null ? new() : Drawn(given.Was).Pieces.Select(p => (p.At, p.Role)).ToHashSet();
            int all = drawn.Pieces.Count(p => !had.Contains((p.At, p.Role))), stand = Math.Max(0, all - Resident.Missing(api.World, given, drawn).Length);
            string now = stand == 0 ? $"Nothing of the {drawn.Name} stands yet." : $"{stand} of {all} parts of the {drawn.Name} stand.";
            if (given.Why?.Length > 0) now += $" I like it there: {Settling.Told(given.Why)}.";
            return ("done", now + " " + (person.OpenOrder != null ? "I am working on it." : Begin(who, person)));
        }

        // A place is written as: plan x y z side
        Building Wished(IPlayer who, Register v, string place)
        {
            var words = (place ?? "").Split(' ');
            var at = new int[3];
            Require(words.Length == 5 && Plans.ContainsKey(words[0]) && Enumerable.Range(0, 3).All(n => int.TryParse(words[n + 1], out at[n])) &&
                BlockFacing.HORIZONTALS.Any(f => f.Code == words[4]), "I do not know what you mean.");
            var door = new BlockPos(at[0], at[1], at[2], who.Entity.Pos.Dimension);
            Require(who.Entity.Pos.SquareDistanceTo(door.X + .5, door.Y, door.Z + .5) <= Pointing * Pointing, "That is too far away. Come closer.");
            return HouseAt(v, words[0], door, words[4]);
        }

        // They begin now, or say why not. The house is planned, so they look again later without being asked.
        string Begin(IPlayer who, Resident person)
        {
            if (person.OpenOrder != null) return "I will begin after the work I have now.";
            if (person.Tired("builder")) return "I am too tired now. I will go on after a night's sleep.";
            try { return TakeOrder(who, Read(), person, "builder").Said; }
            catch (InvalidOperationException e)
            {
                person.Lacking(e.Message); // So they do not say it a second time.
                return $"{e.Message.TrimEnd('.')}. I will look again from time to time.";
            }
        }
    }
}
