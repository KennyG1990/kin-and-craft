using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace VillageSample
{
    // #461. What a child needs, each from 0 to 100. Nobody here eats out of a chest yet (#386), so whoever feeds it has something along.
    // KennyG1990/society-sim#589 will decide one day who looks after it. It knows nothing about the game.
    internal sealed record Needs(double Food, double Company, double Play)
    {
        internal static readonly Needs Born = new(100, 100, 100);
        internal const double Little = 35; // Below this it shows.

        static double Clip(double n) => Math.Clamp(n, 0, 100);

        // Games: 0 when it does not play, 1 alone, 2 with another child. In its sleep a child needs less.
        internal Needs After(double hours, bool asleep, bool near, int games) => new(
            Clip(Food - hours * (asleep ? 2.5 : 5)),
            Clip(Company + hours * (near ? 25 : asleep ? -2 : -8)),
            Clip(Play + hours * (asleep ? -1 : games > 1 ? 45 : games == 1 ? 20 : -7)));

        internal Needs Fed() => this with { Food = 100 };
        // Somebody came and stayed for a while.
        internal Needs Visited() => new(100, Clip(Company + 40), Clip(Play + 30));

        // The worst first. Without any of them it is happy.
        internal string[] Lacks => All.Where(n => n.Level < Little).OrderBy(n => n.Level).Select(n => n.Name).ToArray();
        internal IEnumerable<(string Name, double Level)> All => new[] { ("food", Food), ("company", Company), ("play", Play) };

        // What a child that can walk sets off for. It does not wait until it is bad.
        internal string Wants => Food < 50 ? "food" : Company < 45 ? "company" : Play < 65 ? "play" : null;

        internal string Save() => string.Join(' ', All.Select(n => n.Level.ToString("0.##", CultureInfo.InvariantCulture)));
        internal static Needs Of(string saved) => (saved ?? "").Split(' ') is { Length: 3 } parts &&
            parts.Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : -1).ToArray() is var levels && levels.All(n => n is >= 0 and <= 100)
            ? new(levels[0], levels[1], levels[2]) : null;
    }

    // #463. How somebody was raised: for how many hours, and how much they had of everything in that time.
    internal sealed record Childhood(double Hours, double Food, double Company, double Play)
    {
        internal static readonly Childhood None = new(0, 0, 0, 0);
        internal Childhood And(Needs had, double hours) => new(Hours + hours, Food + had.Food * hours / 100, Company + had.Company * hours / 100, Play + had.Play * hours / 100);

        // From 0 to 1, or nothing for somebody of whom nobody knows.
        double? Share(double part) => Hours < 24 ? null : Math.Clamp(part / Hours, 0, 1);

        // Much of something and little of it leave their mark on many, and on nobody for certain.
        internal string Raise(TraitList list, string traits, string id)
        {
            foreach (var (what, part, much, little) in new[] {
                ("company", Company, new[] { "friendly" }, new[] { "gruff", "gruff", "hardworking" }), // Whoever had to do without others became shy, or needs nobody.
                ("food", Food, new[] { "quick" }, new[] { "slow", "longsleeper" }),
                ("play", Play, new[] { "earlyriser", "hardworking" }, new[] { "slowstarter", "easygoing" }) })
            {
                if (Share(part) is not { } had) continue;
                var draw = TraitList.Draw(id, "raised-" + what);
                double sure = Math.Clamp(Math.Abs(had - .6) * 1.2, 0, .6);
                var one = had >= .6 ? much : little;
                string code = one[draw.Next(one.Length)];
                if (draw.NextDouble() < sure) traits = list.Turn(traits, code);
            }
            return traits;
        }

        // What they say about it later.
        internal string Says(bool mother, bool father) => string.Join(" ", new[] {
            !mother && !father ? "I grew up without my parents." : !mother ? "I grew up without my mother." : !father ? "I grew up without my father." : null,
            Share(Company) < .45 ? "I was often alone as a child." : null,
            Share(Food) < .45 ? "There was often too little to eat." : null,
            Share(Play) < .45 ? "There was not much time to play." : null,
            Share(Food) > .7 && Share(Company) > .7 && Share(Play) > .7 ? "I had a good childhood." : null }.Where(s => s != null));

        internal string Save() => string.Join(' ', new[] { Hours, Food, Company, Play }.Select(n => n.ToString("0.###", CultureInfo.InvariantCulture)));
        internal static Childhood Of(string saved) => (saved ?? "").Split(' ') is { Length: 4 } parts &&
            parts.Select(p => double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : -1).ToArray() is var n && n.All(x => x >= 0)
            ? new(n[0], n[1], n[2], n[3]) : None;
    }
}
