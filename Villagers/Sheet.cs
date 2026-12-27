using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #280. What somebody brought into the world, and what became of it until they came here: how quickly they learn, their
    // gift for each field of work, how far they got in their own trade, what they like and hate doing, and what they
    // believe in. It is drawn once from their identity and kept with them. The words for it are in the language file.
    internal sealed record Sheet(int Wits, int Hand, IReadOnlyDictionary<string, int> Gifts, string Likes, string Hates, string Faith)
    {
        internal const int Never = 0, Poor = 1, Average = 2, Good = 3, Born = 4;
        internal static readonly string[] Fields = { "building", "wood", "farming", "kitchen", "clay", "metal", "glass", "cloth", "animals", "hunting", "fighting" };
        internal static readonly string[] Heads = { "slow", "average", "quick" }, Hands = { "beginner", "trained", "skilled", "master" };
        // Our own, and nobody's real religion. The last one believes in nothing of the kind.
        internal static readonly string[] Faiths = { "hearth", "grove", "bell", "road", "makers", "lights", "none" };

        internal static string Field(string duty) => duty switch
        {
            "builder" or "carpentry" => "building", "arborist" => "wood", "garden" or "farmer" => "farming", "cook" or "baker" or "mill" => "kitchen",
            "potter" => "clay", "smith" => "metal", "glass" => "glass", "weave" => "cloth", "guard" => "fighting", "breeder" => "animals", "butcher" => "hunting", _ => Crafters.Of(duty)?.Skill
        };

        internal int Gift(string field) => Gifts.TryGetValue(field ?? "", out int own) ? own : Average;

        // How fast the work of their own trade goes, and how fast anything else that they help with.
        internal double Trade(string field) => new[] { .85, 1, 1.08, 1.15 }[Hand] * new[] { 1, 1, 1, 1.05, 1.1 }[Gift(field)];
        internal double Help(string field) => field == null ? 1 : new[] { .7, .85, 1, 1.1, 1.2 }[Gift(field)];

        // Each part has a draw of its own, so that a new one later does not change the others.
        static int Pick(string identity, string part, params int[] weights)
        {
            int at = TraitList.Draw(identity, "sheet-" + part).Next(weights.Sum()), n = 0;
            while (at >= weights[n]) at -= weights[n++];
            return n;
        }
        static int WitsOf(string identity) => Pick(identity, "wits", 20, 60, 20);
        static int HandOf(string identity) => Pick(identity, "hand", 20, 45, 27, 8);
        static string FaithOf(string identity) => Faiths[Pick(identity, "faith", 14, 14, 13, 13, 13, 13, 20)];

        internal static Sheet Draw(string identity, string duty)
        {
            string trade = Field(duty);
            int Pick(string part, params int[] weights) => Sheet.Pick(identity, part, weights);
            // Nobody took up a trade that they have no gift for.
            var gifts = Fields.ToDictionary(f => f, f => f == trade ? Average + Pick("gift-" + f, 45, 40, 15) : Poor + Pick("gift-" + f, 30, 45, 20, 5));
            var others = Fields.Where(f => f != trade).OrderBy(f => TraitList.Draw(identity, "sheet-order-" + f).Next()).ToArray();
            int never = Pick("never", 55, 35, 10);
            foreach (string f in others.OrderBy(f => gifts[f]).Take(never)) gifts[f] = Never;
            // Everybody is good at something and bad at something.
            if (gifts.Values.All(g => g < Good)) gifts[others.First(f => gifts[f] != Never)] = Good;
            if (gifts.Values.All(g => g > Poor)) gifts[others.LastOrDefault(f => gifts[f] < Good) ?? others[^1]] = Poor;

            string likes = trade != null && Pick("likes", 70, 30) == 0 ? trade : others.First(f => gifts[f] >= Average);
            var hated = others.Reverse().Where(f => f != likes).OrderByDescending(f => gifts[f] <= Poor).ToArray();
            // Some do not even like their own trade. They work in it all the same.
            string hates = trade != null && likes != trade && Pick("hates", 70, 30) == 1 ? trade : hated[0];
            return new(WitsOf(identity), HandOf(identity), gifts, likes, hates, FaithOf(identity));
        }

        // What a notice on the hiring board can ask for (#286), besides traits. Who is a master is skilled too.
        internal static readonly string[] Marks = new[] { "wits-quick", "wits-slow", "hand-beginner", "hand-skilled", "hand-master" }.Concat(Faiths.Select(f => "faith-" + f)).ToArray();
        static IEnumerable<string> Shows(int wits, int hand, string faith) => new[] { "wits-" + Heads[wits], "hand-" + Hands[hand], hand == 3 ? "hand-skilled" : null, "faith-" + faith }.Where(m => Marks.Contains(m));
        internal IEnumerable<string> Shows() => Shows(Wits, Hand, Faith);
        // The same for somebody who is not in the world yet. These do not depend on the trade that they will have.
        internal static IEnumerable<string> Shows(string identity) => Shows(WitsOf(identity), HandOf(identity), FaithOf(identity));

        internal string Save() => string.Join(';', Wits, Hand, string.Join(',', Gifts.Select(g => g.Key + "=" + g.Value)), Likes, Hates, Faith);

        // Null if there is none, or if it makes no sense. Fields that were not known yet when it was drawn are average.
        internal static Sheet Of(string saved)
        {
            var parts = (saved ?? "").Split(';');
            if (parts.Length != 6 || !int.TryParse(parts[0], out int wits) || wits is < 0 or > 2 || !int.TryParse(parts[1], out int hand) || hand is < 0 or > 3) return null;
            var gifts = new Dictionary<string, int>();
            foreach (var pair in parts[2].Split(',').Select(p => p.Split('=')))
                if (pair.Length == 2 && Fields.Contains(pair[0]) && int.TryParse(pair[1], out int gift) && gift is >= Never and <= Born) gifts[pair[0]] = gift;
            return new(wits, hand, gifts, Fields.Contains(parts[3]) ? parts[3] : null, Fields.Contains(parts[4]) ? parts[4] : null, Faiths.Contains(parts[5]) ? parts[5] : "none");
        }
    }
}
