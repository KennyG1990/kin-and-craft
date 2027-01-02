using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #193. Founding a village, hiring and asking for work by talking. The same rules as for the commands.
    internal sealed partial class Membership
    {
        readonly HashSet<Site> passed = new(); // Beds that the player did not want for the person they talk to.

        // Null if it is not about any of this.
        PactReply Talk(IServerPlayer who, Resident person, PactRequest request, Register v)
        {
            PactReply Says(string state, string said, string ticket = "", string spot = "") =>
                new(request.Request, request.Person, state, said, ticket, said, spot);
            // Nobody else can keep them from their work.
            bool mine = HasRank(v,who);
            if (!Shows(request) && (v == null || mine)) person.Listen(who.PlayerUID);
            if (mine) v = Tidy(v);
            var here = v?.Active(request.Person, Hour);
            string trade = person.Read("trade");
            var replies = dayActive ? Array.Empty<string>() : TalkReplies.For(trade, person.InVillageWorld(), v != null || !Settings.MayFound(who), right => May(v,who,right), here?.Terms.Duty,
                v?.History.Any(g => g.Terms.Person == request.Person && g.AwaitingReceipt && !g.Released) == true, here != null && Unfinished(v, request.Person) != null, v?.Buildings?.Any(Extends) == true, May(v,who,Right.Wolves) && SpareWolf() != null, here != null && Relocates(v, request.Person), here != null && Unfinished(v, request.Person) is { } own && Later(own)).ToArray();
            if (request.Action == "replies") return Says("replies", string.Join(" ", replies));

            if (request.Action == "otherbed")
            {
                Require(pending is { } now && ReferenceEquals(now.Person, person) && now.Offer.Ticket == request.Ticket &&
                    now.Decision.IsCompleted && (May(v,who,Right.Hire) || now.Offer.Owner == who.PlayerUID) && (v == null) == (now.Draft != null), "I do not know what you mean.");
                passed.Add(pending.Offer.Bed);
                var other = FreeBed(v ?? pending.Draft, who, false);
                Require(other != null, "I see no other free bed here.");
                return Offer(pending.Offer.Duty, other, "", pending.Draft);
            }
            if (request.Action == "wolf")
            {
                Require(replies.Contains("wolf"), "We need the wolves that we have. Ask me again when there are more of them.");
                return Says("done", GiveWolf(who, v));
            }
            if (request.Action == "workplace")
            {
                Require(replies.Contains("workplace"), "That is not possible now.");
                return Says("done", Elsewhere(who, v, person));
            }
            if (AskBuilder(who, person, request, v, replies) is { } built) return Says(built.State, built.Text, request.Ticket);
            if (request.Action is not ("order" or "leave") && TalkReplies.Offered(request.Action, trade) == null) return null;
            Require(replies.Contains(request.Action), "That is not possible now.");
            if (request.Action == "order")
            {
                string duty = here.Terms.Duty;
                bool later = person.OpenOrder != null, tired = person.Tired(duty);
                if (!later && !tired) return Says("done", TakeOrder(who, v, person, duty).Said);
                Require(later || here.Terms.Nights, "I am too tired for more work today.");
                person.Ask();
                return Says("done", later ? "I will do that after the work I have now." : "I am too tired now. I will do it after a night's sleep.");
            }
            if (request.Action == "leave")
            {
                const string ended = "Agreement ended. Rights withdrawn.";
                string more = Handle(who, new[] { "end", here.Terms.Ticket });
                return Says("done", "Then I will go. Farewell." + (more.StartsWith(ended, StringComparison.Ordinal) ? more[ended.Length..] : ""));
            }

            passed.Clear();
            // The village begins when they agree, and not before.
            var draft = v == null ? Founding(who, Villages.Of(api).Name(Kept(save.SavegameIdentifier,""),Place(who.Entity.Pos.AsBlockPos))) : null;
            var free = FreeBed(v ?? draft, who, true);
            Require(free != null, "I would need a free bed. Put one down near here, with room to stand beside it, and ask me again.");
            return Offer(TalkReplies.Offered(request.Action, trade), free, draft == null ? "" : $"A village! We could call it {draft.Name}.", draft);

            PactReply Offer(string duty, Site at, string first, Register begins)
            {
                // What the player selected with a command stays selected.
                var selected = bed;
                bed = at;
                try { Handle(who, new[] { "offer", person.EntityId.ToString(), duty, "stay" }, begins); }
                finally { bed = selected; }
                return Says("waiting", first, pending.Offer.Ticket);
            }
        }

        // #467. Somebody who works at a station can move to another one. Whoever asks again does not mean one of those that they had.
        readonly Dictionary<string, HashSet<Site>> had = new();
        bool Relocates(Register v, string person) => v?.Home(person) is { } home && home.Duty != "breeder" && Trade.All.TryGetValue(home.Duty, out var trade) && trade.Keeps.Any(k => k.Place == Main(trade));
        // A wood cutter works wherever trees are, and has a chest for the tools.
        static string Main(Trade trade) => trade.Kind == "tree" ? trade.Supply : trade.Place;
        string Elsewhere(IPlayer who, Register v, Resident person)
        {
            string id = person.Read("identity");
            Require(person.OpenOrder == null && !person.Assigned, "I am in the middle of my work. Ask me again when it is done.");
            var home = v.Home(id);
            var trade = Trade.All[home.Duty];
            if (!had.TryGetValue(id, out var before)) had[id] = before = new();
            if (home.Places.TryGetValue(Main(trade), out var now)) before.Add(now);
            person.GetUp(); // They look for the way from where they stand.
            person.Shuns = before;
            Dictionary<string, Site> places; string problem;
            try { (places, problem) = person.Settle(home.Duty, As(who, v), v.Centre, new Chosen(person.GetName())); }
            finally { person.Shuns = null; }
            if (places?.ContainsKey(Main(trade)) != true)
            {
                before.Clear();
                throw new InvalidOperationException("I know no other place in the village where I could do my work.");
            }
            Settle(person, home.Duty, places);
            return $"I will work at the {Sign(Read().Home(id))} from now on. {problem}".TrimEnd();
        }

        // The game was closed while somebody moved in. Nobody works on that any more, so they can be asked again.
        Register Tidy(Register v)
        {
            foreach (var g in v.History.Where(g => g.AwaitingReceipt && !g.Released && !admitting.Contains(g.Terms.Ticket)).ToArray())
            {
                Store(v, v.Release(v.Owner, g.Terms.Ticket));
                v = Read();
            }
            return v;
        }

        // The bed that the player selected or stands beside, or else the closest free one in a closed room, or anywhere.
        // Nobody moves into a room that the player keeps for themself.
        // Where: somebody moves without being asked, and only there.
        Site FreeBed(Register v, IPlayer owner, bool selected, System.Func<Site, bool> where = null)
        {
            if (selected && Available(v, owner, bed)) return bed;
            double Far(Site p) => owner.Entity.Pos.SquareDistanceTo(p.X + .5, p.Y, p.Z + .5);
            bool chooses = !Alone && where == null && Founder.Here(owner); // A player means the bed beside them.
            var shared = chooses ? null : Lodgings(v);
            return SettlementScan.Stations(api,v.Estate).Where(s => s.Entity is BlockEntityBed).Select(s => Place(s.At)).Where(p => !KeptOut(p) && !PlayersBed(p) && !promised.ContainsValue(p) && where?.Invoke(p) != false)
                .OrderBy(p => Far(p) <= 9 && chooses ? 0 : Indoors(p) ? 1 : 2).ThenBy(p => shared?.Invoke(p) ?? 0).ThenBy(Far)
                .FirstOrDefault(p => !passed.Contains(p) && Available(v, owner, p));
        }

        // What they say to an offer, and which bed they mean.
        (string Said, string Spot) Spoken(Proposal t, Endorsement answer, IPlayer who)
        {
            if (answer.Answer != "endorse") return (TalkReplies.Declined(answer.Answer, answer.Option), "");
            var from = who.Entity.Pos;
            return (TalkReplies.Terms(t.Duty, TalkReplies.Side(t.Bed.X + .5 - from.X, t.Bed.Z + .5 - from.Z)), $"{t.Bed.X} {t.Bed.Y} {t.Bed.Z} {t.Bed.Dimension}");
        }
    }
}
