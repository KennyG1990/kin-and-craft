using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #541. How many modules of a category a poor camp could make with its hands. It counts what a module is built of. Lanterns, benches
    // and flowers can come later. Loose stones and earth are enough for stone paths, their steps and dry walls, as the recipes of the
    // game say. Cobblestone needs clay too. It says nothing about who puts it there: the builder of today works on level ground only.
    internal static class Handmade
    {
        // Rock and earth that stay where they are cost nothing. A chimney is cobblestone in four styles, and brick in the others.
        static readonly HashSet<string> hands=new() {"path","pathsteps","pathhalf","parapet","track","gravel","earth","turf","straw","trunk","halfboard","stairs","palisade","rock"}, clay=new() {"stone","cobble","stonesteps","halfstone","chimney"};
        // #542. What a farm is made of besides its walls. A camp can do all of this by hand, but its builder has not learned it. Glass needs a furnace.
        static readonly HashSet<string> farm=new() {"hurdle","soil","water","trough","manger","henbox","hay","crop","herb","greens","roots","rice","flax","sunflower","berry","bramble","fruittree","tilth"};
        // What stands in the way for the others.
        static string[] Missing(Shared shared,Module m,Func<string,bool> can) => m.Parts.Concat(m.Below).Select(p=>p.Role).Concat(m.Ports.Where(p=>p.Upright && p.Closed!="").Select(p=>p.Closed)).Distinct()
            .Where(r=>shared.Roles[r].Structure || r is "fence" or "gate" or "parapet" or "path" or "door" || m.Farm && farm.Contains(r)).Where(r=>!can(r)).OrderBy(r=>r,StringComparer.Ordinal).ToArray();
        static bool Of(Shared shared,Module m,Func<string,bool> can) => Missing(shared,m,can).Length==0;
        internal static void Count(Shared shared,IEnumerable<Module> modules,bool why)
        {
            foreach (var kind in modules.GroupBy(m=>m.Category).OrderBy(g=>g.Key,StringComparer.Ordinal))
            {
                bool Hand(string r) => r!="glass" && (Handwork.Can(r) || r=="tilth" || hands.Contains(r) || farm.Contains(r));
                var poor=kind.Where(m=>Of(shared,m,Hand)).ToArray(); var more=kind.Where(m=>Of(shared,m,r=>Hand(r) || clay.Contains(r))).Except(poor).ToArray();
                var today=kind.Where(m=>!m.Spans && m.Level==0 && m.Storey is not ("under" or "rock") && m.Needs.Count==0 && Of(shared,m,r=>r!="glass" && (Handwork.Can(r) || r=="tilth"))).ToArray();
                Console.WriteLine($"NOTE {kind.Key}: of {kind.Count()} modules a camp could make {poor.Length} from wood, earth, grass and loose stones, and {more.Length} more with clay for cobblestone. The builder of today knows all parts of {today.Length}");
                if (why) { Console.WriteLine($"     by hand: {string.Join(' ',poor.Select(m=>m.Name))}"); Console.WriteLine($"     with clay: {string.Join(' ',more.Select(m=>m.Name))}"); Console.WriteLine($"     today: {string.Join(' ',today.Select(m=>m.Name))}");
                    foreach (var m in kind.Except(poor).Except(more)) Console.WriteLine($"     {m.Name} needs {string.Join(' ',Missing(shared,m,r=>Hand(r) || clay.Contains(r)))}"); }
            }
        }
    }
}
