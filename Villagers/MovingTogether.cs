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

        // Only in a camp. In a village of a player the player gives out the beds. True when somebody moves.
        bool MoveTogether(Register v)
        {
            foreach (string id in promised.Keys.Where(p => v.Active(p, Hour) != null || Coming.Waiting.All(g => g.Person != p)).ToArray()) promised.Remove(id);
            if (promised.Count > 0 || Hour < nextMove && nextMove - Hour < 1 || Families.Couples.Length == 0) return false;
            nextMove = Hour + .1;
            var members = Members(v);
            if (Rights(v) is not { } self || members.Any(g => !g.Current(Hour) || g.AwaitingReceipt || Unsure(g.Terms.Bed))) return false;
            var houses = HouseOfBed(v);
            var people = members.Select(g => new Sleeper(g.Terms.Person, houses.GetValueOrDefault(g.Terms.Bed), Families.Of(g.Terms.Person) is { Settled: false })).ToArray();
            var free = houses.Keys.Where(p => !KeptOut(p) && Indoors(p) && Available(v, self, p)).ToArray();
            apart = null;
            if (OneHouse.Next(people, free.GroupBy(p => houses[p]).ToDictionary(g => g.Key, g => g.Count()), Families) is not { } move)
            {
                apart = OneHouse.Apart(people, Families);
                return false;
            }
            var goes = members.Single(g => g.Terms.Person == move.Who);
            var gives = move.Swap == null ? null : members.Single(g => g.Terms.Person == move.Swap);
            foreach (var g in new[] { goes, gives })
                if (g != null && (Loaded(g.Terms.Person) is not { Assigned: false, Settling: false, MountedOn: null, InTalk: false } who || Families.Of(g.Terms.Person) is { Age: Family.Baby, Settled: false } || Founder.Beside(who, v.Owner) == null)) return false;
            var bed = gives?.Terms.Bed ?? free.First(p => houses[p] == move.House);
            foreach (var (g, to) in new[] { (goes, bed), (gives, goes.Terms.Bed) })
            {
                if (g == null) continue;
                promised[g.Terms.Person] = to;
                v = v.Release(v.Owner, g.Terms.Ticket); // They keep their workplace.
            }
            Store(Read(), v);
            foreach (var g in new[] { goes, gives }) if (g != null) Coming = Coming.Come(new(g.Terms.Person, Loaded(g.Terms.Person).GetName(), g.Terms.Duty, Hour));
            api.Logger.Notification("Village: {0} moves to the family in {1}{2}.", Loaded(move.Who).GetName(), v.Name, gives == null ? "" : ", and " + Loaded(move.Swap).GetName() + " takes the other bed");
            return true;
        }
    }
}
