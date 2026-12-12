using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace VillageSample
{
    internal static class LocalAddress
    {
        internal static string Name(string name) =>
            (name ?? "").Trim().Normalize(NormalizationForm.FormC);

        internal static bool Same(string a, string b) =>
            Name(a).Equals(Name(b), StringComparison.OrdinalIgnoreCase);

        // Resolve against nearby names only. Never substring-match ordinary speech.
        internal static bool Match(string message, IEnumerable<string> names, out string name, out string question)
        {
            name = question = "";
            if (string.IsNullOrWhiteSpace(message) || message.Length > 512 || message.Any(char.IsControl))
                return false;
            string text;
            try { text = Name(message); }
            catch (ArgumentException) { return false; }
            if (text[0] is '/' or '.') return false;
            foreach (var candidate in names.Select(Name).Where(x => x.Length > 0).OrderByDescending(x => x.Length))
            {
                if (!text.StartsWith(candidate, StringComparison.OrdinalIgnoreCase)) continue;
                var rest = text[candidate.Length..].TrimStart();
                if (rest is "" or "!") { name = candidate; return true; }
                if (rest[0] is not (',' or ':')) continue;
                name = candidate;
                question = rest[1..].Trim();
                return true;
            }
            return false;
        }
    }
}
