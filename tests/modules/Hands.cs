using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #568. What people can build who own nothing but logs, grass, earth and loose stones. A recipe with "hand=yes" promises that, and it
    // is held to it in the style for such people: every part made by hand and known to the builder of today, nothing dug but the pit of a
    // kiln, no roof out of reach, and the same rules for smoke, fire and ways as for everybody else.
    internal static class Hands
    {
        internal static string[] Lacks(Building b,Shared shared)
        {
            var bad=new List<string>();
            string[] buy=b.Parts.Values.Select(p=>p.Role).Distinct().Where(r=>!Handwork.Can(r) && !Shops.Inside(r) && !Material.Spare(r)).OrderBy(r=>r,StringComparer.Ordinal).ToArray();
            if (buy.Length>0) bad.Add($"nobody makes {string.Join(", ",buy)} by hand");
            string[] learn=Builder.Learn(b).Except(buy).ToArray();
            if (learn.Length>0) bad.Add($"builders do not know {string.Join(", ",learn)}");
            int digs=b.Digs-b.Pits.Count();
            if (digs>0) bad.Add($"{digs} blocks have to be dug out");
            if (bad.Count==0 && b.Land==Land.Plain && Builder.Build(b,shared,false) is { } why) bad.Add($"nobody can finish it: {why}");
            return bad.ToArray();
        }

        internal static List<(Building B,Check C,int Turn)> Try(Assembler assembler,Recipe[] recipes,Style[] poor,RoomKinds kinds,Shared shared,Blocks blocks,ParallelOptions few,Action<bool,string,IEnumerable<string>> say)
        {
            var bad=new ConcurrentBag<string>(); var made=new ConcurrentBag<(Building B,Check C,int Turn)>();
            Parallel.ForEach((from r in recipes where r.Hand from s in poor from t in Enumerable.Range(0,4) select (r,s,t)).ToArray(),few,j=>
            {
                string what=$"{j.r.Name}, turned {j.t}";
                try
                {
                    Building b; Check c;
                    if (j.r.Land==null) { b=assembler.Make(j.r,j.s,j.t); c=Check.Of(b,shared,blocks); }
                    else if (Spot.Find(assembler,j.r,j.s,Waters.Of(j.r.Land).Turned(j.t),shared,blocks,new[] {j.t},out string why,60,also:b=>Lacks(b,shared)) is { } found) (b,c)=found;
                    else { bad.Add($"{what}: {why}"); return; }
                    string[] wrong=b.Modules.Where(m=>!j.s.Suits(m.M)).Select(m=>$"{m.M.Name} does not suit {j.s.Name}").Concat(c.Wrong).Concat(Lacks(b,shared)).Concat(Rooms.Known(b,shared,blocks,kinds)).ToArray();
                    foreach (string w in wrong) bad.Add($"{what}: {w}");
                    if (wrong.Length==0) made.Add((b,c,j.t));
                }
                catch (Exception e) when (e is Misfit or KeyNotFoundException or FormatException or InvalidOperationException) { bad.Add($"{what}: cannot be put together, {e.Message}"); }
            });
            say(bad.IsEmpty && !made.IsEmpty,$"{made.Count} buildings from {made.Select(m=>m.B.Name).Distinct().Count()} recipes can be made by people who own nothing but logs, grass, earth and loose stones",bad.OrderBy(b=>!b.Contains("turned 0")).ThenBy(b=>b));
            return made.OrderBy(m=>m.B.Name).ToList();
        }
    }
}
