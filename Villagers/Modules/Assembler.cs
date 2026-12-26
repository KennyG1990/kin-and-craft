using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // A building that cannot be put together, with the reason.
    internal sealed class Misfit : Exception { internal Misfit(string why) : base(why) { } }

    internal sealed record Placed(Module M,int X,int Y,int Z)
    {
        internal Cell To(Cell c) => new(c.X+X,c.Y+Y,c.Z+Z);
        internal bool Over(int x,int z) => M.Ground.Contains((x-X,z-Z));
        internal bool Rim(int x,int z) => M.Rim.Contains((x-X,z-Z));
        internal Port Port(Port p) => p with {Cells=p.Cells.Select(To).ToArray()};
        internal int Ceiling => Y+M.High; // The level of the slab or roof over the walls.
    }

    internal sealed record Join(int A,Port From,int B,Port To); // B is -1 for a door to the outside.

    // The recipe for one building. Every part is a module, and says with which of its ports it joins which port that is
    // there already: "b=bedroom 1 to a.2". A ~ mirrors the module. Out lists the ports that lead outside.
    internal sealed record Recipe(string Name,string[] Parts,string[] Out,int People=0,string Trade=null,string Style=null,string Group="");

    internal sealed class Building
    {
        internal string Name;
        internal Style Style;
        internal List<Placed> Modules=new();
        internal List<Join> Joins=new();
        internal Dictionary<Cell,Put> Parts=new(); // By the cell where it is, without its other half.
        internal Dictionary<Cell,Put> Taken=new(); // By every cell that it takes.
        internal HashSet<Cell> Dug=new(); // Below the ground, and empty.
        internal Dictionary<(int Module,int X,int Z),int> Tops=new(); // The roof over a column of a module.
        internal int People; internal string Trade; internal string[] Recipe=Array.Empty<string>();
        internal string Group="";
        internal int Digs => Dug.Count+Taken.Keys.Count(c=>c.Y<0);
    }

    internal sealed class Assembler
    {
        readonly Shared shared;
        readonly IReadOnlyDictionary<string,Module> modules;
        internal Assembler(Shared shared,IReadOnlyDictionary<string,Module> modules) { this.shared=shared; this.modules=modules; }

        // ---- Which module goes where

        internal Building Make(Recipe r,Style style,int turn=0) { var b=Start(r,style,turn); Finish(b); return b; }
        // Every module at its place, and nothing between them yet.
        internal Building Start(Recipe r,Style style,int turn=0)
        {
            var b=new Building {Name=r.Name,Style=style,People=r.People,Trade=r.Trade,Recipe=r.Parts.Concat(r.Out.Select(o=>"out "+o)).ToArray(),Group=r.Group};
            var ids=new Dictionary<string,int>();
            var flips=new List<bool>();
            foreach (string line in r.Parts)
            {
                var words=line.Split(' '); var name=words[0].Split('=');
                bool flip=name[1].EndsWith('~');
                if (!modules.TryGetValue(name[1].TrimEnd('~'),out var m)) throw new Misfit($"there is no module {name[1]}");
                if (words.Length==1) b.Modules.Add(new(m.Turned(turn,flip),0,0,0));
                else
                {
                    var to=words[3].Split('.');
                    var place=Places(b,ids[to[0]],to[1][0],m,words[1][0]).Where(p=>p.Flip==flip).Select(p=>p.At).FirstOrDefault() ??
                        throw new Misfit($"port {words[1]} of {m.Name} does not meet port {to[1]} of {b.Modules[ids[to[0]]].M.Name}");
                    Add(b,place,ids[to[0]],to[1][0],words[1][0]);
                }
                ids[name[0]]=b.Modules.Count-1;
            }
            foreach (string o in r.Out) { var to=o.Split('.'); Outside(b,ids[to[0]],to[1][0]); }
            return b;
        }

        internal Port Free(Building b,int at,char mark)
        {
            var p=b.Modules[at].Port(b.Modules[at].M[mark]);
            return b.Joins.Any(j=>j.A==at && j.From.Mark==mark || j.B==at && j.To.Mark==mark) ? throw new Misfit($"port {mark} of {b.Modules[at].M.Name} is used twice") : p;
        }

        // Where this port of a module can click onto that port of the building. The same kind, from the other side, at the same height.
        internal IEnumerable<(Placed At,bool Flip)> Places(Building b,int at,char mark,Module m,char own)
        {
            var port=Free(b,at,mark);
            foreach (bool flip in new[] {false,true})
                for (int q=0;q<4;q++)
                {
                    var turned=m.Turned(q,flip); var mine=turned[own];
                    if (!port.Meets(mine)) continue;
                    var place=new Placed(turned,port.Cells[0].X-mine.Cells[0].X,port.Cells[0].Y-mine.Cells[0].Y,port.Cells[0].Z-mine.Cells[0].Z);
                    if (place.Port(mine).Cells.SequenceEqual(port.Cells)) yield return (place,flip);
                }
        }

        internal void Add(Building b,Placed place,int at,char mark,char own)
        {
            var port=Free(b,at,mark);
            if (Clash(b,place) is { } why) throw new Misfit(why);
            // A room under an open platform would be open too.
            if (port.Kind=="stairs" && place.M.Closed!=b.Modules[at].M.Closed) throw new Misfit($"the stairs between {b.Modules[at].M.Name} and {place.M.Name} would leave a room open");
            b.Modules.Add(place);
            b.Joins.Add(new(at,port,b.Modules.Count-1,place.Port(place.M[own])));
        }
        internal void Outside(Building b,int at,char mark) => b.Joins.Add(new(at,Free(b,at,mark),-1,null));

        // Two modules share only their outermost cells.
        internal static string Clash(Building b,Placed p)
        {
            string on=p.Y<0 ? "under" : p.Y==0 ? "ground" : "upper";
            if (!(p.M.Storey==on || p.M.Storey=="any" && on!="under")) return $"{p.M.Name} cannot be on this storey";
            foreach (var o in b.Modules)
            {
                if (o.Y>=p.Ceiling || p.Y>=o.Ceiling) continue;
                foreach (var (x,z) in p.M.Ground.Select(g=>(g.X+p.X,g.Z+p.Z)))
                    if (o.Over(x,z) && !(o.Rim(x,z) && p.Rim(x,z))) return $"{p.M.Name} and {o.M.Name} are in the same place";
            }
            return null;
        }

        // ---- From modules to parts

        static int Rank(string role) => role switch { "chimney"=>7, "biggate"=>6, "stone"=>5, "wall"=>4, "palisade"=>4, "glass"=>3, "window"=>2, "post"=>1, "fence"=>0, _=>-1 };

        // The levels that a module fills in a column, so that no other roof hangs into them.
        static bool Inside(Building b,int m,int x,int y,int z)
        {
            var p=b.Modules[m];
            return p.Over(x,z) && !p.M.Yard && y>=p.Y-1 && y<=(b.Tops.TryGetValue((m,x,z),out int top) ? top : p.Ceiling-1);
        }

        internal void Finish(Building b)
        {
            Module M(int n) => b.Modules[n].M;
            // Walls, paths and stairs that happen to meet click together too, such as the last piece of a ring. Doorways stay shut.
            var used=b.Joins.SelectMany(j=>new[] {(j.A,j.From.Mark),(j.B,j.To?.Mark ?? ' ')}).ToHashSet();
            for (int i=0;i<b.Modules.Count;i++)
                foreach (var p in M(i).Ports.Where(p=>p.Kind is "walk" or "palisade" or "path" or "stairs" && !used.Contains((i,p.Mark))))
                    for (int k=i+1;k<b.Modules.Count;k++)
                        if (M(k).Ports.FirstOrDefault(q=>!used.Contains((k,q.Mark)) && p.Meets(q) && b.Modules[i].Port(p).Cells.SequenceEqual(b.Modules[k].Port(q).Cells)) is { } other)
                        {
                            b.Joins.Add(new(i,b.Modules[i].Port(p),k,b.Modules[k].Port(other)));
                            used.Add((i,p.Mark)); used.Add((k,other.Mark));
                            break;
                        }
            foreach (var (m,i) in b.Modules.Select((m,i)=>(m,i)))
                foreach (var p in m.M.Ports.Where(p=>p.Must && !used.Contains((i,p.Mark))))
                    throw new Misfit($"port {p.Mark} of {m.M.Name}, {p.Kind} {p.Side}, leads nowhere");

            // A storey stands on the one below. It covers a module there completely, or not at all.
            var covered=new bool[b.Modules.Count];
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i];
                if (m.Y<0) continue;
                var above=b.Modules.Where(u=>u.Y==m.Ceiling+1).ToArray();
                int over=m.M.Ground.Count(g=>above.Any(u=>u.Over(g.X+m.X,g.Z+m.Z)));
                // The shared wall of a module beside it may be covered. Its room may not, unless all of it is.
                covered[i]=over==m.M.Ground.Count;
                if (!covered[i] && m.M.Ground.Any(g=>!m.M.Rim.Contains(g) && above.Any(u=>u.Over(g.X+m.X,g.Z+m.Z)))) throw new Misfit($"the storey above covers only a part of {m.M.Name}");
                if (covered[i] && m.M.Room=="greenhouse") throw new Misfit($"{m.M.Name} needs the sky above it");
                if (m.M.Roofs.Length==0 && !m.M.Yard && !covered[i]) throw new Misfit($"{m.M.Name} has no roof and nothing above it");
                if (m.Y>0)
                {
                    var under=b.Modules.Where(u=>u.Ceiling+1==m.Y).ToArray();
                    foreach (var g in m.M.Ground)
                    {
                        var (x,z)=(g.X+m.X,g.Z+m.Z); int far=m.M.Over;
                        if (!(from dx in Enumerable.Range(-far,2*far+1) from dz in Enumerable.Range(-far,2*far+1) select (x+dx,z+dz)).Any(c=>under.Any(u=>u.Over(c.Item1,c.Item2))))
                            throw new Misfit($"{m.M.Name} hangs in the air");
                    }
                }
            }

            // Walls and everything between them.
            void Set(Put p,int owner)
            {
                var role=shared.Roles[p.Role];
                foreach (var c in p.Takes(role))
                    if (b.Taken.TryGetValue(c,out var there)) throw new Misfit($"{p.Role} of {M(owner).Name} is in the place of {there.Role} at {c.X},{c.Y},{c.Z}");
                b.Parts[p.At]=p;
                foreach (var c in p.Takes(role)) b.Taken[c]=p;
            }
            void Clear(Cell c) { if (b.Taken.TryGetValue(c,out var p)) { b.Parts.Remove(p.At); foreach (var t in p.Takes(shared.Roles[p.Role])) b.Taken.Remove(t); } }
            void Merge(Put p,int owner)
            {
                if (b.Taken.TryGetValue(p.At,out var there))
                {
                    if (there with {Look=""}==p with {Look=""}) return;
                    var (old,now)=(Rank(there.Role),Rank(p.Role));
                    if (old<0 || now<0 || old==now) throw new Misfit($"{p.Role} of {M(owner).Name} is in the place of {there.Role} at {p.At.X},{p.At.Y},{p.At.Z}");
                    if (old>now) return;
                    Clear(p.At);
                }
                Set(p,owner);
            }
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i];
                foreach (var p in m.M.Parts.OrderBy(p=>p.At.Y)) Merge(p with {At=m.To(p.At)},i);
                foreach (var p in m.M.Ports)
                    if (p.Upright && p.Closed!="" ) foreach (var c in p.Cells) Merge(new(m.To(c),p.Closed),i);
                foreach (var p in m.M.Below) if (m.Y<=0) { if (p.Role=="pit") b.Dug.Add(m.To(p.At)); else if (p.Role!="tilth") Merge(p with {At=m.To(p.At)},i); }
                if (m.Y<0) foreach (var c in m.M.Empty) b.Dug.Add(m.To(c));
            }

            // Doorways.
            foreach (var j in b.Joins)
            {
                var a=M(j.A); var other=j.B<0 ? null : M(j.B);
                if (j.From.Kind=="stairs")
                {
                    var up=j.From.Side=="up" ? j.From : j.To;
                    var run=up.Cells.OrderBy(c=>up.Climb switch {"north"=>-c.Z,"south"=>c.Z,"east"=>c.X,_=>-c.X}).ToArray();
                    foreach (var c in run) if (c.Y<0) b.Dug.Add(c);
                    b.Dug.Remove(run[^1]);
                    Set(new(run[^1],"stairs",up.Climb),j.A);
                    continue;
                }
                if (j.From.Kind is "path" or "palisade") { if (j.B<0) throw new Misfit($"nobody leaves through port {j.From.Mark} of {a.Name}"); continue; }
                foreach (var c in j.From.Opens)
                {
                    if (b.Taken.TryGetValue(c,out var there) && !(Rank(there.Role) is >=0 and <6)) throw new Misfit($"{there.Role} is in the doorway between {a.Name} and {other?.Name ?? "outside"}");
                    Clear(c);
                }
                if (j.B<0 && (j.From.Kind=="arch" || j.From.Kind=="walk")) throw new Misfit($"nobody leaves through port {j.From.Mark} of {a.Name}");
                if (j.From.Kind=="arch") continue;
                if (j.From.Kind=="gate") { foreach (var c in j.From.Cells) Set(new(c,"gate",j.From.Side),j.A); continue; }
                bool inside=other!=null && a.Closed && other.Closed && !j.From.Shut && !j.To.Shut;
                bool both=other!=null && !a.Closed && !other.Closed;
                if (both && j.From.Kind=="door" && j.From.Cells[0].Y>0) throw new Misfit($"{a.Name} and {other.Name} lead to no room");
                if (!inside && !both) // The door belongs to the room, and opens to the other side.
                    foreach (var c in j.From.Cells) Set(new(c,"door",other!=null && (!a.Closed || other.Closed && j.To.Shut && !j.From.Shut) ? j.To.Side : j.From.Side),j.A);
            }

            // The slab of an upper storey.
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i];
                if (m.Y<=0) continue;
                var holes=b.Joins.Where(j=>j.From.Kind=="stairs").SelectMany(j=>j.From.Cells).ToHashSet();
                var own=m.M.Below.ToDictionary(p=>(p.At.X,p.At.Z),p=>p);
                foreach (var g in m.M.Ground)
                {
                    var c=m.To(new(g.X,-1,g.Z));
                    if (holes.Contains(c) || b.Taken.ContainsKey(c)) continue;
                    var p=own.TryGetValue(g,out var special) ? special with {At=c} : !m.M.Rim.Contains(g) || m.M.Over>0 ? new Put(c,"floor") :
                        b.Taken.TryGetValue(Dir.Step(c,"down"),out var under) && under.Role=="stone" ? new(c,"stone") : new(c,"wall","","band");
                    Set(p,i);
                }
            }

            if (b.Joins.All(j=>j.B>=0) && b.Modules.All(m=>m.M.Closed) && !b.Parts.Values.Any(p=>p.Role=="biggate")) throw new Misfit("no door leads into the building");

            // Two steps before every door to the outside stay free.
            foreach (var (c,side,who) in b.Joins.Where(j=>j.B<0).SelectMany(j=>j.From.Cells.Select(c=>(c,j.From.Side,M(j.A).Name))).Concat(b.Parts.Values.Where(p=>p.Role=="biggate").SelectMany(p=>new[] {p.At,Dir.Step(p.At,Dir.Turn(p.Side,3))}.Select(c=>(c,p.Side,"large gate")))))
                for (int far=1;far<3;far++)
                    if (b.Taken.TryGetValue(Dir.Step(c,side,far),out var before) || b.Taken.TryGetValue(Dir.Step(Dir.Step(c,side,far),"up"),out before)) throw new Misfit($"{before.Role} is in front of the door of {who}");

            // And somebody from outside gets there, and not only into a court between the rooms.
            var plan=b.Modules.Where(m=>m.Y<=0 && m.Ceiling>0).SelectMany(m=>m.M.Ground.Select(g=>(X:g.X+m.X,Z:g.Z+m.Z))).ToHashSet();
            var (west,north,east,south)=(plan.Min(c=>c.X)-3,plan.Min(c=>c.Z)-3,plan.Max(c=>c.X)+3,plan.Max(c=>c.Z)+3);
            var around=new HashSet<(int X,int Z)> {(west,north)}; var next=new Queue<(int X,int Z)>(around);
            while (next.TryDequeue(out var c))
                foreach (var n in new[] {(X:c.X+1,c.Z),(X:c.X-1,c.Z),(c.X,Z:c.Z+1),(c.X,Z:c.Z-1)})
                    if (n.X>=west && n.X<=east && n.Z>=north && n.Z<=south && !plan.Contains(n) && !b.Taken.ContainsKey(new(n.X,0,n.Z)) && around.Add(n)) next.Enqueue(n);
            bool ring=b.Modules.Any(m=>!m.M.Closed && m.M.Parts.Any(p=>p.Role=="biggate")); // The village lies behind its gatehouse.
            foreach (var j in b.Joins.Where(j=>j.B<0 && !ring))
                if (Dir.Step(j.From.Cells[0],j.From.Side) is var c && c.Y==0 && !around.Contains((c.X,c.Z))) throw new Misfit($"the door of {M(j.A).Name} leads into a closed court");

            // Rooms beside open stairs must not close in a corner under them.
            var open=b.Modules.Where(m=>m.M.Yard && m.Y==0 && !m.M.Parts.Any(p=>p.Role=="fence" && p.At.Y==0)).ToArray();
            var feet=open.SelectMany(m=>m.M.Ground.Select(g=>(X:g.X+m.X,Z:g.Z+m.Z))).Where(c=>!b.Taken.ContainsKey(new(c.X,0,c.Z)) && !b.Taken.ContainsKey(new(c.X,1,c.Z))).ToHashSet();
            var walk=new Queue<(int X,int Z)>(around);
            while (walk.TryDequeue(out var c)) foreach (var n in new[] {(X:c.X+1,c.Z),(X:c.X-1,c.Z),(c.X,Z:c.Z+1),(c.X,Z:c.Z-1)}) if (feet.Contains(n) && around.Add(n)) walk.Enqueue(n);
            if (!ring && open.FirstOrDefault(m=>m.M.Closed==false && m.M.Category=="stairs" && m.M.Ground.Any(g=>feet.Contains((g.X+m.X,g.Z+m.Z)) && !around.Contains((g.X+m.X,g.Z+m.Z)))) is { } shut) throw new Misfit($"a corner of {shut.M.Name} is closed in");

            // A garden bed cannot lie on the ceiling of a cellar.
            foreach (var (m,i) in b.Modules.Select((m,i)=>(m,i)).Where(m=>m.m.Y==0))
                foreach (var p in m.M.Below) if (b.Dug.Contains(m.To(p.At) with {Y=-2})) throw new Misfit($"{m.M.Name} has no ground under it");

            Roofs.Cover(b,covered,shared);
            Chimneys(b);
            Dress(b);
        }

        // A chimney goes up through everything above it until it stands out of the roof.
        void Chimneys(Building b)
        {
            foreach (var (x,z) in b.Parts.Values.Where(p=>p.Role=="chimney").Select(p=>(p.At.X,p.At.Z)).Distinct().ToArray())
            {
                int foot=b.Parts.Values.Where(p=>p.Role=="chimney" && p.At.X==x && p.At.Z==z).Max(p=>p.At.Y);
                int top=b.Tops.Where(t=>t.Key.X==x && t.Key.Z==z).Select(t=>t.Value).DefaultIfEmpty(foot).Max();
                bool ridge=b.Taken.TryGetValue(new(x,top,z),out var r) && r.Role is "ridge" or "tip";
                for (int y=foot+1;y<=top+(ridge ? 1 : 2);y++)
                {
                    var c=new Cell(x,y,z);
                    if (b.Taken.TryGetValue(c,out var there))
                    {
                        if (there.Role is not ("wall" or "window" or "stone" or "glass" or "roof" or "ridge" or "valley" or "hip" or "tip" or "deck" or "floor")) throw new Misfit($"the chimney runs into {there.Role} at {x},{y},{z}");
                        b.Parts.Remove(there.At); b.Taken.Remove(c);
                    }
                    b.Parts[c]=b.Taken[c]=new(c,"chimney","",y>top ? "top" : "");
                }
            }
        }

        // Which special place each wall block is in. A style can use other blocks there.
        static void Dress(Building b)
        {
            var plan=new Dictionary<int,HashSet<(int,int)>>();
            foreach (var m in b.Modules.Where(m=>!m.M.Yard))
                for (int y=m.Y-1;y<m.Ceiling;y++) { if (!plan.TryGetValue(y,out var set)) plan[y]=set=new(); set.UnionWith(m.M.Ground.Select(g=>(g.X+m.X,g.Z+m.Z))); }
            int low=0;
            foreach (var p in b.Parts.Values.Where(p=>p.Role=="wall" && p.Look=="").ToArray())
            {
                var (x,y,z)=(p.At.X,p.At.Y,p.At.Z);
                string look="";
                if (plan.TryGetValue(y,out var here))
                {
                    bool In(int dx,int dz) => here.Contains((x+dx,z+dz));
                    // Outside corners have two open sides that meet. Inside corners miss only the cell between them.
                    bool corner=new[] {(1,1),(1,-1),(-1,1),(-1,-1)}.Any(d=>!In(d.Item1,0) && !In(0,d.Item2) || In(d.Item1,0) && In(0,d.Item2) && !In(d.Item1,d.Item2));
                    look=y<low ? "cellar" : corner ? "corner" : y==low ? "base" : y>=low+4 ? "upper" : "";
                }
                if (look!="") b.Parts[p.At]=b.Taken[p.At]=p with {Look=look};
            }
        }
    }

    internal static class Roofs
    {
        sealed class Line
        {
            internal string Kind,Ridge; internal bool North; // Its ridge goes north and south.
            internal int Eave,U0,U1,V0,V1; // Across the ridge and along it, with the walls. Eave is the level of the overhang.
            internal bool W0,W1; // Whether that end is a wing.
            internal int E0,E1; // How far it runs on along the ridge into another roof.
            internal List<int> Owners=new();
            internal int Wide => U1-U0+1;
            internal int Peak => Eave+(Wide+2-1)/2;
            internal (int U,int V) At(int x,int z) => North ? (x,z) : (z,x);
            internal string Low => North ? "east" : "south"; // On the lower half of U the roof rises to this side.
        }

        static int Rise(Shape s,int x,int z) => s.Ridge switch { "north"=>s.Z1+1-z, "south"=>z-s.Z0+1, "east"=>x-s.X0+1, _=>s.X1+1-x };

        internal static void Cover(Building b,bool[] covered,Shared shared)
        {
            int hang=b.Style.Overhang;
            var lines=new List<Line>(); var others=new List<(int Owner,Shape S,int Eave)>();
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i];
                if (covered[i] || m.M.Yard || m.Y<0) continue;
                foreach (var r in m.M.Roofs)
                {
                    var s=r with {Kind=b.Style.Roofs.GetValueOrDefault(r.Kind,r.Kind),X0=r.X0+m.X,X1=r.X1+m.X,Z0=r.Z0+m.Z,Z1=r.Z1+m.Z};
                    if (s.Kind!="gable") { others.Add((i,s,m.Ceiling-1)); continue; }
                    bool n=s.Ridge=="north";
                    lines.Add(new() {Kind="gable",Ridge=s.Ridge,North=n,Eave=m.Ceiling-1,U0=n ? s.X0 : s.Z0,U1=n ? s.X1 : s.Z1,V0=n ? s.Z0 : s.X0,V1=n ? s.Z1 : s.X1,Owners={i}});
                }
            }
            // Roofs of the same width and height with their ridges in one line become one roof.
            for (bool more=true;more;)
            {
                more=false;
                for (int i=0;i<lines.Count && !more;i++)
                    for (int k=i+1;k<lines.Count && !more;k++)
                    {
                        var (a,c)=(lines[i],lines[k]);
                        if (a.North!=c.North || a.Eave!=c.Eave || a.U0!=c.U0 || a.U1!=c.U1 || a.V1!=c.V0 && c.V1!=a.V0) continue;
                        a.V0=Math.Min(a.V0,c.V0); a.V1=Math.Max(a.V1,c.V1); a.Owners.AddRange(c.Owners);
                        lines.RemoveAt(k);
                        more=true;
                    }
            }
            foreach (var l in lines) (l.E0,l.E1)=(l.V0-hang,l.V1+hang);
            // A wing runs on into the roof of the house, up to its ridge. It cannot be wider than the house.
            foreach (var l in lines)
                foreach (var h in lines.Where(h=>h.North!=l.North && h.Eave==l.Eave))
                {
                    bool low=h.U0==l.V1, high=h.U1==l.V0;
                    if (!low && !high || l.U1<=h.V0 || l.U0>=h.V1) continue;
                    if (l.Wide>h.Wide) throw new Misfit($"the roof of {b.Modules[l.Owners[0]].M.Name} is wider than the roof it runs into");
                    if (l.U0<h.V0 || l.U1>h.V1) throw new Misfit($"the roof of {b.Modules[l.Owners[0]].M.Name} stands out past the roof it runs into");
                    int middle=(h.U0+h.U1)/2;
                    if (low) (l.E1,l.W1)=(middle,true); else (l.E0,l.W0)=((h.U0+h.U1+1)/2,true);
                }
            // Two roofs that both come down to the same wall would leave a gutter between them. An edge says on which line it
            // is, from where to where, and whether its roof lies on the higher side of it.
            var edges=lines.SelectMany(l=>new[] {(Owner:l.Owners[0],l.Eave,l.North,At:l.U0,From:l.V0,To:l.V1,After:true),(Owner:l.Owners[0],l.Eave,l.North,At:l.U1,From:l.V0,To:l.V1,After:false)})
                .Concat(others.Where(o=>o.S.Kind is "lean-to" or "hip").SelectMany(o=>new[]
                {
                    (o.Owner,o.Eave,true,o.S.X0,o.S.Z0,o.S.Z1,true,"west"),(o.Owner,o.Eave,true,o.S.X1,o.S.Z0,o.S.Z1,false,"east"),(o.Owner,o.Eave,false,o.S.Z0,o.S.X0,o.S.X1,true,"north"),(o.Owner,o.Eave,false,o.S.Z1,o.S.X0,o.S.X1,false,"south")
                }.Where(e=>o.S.Kind=="hip" || e.Item8==Dir.Back(o.S.Ridge)).Select(e=>(Owner:e.Item1,Eave:e.Item2,North:e.Item3,At:e.Item4,From:e.Item5,To:e.Item6,After:e.Item7)))).ToArray();
            foreach (var e in edges.Where(e=>e.After))
                foreach (var f in edges.Where(f=>!f.After && f.North==e.North && f.Eave==e.Eave && f.At==e.At && f.Owner!=e.Owner && f.From<=e.To && e.From<=f.To))
                    throw new Misfit($"the roofs of {b.Modules[e.Owner].M.Name} and {b.Modules[f.Owner].M.Name} meet in a gutter");

            foreach (var l in lines)
                foreach (var h in lines.Where(h=>h!=l && h.North==l.North && h.Eave==l.Eave && h.V0==l.V1 && h.U0<l.U1 && l.U0<h.U1))
                    if (h.U0+h.U1!=l.U0+l.U1) throw new Misfit($"the roofs of {b.Modules[l.Owners[0]].M.Name} and {b.Modules[h.Owners[0]].M.Name} are not in one line");

            // How high each roof is over each column, and which way it looks there.
            var faces=new Dictionary<(int Group,int X,int Z),List<(int H,string Side,string Kind,int Wide)>>();
            void Face(int group,int x,int z,int h,string side,string kind,int wide)
            {
                if (!faces.TryGetValue((group,x,z),out var l)) faces[(group,x,z)]=l=new();
                l.Add((h,side,kind,wide));
            }
            foreach (var l in lines)
                for (int u=l.U0-1;u<=l.U1+1;u++)
                    for (int v=l.E0;v<=l.E1;v++)
                    {
                        if (hang==0 && (u<l.U0 || u>l.U1)) continue;
                        int d=Math.Min(u-(l.U0-1),l.U1+1-u);
                        bool ridge=l.Wide%2==1 && u*2==l.U0+l.U1;
                        var (x,z)=l.North ? (u,v) : (v,u);
                        // What hangs over never covers another room.
                        bool over=u<l.U0 || u>l.U1 || v<l.V0 && !l.W0 || v>l.V1 && !l.W1;
                        if (over && b.Modules.Any(m=>m.M.Yard && m.Over(x,z) && m.M.Parts.Any(p=>p.Role=="stairs"))) continue; // Nor stairs in the open.
                        if (over && b.Modules.Any(m=>!m.M.Yard && m.Over(x,z) && !l.Owners.Any(o=>b.Modules[o].Over(x,z)) && l.Eave+d>=m.Y-1 &&
                            (l.Eave==m.Ceiling-1 || l.Eave+d<m.Ceiling+(m.M.Roofs.Length>0 ? m.M.Roofs.Max(r=>r.Width)/2+1 : 0)))) continue;
                        Face(l.Eave,x,z,l.Eave+d,ridge ? l.Ridge : u*2<l.U0+l.U1 ? l.Low : Dir.Back(l.Low),ridge ? "ridge" : "roof",l.Wide);
                    }
            int group=-100;
            var owner=new Dictionary<int,int>();
            foreach (var (o,s,eave) in others)
            {
                owner[--group]=o;
                int side=s.Kind=="flat" ? 0 : hang;
                for (int x=s.X0-side;x<=s.X1+side;x++)
                    for (int z=s.Z0-side;z<=s.Z1+side;z++)
                    {
                        if (s.Kind=="flat") { Face(group,x,z,eave+1,"",s.Of=="" ? "deck" : s.Of,0); continue; }
                        if (s.Kind=="lean-to")
                        {
                            int h=Rise(s,x,z);
                            bool top=s.Ridge switch {"north"=>z<s.Z0,"south"=>z>s.Z1,"east"=>x>s.X1,_=>x<s.X0};
                            if (h>=0 && !top) Face(group,x,z,eave+h,s.Ridge,"roof",0);
                            continue;
                        }
                        var far=new[] {("east",x-s.X0+1),("west",s.X1+1-x),("south",z-s.Z0+1),("north",s.Z1+1-z)};
                        int low=far.Min(f=>f.Item2); var near=far.Where(f=>f.Item2==low).Select(f=>f.Item1).ToArray();
                        if (near.Length==1) Face(group,x,z,eave+low,near[0],"roof",0);
                        else if (near.Length==2 && near[0]!=Dir.Back(near[1])) Face(group,x,z,eave+low,Corner(near[0],near[1]),"hip",0);
                        else Face(group,x,z,eave+low,near.Contains("east") && near.Contains("west") ? "north" : "east",near.Length==4 ? "tip" : "ridge",0);
                    }
            }

            var surface=new Dictionary<(int Group,int X,int Z),(int H,string Side,string Role)>();
            foreach (var (key,l) in faces)
            {
                int h=l.Max(f=>f.H);
                var best=l.Where(f=>f.H==h).DistinctBy(f=>(f.Side,f.Kind)).ToArray();
                var slopes=best.Where(f=>f.Kind=="roof").ToArray();
                surface[key]=best.Length==1 ? (h,best[0].Side,best[0].Kind) :
                    slopes.Length==2 && slopes[0].Side!=Dir.Back(slopes[1].Side) ? (h,Corner(slopes[0].Side,slopes[1].Side),"valley") :
                    slopes.Length>0 ? (h,slopes.OrderByDescending(s=>s.Wide).First().Side,"roof") : (h,best.OrderByDescending(s=>s.Wide).First().Side,best[0].Kind);
            }

            // The walls go up to the roof, so a room is closed and a gable has a face.
            int[] Groups(int m) => lines.Where(l=>l.Owners.Contains(m)).Select(l=>l.Eave).Concat(owner.Where(o=>o.Value==m).Select(o=>o.Key)).Distinct().ToArray();
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i];
                foreach (int g in Groups(i))
                    foreach (var (x,z) in m.M.Ground.Select(c=>(c.X+m.X,c.Z+m.Z)))
                    {
                        if (!surface.TryGetValue((g,x,z),out var s)) continue;
                        b.Tops[(i,x,z)]=s.H;
                    }
            }
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i];
                if (Groups(i).Length==0) continue;
                foreach (var (x,z) in m.M.Rim.Select(c=>(c.X+m.X,c.Z+m.Z)))
                {
                    var top=new Cell(x,m.Ceiling-1,z);
                    // A shed has boards only under the ends of its roof. They also carry it.
                    if (!m.M.Closed && !b.Taken.ContainsKey(top) && b.Tops.TryGetValue((i,x,z),out int peak) && lines.Any(l=>l.Owners.Contains(i) && (l.North ? z==l.V0 || z==l.V1 : x==l.V0 || x==l.V1)))
                        for (int y=m.Ceiling;y<peak;y++) if (!b.Taken.ContainsKey(new(x,y,z))) b.Parts[new(x,y,z)]=b.Taken[new(x,y,z)]=new(new(x,y,z),"wall","","gable");
                    if (!b.Tops.TryGetValue((i,x,z),out int h) || !b.Taken.TryGetValue(top,out var wall) || wall.Role is not ("wall" or "window" or "stone" or "glass" or "post" or "door")) continue;
                    string role=wall.Role is "window" or "door" ? "wall" : wall.Role;
                    for (int y=m.Ceiling;y<h;y++)
                    {
                        var c=new Cell(x,y,z);
                        // A wide gable to the outside gets a window under the roof.
                        bool light=role=="wall" && y==m.Ceiling+1 && lines.FirstOrDefault(l=>l.Owners.Contains(i)) is { Wide: >6 } l && h==l.Peak && (l.North ? z==l.V0 && !l.W0 || z==l.V1 && !l.W1 : x==l.V0 && !l.W0 || x==l.V1 && !l.W1) &&
                            b.Modules.Count(n=>n.Over(x,z) && n.Ceiling>=m.Y)==1;
                        if (!b.Taken.ContainsKey(c)) b.Parts[c]=b.Taken[c]=new(c,light ? "window" : role,"","gable");
                    }
                }
            }

            // Where two roofs lie on the same wall at the same height but look to different sides, a small gap would stay open
            // between them. The wall itself fills it.
            for (int i=0;i<b.Modules.Count;i++)
                foreach (int g in Groups(i))
                    foreach (var (x,z) in b.Modules[i].M.Rim.Select(c=>(c.X+b.Modules[i].X,c.Z+b.Modules[i].Z)))
                        for (int k=0;k<i;k++)
                            if (b.Modules[k].Rim(x,z) && surface.TryGetValue((g,x,z),out var s) && Groups(k).Any(o=>o!=g && surface.TryGetValue((o,x,z),out var t) && t.H==s.H && t.Side!=s.Side) &&
                                b.Taken.TryGetValue(new(x,s.H-1,z),out var under) && under.Role is "wall" or "window" or "stone" or "glass" or "post" && !b.Taken.ContainsKey(new(x,s.H,z)))
                                b.Parts[new(x,s.H,z)]=b.Taken[new(x,s.H,z)]=new(new(x,s.H,z),under.Role=="window" ? "wall" : under.Role,"","gable");

            // A lean-to stays below the roof or the storey that it leans on.
            foreach (var (o,s,eave) in others.Where(o=>o.S.Kind=="lean-to"))
                foreach (var (m,i) in b.Modules.Select((m,i)=>(m,i)).Where(m=>m.i!=o && m.m.Y>=0 && !m.m.M.Yard))
                    for (int x=s.X0;x<=s.X1;x++)
                        for (int z=s.Z0;z<=s.Z1;z++)
                        {
                            bool high=s.Ridge switch {"north"=>z==s.Z0,"south"=>z==s.Z1,"east"=>x==s.X1,_=>x==s.X0};
                            if (high && m.Over(x,z) && eave+Rise(s,x,z)-1>(b.Tops.TryGetValue((i,x,z),out int t) ? t : m.Ceiling)) throw new Misfit($"the lean-to roof of {b.Modules[o].M.Name} rises above {m.M.Name}");
                        }

            // Now the roof itself. What hangs over gives way to everything else.
            var hangs=new HashSet<Cell>();
            bool Mine(int g,int x,int z) => g>-100 ? lines.Any(l=>l.Eave==g && l.Owners.Any(o=>b.Modules[o].Over(x,z))) : b.Modules[owner[g]].Over(x,z);
            foreach (var ((g,x,z),s) in surface.OrderBy(s=>!Mine(s.Key.Group,s.Key.X,s.Key.Z)).ThenByDescending(s=>s.Key.Group))
            {
                var c=new Cell(x,s.H,z);
                if (b.Taken.ContainsKey(c)) continue;
                if (!Mine(g,x,z))
                {
                    var own=g>-100 ? lines.Where(l=>l.Eave==g).SelectMany(l=>l.Owners).ToHashSet() : new HashSet<int> {owner[g]};
                    if (Enumerable.Range(0,b.Modules.Count).Any(m=>!own.Contains(m) && Inside(b,m,x,s.H,z))) continue;
                    hangs.Add(c);
                }
                b.Parts[c]=b.Taken[c]=new(c,s.Role,s.Side);
            }
            // A corner of the overhang that nothing holds any more goes away.
            IEnumerable<Cell> Near(Cell c) => Dir.All.SelectMany(d=>new[] {Dir.Step(c,d),Dir.Step(Dir.Step(c,d),"up"),Dir.Step(Dir.Step(c,d),"down")});
            var held=new Queue<Cell>(hangs.Where(c=>Near(c).Any(n=>b.Taken.ContainsKey(n) && !hangs.Contains(n)))); var kept=held.ToHashSet();
            while (held.TryDequeue(out var c)) foreach (var n in Near(c)) if (hangs.Contains(n) && kept.Add(n)) held.Enqueue(n);
            foreach (var c in hangs) if (!kept.Contains(c)) { b.Parts.Remove(c); b.Taken.Remove(c); }
        }

        // The piece that is high on two sides is named after the one of them that comes first clockwise.
        static string Corner(string a,string b) => Dir.Turn(a,1)==b ? a : b;
        static bool Inside(Building b,int m,int x,int y,int z)
        {
            var p=b.Modules[m];
            return p.Over(x,z) && !p.M.Yard && y>=p.Y-1 && y<=(b.Tops.TryGetValue((m,x,z),out int top) ? top : p.Ceiling-1);
        }
    }
}
