using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #558. One switch for each mod that works with the villagers. On: it works for everybody here, and villagers use what it brings. Off: it
    // rests, and nobody uses it. The game loads mods when a server starts, so a change counts from the next start on.
    // A row of the page. Here: the mod is installed. Works: it has since this start. Wanted: its own switch. Next: it will after the next start.
    // Follows: the mod asks for its switch. One that does not always works. Needs: another mod that it stands on, and that is off.
    internal sealed record LinkedMod(string Id,string Name,string Version,bool Here,bool Works,bool Wanted,bool Next,bool Follows,string About,string[] Trades,string[] Goods,string Needs=null,string Fault=null,
        string[] Interactions=null,string LiveStatus=null);

    internal static class Switches
    {
        // Those that rest: the ones that are switched off, and whatever stands on one of them.
        internal static string[] Off(IEnumerable<(string Id,string[] Needs)> mods,IReadOnlyDictionary<string,bool> switches)
        {
            var all=mods.ToArray();
            var off=all.Select(m=>m.Id).Where(id=>switches!=null && switches.TryGetValue(id,out bool on) && !on).ToHashSet();
            while (all.Where(m=>!off.Contains(m.Id) && m.Needs.Any(off.Contains)).Select(m=>m.Id).ToArray() is { Length: >0 } more) off.UnionWith(more);
            return off.OrderBy(id=>id,System.StringComparer.Ordinal).ToArray();
        }

        // What the page says about it, without the word for a mod that it needs.
        internal static string State(LinkedMod m) => !m.Here ? "gone" : !m.Follows && m.Works && m.Next ? "always" :
            m.Works ? m.Next ? "on" : "goes" : m.Next ? "comes" : m.Needs!=null ? "needs" : "off";
    }
}
