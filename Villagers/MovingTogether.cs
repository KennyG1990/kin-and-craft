using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    // #315. A family of a camp moves into one house. Who moves where is in OneHouse.cs.
    internal sealed partial class Membership
    {
        readonly Dictionary<string, Site> promised = new(); // A bed for somebody who is on the way to it.
        double nextMove;
        Couple apart; // They sleep in two houses, and there is no bed to change that.

        // Which house of this village each bed is in, from 1.
        Dictionary<Site, int> HouseOfBed(Register v)
        {
            var all = new Dictionary<Site, int>();
            for (int n = 0; n < (v.Buildings?.Length ?? 0); n++)
                if (v.Buildings[n] is { Room: false, Quit: false } b && (b.Done || b.Was != null))
                    foreach (var bed in Beds(b.Done ? Drawn(b) : Drawn(b.Was), b.At.Dimension)) all[bed] = n + 1;
            return all;
        }

        // #453. Somebody new goes to a house where others live alone, then to an empty one, and to a family when there is nothing else.
        System.Func<Site, int> Lodgings(Register v)
        {
            var houses = HouseOfBed(v); var members = Members(v);
            int House(string id) => members.FirstOrDefault(g => g.Terms.Person == id) is { } g ? houses.GetValueOrDefault(g.Terms.Bed) : 0;
            var lived = members.Select(g => houses.GetValueOrDefault(g.Terms.Bed)).ToHashSet();
            var families = Families.Couples.SelectMany(c => new[] { House(c.Mother), House(c.Father) }).ToHashSet();
            return p => houses.GetValueOrDefault(p) is var h && h == 0 ? 1 : families.Contains(h) ? 2 : lived.Contains(h) ? 0 : 1;
        }

        // Whether they could go to another bed now. A small child stays where it is.
        bool CanMove(string id, string founder) => Loaded(id) is { Assigned: false, Settling: false, MountedOn: null, InTalk: false } who && Families.Of(id) is not { Age: Family.Baby, Settled: false } && Founder.Beside(who, founder) != null;

        // #453. All of them go to one house. What they leave is free for whoever needs it.
        bool Resettle(Register v, Grant[] members, ILookup<int, Site> free, Move[] moves)
        {
            if (moves.Length == 0) return false;
            var beds = free[moves[0].House].OrderBy(p => p.Y).ThenBy(p => p.X).ThenBy(p => p.Z).Take(moves.Length).ToArray();
            if (beds.Length < moves.Length) return false;
            for (int n = 0; n < moves.Length; n++)
            {
                promised[moves[n].Who] = beds[n];
                v = v.Release(v.Owner, members.Single(g => g.Terms.Person == moves[n].Who).Terms.Ticket);
            }
            Store(Read(), v);
            foreach (var m in moves) Coming = Coming.Come(new(m.Who, Loaded(m.Who).GetName(), members.Single(g => g.Terms.Person == m.Who).Terms.Duty, Hour, Moves: !Alone));
            string names = Load.List(moves.Select(m => Loaded(m.Who).GetName()));
            api.Logger.Notification("Village: {0} in {1} {2} to another house. Their old {3} free.", names, v.Name, moves.Length == 1 ? "moves" : "move", moves.Length == 1 ? "bed is" : "beds are");
            return true;
        }

        // True when somebody moves. In a village of a player as well (#892), except for whoever is only there for a while.
        bool MoveTogether(Register v)
        {
            foreach (string id in promised.Keys.Where(p => v.Active(p, Hour) != null || Coming.Waiting.All(g => g.Person != p)).ToArray()) promised.Remove(id);
            if (Waits || promised.Count > 0 || Hour < nextMove && nextMove - Hour < 1 || Families.Couples.Length == 0) return false;
            nextMove = Hour + .1;
            var members = Members(v);
            if (Rights(v) is not { } self || members.Any(g => !g.Current(Hour) || g.AwaitingReceipt || Unsure(g.Terms.Bed))) return false;
            var houses = HouseOfBed(v);
            var people = members.Select(g => new Sleeper(g.Terms.Person, houses.GetValueOrDefault(g.Terms.Bed), Families.Of(g.Terms.Person) is { Settled: false }, Families.Of(g.Terms.Person) is { Age: Family.Baby, Settled: false })).ToArray();
            var free = houses.Keys.Where(p => !KeptOut(p) && !PlayersBed(p) && Indoors(p) && Available(v, self, p)).ToArray();
            apart = null;
            var room = free.GroupBy(p => houses[p]).ToDictionary(g => g.Key, g => g.Count());
            if (OneHouse.Next(people, room, Families) is not { } move)
            {
                apart = OneHouse.Apart(people, Families);
                return Resettle(v, members, free.Where(p => !promised.ContainsValue(p)).ToLookup(p => houses[p]), OneHouse.Settle(people, room, Families,
                    c => c.Due > 0 || Family.Wants(c, Hour, Day, Growing), id => !CanMove(id, v.Owner) || !Alone && members.Any(g => g.Terms.Person == id && !g.Terms.Stays)));
            }
            var goes = members.Single(g => g.Terms.Person == move.Who);
            var gives = move.Swap == null ? null : members.Single(g => g.Terms.Person == move.Swap);
            foreach (var g in new[] { goes, gives })
                if (g != null && (!Alone && !g.Terms.Stays || Loaded(g.Terms.Person) is not { Assigned: false, Settling: false, MountedOn: null, InTalk: false } who || Families.Of(g.Terms.Person) is { Age: Family.Baby, Settled: false } || Founder.Beside(who, v.Owner) == null)) return false;
            var bed = gives?.Terms.Bed ?? free.First(p => houses[p] == move.House);
            foreach (var (g, to) in new[] { (goes, bed), (gives, goes.Terms.Bed) })
            {
                if (g == null) continue;
                promised[g.Terms.Person] = to;
                v = v.Release(v.Owner, g.Terms.Ticket); // They keep their workplace.
            }
            Store(Read(), v);
            foreach (var g in new[] { goes, gives }) if (g != null) Coming = Coming.Come(new(g.Terms.Person, Loaded(g.Terms.Person).GetName(), g.Terms.Duty, Hour, Moves: !Alone));
            api.Logger.Notification("Village: {0} moves to the family in {1}{2}.", Loaded(move.Who).GetName(), v.Name, gives == null ? "" : ", and " + Loaded(move.Swap).GetName() + " takes the other bed");
            return true;
        }
    }
}
