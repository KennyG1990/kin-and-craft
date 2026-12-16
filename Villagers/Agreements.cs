using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed record Site(int X, int Y, int Z, int Dimension);
    internal sealed record Proposal(string World, string VillageId, int Revision, string Owner,
        string Person, string Duty, Site Bed, string Ticket, long Deadline, double Starts, double Ends)
    {
        internal bool Valid => Duty is "home" or "mill" or "workshop" or "garden" or "weave" or "carpentry" or "smith" or "arborist" or "potter" or "glass" or "cook" or "baker" &&
            Guid.TryParseExact(Person, "N", out _) && Guid.TryParseExact(Ticket, "N", out _) &&
            Bed != null && double.IsFinite(Starts) && double.IsFinite(Ends) && Ends > Starts && Ends - Starts <= 24;

        // The choice is whether to endorse these terms. It never grants the owner a right.
        internal async Task<Endorsement> Consider(string preference, int energy, int experience)
        {
            if (!Valid || energy < 0 || energy > 100 || experience < 0) throw new InvalidDataException();
            using var sim = new Society.Actions(World, Person, "invitation-" + Ticket,
                new Need("shelter", 0), new Need("vocation", 0), new Need("independence", 0),
                new Need("energy", energy, 2));
            bool housing = Duty == "home";
            int interest = Duty == preference ? 60 + Math.Min(20, experience) : Duty == "workshop" ? 35 : 0;
            var effects = new[] { new Effect("shelter", 60), new Effect("vocation", housing ? 0 : interest),
                new Effect("energy", housing ? 0 : -15) };
            var accept = new Offer("endorse", Ticket, 1, 0, effects.Where(e => e.Delta != 0).ToArray());
            var decline = new Offer("decline", Ticket, 1, 0, new Effect("independence", 45),
                new Effect("energy", 40));
            var counter = new Offer("counter", Ticket, 1, 0, new Effect("vocation", 70));
            var step = await sim.Choose(housing || Duty == preference ? new[] { accept, decline } :
                new[] { accept, decline, counter });
            if (step == null || step.Offer.Site != Ticket ||
                await sim.Settle(step, true, 1) != "completed") throw new InvalidDataException("Decision not confirmed.");
            return new Endorsement(this, step.Token, step.Offer.Verb);
        }
    }

    internal sealed record Endorsement(Proposal Terms, string Evidence, string Answer);
    internal sealed record Grant(Proposal Terms, string Evidence, bool Released)
    {
        internal bool Current(double hour) => !Released && hour >= Terms.Starts && hour < Terms.Ends;
    }

    // Immutable per-save snapshots. A single write records the membership, its bed and
    // its receipt. Pending invitations never survive a world change or grant permission.
    internal sealed record Register(int Schema, string World, string Id, string Name, string Owner,
        Site Centre, int Revision, Grant[] History, bool Living = false)
    {
        internal static Register Found(string world, string owner, string name, Site centre)
        {
            if (string.IsNullOrWhiteSpace(world) || string.IsNullOrWhiteSpace(owner) || centre == null ||
                string.IsNullOrWhiteSpace(name) || name.Length > 30 || !name.All(char.IsLetterOrDigit))
                throw new InvalidDataException("Invalid founding details.");
            return new Register(1, world, Guid.NewGuid().ToString("N"), name, owner, centre, 1, Array.Empty<Grant>(), false);
        }

        internal Register SetLiving(bool enabled) => this with { Living = enabled };

        internal static Register Decode(byte[] bytes, string world)
        {
            if (bytes == null) return null;
            var v = JsonSerializer.Deserialize<Register>(bytes);
            if (v == null || v.Schema != 1 || v.World != world || !Guid.TryParseExact(v.Id, "N", out _) ||
                string.IsNullOrWhiteSpace(v.Owner) || v.Centre == null || v.History == null ||
                v.Revision != 1 + v.History.Length + v.History.Count(g => g.Released) ||
                v.History.Any(g => g?.Terms is not { Valid:true } t || t.World != world ||
                    t.Owner != v.Owner || t.VillageId != v.Id || t.Revision < 1 || t.Revision >= v.Revision ||
                    !EvidenceValid(g.Evidence)) ||
                v.History.Select(g => g.Terms.Ticket).Distinct().Count() != v.History.Length ||
                v.History.Select(g => g.Evidence).Distinct().Count() != v.History.Length ||
                Overlap(v.History,g=>g.Terms.Person) || Overlap(v.History,g=>g.Terms.Bed))
                throw new InvalidDataException("Unrecognized village save.");
            return v;
        }

        // The current clock can be earlier than a saved grant after a rewind.
        // Compare half-open intervals so a new booking can start at checkout.
        static bool Overlap<T>(Grant[] history, Func<Grant,T> key)
        {
            foreach (var group in history.Where(g=>!g.Released).GroupBy(key))
            {
                double end = double.NegativeInfinity;
                foreach (var grant in group.OrderBy(g=>g.Terms.Starts))
                {
                    if (grant.Terms.Starts < end) return true;
                    end = grant.Terms.Ends;
                }
            }
            return false;
        }

        static bool EvidenceValid(string value) => value?.Length == 64 && value.All(Uri.IsHexDigit);

        internal Grant Active(string person, double hour) =>
            History.SingleOrDefault(g => g.Terms.Person == person && g.Current(hour));

        internal bool Allows(string actor, string person, string duty, double hour, string ticket)
        {
            if (actor != Owner || duty is not ("mill" or "workshop" or "garden" or "weave" or "carpentry" or "smith" or "arborist" or "potter" or "glass" or "cook" or "baker")) return false;
            var grant = Active(person, hour);
            return grant != null && grant.Terms.Duty == duty && grant.Terms.Ticket == ticket;
        }

        internal Register Confirm(Endorsement decision, string requester, string person, string ticket,
            long now, double hour, bool bedAvailable)
        {
            var t = decision?.Terms;
            if (t == null || !t.Valid || t.Owner != Owner || requester != Owner || t.World != World ||
                t.VillageId != Id || t.Person != person || t.Ticket != ticket ||
                decision.Answer != "endorse" || !EvidenceValid(decision.Evidence))
                throw new InvalidOperationException("No matching accepted offer.");
            var prior = History.SingleOrDefault(g => g.Terms.Ticket == ticket);
            if (prior != null && prior.Terms == t && prior.Evidence == decision.Evidence) return this;
            if (prior != null || t.Revision != Revision || now >= t.Deadline || !double.IsFinite(hour) ||
                hour < t.Starts || hour >= t.Ends || !bedAvailable || History.Any(g => g.Evidence == decision.Evidence ||
                    (!g.Released && g.Terms.Starts < t.Ends && t.Starts < g.Terms.Ends &&
                        (g.Terms.Person == person || g.Terms.Bed == t.Bed))))
                throw new InvalidOperationException("Offer changed, expired or no longer available.");
            return this with { Revision = checked(Revision + 1),
                History = History.Append(new Grant(t, decision.Evidence, false)).ToArray() };
        }

        internal Register Release(string requester, string ticket)
        {
            if (requester != Owner) throw new InvalidOperationException("Only the village owner can end this agreement.");
            var grant = History.SingleOrDefault(g => g.Terms.Ticket == ticket);
            if (grant == null || grant.Released) return this;
            return this with { Revision = checked(Revision + 1),
                History = History.Select(g => g == grant ? g with { Released = true } : g).ToArray() };
        }
    }
}
