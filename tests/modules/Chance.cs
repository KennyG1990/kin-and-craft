using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // Buildings that nobody designed: rooms are joined at random, one port after the other. Everything that can be put
    // together has to pass the check, or one of the two is wrong.
    internal sealed class Chance
    {
        readonly Module[] modules; readonly Assembler assembler; readonly Style style; readonly Random random;
        internal int Refused {get;private set;} // How often the assembler said no.
        internal Chance(IEnumerable<Module> modules,Assembler assembler,Style style,Random random) { this.modules=modules.ToArray(); this.assembler=assembler; this.style=style; this.random=random; }

        T One<T>(IReadOnlyList<T> all) => all[random.Next(all.Count)];

        // Every way to lead a building outside: its free doors on the ground, and none when a yard or a shed is open anyway.
        static IEnumerable<string[]> Outs(Building b)
        {
            // An open yard gets its own gate.
            var gates=Enumerable.Range(0,b.Modules.Count).Where(i=>b.Modules[i].M.Yard && b.Modules[i].Y==0).Select(i=>(i,p:b.Modules[i].M.Ports.FirstOrDefault(p=>p.Kind=="gate" && !b.Joins.Any(j=>j.A==i && j.From.Mark==p.Mark || j.B==i && j.To?.Mark==p.Mark))))
                .Where(g=>g.p!=null).Select(g=>$"m{g.i}.{g.p.Mark}").ToArray();
            for (int i=0;i<b.Modules.Count;i++)
                foreach (var p in b.Modules[i].M.Ports.Where(p=>p.Kind is "door" or "wide" && b.Modules[i].Y==0))
                    if (b.Modules[i].M.Closed && !b.Joins.Any(j=>j.A==i && j.From.Mark==p.Mark || j.B==i && j.To?.Mark==p.Mark)) yield return gates.Append($"m{i}.{p.Mark}").ToArray();
            yield return gates;
        }

        // Null when nothing came of it.
        internal Recipe Next(int number,int size)
        {
            var lines=new List<string> {"m0="+One(modules.Where(m=>m.Storey is "ground" or "any" && m.Ports.Length>0).ToArray()).Name};
            Recipe now=null;
            for (int tries=0;tries<size*8 && lines.Count<size;tries++)
            {
                var more=lines.ToList();
                if (!Grow(more,0)) continue;
                if (Whole(more,number) is { } r) { lines=more; now=r; }
            }
            return now==null || random.Next(3)>0 ? now : Around(now);
        }

        // Now and then with a balcony, a veranda or a terrace, wherever chance puts it.
        Recipe Around(Recipe r)
        {
            var b=assembler.Make(r,style); var all=assembler.Edgings.OrderBy(e=>e.Name).ToArray();
            for (int tries=0;tries<6;tries++)
            {
                var e=One(all); int y=e.Storey=="ground" ? 0 : One(b.Modules).Y;
                var doors=(from i in Enumerable.Range(0,b.Modules.Count) where b.Modules[i].Y==y && b.Modules[i].M.Closed from p in b.Modules[i].M.Ports where p.Kind is "door" or "wide" && !b.Joins.Any(j=>j.A==i && j.From.Mark==p.Mark || j.B==i && j.To?.Mark==p.Mark) select $"m{i}.{p.Mark}").ToArray();
                if (doors.Length==0) continue;
                string where=e.Name.Contains("terrace") ? $"over m{random.Next(b.Modules.Count)}" : random.Next(4) switch {0=>"all",1=>$"{One(Dir.All)} {One(Dir.All)}",2=>$"{3+random.Next(5)}",_=>One(Dir.All)};
                var with=r with {Around=new[] {$"{e.Name} {One(doors)} {where}"}};
                try { assembler.Make(with,style); return with; } catch (Misfit) { Refused++; }
            }
            return r;
        }

        // The rooms so far without doors to the outside.
        Building Half(List<string> lines) { try { return assembler.Start(new("",lines.ToArray(),Array.Empty<string>()),style); } catch (Misfit) { Refused++; return null; } }
// With a door at a place that chance picks, and not only where it fits.
        Recipe Whole(List<string> lines,int number)
        {
            if (Half(lines) is not { } half) return null;
            var outs=Outs(half).ToArray();
            var r=new Recipe($"Chance {number}",lines.ToArray(),One(outs.Length>1 ? outs[..^1] : outs),0,null,style.Name,"random");
            try { assembler.Make(r,style); return r; } catch (Misfit) { Refused++; return null; }
        }

        // One module more, and whatever its stairs need above or below.
        bool Grow(List<string> lines,int depth)
        {
            if (Half(lines) is not { } b) return false;
            var free=(from i in Enumerable.Range(0,b.Modules.Count) from p in b.Modules[i].M.Ports where p.Kind!="gate" && !b.Joins.Any(j=>j.A==i && j.From.Mark==p.Mark || j.B==i && j.To?.Mark==p.Mark) select (i,p)).ToArray(); // A gate leads outside.
            var must=free.Where(f=>f.p.Must).ToArray();
            if (must.Length==0 && depth>0) return true;
            if (free.Length==0 || depth>4) return false;
            var (at,port)=must.Length>0 ? must[0] : One(free);
            var fits=(from m in modules from p in m.Ports where p.Kind==port.Kind && (p.Kind!="stairs" || p.Side!=port.Side) select (m,p)).ToArray();
            if (fits.Length==0) return false;
            var (next,own)=One(fits);
            lines.Add($"m{b.Modules.Count}={next.Name}{(random.Next(2)==0 ? "" : "~")} {own.Mark} to m{at}.{port.Mark}");
            return Grow(lines,depth+1);
        }
    }
}
