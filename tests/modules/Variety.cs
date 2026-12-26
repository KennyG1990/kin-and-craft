using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #226. Whether villages look varied. Homes and other buildings are thought up from two numbers, the one of the village and the
    // one of the house, and then compared. The same numbers always give the same house.
    internal sealed class Variety
    {
        readonly Shared shared; readonly Blocks blocks; readonly Assembler assembler; readonly Style style; readonly int village; readonly bool levels;
        readonly Module[] modules; readonly Recipe[] recipes;
        internal int Tried,Refused; // How many buildings it made in vain, and how many of these only the check refused.
        internal const int Size=30;

        // Levels: homes with more than one storey, for when builders can make them.
        internal Variety(Shared shared,Blocks blocks,Assembler assembler,IEnumerable<Module> modules,Recipe[] recipes,Style style,int village,bool levels)
        {
            (this.shared,this.blocks,this.assembler,this.style,this.village,this.levels)=(shared,blocks,assembler,style,village,levels);
            this.modules=modules.Where(m=>style.Suits(m) && !m.Bare).OrderBy(m=>m.Name,StringComparer.Ordinal).ToArray();
            this.recipes=recipes.Where(r=>r.Land==null && (r.Style==null || r.Style==style.Name) && r.Parts.All(p=>this.modules.Any(m=>m.Name==Name(p)))).ToArray();
        }
        static string Name(string part) => part.Split(' ')[0].Split('=')[1].TrimEnd('~');
        static T One<T>(Random r,IReadOnlyList<T> all) => all[r.Next(all.Count)];

        // Whether a module has more than one level inside.
        internal static bool Tall(Module m) => m.High>4 && m.Parts.Any(p=>p.Role is "stairs" or "ladder") || m.Loft || m.Ports.Any(p=>p.Kind=="stairs");
        internal static bool Tall(Building b) => b.Modules.Max(m=>m.Y)-b.Modules.Min(m=>m.Y)>2 || b.Modules.Any(m=>Tall(m.M));

        // What a village of thirty has. The first buildings are the ones that everybody needs.
        static readonly string[] kinds=
        {
            "home","home","home","store","workshop","home","home","farm","home","community","home","workshop","home","home","farm",
            "home","workshop","home","home","store","home","workshop","home","farm","home","workshop","home","community","home","home"
        };
        internal static string Kind(int number) => kinds[number%kinds.Length];

        // The village. Whoever plans a house looks around first, and does not build what already stands there.
        internal int Again; // How often the first idea stood there already.
        internal List<(Building B,Check C,string Told)> Village(int count)
        {
            var all=new List<(Building B,Check C,string Told)>(); var shapes=new HashSet<string>(); var rooms=new HashSet<string>(); var seen=new Dictionary<string,int>();
            for (int n=0;n<count;n++)
            {
                bool first=true;
                for (int again=0;again<24;again++)
                {
                    if (Think(n,again,seen) is not { } b) continue;
                    var (shape,room)=(Shape(b.B),Rooms(b.B));
                    bool twin=!shapes.Add(shape) | !rooms.Add(room);
                    if (twin) { if (first) Again++; first=false; continue; }
                    all.Add(b); string main=Main(b.B); seen[main]=seen.GetValueOrDefault(main)+1; break;
                }
            }
            return all;
        }

        internal static string Main(Building b) => Name(b.Recipe[0]);

        // One building, or null when nothing came of it.
        // Seen: how many buildings of the village have which main room. One that stands there twice is not chosen again.
        internal (Building B,Check C,string Told)? Think(int number,int again=0,IReadOnlyDictionary<string,int> seen=null)
        {
            T[] New<T>(T[] all,System.Func<T,string> name,int often) => seen==null || all.Where(a=>seen.GetValueOrDefault(name(a))<often).ToArray() is not { Length: >0 } some ? all : some;
            var dice=new Random(unchecked(village*92821+number*68917+again*31+7));
            string kind=Kind(number); int people=One(dice,new[] {1,1,2,2,2,3,3,4,4,5,6});
            bool tall=levels && dice.Next(100)<45;
            for (int tries=0;tries<14;tries++)
            {
                Tried++;
                var r=kind=="home" ? Home(dice,people,tall,again,all=>New(all,m=>m.Name,2)) : Other(dice,kind,again,all=>New(all,r=>Name(r.Parts[0]),1));
                if (r==null) continue;
                var look=Look.Of(style,village,number*64+again*16+tries%16);
                try
                {
                    var b=assembler.Make(r with {Name=$"{r.Name}, village {village}, number {number}"},style,dice.Next(4),null,look);
                    var c=Check.Of(b,shared,blocks);
                    if (c.Wrong.Any()) { Refused++; if (Odd!=null) Odd.Add($"{string.Join(", ",r.Parts)}: {c.Wrong[0]}"); continue; }
                    return (b,c,look.Told);
                }
                catch (Misfit) { }
            }
            return null;
        }
        internal List<string> Odd; // What only the check refused, to see what the planner has to learn.

        // A workshop, a store or a barn from the recipes, sometimes with one room more.
        Recipe Other(Random dice,string kind,int again,System.Func<Recipe[],Recipe[]> fresh)
        {
            var some=recipes.Where(r=>r.Group==(kind=="store" ? "storage" : kind) && !r.Parts.Any(p=>levels ? false : Tall(modules.First(m=>m.Name==Name(p))))).ToArray();
            if (some.Length==0) return null;
            var r=One(dice,fresh(some));
            if (dice.Next(3)==0 && again<4) return r;
            var lines=r.Parts.Select((p,i)=>p).ToList();
            return Grow(dice,lines,m=>m.Category is "storage" or "outdoors" or "farm" && m.Closed && m.Wide*m.Deep<=45 && m.Storey is "ground" or "any" || m.Name is "porch" or "wind-porch",r.Out,true) ? r with {Parts=lines.ToArray()} : r;
        }

        static readonly string[] passages={"short-hallway","long-hallway","sitting-hallway","corner-hallway","branching-hallway","garden-hallway","crossing-hallways","entry-hall","cross-passage","fire-passage","bedroom-lobby","mudroom","screens-passage","antechamber"};
        static int Has(IEnumerable<Module> all,string role) => all.Sum(m=>m.Holds.GetValueOrDefault(role));

        // A home: a room to begin with, then a room for whatever is missing, until there is a bed for everybody, a fire, a table and a
        // chest. Whoever has these adds what they like.
        Recipe Home(Random dice,int people,bool tall,int again,System.Func<Module[],Module[]> fresh)
        {
            bool Ground(Module m) => m.Storey is "ground" or "any" && m.Closed && m.Wide<=15 && m.Deep<=15;
            bool Level(Module m) => tall || !Tall(m) && (levels || m.Level==0); // A room below the ground outside has to be dug, too.
            int beds=0;
            // A whole house in one module, a living room, a hallway, or stairs.
            var whole=modules.Where(m=>m.Category is "living" or "loft" && Has(new[] {m},"bed") is >0 and var b && b<=people && Ground(m) && Level(m) && Tall(m)==tall && !m.Ports.Any(p=>p.Must)).ToArray();
            var rooms=modules.Where(m=>m.Category is "living" or "kitchen" && Has(new[] {m},"bed")==0 && Has(new[] {m},"firepit")>0 && Ground(m) && !Tall(m) && Level(m)).ToArray();
            var ways=modules.Where(m=>passages.Contains(m.Name) && Level(m)).ToArray();
            var stairs=modules.Where(m=>m.Category=="stairs" && Ground(m) && m.Ports.Any(p=>p.Kind=="door" && p.Cells[0].Y==m.Level)).ToArray();
            int which=dice.Next(10)+(again>3 ? 4 : 0); // Whoever sees their first ideas everywhere already thinks of something larger.
            (whole,rooms,ways,stairs)=(fresh(whole),fresh(rooms),fresh(ways),fresh(stairs));
            var core=tall ? which<6 && whole.Length>0 ? One(dice,whole) : One(dice,stairs) : which<5 && whole.Length>0 ? One(dice,whole) : which<8 || people<2 ? One(dice,rooms) : One(dice,ways);
            var lines=new List<string> {"m0="+core.Name};
            var got=new List<Module> {core};
            bool Add(System.Func<Module,bool> want)
            {
                if (!Grow(dice,lines,m=>Level(m) && want(m),null,false,m=>Has(new[] {m},"bed")<=people-Has(got,"bed"))) return false;
                got=lines.Select(l=>modules.First(m=>m.Name==Name(l))).ToList(); return true;
            }
            for (int n=0;n<9;n++)
            {
                beds=Has(got,"bed"); int left=people-beds;
                if (left>0 && (dice.Next(3)==0 || Has(got,"firepit")>0))
                {
                    if (!Add(m=>m.Category is "bedroom" or "attic" or "loft" && Has(new[] {m},"bed") is >0 and var b && b<=left)) return null;
                }
                else if (Has(got,"firepit")==0) { if (!Add(m=>m.Category is "living" or "kitchen" && Has(new[] {m},"firepit")>0 && Has(new[] {m},"bed")<=left)) return null; }
                else if (left>0) { }
                else if (Has(got,"table")==0) { if (!Add(m=>m.Category is "dining" or "living" && Has(new[] {m},"table")>0 && Has(new[] {m},"bed")==0)) return null; }
                else if (Has(got,"chest")==0) { if (!Add(m=>m.Category is "storage" && Has(new[] {m},"chest")>0)) return null; }
                else break;
            }
            if (Has(got,"bed")!=people || Has(got,"firepit")==0) return null;
            for (int more=dice.Next(3)+(got.Count==1 ? dice.Next(3) : 0)+(again>3 ? 1 : 0);more>0;more--)
                Add(m=>!got.Any(g=>g.Name==m.Name) && Has(new[] {m},"bed")==0 && Has(new[] {m},"firepit")==0 && (m.Category is "storage" or "dining" or "attic" || m.Name is "pantry" or "dairy" or "library" or "parlour" or "winter-garden" or "larder-passage" or "raised-pantry") && m.Closed && m.Wide*m.Deep<=63 || m.Name is "porch" or "wind-porch" or "greenhouse" && !got.Any(g=>g.Name==m.Name));
            // A door to the outside, from a room where everybody goes.
            if (Half(lines) is not { } half) return null;
            var doors=Free(half).Where(f=>f.P.Kind is "door" or "wide" && half.Modules[f.I].Y+f.P.Cells[0].Y==0 && !Bed(half.Modules[f.I].M)).ToArray();
            // Guests do not come in through the pantry, if there is another way.
            if (doors.Where(f=>half.Modules[f.I].M.Category is "living" or "loft" or "kitchen" or "hall" or "stairs").ToArray() is { Length: >0 } good) doors=good;
            string[] outs=Array.Empty<string>();
            if (doors.Length>0 && (dice.Next(2)==0 || !half.Modules.Any(m=>m.M.Name=="porch"))) { var (i,p)=One(dice,doors); outs=new[] {$"m{i}.{p.Mark}"}; }
            string[] around=null;
            if (outs.Length>0 && dice.Next(5)==0) around=new[] {$"{One(dice,new[] {"veranda","veranda","stone-terrace","arcade"}.Where(assembler.Edgings.Select(e=>e.Name).Contains).ToArray())} {outs[0]} {One(dice,new[] {"south","north","east","west","all","3","5","south east","north west"})}"};
            return new Recipe(people==1 ? "Home for one" : $"Home for {people}",lines.ToArray(),outs,people,null,style.Name,"thought",around,null,null,true);
        }

        // People sleep there, so nobody walks through.
        static bool Bed(Module m) => m.Category is "bedroom" or "attic";
        static IEnumerable<(int I,Port P)> Free(Building b) => from i in Enumerable.Range(0,b.Modules.Count) from p in b.Modules[i].M.Ports where !b.Joins.Any(j=>j.A==i && j.From.Mark==p.Mark || j.B==i && j.To?.Mark==p.Mark) select (i,p);
        Building Half(List<string> lines,string[] outs=null) { try { return assembler.Start(new("",lines.ToArray(),outs ?? Array.Empty<string>()),style); } catch (Misfit) { return null; } }

        // One module more at a free doorway, and whatever its stairs need. Every fitting place has the same chance.
        bool Grow(Random dice,List<string> lines,System.Func<Module,bool> want,string[] outs,bool keep,System.Func<Module,bool> room=null,int deep=0)
        {
            if (Half(lines,outs) is not { } b) return false;
            string A(int i) => lines[i].Split('=')[0];
            var free=Free(b).Where(f=>f.P.Kind is "door" or "wide" or "stairs" && !Bed(b.Modules[f.I].M) && b.Modules[f.I].M.Name is not ("porch" or "wind-porch") && b.Modules[f.I].M.Closed).ToArray();
            if (free.Length==0) return false;
            var must=free.Where(f=>f.P.Must).ToArray();
            for (int tries=0;tries<30;tries++)
            {
                var more=lines.ToList();
                var (at,port)=must.Length>0 ? must[0] : One(dice,free);
                var fits=modules.Where(m=>must.Length>0 && port.Kind=="stairs" ? m.Storey is "upper" or "under" && m.Category is "stairs" or "attic" or "bedroom" or "dining" or "cellar" or "workshop" && (outs!=null || room(m)) : want(m)).SelectMany(m=>m.Ports.Where(p=>p.Kind==port.Kind && (p.Kind!="stairs" || p.Side!=port.Side)).Select(p=>(M:m,P:p))).ToArray();
                if (fits.Length==0) continue;
                var (next,own)=One(dice,fits);
                more.Add($"m{more.Count}={next.Name}{(dice.Next(2)==0 ? "" : "~")} {own.Mark} to {A(at)}.{port.Mark}");
                if (Half(more,outs) is not { } now || now.Modules.Any(m=>m.Y is >4 or <-4)) continue; // Two storeys and a cellar are enough for a home.
                // Upstairs has to rest on what is below, and the roofs have to fit. The assembler knows, so it finishes the house for a try.
                var loose=Free(now).Where(f=>f.P.Must).ToArray(); bool open=loose.Length>0;
                if (loose.Length>1 || open && (deep>1 || Bed(now.Modules[loose[0].I].M))) continue;
                if (!open) try { assembler.Make(new("",more.ToArray(),outs ?? Array.Empty<string>()),style,whole:false); } catch (Misfit e) { Odd?.Add("grow: "+System.Text.RegularExpressions.Regex.Replace(e.Message,"[0-9]+","#")+"  <- "+string.Join(", ",more)); continue; }
                if (keep && open) continue;
                if (open && !Grow(dice,more,want,outs,keep,room,deep+1)) continue;
                lines.Clear(); lines.AddRange(more);
                return true;
            }
            return false;
        }

        // ---- When two buildings are the same

        static readonly System.Func<int,int,(int,int)>[] turns=
        {
            (x,z)=>(x,z),(x,z)=>(-x,z),(x,z)=>(x,-z),(x,z)=>(-x,-z),(x,z)=>(z,x),(x,z)=>(-z,x),(x,z)=>(z,-x),(x,z)=>(-z,-x)
        };
        // Everything solid that somebody sees from outside, whatever it is made of. A window is a wall here, and how far the edge of a
        // roof hangs over belongs to the style.
        IEnumerable<(int X,int Y,int Z)> Solid(Building b)
        {
            bool Own(Cell c) => b.Modules.Any(m=>m.Over(c.X,c.Z)) || b.Edges.Any(e=>e.All.Contains((c.X,c.Z)));
            var all=b.Parts.Values.Where(p=>p.At.Y>=0 && (shared.Roles[p.Role].Structure || shared.Roles[p.Role].Fill is "fence") && Own(p.At)).Select(p=>p.At).ToHashSet();
            bool Out(Cell c) => !all.Contains(c) && !b.Modules.Any(m=>m.Over(c.X,c.Z) && c.Y>=m.Y && c.Y<m.Ceiling);
            return all.Where(c=>Dir.All.Append("up").Any(d=>Out(Dir.Step(c,d)))).Select(c=>(c.X,c.Y,c.Z));
        }
        static (int,int,int)[] Moved(IEnumerable<(int X,int Y,int Z)> cells,System.Func<int,int,(int,int)> turn)
        {
            var all=cells.Select(c=>(P:turn(c.X,c.Z),c.Y)).ToArray(); int x=all.Min(c=>c.P.Item1), z=all.Min(c=>c.P.Item2);
            return all.Select(c=>(c.P.Item1-x,c.Y,c.P.Item2-z)).OrderBy(c=>c).ToArray();
        }
        // The same words for the same shape, however it is turned or mirrored.
        internal string Shape(Building b) { var cells=Solid(b).ToArray(); return cells.Length==0 ? "" : turns.Select(t=>string.Join(";",Moved(cells,t))).Min(StringComparer.Ordinal); }
        internal static string Rooms(Building b) => turns.Select(t=>
        {
            var all=b.Modules.Select(m=>(m.M.Name,m.Y,A:t(m.X,m.Z),B:t(m.X+m.M.Wide-1,m.Z+m.M.Deep-1))).ToArray();
            int x=all.Min(m=>Math.Min(m.A.Item1,m.B.Item1)), z=all.Min(m=>Math.Min(m.A.Item2,m.B.Item2));
            return string.Join(";",all.Select(m=>$"{m.Name} {m.Y} {Math.Min(m.A.Item1,m.B.Item1)-x} {Math.Min(m.A.Item2,m.B.Item2)-z} {Math.Abs(m.A.Item1-m.B.Item1)}").OrderBy(s=>s,StringComparer.Ordinal));
        }).Min(StringComparer.Ordinal);
        // How much of two shapes lies in the same cells, when one is turned and moved to where it fits best at the corners. 1 for twins.
        internal double Alike(Building a,Building b)
        {
            var one=Moved(Solid(a),turns[0]).ToHashSet(); var two=Solid(b).ToArray(); double best=0;
            if (Math.Min(one.Count,two.Length)<.8*Math.Max(one.Count,two.Length)) return 0;
            foreach (var t in turns) { var there=Moved(two,t); int both=there.Count(one.Contains); best=Math.Max(best,both/(double)(one.Count+there.Length-both)); }
            return best;
        }
    }
}
