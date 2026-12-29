using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #568. Which workshops somebody can build today: a village that has bought or made everything, and a poor one that makes all parts
    // with its own hands. What stands inside, such as an anvil or a chest, always comes from a chest of the village.
    internal static class Shops
    {
        static readonly string[] inside={"anvil","forge","mold","oven","bloomery","flue","quern","chest","table","chair","barrel","crate","vessel","shelf","rack","lamp","sconce","chandelier","display","firepit","books","hay","stand","hide"};
        internal static bool Inside(string role) => inside.Contains(role);
        internal static void Told(IEnumerable<Building> all,Func<Building,string> ground)
        {
            foreach (var land in all.GroupBy(ground).OrderBy(g=>g.Key,StringComparer.Ordinal))
            {
                var rows=land.GroupBy(b=>b.Name).Select(g=>
                {
                    // In the style that asks for the least.
                    var b=g.OrderBy(x=>Builder.Learn(x).Length).ThenBy(x=>x.Digs).First();
                    string[] learn=Builder.Learn(b), buy=g.Select(x=>x.Parts.Values.Select(p=>p.Role).Distinct().Where(r=>!Handwork.Can(r) && !inside.Contains(r) && !Material.Spare(r)).OrderBy(r=>r,StringComparer.Ordinal).ToArray()).OrderBy(x=>x.Length).First();
                    return (Name:g.Key,Learn:learn,b.Digs,Buy:buy);
                }).OrderBy(r=>r.Name,StringComparer.Ordinal).ToArray();
                Console.WriteLine($"NOTE {land.Key}: builders of today know every part of {rows.Count(r=>r.Learn.Length==0)} of {rows.Length} workshops, {rows.Count(r=>r.Learn.Length==0 && r.Digs==0)} of them need no digging, and a poor village makes the house itself for {rows.Count(r=>r.Learn.Length==0 && r.Digs==0 && r.Buy.Length==0)}");
                foreach (var r in rows) Console.WriteLine($"     {r.Name}: {(r.Learn.Length==0 ? "every part is known" : "to learn "+string.Join(", ",r.Learn))}{(r.Digs==0 ? "" : $", {r.Digs} blocks to dig out")}{(r.Buy.Length==0 ? ", own hands are enough" : ", not made by hand: "+string.Join(", ",r.Buy))}");
            }
        }
    }
}
