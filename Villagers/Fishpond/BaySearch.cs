using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // A piece of sea that one straight wall closes off. Wall: its columns from shore to shore, with the depth of the water in each. Gate: the place in it for the gate.
    // Side: on which side of the wall the pond lies, along the other axis.
    // Gates: every place where a gate has the pond on one side and the open sea on the other, the best first.
    internal sealed record Bay(bool Along,int Side,(int X,int Z,int Deep)[] Wall,int Gate,int Volume,int Floor,int Deepest)
    {
        internal int[] Gates {get;init;}=Array.Empty<int>();
        internal int Stones => Wall.Sum(w=>w.Deep);
    }

    // #703. Where people at the coast would build a fishpond.
    internal static class BaySearch
    {
        internal const int Shortest=3, Longest=22, Wide=30, Fewest=60, Shallowest=2, Deepest=6, WallDeep=4, OpenSea=1500;

        // Depth: 0 is firm land, more is sea, and everything else is null: fresh water, a hollow at the shore, or land that nobody knows.
        // Every bay within the square, the one that is worth the most for its wall first. No two share any water.
        internal static Bay[] Find((int X,int Z) middle,int far,Func<int,int,int?> depth,int most=8,int wallDeep=WallDeep)
        {
            int size=2*far+1, x0=middle.X-far, z0=middle.Z-far; const int Unknown=-1;
            var deep=new int[size*size];
            for (int j=0;j<size;j++) for (int i=0;i<size;i++) deep[j*size+i]=depth(x0+i,z0+j) ?? Unknown;
            var sea=Seas(deep,size);
            var found=new List<(Bay Bay,int[] Water)>(); var mark=new int[size*size]; int round=0;
            foreach (bool along in new[] {true,false})
            {
                int on=along ? 1 : size, off=along ? size : 1; // One step along the wall, and one away from it.
                for (int v=3;v<size-3;v++)
                    for (int u=1;u<size-1;u++)
                    {
                        if (deep[u*on+v*off]<=0) continue;
                        int first=u; while (u<size-1 && deep[u*on+v*off]>0) u++;
                        int long_=u-first;
                        if (long_ is <Shortest or >Longest || deep[(first-1)*on+v*off]!=0 || deep[u*on+v*off]!=0) continue;
                        var wall=Enumerable.Range(first,long_).Select(n=>n*on+v*off).ToArray();
                        if (wall.Max(w=>deep[w])>wallDeep) continue;
                        foreach (int side in new[] {1,-1})
                        {
                            round++; foreach (int w in wall) mark[w]=round;
                            // Behind a wall can lie several waters with land between them. The largest one is the pond.
                            var parts=wall.Select(w=>w+side*off).Where(w=>deep[w]>0).Select(w=>mark[w]==round ? Array.Empty<int>() : Inside(w,deep,size,mark,round)).ToArray();
                            if (parts.Any(p=>p==null) || parts.MaxBy(p=>p.Sum(w=>deep[w])) is not { Length: >0 } water) continue;
                            int volume=water.Sum(w=>deep[w]), deepest=water.Max(w=>deep[w]);
                            if (volume<Fewest || deepest is <Shallowest or >Deepest || Span(water.Select(w=>w%size))>Wide || Span(water.Select(w=>w/size))>Wide) continue;
                            // The gate needs the pond on one side and the open sea on the other. In the middle of the wall the most water goes through it.
                            var inside=water.ToHashSet();
                            var gates=Enumerable.Range(0,long_).OrderBy(n=>Math.Abs(2*n-long_+1)).ThenByDescending(n=>deep[wall[n]]).Where(n=>inside.Contains(wall[n]+side*off) && deep[wall[n]-side*off]>0 && Reaches(wall[n]-side*off,sea,wall,deep,size)).ToArray();
                            if (gates.Length==0) continue;
                            found.Add((new(along,side,wall.Select(w=>(x0+w%size,z0+w/size,deep[w])).ToArray(),gates[0],volume,water.Length,deepest) {Gates=gates},wall.Concat(parts.SelectMany(p=>p)).ToArray()));
                        }
                    }
            }
            var chosen=new List<Bay>(); var taken=new HashSet<int>();
            foreach (var (bay,water) in found.OrderByDescending(f=>Worth(f.Bay)).ThenBy(f=>f.Bay.Wall[0].X).ThenBy(f=>f.Bay.Wall[0].Z))
            {
                if (chosen.Count==most) break;
                if (water.Any(taken.Contains)) continue;
                chosen.Add(bay); taken.UnionWith(water);
            }
            return chosen.ToArray();
        }

        // How many blocks of pond each block of wall brings.
        internal static double Worth(Bay b) => (double)b.Volume/b.Stones;
        static int Span(IEnumerable<int> of) { var all=of.ToArray(); return all.Max()-all.Min()+1; }

        // Everything behind the wall, or null when it goes on too far, or leads to somewhere that nobody knows.
        static int[] Inside(int from,int[] deep,int size,int[] mark,int round)
        {
            var all=new List<int> {from}; mark[from]=round;
            for (int i=0;i<all.Count;i++)
            {
                if (all.Count>Wide*Wide) return null;
                int x=all[i]%size, z=all[i]/size;
                if (x==0 || z==0 || x==size-1 || z==size-1) return null;
                foreach (int n in new[] {all[i]+1,all[i]-1,all[i]+size,all[i]-size})
                {
                    if (mark[n]==round || deep[n]==0) continue;
                    if (deep[n]<0) return null;
                    mark[n]=round; all.Add(n);
                }
            }
            return all.ToArray();
        }

        // How large the water is that each column belongs to.
        static int[] Seas(int[] deep,int size)
        {
            var sea=new int[deep.Length]; var all=new List<int>();
            for (int s=0;s<deep.Length;s++)
            {
                if (deep[s]<=0 || sea[s]!=0) continue;
                all.Clear(); all.Add(s); sea[s]=-1;
                for (int i=0;i<all.Count;i++) foreach (int n in Next(all[i],size)) if (deep[n]>0 && sea[n]==0) { sea[n]=-1; all.Add(n); }
                foreach (int a in all) sea[a]=all.Count;
            }
            return sea;
        }
        static IEnumerable<int> Next(int at,int size)
        {
            int x=at%size;
            if (x>0) yield return at-1; if (x<size-1) yield return at+1;
            if (at>=size) yield return at-size; if (at+size<size*size) yield return at+size;
        }

        // Whether fish come here from the open sea when the wall stands. A puddle on the far side brings none.
        static bool Reaches(int from,int[] sea,int[] wall,int[] deep,int size)
        {
            if (sea[from]<OpenSea) return false;
            var seen=new HashSet<int>(wall) {from}; var next=new Queue<int>(); next.Enqueue(from); int count=1;
            while (next.TryDequeue(out int at) && count<OpenSea) foreach (int n in Next(at,size)) if (deep[n]>0 && seen.Add(n)) { next.Enqueue(n); count++; }
            return count>=OpenSea;
        }
    }
}
