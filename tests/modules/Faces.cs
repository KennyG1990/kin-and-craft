using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #568. Rock faces and hillsides that are not straight. A room cut into a cliff has to fit wherever a village finds one, so each
    // recipe for a cliff or a steep slope has to find a place on every shape here.
    internal static class Faces
    {
        // How far the hill comes out towards the valley (south) in each column.
        static readonly (string Name,Func<int,double> Out)[] shapes=
        {
            ("straight",_=>0),
            ("bulging",x=>Round(x)), // Round like towers that stand half out of the mountain, one beside the other.
            ("hollow",x=>-Round(x)), // Bays between horns of rock.
            ("ragged",x=>Land.Noise(x,0,3,41)*5+Land.Noise(x,0,1,42)*1.6), // Teeth and gaps of one to six blocks.
            ("slanting",x=>x*.7) // It runs across the grid of the blocks.
        };
        static double Round(int x) { int d=((x+9)%19+19)%19-9; return Math.Sqrt(90-d*d)*.9; } // Half circles, so no part of it is straight.
        internal static IEnumerable<string> Names => shapes.Select(s=>s.Name);

        internal static Land Cliff(string name)
        {
            var o=shapes.First(s=>s.Name==name).Out;
            double Into(int x,int z) => -z+o(x)-1;
            bool ragged=name=="ragged";
            int Top(int x,int z)
            {
                double d=Into(x,z);
                if (d<0) return Land.Down(Land.Noise(x,z,7,8)*1.3-1)+(ragged && d>-4 && Land.Noise(x,z,2,43)>.8 ? 1 : 0); // Stones lie before a ragged one.
                return d<3 ? Land.Down(5+d*3+Land.Noise(x,z,3,10)*(ragged ? 4 : 2)) : Land.Down(13+Math.Min(9,(d-3)*.3)+Land.Noise(x,z,5,11)*1.5);
            }
            return With($"{name} cliff",Top,(x,z)=>Into(x,z) is var d && d>=0 && d<4 ? 0 : d>=4 ? 1+(int)(Land.Noise(x,z,8,6)*2) : 3);
        }
        internal static Land Slope(string name)
        {
            var o=shapes.First(s=>s.Name==name).Out;
            return With($"{name} slope",(x,z)=>Land.Down((-z+o(x)*.7)*.6+Land.Noise(x,z,name=="ragged" ? 3 : 6,3)*1.4-1),(x,z)=>2+(int)(Land.Noise(x,z,9,4)*2));
        }
        static Land With(string name,Func<int,int,int> top,Func<int,int,int> soil) => new(name,top,soil,null,c=>Land.Lens(c,top(c.X,c.Z)));

        internal static Land Of(Recipe r,string shape) => r.Land=="cliff" ? Cliff(shape) : r.Land is "steep slope" ? Slope(shape) : null;

        // Every recipe on every shape, seen from all four directions, in several styles. Only says which recipes have to find a place
        // everywhere. The others are counted: a great hall may need a wide face.
        internal static List<(Building B,Check C,int Turn)> Try(Assembler assembler,(Recipe R,Style S,int Turn)[] jobs,Func<Recipe,bool> must,string face,Shared shared,Blocks blocks,ParallelOptions few,Action<bool,string,IEnumerable<string>> say)
        {
            var bad=new ConcurrentBag<string>(); var made=new ConcurrentBag<(Building B,Check C,int Turn,string Face,bool Must)>(); var not=new ConcurrentBag<(string Name,string Face,string Why)>();
            var all=(from j in jobs from s in Names where s.Contains(face,StringComparison.OrdinalIgnoreCase) let l=Of(j.R,s) where l!=null select (j,s,l)).ToArray();
            Parallel.ForEach(all,few,x=>
            {
                string what=$"{x.j.R.Name}, {x.j.S.Name}, turned {x.j.Turn}, {x.l.Name}", why;
                try
                {
                    if (Spot.Find(assembler,x.j.R,x.j.S,x.l.Turned(x.j.Turn),shared,blocks,new[] {x.j.Turn},out why,24) is { } found) { made.Add((found.B,found.C,x.j.Turn,x.l.Name,must(x.j.R))); return; }
                }
                catch (Exception e) when (e is Misfit or KeyNotFoundException or FormatException or InvalidOperationException) { why=e.Message; }
                if (must(x.j.R)) bad.Add($"{what}: {why}"); else not.Add((x.j.R.Name,x.l.Name,why));
            });
            foreach (string s in all.Select(a=>a.l.Name).Distinct()) Console.WriteLine($"NOTE {s}: {made.Count(m=>m.Face==s && m.Must)} workshops in it, and {made.Count(m=>m.Face==s && !m.Must)} of {made.Count(m=>m.Face==s && !m.Must)+not.Count(n=>n.Face==s)} other buildings");
            foreach (var g in not.GroupBy(n=>(n.Name,n.Face)).OrderBy(g=>g.Key.Name).ThenBy(g=>g.Key.Face)) Console.WriteLine($"     {g.Key.Name}, {g.Key.Face}: {g.Count()} times not, such as {g.First().Why}");
            say(bad.IsEmpty,$"{made.Count(m=>m.Must)} workshops from {all.Select(a=>a.j.R).Where(must).Distinct().Count()} recipes find a place in {all.Select(a=>a.l.Name).Distinct().Count()} shapes of cliffs and slopes",bad.OrderBy(b=>b));
            return made.Select(m=>{ m.B.Name+=$" in a {m.Face}"; return (m.B,m.C,m.Turn); }).ToList();
        }
    }
}
