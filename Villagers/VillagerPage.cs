using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #172. What the window of a villager says, without the window. Only things that they know themselves.
    internal sealed record VillagerPage(string Name, string Trade, string Doing, string Story, string Opinion,
        string Home, string Workplace, (string Name, string Text, string Me)[] Traits, Rest Rest, (string Text, double? Hour)[] Work,
        string Able = "", string Faith = "", string Goal = "", string Family = "", string Worn = "", string Needs = "", string Standing = "", string Known = "")
    {
        internal sealed record Topic(string Code, string Question);

        internal static readonly Topic[] Topics =
        {
            new("doing", "What are you doing?"), new("goal", "What does this village need?"), new("work", "How is work going?"), new("self", "Tell me about yourself."),
            new("able", "What are you good at?"), new("needs", "What do you need for your work?"),
            new("others", "Who do you get along with?"), new("sleep", "When do you sleep?")
        };

        internal string Answer(string topic, double now, double day) => topic switch
        {
            "doing" => (Doing == "" ? "Nothing in particular." : End(Doing)) + (Worn == "" ? "" : " " + Worn),
            "work" => Work.Length == 0 ? "I have not finished anything here yet." :
                (Work.Length == 1 ? "I have finished one job here. " : $"I have finished {Work.Length} jobs here. The last one: ") + End(Work[^1].Text) +
                (Work[^1].Hour is { } h ? $" That was {Ago(h, now, day)}." : ""),
            "self" => string.Join(" ", new[] { Story }.Concat(Traits.Select(t => End(t.Me))).Append(Faith).Append(Known).Where(t => t != "")) is { Length: > 0 } me ? me :
                "There is not much to tell.",
            "goal" => Goal, "able" => Able, "needs" => TradeNeeds.Spoken(Trade, Needs),
            "others" => Family == "" && Opinion == "" ? "I do not know anybody here well yet." : string.Join(" ", new[] { Family, Opinion == "" ? "" : End(Opinion) }.Where(t => t != "")),
            "sleep" => $"I go to bed at about {Clock(Rest.Bedtime)} and get up at about {Clock(Rest.Bedtime + Rest.Length)}.",
            _ => ""
        };

        // Latest first.
        internal IEnumerable<(string When, string Text)> Memories(double now, double day) => Work.Reverse()
            .Where(w => !string.IsNullOrWhiteSpace(w.Text)).Select(w => (w.Hour is { } h ? Capital(Ago(h, now, day)) : "Earlier", End(w.Text)));

        internal static string Clock(double hour)
        {
            int minutes = (int)Math.Round(hour * 60) % (24 * 60);
            return $"{minutes / 60:00}:{minutes % 60:00}";
        }

        // Days change at midnight, on a day of any length.
        internal static string Ago(double then, double now, double day)
        {
            long days = (long)Math.Floor(now / day) - (long)Math.Floor(then / day);
            string at = Clock(then % day * 24 / day);
            return days <= 0 ? "today at " + at : days == 1 ? "yesterday at " + at : $"{days} days ago";
        }

        static string End(string text) => text.Length == 0 || ".!?".Contains(text[^1]) ? text : text + ".";
        static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }
}
