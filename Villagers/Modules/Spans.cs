using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #541. What leads over something: a bridge, a boardwalk, a landing. The ground and the water below stay as they are, so the
    // water goes on flowing. It stands on what its module draws in its lowest map: posts and piers go down from there to the bed.
    internal static class Spans
    {
        internal const int Deep=9; // No pier is longer than this below its module.
        static readonly HashSet<string> piers=new() {"stone","cobble","post","palisade","earth","track"};

        // Nobody digs where the module draws nothing further down. Over its boards and steps the bank gives way.
        internal static bool Leaves(Building b,Placed m,Cell c)
        {
            if (!m.M.Spans) return false;
            for (int y=m.Y;y<c.Y;y++) if (b.Taken.ContainsKey(c with {Y=y})) return false;
            return true;
        }

        internal static void Stand(Building b,Shared shared,Placed m,Action<Put> set)
        {
            foreach (var g in m.M.Ground.OrderBy(g=>g.X).ThenBy(g=>g.Z))
            {
                var top=m.To(new(g.X,0,g.Z));
                if (!b.Parts.TryGetValue(top,out var pier) || !piers.Contains(pier.Role)) continue;
                for (var d=Dir.Step(top,"down");!b.Land.Solid(d);d=Dir.Step(d,"down"))
                {
                    if (b.Taken.TryGetValue(d,out var there)) { if (shared.Roles[there.Role].Structure) break; throw new Misfit($"{m.M.Name} would stand on {there.Role}"); }
                    if (top.Y-d.Y>Deep) throw new Misfit($"the ground is too far below {m.M.Name}");
                    set(new(d,pier.Role));
                }
            }
        }

        // Two ways share the row where they meet. The paving of the first one stays there, and so does its edge.
        static readonly string[][] alike={new[] {"path","cobble","track","gravel","turf","earth","rock","stonefloor","floor","logs","stone","post"},new[] {"fence","parapet","hedge","palisade","post","stone","wall","earth"}};
        static bool On(Building b,Cell c) => b.Modules.Any(m=>m.M.Category is "way" or "bridge" && m.Over(c.X,c.Z));
        // Flowers beside a way make room for whatever comes there.
        internal static bool Yields(Building b,Cell c,string role) => role is "flower" or "herb" or "planter" && On(b,c);
        internal static bool Alike(Building b,Cell c,string there,string now) => alike.Any(k=>k.Contains(there) && k.Contains(now)) && On(b,c);
    }
}
