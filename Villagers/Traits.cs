using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace VillageSample
{
    // One trait and what it does in the world. Its name and text are in the language file.
    internal sealed record Trait(string Code, string Kind, double Walk = 1, double Work = 1, double Morning = 1,
        double Greet = 1, double? Sleep = null, double? Bedtime = null);

    // When somebody sleeps, in hours of a day of 24. A bedtime of 25 is one o'clock at night.
    internal sealed record Rest(double Bedtime, double Length)
    {
        internal static readonly Rest Usual = new(22, 8);

        // The same sleep at another bedtime, to a quarter of an hour. From noon to noon, so that a night stays one night.
        internal Rest At(double bedtime)
        {
            if (!double.IsFinite(bedtime)) return this;
            double hour = (Math.Round(bedtime * 4) / 4 - 12) % 24;
            return this with { Bedtime = (hour < 0 ? hour + 24 : hour) + 12 };
        }

        // The same for somebody who has to be up at a certain hour. They get up earlier for it, but for less than half
        // of their sleep they do not go to bed at all.
        internal long Night(double hour, double day, double up, out double wake)
        {
            long night = Night(hour, day, out wake);
            double length = Length * day / 24;
            if (wake <= up) return night;
            bool worth = up - (wake - length) >= length / 2;
            wake = up;
            return worth && hour < up ? night : -1;
        }

        // The number of the night that this hour falls in, or -1 by day, and when it ends.
        internal long Night(double hour, double day, out double wake)
        {
            double scale = day / 24, start = Bedtime * scale, length = Length * scale;
            long night = (long)Math.Floor((hour - start) / day);
            wake = night * day + start + length;
            return hour < wake ? night : -1;
        }
    }

    // The traits of one person, taken together.
    internal sealed record Character(Trait[] Traits)
    {
        internal double Walk => Product(t => t.Walk);
        internal double Greet => Product(t => t.Greet);
        internal double Work(double hoursAwake) =>
            Product(t => t.Work) * (hoursAwake is >= 0 and < 1 ? Product(t => t.Morning) : 1);
        double Product(Func<Trait, double> part) => Traits.Aggregate(1.0, (all, t) => all * part(t));

        // Half an hour more or less, so that not everybody goes to bed at the same moment.
        internal Rest Rest(string identity) => new(
            (Traits.Select(t => t.Bedtime).FirstOrDefault(b => b != null) ?? VillageSample.Rest.Usual.Bedtime) +
                TraitList.Draw(identity, "bedtime").Next(-30, 31) / 60.0,
            Traits.Select(t => t.Sleep).FirstOrDefault(s => s != null) ?? VillageSample.Rest.Usual.Length);
    }

    internal sealed class TraitList
    {
        internal const int Most = 4;
        readonly Dictionary<string, Trait> traits;
        readonly HashSet<(string, string)> apart = new();

        internal IEnumerable<Trait> All => traits.Values;

        internal static TraitList Read(string json)
        {
            var file = JsonSerializer.Deserialize<Source>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            return new TraitList(file.Traits, file.Exclude);
        }
        sealed record Source(Trait[] Traits, string[][] Exclude);

        TraitList(Trait[] all, string[][] exclude)
        {
            foreach (var t in all)
                if (string.IsNullOrWhiteSpace(t.Code) || t.Kind is not ("good" or "bad" or "mixed") ||
                    t.Walk is < .5 or > 1.5 || t.Work is < .5 or > 1.5 || t.Morning is < .25 or > 1 || t.Greet is < 0 or > 10 ||
                    t.Sleep is < 4 or > 12 || t.Bedtime is < 18 or > 28)
                    throw new InvalidDataException("Check trait " + t.Code);
            traits = all.ToDictionary(t => t.Code, StringComparer.Ordinal);
            foreach (var pair in exclude ?? Array.Empty<string[]>())
            {
                if (pair.Length != 2 || pair.Any(c => !traits.ContainsKey(c))) throw new InvalidDataException("Check excluded traits");
                apart.Add((pair[0], pair[1]));
                apart.Add((pair[1], pair[0]));
            }
        }

        // Kept codes that no longer exist are skipped, so a changed list never blocks a save.
        internal Character Of(string saved) => new((saved ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(c => traits.GetValueOrDefault(c)).Where(t => t != null).ToArray());

        // One good and one bad trait, and up to two more. The same person always draws the same.
        internal string Choose(string identity)
        {
            var draw = Draw(identity, "traits");
            var own = new List<Trait>();
            void Add(Func<Trait, bool> kind)
            {
                var left = traits.Values.Where(t => kind(t) && !own.Contains(t) && own.All(o => !apart.Contains((o.Code, t.Code))))
                    .OrderBy(t => t.Code, StringComparer.Ordinal).ToArray();
                if (left.Length > 0) own.Add(left[draw.Next(left.Length)]);
            }
            Add(t => t.Kind == "good");
            Add(t => t.Kind == "bad");
            int more = draw.Next(Most - 1);
            for (int i = 0; i < more; i++) Add(_ => true);
            return string.Join(',', own.Select(t => t.Code));
        }

        // #463. This trait instead of its opposite, or beside the others, or instead of the last one when they have enough.
        internal string Turn(string saved, string code)
        {
            if (!traits.TryGetValue(code, out var trait)) return saved;
            var own = Of(saved).Traits.Where(t => t.Code == code || !apart.Contains((t.Code, code))).ToList();
            if (own.Contains(trait)) return string.Join(',', own.Select(t => t.Code));
            if (own.Count >= Most) own.RemoveAt(own.Count - 1);
            own.Add(trait);
            return string.Join(',', own.Select(t => t.Code));
        }

        internal static Random Draw(string identity, string purpose) => new(BitConverter.ToInt32(
            SHA256.HashData(Encoding.UTF8.GetBytes(purpose + "/" + identity)), 0));
    }
}
