using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #164. Everybody has a name of their own.
    internal static class Names
    {
        // The wanted name, or another one when somebody has it. When all are given away, a name comes back with a number.
        internal static string Choose(string wanted, string[] list, ICollection<string> taken, string identity)
        {
            bool Free(string name) => !taken.Contains(name, StringComparer.OrdinalIgnoreCase);
            if (Free(wanted)) return wanted;
            var free = list.Where(Free).ToArray();
            if (free.Length > 0) return free[TraitList.Draw(identity, "name").Next(free.Length)];
            for (int n = 2; ; n++)
                if (Free(wanted + " " + n)) return wanted + " " + n;
        }
    }
}
