using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace VillageSample
{
    // #281. What a village can be called, put together from the parts in config/villagertowns.json. A few parts make thousands of names.
    internal sealed class VillageTitles
    {
        internal sealed class Parts
        {
            public string[] Starts { get; set; }
            public string[] Ends { get; set; }
            public string[] Nouns { get; set; }
        }
        public Dictionary<string,Parts> Land { get; set; }
        public string[] Before { get; set; }
        public string[] Kinds { get; set; }
        public string[] People { get; set; }
        public string[] Homes { get; set; }

        internal const int Longest=24; // The window has room for that.

        // Letters and digits, and between them a space, a hyphen, an apostrophe or a full stop with a space.
        static readonly Regex plain=new(@"^[\p{L}\p{N}]+(?:(?: |-|'|’|\. )[\p{L}\p{N}]+)*$",RegexOptions.CultureInvariant);
        internal static bool Allowed(string name) => name is { Length: >0 and <=30 } && plain.IsMatch(name);
        internal static string Tidy(string name) => Regex.Replace((name ?? "").Trim(),@"\s+"," ");

        // The same words in the same land always give the same name.
        internal string Name(string seed,IReadOnlyCollection<string> land=null)
        {
            var kinds=(land ?? Array.Empty<string>()).Where(k=>k!="any" && Land?.ContainsKey(k)==true).OrderBy(k=>k,StringComparer.Ordinal).ToArray();
            for (int n=0;n<40;n++)
            {
                uint state=Hash(seed+"/"+n);
                int Next(int below) { state^=state<<13; state^=state>>17; state^=state<<5; return (int)(state%(uint)below); }
                string One(string[] some) => some is { Length: >0 } ? some[Next(some.Length)] : null;
                // What the land has is in most names, but not in all of them.
                Parts Kind() => kinds.Length>0 && Next(10)<7 ? Land[kinds[Next(kinds.Length)]] : Land?.GetValueOrDefault("any");
                string Joined() => Join(One(Kind()?.Starts),One(Kind()?.Ends));
                string name=Next(20) switch
                {
                    < 10 => Joined(),
                    < 13 => Join(One(People),One(Homes)),
                    < 15 => One(People) is { } saint ? "Saint "+saint : null,
                    < 18 => Pair(One(Before),One(Kind()?.Nouns)),
                    _ => Pair(One(Kinds),Joined())
                };
                if (name!=null && name.Length<=Longest && Allowed(name)) return name;
            }
            return TalkReplies.Name(seed);
        }

        static string Pair(string a,string b) => a==null || b==null || a.Equals(b,StringComparison.OrdinalIgnoreCase) ? null : a+" "+b;
        // Nothing that is hard to read aloud, such as the same letter twice where the parts meet.
        static string Join(string a,string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return null;
            char last=char.ToLowerInvariant(a[^1]), first=char.ToLowerInvariant(b[0]);
            bool Open(char c) => "aeiouy".Contains(c);
            return last==first || Open(last) && Open(first) || a.EndsWith(b,StringComparison.OrdinalIgnoreCase) || a.Equals(b,StringComparison.OrdinalIgnoreCase) ? null : a+b;
        }
        static uint Hash(string text)
        {
            uint sum=2166136261;
            foreach (char c in text ?? "") sum=(sum^c)*16777619;
            sum^=sum>>15; sum*=2246822519; sum^=sum>>13;
            return sum==0 ? 1 : sum;
        }
    }
}
