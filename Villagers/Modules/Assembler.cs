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

    internal sealed record Join(int A,Port From,int B,Port To); // B is -1 for a door to the outside, and -2 for one to a balcony.

    // The recipe for one building. Every part is a module, and says with which of its ports it joins which port that is
    // there already: "b=bedroom 1 to a.2". A ~ mirrors the module. Out lists the ports that lead outside.
    // Around has balconies and the like, see Along. Hand promises that people who own nothing can build it.
    internal sealed record Recipe(string Name,string[] Parts,string[] Out,int People=0,string Trade=null,string Style=null,string Group="",string[] Around=null,string Land=null,string Foot=null,bool Private=false,bool Hand=false);

    internal sealed class Building
    {
        internal string Name;
        internal Style Style;
        internal Look Look; // How it differs from other buildings with these rooms. Without one it is as its modules are drawn.
        internal int Reach=int.MaxValue; // Up to where a flat roof gets a low wall at its edge. Without a ladder nobody gets onto a higher one.
        internal HashSet<(int X,int Z)> Fronts=new(); // The walls under the gables.
        internal List<Placed> Modules=new();
        internal List<Join> Joins=new();
        internal Dictionary<Cell,Put> Parts=new(); // By the cell where it is, without its other half.
        internal Dictionary<Cell,Put> Taken=new(); // By every cell that it takes.
        internal HashSet<Cell> Dug=new(); // Below the ground, and empty.
        internal Dictionary<(int Module,int X,int Z),int> Tops=new(); // The roof over a column of a module.
        internal List<Along> Around=new(); internal List<Edge> Edges=new();
        internal HashSet<Cell> Pits=new(); // Where a pit kiln burns.
        internal HashSet<Cell> Keep=new(); // Where people walk under the open sky, so no edge of a roof hangs there.
        internal Land Land=Land.Plain; internal string Foot="stone"; // What carries it where the ground is too low: a wall of stone, or posts.
        internal string[] On=Array.Empty<string>(); // For every module, whether it is upper, ground, under or rock.
        internal HashSet<Cell> Left=new(); // Living rock and earth that stays as a wall or a pillar.
        internal HashSet<Cell> Steps=new(); // The way from a door down or up to the ground.
        internal bool Natural(Cell c) => Land.Solid(c) && !Dug.Contains(c) && !Taken.ContainsKey(c);
        internal bool Whole=true; // Otherwise more rooms will follow, so a hallway may still lead nowhere, and the door may be missing.
        internal int People; internal string Trade; internal bool Private; // Private: nobody walks through a bedroom to get to another room.
        internal string[] Recipe=Array.Empty<string>();
        internal string Group="";
        internal int Digs => Dug.Count+Taken.Count(t=>Land.Solid(t.Key) && t.Value.Role is not ("woodfloor" or "stonefloor")); // A floor takes only the top of the ground.
    }

    internal sealed class Assembler
    {
        readonly Shared shared;
        readonly IReadOnlyDictionary<string,Module> modules;
        internal Assembler(Shared shared,IReadOnlyDictionary<string,Module> modules) { this.shared=shared; this.modules=modules; }

        internal IEnumerable<Edging> Edgings => shared.Edgings.Values;

        // Floors for the ground floor, as soon as builders know how to lay them. The check of the library always wants them.
        internal static bool Floored=Material.Known("woodfloor");

        // ---- Which module goes where

        // A planner that is not done yet asks with whole=false, whether everything fits that is there so far.
        internal Building Make(Recipe r,Style style,int turn=0,Land land=null,Look look=null,bool whole=true) { var b=Start(r,look?.Style ?? style,turn,land); b.Look=look; b.Whole=whole; Finish(b); return b; }
        // Every module at its place, and nothing between them yet.
        internal Building Start(Recipe r,Style style,int turn=0,Land land=null)
        {
            var b=new Building {Land=land ?? Land.Plain,Foot=r.Foot ?? "stone",Name=r.Name,Style=style,People=r.People,Private=r.Private,Trade=r.Trade,Recipe=r.Parts.Concat(r.Out.Select(o=>"out "+o)).Concat((r.Around ?? Array.Empty<string>()).Select(o=>"around "+o)).ToArray(),Group=r.Group};
            var ids=new Dictionary<string,int>();
            var flips=new List<bool>();
            foreach (string line in r.Parts)
            {
                var words=line.Split(' '); var name=words[0].Split('=');
                bool flip=name[1].EndsWith('~');
                if (!modules.TryGetValue(name[1].TrimEnd('~'),out var m)) throw new Misfit($"there is no module {name[1]}");
                if (words.Length==1) b.Modules.Add(new(m.Turned(turn,flip),0,-m.Level,0));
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
            foreach (string o in r.Around ?? Array.Empty<string>())
            {
                var words=o.Split(' ');
                if (!shared.Edgings.TryGetValue(words[0],out var e)) throw new Misfit($"there is no module {words[0]}");
                var doors=words[1].Split('+').Where(w=>w.Contains('.')).Select(w=>w.Split('.')).Select(w=>(ids[w[0]],w[1][0])).ToArray();
                int at=ids[words[1].Split('+')[0].Split('.')[0]];
                if (e.Storey=="upper" && doors.Length==0) throw new Misfit($"no door leads to {e.Name}");
                foreach (var (m,p) in doors)
                {
                    if (b.Modules[m].Y!=b.Modules[at].Y) throw new Misfit($"{e.Name} has doors on two storeys");
                    if (b.Modules[m].M[p].Kind is not ("door" or "wide")) throw new Misfit($"port {p} of {b.Modules[m].M.Name} is no door to {e.Name}");
                    if (e.Storey=="upper") b.Joins.Add(new(m,Free(b,m,p),-2,null));
                    else if (!b.Joins.Any(j=>j.A==m && j.From.Mark==p && j.B==-1)) Outside(b,m,p);
                }
                if ((b.Modules[at].Y>0)!=(e.Storey=="upper")) throw new Misfit($"{e.Name} cannot be on this storey");
                b.Around.Add(new(e,at,doors,words.Skip(2).Select((w,i)=>i==1 && words[2]=="over" ? ids[w].ToString() : w).ToArray(),turn));
            }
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
            // On the plain the height says already what cannot be. The rest shows when everything is there.
            if (b.Land==Land.Plain && !(p.M.Storey switch {"under"=>p.Y<0,"ground"=>p.Y+p.M.Level is >-4 and <4,"upper"=>p.Y>0,"rock"=>false,_=>p.Y>-4})) return $"{p.M.Name} cannot be on this storey";
            foreach (var o in b.Modules)
            {
                var (low,high)=o.Y<p.Y ? (o,p) : (p,o);
                if (high.Y>low.Ceiling) continue;
                foreach (var (x,z) in p.M.Ground.Select(g=>(g.X+p.X,g.Z+p.Z)))
                    if (o.Over(x,z) && !(o.Rim(x,z) && p.Rim(x,z))) return $"{p.M.Name} and {o.M.Name} are in the same place";
            }
            return null;
        }

        // ---- From modules to parts

        static int Rank(string role) => role switch { "chimney"=>7, "biggate"=>6, "stone"=>5, "wall"=>4, "rock"=>4, "palisade"=>4, "glass"=>3, "window"=>2, "post"=>1, "fence"=>0, _=>-1 };

        // The levels that a module fills in a column, so that no other roof hangs into them.
        static bool Inside(Building b,int m,int x,int y,int z)
        {
            var p=b.Modules[m];
            return p.Over(x,z) && !p.M.Yard && y>=p.Y-1 && y<=(b.Tops.TryGetValue((m,x,z),out int top) ? top : p.Ceiling-1);
        }

        internal void Finish(Building b)
        {
            Module M(int n) => b.Modules[n].M;
            // Walls, paths and stairs that happen to meet click together too, such as the last piece of a ring. Doorways stay shut, unless
            // both of them have to lead somewhere.
            var used=b.Joins.SelectMany(j=>new[] {(j.A,j.From.Mark),(j.B,j.To?.Mark ?? ' ')}).ToHashSet();
            for (int i=0;i<b.Modules.Count;i++)
                foreach (var p in M(i).Ports.Where(p=>(p.Kind is "walk" or "palisade" or "path" or "stairs" || p.Must) && !used.Contains((i,p.Mark))))
                    for (int k=i+1;k<b.Modules.Count;k++)
                        if (M(k).Ports.FirstOrDefault(q=>!used.Contains((k,q.Mark)) && (q.Must || !p.Must) && p.Meets(q) && b.Modules[i].Port(p).Cells.SequenceEqual(b.Modules[k].Port(q).Cells)) is { } other)
                        {
                            b.Joins.Add(new(i,b.Modules[i].Port(p),k,b.Modules[k].Port(other)));
                            used.Add((i,p.Mark)); used.Add((k,other.Mark));
                            break;
                        }
            foreach (var (m,i) in b.Modules.Select((m,i)=>(m,i)))
                foreach (var p in m.M.Ports.Where(p=>p.Must && !used.Contains((i,p.Mark))))
                    throw new Misfit($"port {p.Mark} of {m.M.Name}, {p.Kind} {p.Side}, leads nowhere");

            // What everything stands on.
            b.On=b.Modules.Select(p=>p.M.Storey is "under" or "rock" ? p.M.Storey :
                b.Modules.Any(u=>u.M.Storey is not ("under" or "rock") && u.Ceiling+1==p.Y && (p.M.Over>0 || p.M.Ground.Any(g=>!p.M.Rim.Contains(g) && u.Over(g.X+p.X,g.Z+p.Z)))) ? "upper" : "ground").ToArray();
            int foot=b.Foot=="posts" ? 9 : b.Land==Land.Plain ? 2 : 5;
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i]; string on=b.On[i];
                if (on=="upper" && m.M.Storey=="ground" || on=="ground" && m.M.Storey=="upper" && b.Land==Land.Plain) throw new Misfit($"{m.M.Name} cannot be on this storey");
                foreach (var ((gx,gz),need) in m.M.Needs)
                {
                    var c=new Cell(gx+m.X,m.Y+m.M.Level+1,gz+m.Z);
                    if (!b.Land.Suits(need,c)) throw new Misfit($"{m.M.Name} needs {Land.Needs[need]} at {c.X},{c.Y},{c.Z}");
                }
                if (on is "ground" or "upper" && m.M.Ground.Max(g=>b.Land.Top(g.X+m.X,g.Z+m.Z))>m.Ceiling+3) throw new Misfit($"{m.M.Name} lies too deep in the hill");
                if (on=="ground" && m.M.Yard && m.M.Storey=="ground" && m.M.Ground.All(g=>b.Land.Top(g.X+m.X,g.Z+m.Z)>m.Y+m.M.Level)) throw new Misfit($"{m.M.Name} would lie in a pit");
                if (on=="under" && m.M.Ground.Any(g=>b.Land.Top(g.X+m.X,g.Z+m.Z)<m.Y+1)) throw new Misfit($"{m.M.Name} does not lie in the ground");
                // #618, #641. A cellar room must lie fully in the ground so the warmth of the house stays out,
                // except a farm mound cellar standing on the ground that brings its own earth or turf.
                bool moundCellar=m.M.Category is "farm" or "barn" && on=="ground" &&
                    (m.M.Parts.Any(p=>p.Role is "earth" or "turf") || m.M.Roofs.Any(r=>r.Of is "earth" or "turf"));
                if (m.M.Room=="cellar" && !moundCellar &&
                    m.M.Ground.Where(g=>!m.M.Rim.Contains(g)).Any(g=>b.Land.Top(g.X+m.X,g.Z+m.Z)<m.Ceiling-1))
                    throw new Misfit($"{m.M.Name} does not lie in the ground");
            }

            // A storey stands on the one below. It covers a module there completely, or not at all.
            var covered=new bool[b.Modules.Count];
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i];
                if (b.On[i] is "under" or "rock") continue;
                var above=b.Modules.Where(u=>u.Y==m.Ceiling+1).ToArray();
                // One over the other needs just the slab between them.
                if (b.Modules.FirstOrDefault(u=>u.Y>m.Ceiling+1 && m.M.Ground.Any(g=>!m.M.Rim.Contains(g) && u.Over(g.X+m.X,g.Z+m.Z) && !above.Any(a=>a.Over(g.X+m.X,g.Z+m.Z)))) is { } high) throw new Misfit($"{high.M.Name} is too high above {m.M.Name}");
                int over=m.M.Ground.Count(g=>above.Any(u=>u.Over(g.X+m.X,g.Z+m.Z)));
                if (b.Around.Any(a=>a.Where.Length>1 && a.Where[0]=="over" && a.Where[1]==i.ToString()))
                {
                    if (m.M.Ground.Any(g=>!m.M.Rim.Contains(g) && above.Any(u=>u.Over(g.X+m.X,g.Z+m.Z)))) throw new Misfit($"{m.M.Name} has a storey and a terrace above it");
                    if (m.M.Room=="greenhouse" || m.M.Shelter) throw new Misfit($"{m.M.Name} cannot carry a terrace");
                    covered[i]=true; continue;
                }
                // The shared wall of a module beside it may be covered. Its room may not, unless all of it is.
                covered[i]=over==m.M.Ground.Count;
                if (!covered[i] && m.M.Ground.Any(g=>!m.M.Rim.Contains(g) && above.Any(u=>u.Over(g.X+m.X,g.Z+m.Z)))) throw new Misfit($"the storey above covers only a part of {m.M.Name}");
                if (covered[i] && m.M.Room=="greenhouse") throw new Misfit($"{m.M.Name} needs the sky above it");
                if (m.M.Roofs.Length==0 && !m.M.Yard && !m.M.Covered && !covered[i]) throw new Misfit($"{m.M.Name} has no roof and nothing above it");
                // Every cell of its floor lies on the storey below or on the ground, or has a wall or a post under it.
                if (m.M.Spans) continue;
                var under=b.Modules.Where(u=>u.Ceiling+1==m.Y).ToArray(); int far=m.M.Over;
                foreach (var g in m.M.Ground)
                {
                    var (x,z)=(g.X+m.X,g.Z+m.Z);
                    if (m.Y-2-b.Land.Top(x,z)+1<=foot) continue;
                    if (!(from dx in Enumerable.Range(-far,2*far+1) from dz in Enumerable.Range(-far,2*far+1) select (x+dx,z+dz)).Any(c=>under.Any(u=>u.Over(c.Item1,c.Item2))))
                        throw new Misfit($"{m.M.Name} hangs in the air");
                }
            }

            // Walls and everything between them.
            void Set(Put p,int owner)
            {
                var role=shared.Roles[p.Role];
                foreach (var c in p.Takes(role))
                    if (b.Taken.TryGetValue(c,out var there)) throw new Misfit($"{p.Role} of {M(owner).Name} is in the place of {there.Role} at {c.X},{c.Y},{c.Z}");
                b.Parts[p.At]=p;
                foreach (var c in p.Takes(role)) { b.Taken[c]=p; b.Dug.Remove(c); b.Left.Remove(c); }
            }
            void Clear(Cell c) { if (b.Taken.TryGetValue(c,out var p)) { b.Parts.Remove(p.At); foreach (var t in p.Takes(shared.Roles[p.Role])) b.Taken.Remove(t); } }
            void Merge(Put p,int owner)
            {
                // Rock and earth stay where they are. Where there is none, stone takes their place.
                if (p.Role=="rock")
                {
                    if (b.Land.Solid(p.At) && (b.On[owner]!="rock" || b.Land.Rock(p.At)) && b.Land.Kind(p.At)!="gravel") { if (!b.Taken.ContainsKey(p.At)) b.Left.Add(p.At); return; }
                    p=p with {Role="stone"};
                }
                if (b.Taken.TryGetValue(p.At,out var there))
                {
                    if (there with {Look=""}==p with {Look=""}) return;
                    var (old,now)=(Rank(there.Role),Rank(p.Role));
                    if (Spans.Yields(b,p.At,p.Role)) return;
                    if (Spans.Yields(b,p.At,there.Role)) { Clear(p.At); Set(p,owner); return; }
                    if ((old<0 || now<0 || old==now) && Spans.Alike(b,p.At,there.Role,p.Role)) return;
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
                if (b.On[i]!="upper") foreach (var p in m.M.Below) { if (p.Role=="pit") { b.Dug.Add(m.To(p.At)); b.Pits.Add(m.To(p.At)); } else if (p.Role!="tilth") Merge(p with {At=m.To(p.At)},i); }
            }

            // Doorways.
            foreach (var j in b.Joins)
            {
                var a=M(j.A); var other=j.B<0 ? null : M(j.B);
                if (j.From.Kind=="stairs")
                {
                    var up=j.From.Side=="up" ? j.From : j.To;
                    var run=up.Cells.OrderBy(c=>up.Climb switch {"north"=>-c.Z,"south"=>c.Z,"east"=>c.X,_=>-c.X}).ToArray();
                    foreach (var c in run) if (b.Land.Solid(c)) b.Dug.Add(c);
                    b.Dug.Remove(run[^1]);
                    Set(new(run[^1],"stairs",up.Climb),j.A);
                    continue;
                }
                if (j.From.Kind is "path" or "palisade") { if (j.B<0 && (j.From.Kind!="path" || b.Land==Land.Plain)) throw new Misfit($"nobody leaves through port {j.From.Mark} of {a.Name}"); continue; }
                foreach (var c in j.From.Opens)
                {
                    if (b.Taken.TryGetValue(c,out var there) && !(Rank(there.Role) is >=0 and <6)) throw new Misfit($"{there.Role} is in the doorway between {a.Name} and {other?.Name ?? "outside"}");
                    Clear(c); b.Left.Remove(c);
                }
                if (j.B<0 && j.From.Kind is "arch" or "portal" or "walk") throw new Misfit($"nobody leaves through port {j.From.Mark} of {a.Name}");
                if (j.From.Kind is "arch" or "portal" && a.Closed!=other.Closed) throw new Misfit($"{(a.Closed ? a : other).Name} would stand open to {(a.Closed ? other : a).Name}, for an arch has no door");
                if (j.From.Kind is "arch" or "portal" or "berth") continue;
                if (j.From.Kind=="gate") { foreach (var c in j.From.Cells) Set(new(c,"gate",j.From.Side),j.A); continue; }
                bool inside=other!=null && a.Closed && other.Closed && !j.From.Shut && !j.To.Shut;
                bool both=other!=null && !a.Closed && !other.Closed;
                if (both && j.From.Kind=="door" && j.From.Cells[0].Y>0) throw new Misfit($"{a.Name} and {other.Name} lead to no room");
                if (!inside && !both) // The door belongs to the room, and opens to the other side.
                    foreach (var c in j.From.Cells) Set(new(c,"door",other!=null && (!a.Closed || other.Closed && j.To.Shut && !j.From.Shut) ? j.To.Side : j.From.Side),j.A);
            }

            // What has to be dug out: the rooms themselves, and everything above those that have a roof.
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i]; bool deep=b.On[i] is "under" or "rock" || covered[i];
                foreach (var g in m.M.Ground)
                    for (int y=m.Y;y<=(deep && !(Front(m,g) && b.Land.Top(g.X+m.X,g.Z+m.Z)<=m.Ceiling) ? m.Ceiling-1 : Math.Max(m.Ceiling-1,b.Land.Top(g.X+m.X,g.Z+m.Z)));y++)
                        if (m.To(new(g.X,y-m.Y,g.Z)) is var c && b.Land.Solid(c) && !b.Taken.ContainsKey(c) && !b.Left.Contains(c) && !Spans.Leaves(b,m,c)) b.Dug.Add(c);
            }
            var holes=b.Joins.Where(j=>j.From.Kind=="stairs").SelectMany(j=>j.From.Cells).ToHashSet();
            // Rooms in the ground have the ground above them, or a storey. Everywhere else they get a lid of stone.
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i];
                if (b.On[i] is not ("under" or "rock")) continue;
                foreach (var g in m.M.Ground)
                    if (m.To(new(g.X,m.M.High,g.Z)) is var c && !(Front(m,g) && !b.Natural(c)) && !holes.Contains(c) && !b.Taken.ContainsKey(c) && !b.Modules.Any(u=>u.Y==m.Ceiling+1 && u.Over(c.X,c.Z)) &&
                        !(b.Natural(c) && b.Land.Kind(c) is var kind && (kind=="rock" || kind=="earth" && b.On[i]=="under"))) Set(new(c,"stone"),i);
            }

            // Floors, where there is no ground: the slab of an upper storey, or boards on a foot of stone or on posts.
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i]; bool upper=b.On[i]=="upper";
                if (m.M.Spans) { Spans.Stand(b,shared,m,p=>Set(p,i)); continue; }
                var own=m.M.Below.ToDictionary(p=>(p.At.X,p.At.Z),p=>p);
                bool Under(int x,int z) => b.Modules.Any(u=>u.Ceiling+1==m.Y && u.Over(x,z));
                var rim=m.M.Rim.OrderBy(g=>g.X).ThenBy(g=>g.Z).ToArray();
                bool Post((int X,int Z) g) => (Dir.All.Count(d=>Dir.Step(new(g.X,0,g.Z),d) is var n && m.M.Rim.Contains((n.X,n.Z)))==2 && !(m.M.Rim.Contains((g.X-1,g.Z)) && m.M.Rim.Contains((g.X+1,g.Z))) && !(m.M.Rim.Contains((g.X,g.Z-1)) && m.M.Rim.Contains((g.X,g.Z+1)))) || (g.X+g.Z)%4==0;
                // A room with boards in one corner has boards everywhere. A pit or a bed for plants needs real ground.
                Cell Low((int X,int Z) g) => m.To(new(g.X,-1,g.Z));
                if (!upper && own.Where(p=>p.Value.Role=="pit").Any(p=>!b.Land.Solid(Dir.Step(Low(p.Key),"down")))) throw new Misfit($"{m.M.Name} needs earth for its pit");
                if (!upper && own.Where(p=>p.Value.Role=="soil").Any(p=>Low(p.Key) is var s && !b.Land.Solid(s) && !b.Land.Solid(Dir.Step(s,"down")))) throw new Misfit($"{m.M.Name} needs earth for its beds");
                bool boards=b.On[i]=="ground" && !m.M.Yard && m.M.Ground.Any(g=>!m.M.Rim.Contains(g) && Low(g) is var l && !b.Taken.ContainsKey(l) && !b.Natural(l) && !b.Dug.Contains(l) && !holes.Contains(l) && !Under(l.X,l.Z));
                if (boards && m.M.Floor=="earth") foreach (var g in m.M.Ground.Where(g=>!m.M.Rim.Contains(g))) if (b.Natural(Low(g)) && !holes.Contains(Low(g)) && !Hot(b,m.To(new(g.X,0,g.Z))) && !m.M.Parts.Any(p=>p.Role=="rock" && p.At==new Cell(g.X,0,g.Z))) Set(new(Low(g),"floor"),i);
                bool posts=b.Foot=="posts" && (!m.M.Yard || m.M.Below.Any(p=>p.Role=="floor"));
                foreach (var g in m.M.Ground)
                {
                    var c=m.To(new(g.X,-1,g.Z)); bool edge=m.M.Rim.Contains(g), under=Under(c.X,c.Z);
                    if (b.Land.Wet(Dir.Step(c,"down")) && b.Foot!="posts") throw new Misfit($"{m.M.Name} would dam the water. It needs posts");
                    if (!upper && own.TryGetValue(g,out var pit) && pit.Role=="pit") continue;
                    if (holes.Contains(c)) continue;
                    if (!b.Taken.ContainsKey(c) && !b.Natural(c))
                    {
                        bool ground=!under && !upper;
                        Set(upper && own.TryGetValue(g,out var special) ? special with {At=c} : !edge && Hot(b,Dir.Step(c,"up")) ? new(c,"stonefloor") : ground && m.M.Yard ? new(c,posts ? "floor" : edge ? "stone" : "turf") : ground && edge && b.Foot!="posts" ? new(c,"stone") : !edge || m.M.Over>0 ? new Put(c,"floor") :
                            b.Taken.TryGetValue(Dir.Step(c,"down"),out var low) && low.Role=="stone" ? new(c,"stone") : new(c,"wall","","band"),i);
                    }
                    // #617. Water basins above solid ground (such as a bath house on half floors) need a stone floor down to the ground.
                    if (b.Taken.TryGetValue(c,out var below) && shared.Roles[below.Role].Fill=="water")
                    {
                        if (b.Modules.FirstOrDefault(o=>o!=m && !o.M.Yard && o.Y<=c.Y && o.Ceiling>c.Y && o.Over(c.X,c.Z)) is { } overRoom)
                            throw new Misfit($"{m.M.Name} cannot place its {below.Role} over {overRoom.M.Name}");
                        for (var d=Dir.Step(c,"down");!b.Land.Solid(d);d=Dir.Step(d,"down"))
                        {
                            if (b.Taken.TryGetValue(d,out var there)) { if (shared.Roles[there.Role].Structure) break; throw new Misfit($"{m.M.Name} has no ground under its {below.Role}"); }
                            if (b.Modules.FirstOrDefault(o=>o!=m && !o.M.Yard && o.Y<=d.Y && o.Ceiling>d.Y && o.Over(d.X,d.Z)) is { } room)
                                throw new Misfit($"{m.M.Name} cannot place its {below.Role} over {room.M.Name}");
                            if (b.Land.Wet(d) && !posts) throw new Misfit($"{m.M.Name} would stand in water");
                            Set(new(d,"stone"),i);
                        }
                        continue;
                    }
                    if (under || b.Natural(c) || m.M.Over>0 && upper) continue;
                    // Down to the ground, under the walls and under a garden.
                    if (!edge && (!m.M.Yard || posts) && !(posts && g.X%4==0 && g.Z%4==0) || edge && posts && !Post(g)) continue;
                    for (var d=Dir.Step(c,"down");!b.Land.Solid(d);d=Dir.Step(d,"down"))
                    {
                        if (b.Taken.TryGetValue(d,out var there)) { if (shared.Roles[there.Role].Structure) break; throw new Misfit($"{m.M.Name} would stand on {there.Role}"); }
                        if (b.Land.Wet(d) && m.M.Yard && !posts) throw new Misfit($"{m.M.Name} would stand in water");
                        Set(new(d,posts ? "post" : edge ? "stone" : "earth"),i);
                    }
                }
            }
            Shafts(b,Set);
            if (Floored) Floors(b,(c,role,i)=>{ Clear(c); Set(new(c,role),i); });

            // Balconies and verandas. They are there before the roofs, so that no edge of a roof hangs into them.
            foreach (var a in b.Around) { var e=a.Lay(b,shared); b.Edges.Add(e); Along.Build(b,shared,e,p=>Set(p,a.At)); }

            // A hallway leads somewhere, and stairs lead to another storey.
            for (int i=0;b.Whole && i<b.Modules.Count;i++)
            {
                var m=b.Modules[i]; if (m.M.Connects=="") continue;
                var ways=b.Joins.SelectMany(j=>new[] {(At:j.A,Port:j.From),(At:j.B,Port:j.To)}).Where(w=>w.At==i && w.Port!=null).Select(w=>w.Port.Kind=="stairs" ? w.Port.Side=="up" ? 99 : -99 : w.Port.Feet[0].Y).ToList();
                if (!m.M.Closed || m.M.Parts.Any(p=>p.Role=="biggate")) ways.Add(m.Y+m.M.Level);
                if (ways.Count<2) throw new Misfit($"{m.M.Name} only connects, and leads to one place");
                if (ways.Distinct().Count()<2 && m.M.Ports.Select(p=>p.Feet[0].Y).Distinct().Count()>1) throw new Misfit($"the stairs of {m.M.Name} lead to no room");
            }

            if (b.Whole && b.Joins.All(j=>j.B!=-1) && b.Modules.All(m=>m.M.Closed || m.M.Connects=="walk") && !b.Parts.Values.Any(p=>p.Role=="biggate")) throw new Misfit("no door leads into the building");

            var ownSteps=new List<(Cell[] Feet,string Side,string Who,HashSet<Cell> Own)>();
            foreach (var j in b.Joins.Where(j=>j.B==-1 && j.From.Kind!="berth").ToArray())
            {
                var own=new HashSet<Cell>();
                Approach(b,j.From.Feet,j.From.Side,M(j.A).Name,Set,own);
                ownSteps.Add((j.From.Feet,j.From.Side,M(j.A).Name,own));
            }
            foreach (var p in b.Parts.Values.Where(p=>p.Role=="biggate").ToArray())
            {
                var feet=new[] {p.At,Dir.Step(p.At,Dir.Turn(p.Side,3))};
                var own=new HashSet<Cell>();
                Approach(b,feet,p.Side,M(0).Name,Set,own);
                ownSteps.Add((feet,p.Side,"large gate",own));
            }
            foreach (var p in b.Parts.Values.Where(p=>p.Role=="biggate"))
                foreach (var c in p.Swings(shared.Roles[p.Role])) if (b.Taken.TryGetValue(c,out var inside)) throw new Misfit($"{inside.Role} is right behind the large gate");

            // #615. Two steps before every door or large gate to the outside stay free of everything except that entrance's own steps.
            foreach (var (feet,side,who,own) in ownSteps)
                foreach (var c in feet)
                    for (int far=1;far<3 || b.Edges.Any(e=>e.Gap.Contains((Dir.Step(c,side,far-1).X,Dir.Step(c,side,far-1).Z)));far++)
                        if (b.Taken.TryGetValue(Dir.Step(c,side,far),out var before) || b.Taken.TryGetValue(Dir.Step(Dir.Step(c,side,far),"up"),out before)) if (!own.Contains(before.At)) throw new Misfit($"{before.Role} is in front of the door of {who}");

            // And somebody from outside gets there, and not only into a court between the rooms.
            if (b.Land==Land.Plain)
            {
            var plan=b.Modules.Where(m=>m.Y<=0 && m.Ceiling>0).SelectMany(m=>m.M.Ground.Select(g=>(X:g.X+m.X,Z:g.Z+m.Z))).ToHashSet();
            int more=3+b.Edges.Select(e=>e.E.Deep).DefaultIfEmpty().Max();
            var (west,north,east,south)=(plan.Min(c=>c.X)-more,plan.Min(c=>c.Z)-more,plan.Max(c=>c.X)+more,plan.Max(c=>c.Z)+more);
            var around=new HashSet<(int X,int Z)> {(west,north)}; var next=new Queue<(int X,int Z)>(around);
            while (next.TryDequeue(out var c))
                foreach (var n in new[] {(X:c.X+1,c.Z),(X:c.X-1,c.Z),(c.X,Z:c.Z+1),(c.X,Z:c.Z-1)})
                    if (n.X>=west && n.X<=east && n.Z>=north && n.Z<=south && !plan.Contains(n) && !b.Taken.ContainsKey(new(n.X,0,n.Z)) && around.Add(n)) next.Enqueue(n);
            bool ring=b.Modules.Any(m=>!m.M.Closed && m.M.Parts.Any(p=>p.Role=="biggate")); // The village lies behind its gatehouse.
            foreach (var j in b.Joins.Where(j=>j.B==-1 && !ring))
                if (Dir.Step(j.From.Cells[0],j.From.Side) is var c && c.Y==0 && !around.Contains((c.X,c.Z))) throw new Misfit($"the door of {M(j.A).Name} leads into a closed court");
            foreach (var p in b.Parts.Values.Where(p=>p.Role=="biggate" && !ring))
                foreach (var leaf in new[] {p.At,Dir.Step(p.At,Dir.Turn(p.Side,3))})
                    if (Dir.Step(leaf,p.Side) is var c && c.Y==0 && !around.Contains((c.X,c.Z))) throw new Misfit("nobody gets through the large gate");

            // Rooms beside open stairs must not close in a corner under them.
            var open=b.Modules.Where(m=>m.M.Yard && m.Y==0 && !m.M.Parts.Any(p=>p.Role=="fence" && p.At.Y==0)).ToArray();
            var feet=open.SelectMany(m=>m.M.Ground.Select(g=>(X:g.X+m.X,Z:g.Z+m.Z))).Where(c=>!b.Taken.ContainsKey(new(c.X,0,c.Z)) && !b.Taken.ContainsKey(new(c.X,1,c.Z))).ToHashSet();
            var walk=new Queue<(int X,int Z)>(around);
            while (walk.TryDequeue(out var c)) foreach (var n in new[] {(X:c.X+1,c.Z),(X:c.X-1,c.Z),(c.X,Z:c.Z+1),(c.X,Z:c.Z-1)}) if (feet.Contains(n) && around.Add(n)) walk.Enqueue(n);
            if (!ring && open.FirstOrDefault(m=>m.M.Closed==false && m.M.Category=="stairs" && m.M.Ground.Any(g=>feet.Contains((g.X+m.X,g.Z+m.Z)) && !around.Contains((g.X+m.X,g.Z+m.Z)))) is { } shut) throw new Misfit($"a corner of {shut.M.Name} is closed in");
            }
            foreach (var j in b.Joins.Where(j=>j.B==-1 && j.From.Kind!="berth"))
                if ((b.Land!=Land.Plain || j.From.Cells[0].Y!=0) && !OnFoot.Outside(b,shared,Dir.Step(j.From.Feet[0],j.From.Side))) throw new Misfit($"nobody gets to the door of {M(j.A).Name}");
            foreach (var p in b.Parts.Values.Where(p=>p.Role=="biggate" && !b.Modules.Any(m=>!m.M.Closed && m.M.Parts.Any(q=>q.Role=="biggate"))))
                foreach (var leaf in new[] {p.At,Dir.Step(p.At,Dir.Turn(p.Side,3))})
                    if ((b.Land!=Land.Plain || p.At.Y!=0) && !OnFoot.Outside(b,shared,Dir.Step(leaf,p.Side))) throw new Misfit("nobody gets through the large gate");

            // A garden bed cannot lie on the ceiling of a cellar.
            foreach (var (m,i) in b.Modules.Select((m,i)=>(m,i)).Where(m=>b.On[m.i]=="ground"))
                foreach (var p in m.M.Below) if (b.Dug.Contains(Dir.Step(m.To(p.At),"down"))) throw new Misfit($"{m.M.Name} has no ground under it");

            Roofs.Cover(b,covered,shared);
            Look.Parapet(b); Look.Pots(b);
            Chimneys(b);
            Look.Windows(b,shared);
            Look.Gables(b);
            Ledges(b);
            // A window that looks into the hill is a wall.
            foreach (var p in b.Parts.Values.Where(p=>shared.Roles[p.Role] is {Light: true,Fill: "solid"} && Dir.All.Any(d=>b.Natural(Dir.Step(p.At,d)))).ToArray()) b.Parts[p.At]=b.Taken[p.At]=new(p.At,b.On.Contains("rock") ? "stone" : "wall");
            Dress(b);
            foreach (var (what,at) in Mills.Wrong(b,shared)) throw new Misfit($"{what} at {at.X},{at.Y},{at.Z}");
        }

        // #568. A room in the rock can have a roof for where the mountain does not reach. There it stands out of the face, whatever shape
        // that has. Where the mountain covers it, no roof is built. This says whether the roof is meant for this column.
        internal static bool Front(Placed m,(int X,int Z) g) => m.M.Storey=="rock" && m.M.Roofs.Any(r=>g.X>=r.X0 && g.X<=r.X1 && g.Z>=r.Z0 && g.Z<=r.Z1);

        // Steps from a door down to the ground or up to it, straight on. Stone carries them, or they are cut into the hill. Where
        // it goes down beside them they get a low wall.
        void Approach(Building b,Cell[] door,string side,string who,Action<Put,int> set,HashSet<Cell> own)
        {
            int feet=door[0].Y;
            void Open(Cell c,int high) { for (int h=0;h<high;h++) if (Dir.Step(c,"up",h) is var a && b.Natural(a)) b.Dug.Add(a); }
            void Fill(Cell c,string role,string look="") // This block, and stone below it down to the ground.
            {
                for (var d=c;!b.Land.Solid(d);d=Dir.Step(d,"down"))
                {
                    if (b.Taken.TryGetValue(d,out var there)) { if (shared.Roles[there.Role].Structure || own.Contains(d)) return; throw new Misfit($"{there.Role} is in the way of the steps to {who}"); }
                    // #614, #616. High steps may lead over a low room, but what carries them must not stand in it.
                    if (b.Modules.FirstOrDefault(m=>!m.M.Yard && m.Y<=d.Y && m.Ceiling>d.Y && m.Over(d.X,d.Z)) is { } room)
                        throw new Misfit($"the steps to {who} would stand in {room.M.Name}");
                    set(d==c ? new(d,role,look) : new(d,"stone"),0); b.Steps.Add(d); own.Add(d);
                }
            }
            var veranda=b.Edges.Where(e=>e.Y==feet && e.E.Storey=="ground" && door.Any(d=>e.Gap.Contains((Dir.Step(d,side).X,Dir.Step(d,side).Z)))).Select(e=>e.E.Deep).DefaultIfEmpty().Max();
            var path=new List<Cell>(); // Where feet go.
            int far=veranda+1;
            if (veranda==0) { foreach (var d in door) if (Dir.Step(d,side) is var c) { Open(c,3); Fill(Dir.Step(c,"down"),"stone"); path.Add(c); } far++; }
            for (int last=far+18;;far++)
            {
                if (far>last) throw new Misfit($"the ground is too far below or above the door of {who}");
                var next=door.Select(d=>Dir.Step(d,side,far)).ToArray();
                int low=next.Min(c=>b.Land.Top(c.X,c.Z))+1, high=next.Max(c=>b.Land.Top(c.X,c.Z))+1;
                if (next.Any(c=>b.Land.Wet(c with {Y=b.Land.Top(c.X,c.Z)+1}))) throw new Misfit($"the steps to {who} would end in the water");
                if (b.Edges.FirstOrDefault(e=>e.Y<feet && next.Any(c=>e.All.Contains((c.X,c.Z)))) is { } across) throw new Misfit($"the steps to {who} would cut through {across.E.Name}");
                bool met=Math.Abs(low-feet)<=1 && Math.Abs(high-feet)<=1;
                if (next.Any(c=>b.Modules.Any(m=>m.Over(c.X,c.Z) && m.Y<=feet+1 && m.Ceiling>feet-1))) { if (met) break; throw new Misfit($"something is in the way of the steps to {who}"); }
                if (met)
                {
                    foreach (var c in next) Open(c with {Y=high},3);
                    // One step further it has to go on in the same way.
                    feet=low;
                    if (door.Select(d=>Dir.Step(d,side,far+1)).All(c=>Math.Abs(b.Land.Top(c.X,c.Z)+1-low)<=1)) break;
                    continue;
                }
                if (low<feet)
                {
                    feet--;
                    foreach (var c in next) { Open(c with {Y=feet},4); Fill(c with {Y=feet-1},"stairs",Dir.Back(side)); path.Add(c with {Y=feet}); }
                }
                else
                {
                    foreach (var c in next) { Open(c with {Y=feet},4); b.Dug.Remove(c with {Y=feet}); set(new(c with {Y=feet},"stairs",side),0); b.Steps.Add(c with {Y=feet}); own.Add(c with {Y=feet}); path.Add(c with {Y=feet+1}); Fill(c with {Y=feet-1},"stone"); }
                    feet++;
                }
            }
            foreach (var c in path) for (int h=0;h<4;h++) b.Keep.Add(Dir.Step(c,"up",h)); // No edge of a roof hangs into the steps.
            bool Free(Cell c) => !b.Taken.ContainsKey(c) && !b.Natural(c);
            foreach (var c in path)
                foreach (string d in new[] {Dir.Turn(side,1),Dir.Turn(side,3)})
                {
                    var n=Dir.Step(c,d); int down=1;
                    if (!Free(n) || !Free(Dir.Step(n,"up")) || b.Modules.Any(m=>m.Over(n.X,n.Z) && m.Y<=n.Y && m.Ceiling>n.Y)) continue;
                    while (down<9 && Free(Dir.Step(n,"down",down))) down++;
                    if (down<3) continue; // One block down is no fall.
                    Fill(Dir.Step(n,"down"),"stone"); set(new(n,"parapet"),0); b.Steps.Add(n); own.Add(n);
                }
        }

        // What has to stand before the floor is laid. Builders lay floors last, and cannot reach the ground under these any more.
        internal static bool Frame(Shared shared,string role) => shared.Roles[role].Structure || shared.Roles[role].Fill is "fence" or "gate";

        // Nobody lives on bare earth. The earth under a room goes, and boards or stones take its place, but not under the frame.
        void Floors(Building b,Action<Cell,string,int> set)
        {
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i]; if (m.M.Floor=="earth" || !m.M.Closed && m.M.Below.Any(p=>p.Role=="pit")) continue; // Nor beside a pit under the open sky.
                foreach (var g in m.M.Ground)
                    for (int y=m.Y;y<m.Ceiling;y++)
                    {
                        var (c,low)=(new Cell(g.X+m.X,y,g.Z+m.Z),new Cell(g.X+m.X,y-1,g.Z+m.Z));
                        if (b.Natural(c) || b.Taken.TryGetValue(c,out var p) && Frame(shared,p.Role) || !(b.Taken.TryGetValue(low,out var under) ? under.Role=="earth" : b.Natural(low))) continue;
                        set(low,m.M.Floor=="stone" || Hot(b,c) ? "stonefloor" : "woodfloor",i);
                    }
            }
        }
        // For whoever furnishes an empty room after this: around their fire, the boards become stones.
        internal static void Hearths(Building b,IEnumerable<Put> things)
        {
            var fires=things.Where(t=>t.Role is "firepit" or "oven" or "forge" or "bloomery").Select(t=>t.At).ToArray();
            foreach (var p in b.Parts.Values.Where(p=>p.Role=="woodfloor" && fires.Any(f=>f.Y==p.At.Y+1 && Math.Max(Math.Abs(f.X-p.At.X),Math.Abs(f.Z-p.At.Z))<2)).ToArray())
                b.Parts[p.At]=b.Taken[p.At]=p with {Role="stonefloor"};
        }
        // Whether sparks from a fire land here.
        internal static bool Hot(Building b,Cell c) => (from dx in new[] {-1,0,1} from dz in new[] {-1,0,1} select new Cell(c.X+dx,c.Y,c.Z+dz))
            .Any(n=>b.Taken.TryGetValue(n,out var f) && f.Role is "firepit" or "oven" or "forge" or "bloomery" || b.Pits.Contains(Dir.Step(n,"down")));

        // Whoever walks down the hill comes onto a roof of turf, or down the steps from a door upstairs. A low wall keeps them from falling off its front.
        static void Ledges(Building b)
        {
            bool Free(Cell c) => !b.Taken.ContainsKey(c) && !b.Natural(c);
            var roof=b.Parts.Values.Where(p=>p.Role=="turf" && p.At.Y>0 && Free(Dir.Step(p.At,"up"))).Select(p=>p.At).ToHashSet();
            if (!roof.Any(r=>Dir.All.Any(d=>Dir.Step(r,d) is var n && !roof.Contains(n) && (Math.Abs(b.Land.Top(n.X,n.Z)-r.Y)<=1 || Enumerable.Range(-1,3).Any(h=>b.Steps.Contains(n with {Y=r.Y+h})))))) return;
            foreach (var r in roof)
                if (Dir.All.Any(d=>Dir.Step(r,d) is var n && Free(Dir.Step(n,"up")) && Free(n) && Free(Dir.Step(n,"down"))))
                    b.Parts[Dir.Step(r,"up")]=b.Taken[Dir.Step(r,"up")]=new(Dir.Step(r,"up"),"parapet");
        }

        // A shaft goes up from a room to the light. Glass closes it at the top.
        void Shafts(Building b,Action<Put,int> set)
        {
            for (int i=0;i<b.Modules.Count;i++)
                foreach (var s in b.Modules[i].M.Shafts)
                {
                    var foot=b.Modules[i].To(s); int top=b.Land.Top(foot.X,foot.Z);
                    if (top-foot.Y>14) throw new Misfit($"the mountain is too high above the shaft of {b.Modules[i].M.Name}");
                    for (int y=foot.Y;y<=Math.Max(top,foot.Y);y++)
                    {
                        var c=foot with {Y=y};
                        if (b.Modules.Any(m=>m!=b.Modules[i] && m.Over(c.X,c.Z) && m.Y-1<=y && m.Ceiling>=y)) throw new Misfit($"the shaft of {b.Modules[i].M.Name} runs into another room");
                        if (b.Taken.TryGetValue(c,out var lid)) { b.Taken.Remove(c); b.Parts.Remove(lid.At); }
                        if (y>=top) set(new(c,"glass"),i);
                        else { b.Left.Remove(c); b.Dug.Add(c); }
                    }
                    // #585. On a steep face it stands out of the rock on one side before it has reached its top. There it gets a wall.
                    for (int y=foot.Y;y<top;y++)
                        foreach (string d in Dir.All)
                            if (Dir.Step(foot with {Y=y},d) is var n && !b.Natural(n) && !b.Taken.ContainsKey(n) && !b.Modules.Any(m=>m.Over(n.X,n.Z) && m.Y<=y && m.Ceiling>y)) set(new(n,"stone"),i);
                }
        }

        // A chimney goes up through everything above it until it stands out of the roof.
        void Chimneys(Building b)
        {
            foreach (var (x,z) in b.Parts.Values.Where(p=>p.Role=="chimney").Select(p=>(p.At.X,p.At.Z)).Distinct().ToArray())
            {
                int foot=b.Parts.Values.Where(p=>p.Role=="chimney" && p.At.X==x && p.At.Z==z).Max(p=>p.At.Y);
                int top=b.Tops.Where(t=>t.Key.X==x && t.Key.Z==z).Select(t=>t.Value).DefaultIfEmpty(Math.Max(foot,b.Land.Top(x,z))).Max();
                if (b.Land.Top(x,z) is var peak && peak>top && b.Natural(new(x,peak,z))) top=peak; // The mountain is higher than the roof there.
                if (top-foot>16) throw new Misfit("the mountain is too high above a chimney");
                bool ridge=b.Taken.TryGetValue(new(x,top,z),out var r) && r.Role is "ridge" or "tip";
                for (int y=foot+1;y<=top+(ridge ? 1 : 2)+(b.Look?.Chimney ?? 0);y++)
                {
                    var c=new Cell(x,y,z);
                    if (b.Taken.TryGetValue(c,out var there))
                    {
                        if (there.Role is not ("wall" or "window" or "stone" or "glass" or "roof" or "ridge" or "valley" or "hip" or "tip" or "deck" or "floor" or "woodfloor" or "stonefloor" or "flatroof" or "coping" or "turf" or "earth")) throw new Misfit($"the chimney runs into {there.Role} at {x},{y},{z}");
                        b.Parts.Remove(there.At); b.Taken.Remove(c);
                    }
                    b.Dug.Remove(c); b.Left.Remove(c);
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
            foreach (var p in b.Parts.Values.Where(p=>p.Role=="wall" && p.Look=="").ToArray())
            {
                var (x,y,z)=(p.At.X,p.At.Y,p.At.Z);
                string look="", side="";
                if (plan.TryGetValue(y,out var here))
                {
                    bool In(int dx,int dz) => here.Contains((x+dx,z+dz));
                    // Outside corners have two open sides that meet. Inside corners miss only the cell between them.
                    bool corner=new[] {(1,1),(1,-1),(-1,1),(-1,-1)}.Any(d=>!In(d.Item1,0) && !In(0,d.Item2) || In(d.Item1,0) && In(0,d.Item2) && !In(d.Item1,d.Item2));
                    int low=b.Modules.Select((m,i)=>(m,i)).Where(m=>!m.m.M.Yard && (b.On[m.i] is not ("under" or "rock") || Front(m.m,(x-m.m.X,z-m.m.Z))) && m.m.Over(x,z)).Select(m=>m.m.Y+m.m.M.Level).DefaultIfEmpty(y+1).Min();
                    look=y<low || b.Land.Solid(p.At) ? "cellar" : corner ? "corner" : y==low ? "base" : y>=low+4 ? "upper" : "";
                    if (look is "" or "upper") look=Look.Wall(b,p.At,In,look);
                    side=Look.Lies(b,p.At,In,look,corner);
                }
                if (look!="" || side!="") b.Parts[p.At]=b.Taken[p.At]=p with {Look=look,Side=side};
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
            internal int H0=-1,H1=-1; // Where that end slopes too, how high it starts to: 0 for a hip, more for half a hip. -1 for a gable.
            internal bool Cross; // A gable over a part of a long wall.
            internal List<int> Owners=new();
            internal int Wide => U1-U0+1;
            internal int Peak => Eave+(Wide+2-1)/2;
            internal (int U,int V) At(int x,int z) => North ? (x,z) : (z,x);
            internal string Low => North ? "east" : "south"; // On the lower half of U the roof rises to this side.
        }

        // What a look does to the roofs: ridges the other way, ends that slope, and gables over a part of a long wall. It only
        // takes what goes here, so a house that stands without a look stands with it.
        static void Shape(Building b,List<Line> lines)
        {
            var look=b.Look; int turn=look.Number;
            // Nothing else within two blocks of this piece of a wall, from its lower half up.
            bool Free(Line l,bool end,int at,int way,int from,int to) => Enumerable.Range(from-1,to-from+3).All(w=>Enumerable.Range(1,2).All(k=>
            {
                var (u,v)=end ? (w,at+way*k) : (at+way*k,w); var (x,z)=l.North ? (u,v) : (v,u);
                return !b.Modules.Any(m=>m.Over(x,z) && m.Ceiling>=l.Eave-1) && !b.Edges.Any(e=>e.Y>=l.Eave-3 && e.All.Contains((x,z)));
            }));
            // The whole piece is an outer wall of rooms that lie under this roof.
            bool Wall(Line l,bool end,int at,int from,int to) => Enumerable.Range(from,to-from+1).All(w=>
            {
                var (u,v)=end ? (w,at) : (at,w); var (x,z)=l.North ? (u,v) : (v,u);
                return l.Owners.Any(o=>b.Modules[o].Rim(x,z) && b.Modules[o].Ceiling-1==l.Eave) && !b.Modules.Any(m=>m.Over(x,z) && m.Ceiling>=l.Eave-1 && !l.Owners.Any(o=>b.Modules[o]==m)) && b.Taken.ContainsKey(new(x,l.Eave,z));
            });
            bool Low(Line l) => l.Owners.All(o=>!b.Modules[o].M.Loft && b.Modules[o].M.Closed); // Nobody lives between its slopes.
            if (look.Across && b.People is 0 or >4) // The ridge of a small home stays as it is, so that the home can get another room. (#311)
                foreach (var l in lines.Where(l=>l.Owners.Count==1 && Low(l) && (l.V1-l.V0)%2==0 && l.V1-l.V0 is >3 and <11 && !lines.Any(h=>h!=l && h.Eave==l.Eave)).ToArray())
                    if (Free(l,true,l.V0,-1,l.U0,l.U1) && Free(l,true,l.V1,1,l.U0,l.U1) && Free(l,false,l.U0,-1,l.V0,l.V1) && Free(l,false,l.U1,1,l.V0,l.V1))
                        (l.North,l.Ridge,l.U0,l.U1,l.V0,l.V1)=(!l.North,l.North ? "east" : "north",l.V0,l.V1,l.U0,l.U1);
            var main=lines.ToArray();
            if (look.Ends!="gable")
                foreach (var l in main.Where(l=>Low(l) && l.Wide>4 && l.V1-l.V0>=(look.Ends=="hip" ? l.Wide-1 : 4)))
                {
                    int from=look.Ends=="hip" ? 0 : l.Wide/4+(l.Wide>9 ? 1 : 0);
                    if (Free(l,true,l.V0,-1,l.U0,l.U1) && Wall(l,true,l.V0,l.U0,l.U1)) l.H0=from;
                    if (Free(l,true,l.V1,1,l.U0,l.U1) && Wall(l,true,l.V1,l.U0,l.U1)) l.H1=from;
                }
            int left=look.Cross;
            foreach (var l in main.Where(Low).OrderByDescending(l=>(l.V1-l.V0)*100+l.Wide))
                foreach (bool first in turn%2==0 ? new[] {true,false} : new[] {false,true})
                {
                    if (left==0) break;
                    int at=first ? l.U0 : l.U1, way=first ? -1 : 1;
                    var doors=b.Joins.Where(j=>j.B<0 && l.Owners.Contains(j.A)).Select(j=>l.At(j.From.Cells[0].X,j.From.Cells[0].Z)).Where(p=>p.U==at).Select(p=>p.V).ToArray();
                    foreach (int wide in new[] {7,5,3}.Where(w=>w<=l.Wide-(l.Wide>7 ? 2 : 0) && w>=l.Wide/2-1).OrderBy(w=>(w/2+turn)%3))
                    {
                        int near=l.V0+1+Math.Max(0,1-l.H0)*(l.H0>=0 ? 2 : 0), far=l.V1-1-Math.Max(0,1-l.H1)*(l.H1>=0 ? 2 : 0);
                        var places=Enumerable.Range(near,Math.Max(0,far-near-wide+2)).Where(v=>Wall(l,false,at,v,v+wide-1) && Free(l,false,at,way,v,v+wide-1) &&
                            !lines.Any(h=>h.North!=l.North && h.Eave==l.Eave && (h.V0==at || h.V1==at) && h.U1>=v-2 && h.U0<=v+wide+1)).ToArray();
                        if (places.Length==0) continue;
                        int middle=(l.V0+l.V1-wide+1)/2;
                        int start=places.Where(v=>doors.Contains(v+wide/2)).Concat(turn%3==0 ? Array.Empty<int>() : places.Where(v=>v==middle)).Append(places[turn/7%places.Length]).First();
                        lines.Add(new() {Kind="gable",Ridge=l.North ? "east" : "north",North=!l.North,Eave=l.Eave,U0=start,U1=start+wide-1,V0=at,V1=at,Cross=true,
                            Owners=l.Owners.Where(o=>Enumerable.Range(start,wide).Any(v=>l.North ? b.Modules[o].Over(at,v) : b.Modules[o].Over(v,at))).ToList()});
                        left--; break;
                    }
                }
        }

        static int Rise(Shape s,int x,int z) => s.Ridge switch { "north"=>s.Z1+1-z, "south"=>z-s.Z0+1, "east"=>x-s.X0+1, _=>s.X1+1-x };

        internal static void Cover(Building b,bool[] covered,Shared shared)
        {
            int hang=b.Style.Overhang;
            var lines=new List<Line>(); var others=new List<(int Owner,Shape S,int Eave)>();
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i];
                if (covered[i] || m.M.Yard || b.On[i]=="under") continue;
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
            if (b.Look!=null) Shape(b,lines);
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
                foreach (var f in edges.Where(f=>!f.After && f.North==e.North && f.Eave==e.Eave && f.At==e.At && f.Owner!=e.Owner && f.From<e.To && e.From<f.To))
                    throw new Misfit($"the roofs of {b.Modules[e.Owner].M.Name} and {b.Modules[f.Owner].M.Name} meet in a gutter");

            foreach (var l in lines)
                foreach (var h in lines.Where(h=>h!=l && h.North==l.North && h.Eave==l.Eave && h.V0==l.V1 && h.U0<l.U1 && l.U0<h.U1))
                    if (h.U0+h.U1!=l.U0+l.U1) throw new Misfit($"the roofs of {b.Modules[l.Owners[0]].M.Name} and {b.Modules[h.Owners[0]].M.Name} are not in one line");

            foreach (var l in lines)
                for (int u=l.U0;u<=l.U1;u++)
                {
                    if (!l.W0 && l.H0!=0) b.Fronts.Add(l.North ? (u,l.V0) : (l.V0,u));
                    if (!l.W1 && l.H1!=0) b.Fronts.Add(l.North ? (u,l.V1) : (l.V1,u));
                }

            // How high each roof is over each column, and which way it looks there.
            var faces=new Dictionary<(int Group,int X,int Z),List<(int H,string Side,string Kind,int Wide)>>();
            var beside=new Dictionary<(int,int),bool>(); // Over a cut corner the roof is cut too.
            bool Beside(int x,int z)
            {
                if (!beside.TryGetValue((x,z),out bool yes)) beside[(x,z)]=yes=b.Modules.Where((m,i)=>m.M.Storey!="under" && !m.M.Yard && b.On[i]!="under" && (b.On[i]!="rock" || m.M.Roofs.Length>0))
                    .Any(m=>(from dx in new[] {0,-1,1} from dz in new[] {0,-1,1} select m.Over(x+dx,z+dz)).Any(o=>o));
                return yes;
            }
            void Face(int group,int x,int z,int h,string side,string kind,int wide)
            {
                if (!Beside(x,z)) return;
                if (!faces.TryGetValue((group,x,z),out var l)) faces[(group,x,z)]=l=new();
                l.Add((h,side,kind,wide));
            }
            foreach (var l in lines)
                for (int u=l.U0-1;u<=l.U1+1;u++)
                    for (int v=l.E0;v<=l.E1;v++)
                    {
                        if (hang==0 && (u<l.U0 || u>l.U1)) continue;
                        int d=Math.Min(u-(l.U0-1),l.U1+1-u);
                        int e0=l.H0<0 ? 99 : v-l.V0+1+l.H0, e1=l.H1<0 ? 99 : l.V1+1-v+l.H1, e=Math.Min(e0,e1);
                        bool ridge=l.Wide%2==1 && u*2==l.U0+l.U1;
                        var (x,z)=l.North ? (u,v) : (v,u);
                        // What hangs over never covers another room.
                        bool over=u<l.U0 || u>l.U1 || v<l.V0 && !l.W0 || v>l.V1 && !l.W1;
                        if (over && b.Modules.Any(m=>m.M.Yard && m.Over(x,z) && m.M.Parts.Any(p=>p.Role=="stairs"))) continue; // Nor stairs in the open.
                        if (over && b.Modules.Any(m=>!m.M.Yard && m.Over(x,z) && !l.Owners.Any(o=>b.Modules[o].Over(x,z)) && l.Eave+d>=m.Y-1 &&
                            (l.Eave==m.Ceiling-1 || l.Eave+d<m.Ceiling+(m.M.Roofs.Length>0 ? m.M.Roofs.Max(r=>r.Width)/2+1 : 0)))) continue;
                        // An end that slopes too. Where both slopes are as high as each other they meet in an edge.
                        string end=e0<=e1 ? l.North ? "south" : "east" : l.North ? "north" : "west", across=u*2<l.U0+l.U1 ? l.Low : Dir.Back(l.Low);
                        if (e<d) { Face(l.Eave,x,z,l.Eave+e,end,"roof",l.Wide); continue; }
                        if (e==d && !ridge) { Face(l.Eave,x,z,l.Eave+e,Corner(across,end),"hip",l.Wide); continue; }
                        if (e==d && e0==e1) { Face(l.Eave,x,z,l.Eave+e,"","tip",l.Wide); continue; }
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
                        if (s.Kind=="flat") { Face(group,x,z,eave+1,"",s.Of=="" ? "flatroof" : s.Of,0); continue; }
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
            // #612. Balcony posts are already placed before roofs; keep a gable cell closed where a post stands as near as the balcony is deep.
            bool BehindPost(Cell at) => b.Edges.Any(e=>e.Over==null && at.Y<=e.Y+1 && at.Y>=e.Y-9 && Dir.All.Any(d=>
            {
                for (int k=1;k<=e.E.Deep;k++)
                {
                    var n=Dir.Step(at,d,k);
                    if (e.Posts.Contains((n.X,n.Z)) && b.Taken.TryGetValue(n,out var post) && (post.Role is "post" or "stone" || post.Role==e.E.Post)) return true;
                    if (b.Taken.TryGetValue(n,out var block) && !shared.Roles[block.Role].In.Open) break;
                }
                return false;
            }));
            for (int i=0;i<b.Modules.Count;i++)
            {
                var m=b.Modules[i];
                if (Groups(i).Length==0) continue;
                // A shed with a room in it: the wall between them ends the room, so it goes up to the roof too.
                bool Between((int X,int Z) g) => !m.M.Closed && !m.M.Rim.Contains(g) && b.Taken.TryGetValue(new(g.X+m.X,m.Ceiling-1,g.Z+m.Z),out var p) && p.Role is "wall" or "stone" or "window" or "glass";
                foreach (var (x,z) in m.M.Rim.Concat(m.M.Ground.Where(Between)).Select(c=>(c.X+m.X,c.Z+m.Z)))
                {
                    var top=new Cell(x,m.Ceiling-1,z);
                    // A shed has boards only under the ends of its roof. They also carry it.
                    if (!m.M.Closed && !b.Taken.ContainsKey(top) && b.Tops.TryGetValue((i,x,z),out int peak) && lines.Any(l=>l.Owners.Contains(i) && (l.North ? z==l.V0 || z==l.V1 : x==l.V0 || x==l.V1)))
                        for (int y=m.Ceiling;y<peak;y++) if (!b.Taken.ContainsKey(new(x,y,z)) && !b.Natural(new(x,y,z))) b.Parts[new(x,y,z)]=b.Taken[new(x,y,z)]=new(new(x,y,z),"wall","","gable");
                    if (!b.Tops.TryGetValue((i,x,z),out int h)) continue;
                    bool rock=b.On[i]=="rock" && b.Natural(top); // The wall is the mountain, and may end below the roof.
                    // A low room that joins a higher one: its doorway reaches up to its ceiling, and the wall of the other goes on above that.
                    bool way=!rock && m.M.Closed && !b.Taken.ContainsKey(top) && b.Taken.TryGetValue(Dir.Step(top,"up"),out var other) && other.Role is "wall" or "stone" or "window" or "glass" or "post";
                    if (!rock && !way && (!b.Taken.TryGetValue(top,out var under) || under.Role is not ("wall" or "window" or "stone" or "glass" or "post" or "door"))) continue;
                    string role=rock ? "stone" : way ? "wall" : b.Taken[top].Role is "window" or "door" ? "wall" : b.Taken[top].Role;
                    for (int y=m.Ceiling;y<h;y++)
                    {
                        var c=new Cell(x,y,z);
                        // A wide gable to the outside gets a window under the roof.
                        bool light=role=="wall" && y==m.Ceiling+1 && lines.FirstOrDefault(l=>l.Owners.Contains(i)) is { Wide: >6 } l && h==l.Peak && (l.North ? z==l.V0 && !l.W0 || z==l.V1 && !l.W1 : x==l.V0 && !l.W0 || x==l.V1 && !l.W1) &&
                            b.Modules.Count(n=>n.Over(x,z) && n.Ceiling>=m.Y)==1;
                        if (b.Look!=null) light=role=="wall" && b.Modules.Count(n=>n.Over(x,z) && n.Ceiling>=m.Y)==1 && lines.Any(l=>l.Owners.Contains(i) && l.At(x,z) is var at && (at.V==l.V0 && !l.W0 || at.V==l.V1 && !l.W1) && Look.Light(b,at.U*2-l.U0-l.U1,y-m.Ceiling,h-y,l.Wide));
                        if (light && BehindPost(c)) light=false;
                        if (!b.Taken.ContainsKey(c) && !b.Natural(c)) b.Parts[c]=b.Taken[c]=new(c,light ? "window" : role,"","gable");
                    }
                }
            }

            // Where two roofs lie on the same wall at the same height but look to different sides, a small gap would stay open
            // between them. The wall itself fills it.
            for (int i=0;i<b.Modules.Count;i++)
                foreach (int g in Groups(i))
                    foreach (var (x,z) in b.Modules[i].M.Rim.Select(c=>(c.X+b.Modules[i].X,c.Z+b.Modules[i].Z)))
                        for (int k=0;k<i;k++)
                            if (b.Modules[k].Rim(x,z) && surface.TryGetValue((g,x,z),out var s) && Groups(k).Any(o=>o!=g && surface.TryGetValue((o,x,z),out var t) && t.H==s.H && (t.Side!=s.Side || t.Role!=s.Role)) &&
                                b.Taken.TryGetValue(new(x,s.H-1,z),out var under) && under.Role is "wall" or "window" or "stone" or "glass" or "post" && !b.Taken.ContainsKey(new(x,s.H,z)))
                                b.Parts[new(x,s.H,z)]=b.Taken[new(x,s.H,z)]=new(new(x,s.H,z),under.Role=="window" ? "wall" : under.Role,"","gable");

            // Two roofs of one height can touch in a corner of their walls. Both come down there, so the wall goes up between them.
            foreach (var ((g,x,z),l) in faces)
                if (l.Where(f=>f.Kind=="roof" && f.H==l.Max(h=>h.H)).ToArray() is var low && low.Any(f=>low.Any(o=>o.Side==Dir.Back(f.Side))) && surface[(g,x,z)].H is var y && b.Modules.Any(m=>m.Rim(x,z) && m.Ceiling==y) &&
                    b.Taken.TryGetValue(new(x,y-1,z),out var under) && under.Role is "wall" or "window" or "stone" or "glass" or "post" && !b.Taken.ContainsKey(new(x,y,z)))
                    b.Parts[new(x,y,z)]=b.Taken[new(x,y,z)]=new(new(x,y,z),under.Role=="window" ? "wall" : under.Role,"","gable");

            // A lean-to stays below the roof or the storey that it leans on. One with a high wall of its own does not lean on anything.
            foreach (var (o,s,eave) in others.Where(o=>o.S.Kind=="lean-to" && b.Modules[o.Owner] is var l && l.M.Ports.Any(p=>p.Must && l.Port(p).Side==o.S.Ridge)))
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
                if (b.Taken.ContainsKey(c) || b.Natural(c)) continue;
                b.Dug.Remove(c);
                if (!Mine(g,x,z))
                {
                    var own=g>-100 ? lines.Where(l=>l.Eave==g).SelectMany(l=>l.Owners).ToHashSet() : new HashSet<int> {owner[g]};
                    if (Enumerable.Range(0,b.Modules.Count).Any(m=>!own.Contains(m) && Inside(b,m,x,s.H,z))) continue;
                    if (b.Keep.Contains(c)) continue;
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
        internal static string Corner(string a,string b) => Dir.Turn(a,1)==b ? a : b;
        static bool Inside(Building b,int m,int x,int y,int z)
        {
            var p=b.Modules[m];
            return p.Over(x,z) && !p.M.Yard && y>=p.Y-1 && y<=(b.Tops.TryGetValue((m,x,z),out int top) ? top : p.Ceiling-1);
        }
    }
}
