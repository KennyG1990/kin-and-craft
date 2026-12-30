using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed record Site(int X, int Y, int Z, int Dimension);
    internal sealed record Proposal(string World, string VillageId, int Revision, string Owner,
        string Person, string Duty, Site Bed, string Ticket, long Deadline, double Starts, double Ends)
    {
        // #183. The end of an agreement that lasts until the player ends it or the villager dies.
        internal const double Never = 1e12;
        internal bool Stays => Ends == Never;
        // Long enough to sleep in the bed.
        internal bool Nights => Ends - Starts > 8.01;

        internal bool Valid => Duties.Word(Duty) &&
            Guid.TryParseExact(Person, "N", out _) && Guid.TryParseExact(Ticket, "N", out _) &&
            Bed != null && double.IsFinite(Starts) && double.IsFinite(Ends) && Ends > Starts && (Ends - Starts <= 24 || Stays);

        internal Task<Endorsement> Consider(string training, int energy)
        {
            if (!Valid || energy < 0 || energy > 100) throw new InvalidDataException();
            return Society.ResidentClock.Consider(this,training ?? Society.ResidentClock.Untrained,energy);
        }
    }

    internal sealed record Endorsement(Proposal Terms, string Evidence, string Answer,
        string Option=null,JsonElement Proposal=default);
    internal sealed record Grant(Proposal Terms, string Evidence, bool Released, bool AwaitingReceipt=false)
    {
        internal bool Current(double hour) => !Released && !AwaitingReceipt && hour >= Terms.Starts && hour < Terms.Ends;
    }

    // Somebody with a rank in the village (#549). The name is the last one that the server knew.
    internal sealed record Helper(string Uid,string Name)
    {
        internal const int Most=Charter.MostPeople;
        internal static Helper[] Usable(Helper[] all) => all?.Where(h=>!string.IsNullOrWhiteSpace(h?.Uid) && h.Name!=null).DistinctBy(h=>h.Uid).Take(Most).ToArray() is { Length: >0 } some ? some : null;
    }

    // Immutable per-save snapshots. A single write records the membership, its bed and
    // its receipt. Pending invitations never survive a world change or grant permission.
    internal sealed record Register(int Schema, string World, string Id, string Name, string Owner,
        Site Centre, int Revision, Grant[] History, bool Living = false)
    {
        internal static Register Found(string world, string owner, string name, Site centre, Estate land = null)
        {
            if (string.IsNullOrWhiteSpace(world) || string.IsNullOrWhiteSpace(owner) || centre == null ||
                !VillageTitles.Allowed(name))
                throw new InvalidDataException("Invalid founding details.");
            return new Register(1, world, Guid.NewGuid().ToString("N"), name, owner, centre, 1, Array.Empty<Grant>(), false) { Plots = (land ?? Estate.New(centre)).Kept };
        }

        internal Register SetLiving(bool enabled) => this with { Living = enabled };

        // #159. A villager keeps their workplace when an agreement runs out, for the next one.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public Workshop[] Workplaces { get; init; }
        // #163. The houses that villagers built or still build.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public Building[] Buildings { get; init; }
        // #256. Who else belongs to the village. What they may do is up to their rank.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public Helper[] Helpers { get; init; }
        // #892. Whether they see for themselves what the village needs. Null as long as nobody there sleeps under a roof, and false when the founder does not want it.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public bool? Runs { get; init; }
        internal bool Managed(string uid) => uid==Owner || Helpers?.Any(h=>h.Uid==uid)==true;
        internal Register Helped(Helper[] helpers) => this with { Helpers = Helper.Usable(helpers) };
        // #184. How much of each good the player wants the village to have.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public System.Collections.Generic.Dictionary<string,int> Wanted { get; init; }
        // It keeps its place among the others, because they stand in the order in which somebody began them. (#528)
        // #673. Remembered bloomery sites belonging to this village so a new glassmaker can rebuild after a predecessor dies.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public Site[] Bloomeries { get; init; }
        // The land that is theirs, plot by plot. Without it they are from before there were plots.
        [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
        public int[] Plots { get; init; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object,Estate> lands=new();
        internal Estate Estate
        {
            get
            {
                object of=Plots ?? (object)Centre;
                if (of==null) return null;
                if (!lands.TryGetValue(of,out var land) || land.Middle!=Centre) lands.AddOrUpdate(of,land=Estate.Read(Centre,Plots));
                return land;
            }
        }
        internal Register Build(Building house) => this with { Buildings = Building.Usable(
            Buildings?.Any(b=>b.Id==house.Id)==true ? Buildings.Select(b=>b.Id==house.Id ? house : b).ToArray() : (Buildings ?? Array.Empty<Building>()).Append(house).ToArray(),Estate) };

        internal Workshop Home(string person) => Workplaces?.FirstOrDefault(w=>w.Person==person);
        internal Register Settle(Workshop home)
        {
            var rest = (Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Person!=home.Person).ToArray();
            if (!home.Valid(Estate) || rest.Any(w=>w.Shares(home)))
                throw new InvalidOperationException("That place cannot be the workplace of "+home.Name+".");
            var bloomeries = Bloomeries;
            if (home.Duty == "glass" && home.Places.TryGetValue("bloomery", out var bSite) &&
                (bloomeries == null || !bloomeries.Contains(bSite)))
                bloomeries = (bloomeries ?? Array.Empty<Site>()).Append(bSite).ToArray();
            return this with { Workplaces = rest.Append(home).ToArray(), Buildings = Furnished(home.Person), Bloomeries = bloomeries };
        }
        internal Register RememberBloomery(Site at) => at == null || (Bloomeries != null && Bloomeries.Contains(at))
            ? this
            : this with { Bloomeries = (Bloomeries ?? Array.Empty<Site>()).Append(at).ToArray() };
        internal Register Vacate(string person) => Home(person)==null && Furnished(person)==Buildings ? this :
            this with { Workplaces = Workshop.Usable(Workplaces?.Where(w=>w.Person!=person).ToArray(),Estate), Buildings = Furnished(person) };
        // Without the room that somebody has not finished yet.
        Building[] Furnished(string person) => Buildings?.Any(b=>b.Room && !b.Done && b.Person==person)!=true ? Buildings :
            Building.Usable(Buildings.Where(b=>!(b.Room && !b.Done && b.Person==person)).ToArray(),Estate);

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
            if (v.Helpers!=null) v=v.Helped(v.Helpers);
            // #425. A trade whose mod is not there any more stays a trade, so that these people keep their home, their chest and their order.
            foreach (string duty in v.History.Where(g=>!g.Released).Select(g=>g.Terms.Duty).Distinct()) Crafters.Remember(duty);
            return v.Workplaces==null && v.Buildings==null ? v :
                v with { Workplaces = Workshop.Usable(v.Workplaces,v.Estate), Buildings = Building.Usable(v.Buildings,v.Estate) };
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
            if (actor != Owner || duty is not ("mill" or "workshop" or "garden" or "weave" or "carpentry" or "smith" or "arborist" or "potter" or "glass" or "cook" or "baker" or "builder" or "breeder" or "farmer" or "butcher") && !Crafters.Has(duty)) return false;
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

        internal Register Admission(string ticket,bool waiting)
        {
            var match=History.Single(g=>g.Terms.Ticket==ticket && !g.Released);
            return this with {History=History.Select(g=>g==match ? g with {AwaitingReceipt=waiting} : g).ToArray()};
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
