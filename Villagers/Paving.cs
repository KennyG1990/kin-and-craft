using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #439. Where people walk most they lay stones. It only thinks about which cell comes next, and it does not know the game.
    internal static class Paving
    {
        internal const int Worn=40, Along=20, Stones=4, Load=8, Left=16; // So many steps before somebody goes for a cell, and before they lay it when they are there anyway, stones for one, cells at once, and stones that stay for something else.
        static int Off((int X,int Z) a,(int X,int Z) b) => Math.Max(Math.Abs(a.X-b.X),Math.Abs(a.Z-b.Z));

        // Steps: how often somebody stepped on each cell of the paths. Bare: whether there is trampled earth now. Paved: whether stones lie
        // there. Doors: in front of them. From: the cell that somebody has just laid, and then only one close by counts. Null when there is none.
        internal static (int X,int Z)? Next(IReadOnlyDictionary<(int X,int Z),int> steps,Func<(int X,int Z),bool> bare,Func<(int X,int Z),bool> paved,IEnumerable<(int X,int Z)> doors,(int X,int Z)? from=null)
        {
            var open=steps.Where(s=>s.Value>=(from==null ? Worn : Along) && (from is not { } f || Off(f,s.Key)<=3) && bare(s.Key)).ToArray();
            if (open.Length==0) return null;
            bool Joins((int X,int Z) c) => (from x in new[] {-1,0,1} from z in new[] {-1,0,1} where x!=0 || z!=0 select (X:c.X+x,Z:c.Z+z)).Any(n=>steps.ContainsKey(n) && paved(n));
            if (from is { } last) return open.Where(o=>Joins(o.Key)).OrderBy(o=>Off(last,o.Key)).ThenByDescending(o=>o.Value).ThenBy(o=>o.Key).Select(o=>((int,int)?)o.Key).FirstOrDefault();
            // A path grows from what is paved already. Without that it begins at a door, and otherwise where most people walk.
            var ends=doors.ToArray();
            return open.OrderBy(o=>Joins(o.Key) ? 0 : ends.Any(d=>Off(d,o.Key)<=1) ? 1 : 2).ThenByDescending(o=>o.Value).ThenBy(o=>o.Key).First().Key;
        }

        // How many cells somebody can lay who begins at this one.
        internal static int Run(IReadOnlyDictionary<(int X,int Z),int> steps,Func<(int X,int Z),bool> bare,Func<(int X,int Z),bool> paved,(int X,int Z) first)
        {
            var laid=new HashSet<(int X,int Z)> {first};
            for (var at=first;laid.Count<Load && Next(steps,c=>!laid.Contains(c) && bare(c),c=>laid.Contains(c) || paved(c),Array.Empty<(int,int)>(),at) is { } next;at=next) laid.Add(next);
            return laid.Count;
        }

        // Which goods somebody takes along for as many cells as they can carry in so many pockets. One more pocket is for the earth. Of each
        // kind of stone four, because the recipe takes no mixture.
        internal static (string Code,int Count)[] Goods(IEnumerable<(string Code,int Count)> chest,int pockets,int most=Load)
        {
            var all=chest.GroupBy(g=>g.Code).Select(g=>(Code:g.Key,Count:g.Sum(x=>x.Count))).ToArray();
            var stones=all.Where(g=>g.Code.StartsWith("stone-",StringComparison.Ordinal)).OrderByDescending(g=>g.Count).ThenBy(g=>g.Code,StringComparer.Ordinal).ToArray();
            var soil=all.Where(g=>g.Code.StartsWith("soil-",StringComparison.Ordinal)).OrderByDescending(g=>g.Count).ThenBy(g=>g.Code,StringComparer.Ordinal).FirstOrDefault();
            int cells=Math.Min(most,Math.Min(soil.Count,(stones.Sum(s=>s.Count)-Left)/Stones));
            var take=new List<(string Code,int Count)>();
            foreach (var s in stones.Take(Math.Max(0,pockets-2)))
                if (Math.Min(cells-take.Sum(t=>t.Count)/Stones,s.Count/Stones) is > 0 and var n) take.Add((s.Code,n*Stones));
            int will=take.Sum(t=>t.Count)/Stones;
            return will<Math.Min(4,most) ? Array.Empty<(string,int)>() : take.Append((soil.Code,will)).ToArray();
        }
    }
}
