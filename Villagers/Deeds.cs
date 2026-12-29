using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VillageSample
{
    // #549. What a player has done for a village. Days: on how many days they were there. Loads: how many full stacks they brought, less what they took. Beaten: how many attackers.
    internal sealed record Deeds(string Uid,string Name,int Days=0,double Loads=0,int Beaten=0,int Last=-1)
    {
        internal const int Most=64, Fight=4;
        // Nobody buys a rank in one evening, and nobody gets one for standing around.
        static readonly (string From,string To,int Days,double Help)[] Steps={(Charter.Guest,Charter.Member,3,8),(Charter.Member,Charter.Helper,12,40)};
        internal double Help => Loads+Fight*Beaten;
        // The next rank that they have earned, or null. It is only a word for the owner, and gives no right.
        internal string Earned(Charter ranks)
        {
            string now=ranks.Of(Uid).Id;
            return Steps.FirstOrDefault(s=>s.From==now) is { To: { } to } step && Days>=step.Days && Help>=step.Help && ranks.Ranks.Any(r=>r.Id==to) ? to : null;
        }
        internal Deeds There(int day) => day==Last ? this : this with {Days=Days+1,Last=day};

        // How many stacks of it went from the player into the chest between two looks. Somebody else can have used the chest meanwhile, so only what both sides show counts.
        internal static double Brought(IReadOnlyDictionary<string,int> had,IReadOnlyDictionary<string,int> has,IReadOnlyDictionary<string,int> held,IReadOnlyDictionary<string,int> holds,Func<string,int> stack)
        {
            double sum=0;
            foreach (string code in had.Keys.Concat(has.Keys).Concat(held.Keys).Concat(holds.Keys).Distinct())
            {
                int lost=had.GetValueOrDefault(code)-has.GetValueOrDefault(code), gained=holds.GetValueOrDefault(code)-held.GetValueOrDefault(code);
                if (lost>0 && gained>0) sum+=Math.Min(lost,gained)/(double)Math.Max(1,stack(code));
                else if (lost<0 && gained<0) sum-=Math.Min(-lost,-gained)/(double)Math.Max(1,stack(code));
            }
            return sum;
        }

        internal static Dictionary<string,Deeds> Read(byte[] raw)
        {
            if (raw is not { Length: >0 }) return new();
            try
            {
                return (JsonSerializer.Deserialize<Deeds[]>(raw) ?? Array.Empty<Deeds>()).Where(d=>!string.IsNullOrEmpty(d?.Uid) && d.Name!=null && double.IsFinite(d.Loads)).DistinctBy(d=>d.Uid).ToDictionary(d=>d.Uid);
            }
            catch (JsonException) { return new(); }
        }
        // Those who were there last stay, and of the others those who did most.
        internal static byte[] Save(IEnumerable<Deeds> all) => JsonSerializer.SerializeToUtf8Bytes(all.OrderByDescending(d=>d.Help+d.Days).ThenByDescending(d=>d.Last).Take(Most).ToArray());
    }
}
