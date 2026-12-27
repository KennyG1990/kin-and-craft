using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #193. The part of a talk that changes something. What can be said comes from the server, which also decides what follows.
    internal sealed partial class VillagerWindow
    {
        const int Marked = 52493; // The highlighted bed.
        PactChannel channel;
        string[] replies = Array.Empty<string>();
        string request, ticket, doing;
        long deadline, limit, again, offered, refresh, changed, pressed;
        string listed;
        int key;
        string sure; // What they were asked to do, and what they asked about once more.
        (string Code, string Name)[] plans = Array.Empty<(string, string)>(); // To choose from.
        (string Code, string Name)[] homes = Array.Empty<(string, string)>(); // Houses that can have one more room.
        bool marked, household; // For how many people a house is that they think of themselves.

        // Everything the player can say now, in the order of the numbers.
        IEnumerable<(string Text, Action Do)> Choices()
        {
            string Line(string code) => Lang.Get("villagersample:" + code);
            // While they think, there is nothing to choose. Otherwise a number could mean something else when the answer comes.
            if (request != null && doing != "replies") yield break;
            if (ticket != null)
            {
                yield return (Line("say-agreed"), () => Send("confirm", Line("say-agreed")));
                yield return (Line("say-otherbed"), () => Send("otherbed", Line("say-otherbed")));
                yield return (Line("say-changed"), () => { ticket = null; Mark(null); Told(Line("say-changed"), Line("say-understood")); });
                yield break;
            }
            if (sure is { } what)
            {
                yield return (Line($"say-{what}-yes"), () => { sure = null; Send(what, Line($"say-{what}-yes")); });
                yield return (Line($"say-{what}-no"), () => { sure = null; Told(Line($"say-{what}-no"), Line("say-understood")); });
                yield break;
            }
            if (homes.Length > 0)
            {
                foreach (var home in homes) yield return (home.Name, () => { homes = Array.Empty<(string, string)>(); Send("room", home.Name, home.Code); });
                yield return (Line("say-changed"), () => { homes = Array.Empty<(string, string)>(); Told(Line("say-changed"), Line("say-understood")); });
                yield break;
            }
            if (plans.Length > 0 && household)
            {
                foreach (int people in Enumerable.Range(1, Membership.MostPeople))
                {
                    string text = Line("say-for-" + people);
                    yield return (text, () => { household = false; plans = Array.Empty<(string, string)>(); Send("ownhouse", text, people.ToString()); });
                }
                yield return (Line("say-changed"), () => { household = false; plans = Array.Empty<(string, string)>(); Told(Line("say-changed"), Line("say-understood")); });
                yield break;
            }
            if (plans.Length > 0)
            {
                yield return (Line("say-ownhouse"), () => { household = true; Told(Line("say-ownhouse"), Line("say-howmany")); });
                foreach (var plan in plans) yield return (Lang.Get("villagersample:say-plan", plan.Name), () => Place(plan.Code, plan.Name));
                yield return (Line("say-changed"), () => { plans = Array.Empty<(string, string)>(); Told(Line("say-changed"), Line("say-understood")); });
                yield break;
            }
            foreach (var topic in VillagerPage.Topics.Where(t => t.Code != "goal" || person.Read("goal") != ""))
            {
                string question = Line("ask-" + topic.Code);
                yield return (question, () => Told(question, person.Page().Answer(topic.Code, Now, Day)));
            }
            if (freely != null) yield return (Line("ask-freely"), () => Leave(freely));
            string duty = Duties.Training(person.Read("trade"));
            foreach (string reply in replies)
            {
                string text = reply == "order" ? Line("say-order-" + duty) :
                    Lang.Get("villagersample:say-" + reply, duty == null ? "" : Crafters.Of(duty)?.Name ?? Line("role-" + duty));
                yield return (text, reply is "leave" or "stophouse" ? () => { sure = reply; Told(text, Line($"say-{reply}-sure")); } : () => Send(reply, text));
            }
        }

        // What is under the hand may have changed a moment ago. A second click of the same hand was not meant for that.
        void Choose(Action what)
        {
            if (Environment.TickCount64 - changed > 500) what();
        }

        // A key that is held down counts once.
        bool Press(int number)
        {
            long now = Environment.TickCount64;
            bool held = key == number && now - pressed < 300;
            (key, pressed) = (number, now);
            if (Choices().Skip(number).FirstOrDefault().Do is not { } act) return false;
            if (!held) Choose(act);
            return true;
        }

        // The player says something, and the villager answers.
        void Told(string line, string answer)
        {
            capi.Gui.PlaySound("menubutton_press");
            said.Add((Lang.Get("villagersample:talk-you"), line));
            stays = Environment.TickCount64 + 6000;
            if (answer != null) said.Add((person.GetName(), answer));
            Again();
        }

        // The link that was clicked is part of the window that is replaced here.
        void Again()
        {
            while (said.Count > 40) said.RemoveAt(0);
            capi.Event.EnqueueMainThreadTask(() => { if (IsOpened() && tab == 0) Compose(); }, "villager-answer");
        }

        void Send(string action, string line = null, string more = null)
        {
            if (channel == null || request != null && doing != "replies") return;
            string about = action is "confirm" or "otherbed" ? ticket : more;
            doing = action;
            limit = 0;
            // An offer holds for two minutes, and thinking is part of that.
            if (action is not ("replies" or "confirm")) offered = Environment.TickCount64;
            ticket = null;
            Mark(null);
            Ask(action, about);
            if (line != null) Told(line, null);
        }

        void Ask(string action, string about)
        {
            request = channel.Send(capi, action, about);
            again = 0;
            // Deciding can take a while on a busy computer. As long as the game answers, there is no hurry.
            deadline = Environment.TickCount64 + 20000;
            if (limit == 0) limit = Environment.TickCount64 + 120000;
        }

        // Whoever is asked for work walks off at once. What they said can still be read.
        // Somebody in creative mode clicks from further away, and people walk on until they have heard it.
        long stays = Environment.TickCount64 + 6000;

        // Once in every frame.
        void Listen()
        {
            long now = Environment.TickCount64;
            if (request == null)
            {
                if (ticket != null && now - offered > 110000)
                {
                    ticket = null;
                    Mark(null);
                    End(Lang.Get("villagersample:say-late"), true);
                }
                // They may have begun or finished something.
                else if (ticket == null && sure == null && plans.Length == 0 && tab == 0 && now > refresh) Send("replies");
                return;
            }
            if (channel.Reply is not { } reply || reply.Request != request || reply.Person != person.Read("identity"))
            {
                if (now > Math.Min(deadline, limit)) End(doing == "replies" ? null : Lang.Get("villagersample:say-silent"), false);
                return;
            }
            string words = string.IsNullOrEmpty(reply.Said) ? reply.Message : reply.Said;
            switch (reply.State)
            {
                case "waiting":
                    if (again == 0)
                    {
                        again = now + 250;
                        // A village that was just founded gets its name before the rest is decided.
                        if (!string.IsNullOrEmpty(reply.Said)) { said.Add((person.GetName(), reply.Said)); Again(); }
                    }
                    else if (now > limit) End(Lang.Get("villagersample:say-silent"), false);
                    else if (now >= again) Ask("review", reply.Ticket);
                    break;
                case "replies":
                    var before = replies;
                    replies = reply.Message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    request = null;
                    refresh = now + 2000;
                    if (!replies.SequenceEqual(before)) Again();
                    break;
                case "plans":
                    plans = reply.Message.Split(';').Select(p => p.Split('=')).Select(p => (p[0], p[1])).ToArray();
                    End(Lang.Get("villagersample:say-which"), false);
                    break;
                case "homes": // number=who lives there|how far away
                    homes = reply.Message.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(h => h.Split('=', '|')).Where(h => h.Length == 3)
                        .Select(h => (h[0], h[1] == "" ? Lang.Get("villagersample:say-home-empty", h[2]) : Lang.Get("villagersample:say-home-of", h[1]))).ToArray();
                    End(Lang.Get("villagersample:say-whichhome"), false);
                    break;
                case "review":
                    ticket = reply.Ticket;
                    Mark(reply.Spot);
                    End(words, false);
                    break;
                default:
                    // If they cannot say now what is possible, asking again would not help.
                    End(doing == "replies" ? null : words, doing != "replies");
                    break;
            }
        }

        void End(string words, bool more)
        {
            request = null;
            refresh = Environment.TickCount64 + 2000;
            if (!string.IsNullOrEmpty(words)) stays = Environment.TickCount64 + 6000;
            if (!string.IsNullOrEmpty(words)) said.Add((person.GetName(), ".!?".Contains(words[^1]) ? words : words + "."));
            if (more) Send("replies");
            if (more || !string.IsNullOrEmpty(words)) Again();
        }

        // The player shows them where. The window would be in the way.
        void Place(string code, string name)
        {
            request = null;
            capi.Event.EnqueueMainThreadTask(() =>
            {
                TryClose();
                HousePlacer.Begin(capi, person, channel, code, name);
            }, "villager-place");
        }

        // The bed they talk about lights up while the player decides.
        void Mark(string spot)
        {
            var cells = new List<BlockPos>();
            if (spot?.Split(' ') is { Length: 4 } at && at.All(n => int.TryParse(n, out _)))
            {
                var head = new BlockPos(int.Parse(at[0]), int.Parse(at[1]), int.Parse(at[2]), int.Parse(at[3]));
                cells.Add(head);
                if (BlockFacing.FromCode(capi.World.BlockAccessor.GetBlock(head).Code?.Path.Split('-').Last()) is { } side) cells.Add(head.AddCopy(side));
            }
            if (cells.Count == 0 && !marked) return;
            marked = cells.Count > 0;
            capi.World.HighlightBlocks(capi.World.Player, Marked, cells);
        }

        public override void OnGuiClosed()
        {
            Mark(null);
            channel?.Send(capi, "bye", null);
            base.OnGuiClosed();
        }
    }
}
