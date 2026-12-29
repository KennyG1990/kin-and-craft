using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VillageSample
{
    // #532. What a player knows about a village: how it was when they were there last. Sign: the one on their own map, and Says: what was written on it.
    // A sign that they took down or that says something of their own stays as they left it.
    internal sealed record Seen(string Village,string Name,int People,double Hour,string Sign=null,string Says=null)
    {
        internal const int Most=200;
        internal static Dictionary<string,Seen> Read(string raw)
        {
            try { return (JsonSerializer.Deserialize<Seen[]>(raw ?? "[]") ?? Array.Empty<Seen>()).Where(s=>!string.IsNullOrEmpty(s?.Village)).DistinctBy(s=>s.Village).ToDictionary(s=>s.Village); }
            catch (JsonException) { return new(); }
        }
        // The ones that they saw last stay.
        internal static string Write(IEnumerable<Seen> all) => JsonSerializer.Serialize(all.OrderByDescending(s=>s.Hour).Take(Most).ToArray());
        internal string Title => People<1 ? Name : $"{Name} ({People})";
        // Something of it is new. The hour alone is not, until it is half a day later.
        internal bool Tells(Seen before) => before==null || before.Name!=Name || before.People!=People || before.Sign!=Sign || before.Says!=Says || Hour-before.Hour>=12;
    }
}
