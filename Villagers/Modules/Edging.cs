using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VillageSample.Library
{
    // What goes along the outside of a house: a balcony, a gallery, a veranda, or a terrace on a flat roof. A module of this kind
    // says how deep it is and what it is made of. The pieces for a straight wall, for an outer or an inner corner and for an
    // end follow from the house, so it fits around every shape.
    internal sealed class Edging
    {
        internal string Name,Title,Category,Good,Storey,Floor,Rail,Post,Roof,Under;
        internal string[] Styles,Things;
        internal int Deep,Every; // Deep counts the railing. Every: how far apart posts and beams can be.

        internal static bool Is(string json) => JsonDocument.Parse(json).RootElement.TryGetProperty("edging",out _);
        internal static Edging Read(string name,string category,string json,Shared shared)
        {
            var file=JsonDocument.Parse(json).RootElement;
            void Fair(bool ok,string what) { if (!ok) throw new FormatException($"The module {name} {what}."); }
            var own=file.GetProperty("edging");
            string T(JsonElement e,string key,string other="") => e.TryGetProperty(key,out var v) ? v.GetString() : other;
            string[] W(JsonElement e,string key) => e.TryGetProperty(key,out var v) ? v.EnumerateArray().Select(s=>s.GetString()).ToArray() : Array.Empty<string>();
            Fair(T(file,"name")==name,"has another name than its file");
            Fair(T(file,"category")==category,"lies in the folder of another category");
            foreach (string key in new[] {"title","good"}) Fair(T(file,key).Trim()!="",$"does not say its {key}");
            var m=new Edging {Name=name,Category=category,Title=T(file,"title"),Good=T(file,"good"),Styles=W(file,"styles"),Storey=T(file,"storey"),Deep=own.GetProperty("deep").GetInt32(),
                Every=own.TryGetProperty("every",out var n) ? n.GetInt32() : 4,Floor=T(own,"floor"),Rail=T(own,"rail"),Post=T(own,"post","post"),Roof=T(own,"roof"),Under=T(own,"under"),Things=W(own,"things")};
            Fair(m.Styles.Length>0,"does not say which styles it suits");
            Fair(m.Storey is "ground" or "upper","does not say on which storey it can be");
            Fair(m.Deep is >1 and <6,"has no room to walk");
            Fair(m.Under is "" or "beams" or "posts","is held up by something unknown");
            foreach (string role in new[] {m.Floor,m.Rail,m.Post,m.Roof}.Concat(m.Things).Where(r=>r!="")) Fair(shared.Roles.ContainsKey(role),$"uses the unknown part {role}");
            Fair(m.Storey=="ground" || m.Floor!="" && m.Rail!="","has an upper floor without boards or without a railing");
            return m;
        }
    }

    // One of them at its place. Walk is where people go, and Rail its outermost cells.
    internal sealed class Edge
    {
        internal Edging E; internal int Y; internal bool Ring; // Ring: it goes all the way around.
        internal HashSet<(int X,int Z)> All=new(),Walk=new(),Rail=new(),Posts=new(),Gap=new();
        internal Dictionary<(int X,int Z),(string[] Sides,bool Corner)> Faces=new(); // Which walls the outermost cells look away from.
        internal Dictionary<(int X,int Z),string> Looks=new(); // The side to which the roof over a cell slopes down.
        internal string Over; // The module whose roof it is.
    }

    // What a recipe asks for: "gallery b.3 all", "balcony b.3 5", "gallery b.3+b.4 south east", "veranda a south", "terrace b.2 over c".
    internal sealed record Along(Edging E,int At,(int Module,char Port)[] Doors,string[] Where,int Turn)
    {
        internal static readonly (string Side,int X,int Z)[] Steps={("north",0,-1),("east",1,0),("south",0,1),("west",-1,0)};

        static HashSet<(int X,int Z)> Plan(Building b,int y) => b.Modules.Where(m=>m.Y==y && !m.M.Yard).SelectMany(m=>m.M.Ground.Select(g=>(g.X+m.X,g.Z+m.Z))).ToHashSet();

        // Whether something else is where the balcony would be.
        static string Blocked(Building b,int y,int x,int z)
        {
            foreach (var m in b.Modules.Where(m=>m.Over(x,z)))
                if (m.M.Yard ? m.Y==y || b.Taken.Any(t=>t.Key.X==x && t.Key.Z==z && t.Key.Y>=y-2 && t.Key.Y<y+3) : m.Y<=y+3 && m.Ceiling>=y-1) return m.M.Name;
            if (y>0 && b.Land.Solid(new(x,y-1,z))) return "the hill";
            return null;
        }

        internal Edge Lay(Building b,Shared shared)
        {
            int y=b.Modules[At].Y, d=E.Deep;
            var house=Plan(b,y);
            var edge=new Edge {E=E,Y=y};
            // Which wall every cell belongs to. Outer corners belong to two walls.
            var walls=new Dictionary<(int X,int Z),(string[] Sides,bool Corner)>();
            foreach (var c in house)
                for (int dx=-d;dx<=d;dx++)
                    for (int dz=-d;dz<=d;dz++)
                        if (!house.Contains((c.X+dx,c.Z+dz))) walls.TryAdd((c.X+dx,c.Z+dz),default);
            foreach (var c in walls.Keys.ToArray())
            {
                var straight=Steps.Where(s=>Enumerable.Range(1,d).Any(k=>house.Contains((c.X-s.X*k,c.Z-s.Z*k)))).Select(s=>s.Side).ToArray();
                if (straight.Length>0) { walls[c]=(straight,false); continue; }
                var near=(from sx in new[] {-1,1} from sz in new[] {-1,1} from i in Enumerable.Range(1,d) from k in Enumerable.Range(1,d) where house.Contains((c.X-sx*i,c.Z-sz*k)) orderby Math.Max(i,k),i+k select (sx,sz)).First();
                walls[c]=(new[] {near.sx<0 ? "west" : "east",near.sz<0 ? "north" : "south"},true);
            }
            var fronts=Doors.SelectMany(p=>b.Modules[p.Module].Port(b.Modules[p.Module].M[p.Port]) is var q ? q.Cells.Select(c=>(Cell:c,q.Side)) : null).ToArray();
            string first=Where.Length==0 ? "all" : Where[0];
            bool strict=false;
            if (first=="over")
            {
                var under=b.Modules[int.Parse(Where[1])];
                if (under.Ceiling!=y-1 || under.M.Yard) throw new Misfit($"{E.Name} cannot lie on the roof of {under.M.Name}");
                edge.Over=under.M.Name;
                edge.All=under.M.Ground.Select(g=>(g.X+under.X,g.Z+under.Z)).Where(c=>!house.Contains(c)).ToHashSet();
            }
            else if (int.TryParse(first,out int wide))
            {
                var (cell,side)=fronts[0]; var out1=Steps.First(s=>s.Side==side); var along=Steps.First(s=>s.Side==Dir.Turn(side,1));
                for (int u=-(wide/2);u<=(wide-1)/2;u++)
                    for (int k=1;k<=d;k++)
                        if (house.Contains((cell.X+along.X*u,cell.Z+along.Z*u))) edge.All.Add((cell.X+along.X*u+out1.X*k,cell.Z+along.Z*u+out1.Z*k));
            }
            else
            {
                strict=first=="all";
                var sides=Where.Select(s=>Dir.Turn(s,Turn)).ToHashSet();
                foreach (var (c,(at,corner)) in walls) if (strict || (corner ? at.All(sides.Contains) : at.Any(sides.Contains))) edge.All.Add(c);
            }
            foreach (var c in edge.All.ToArray())
                if (house.Contains(c) || edge.Over==null && Blocked(b,y,c.X,c.Z) is { } what && (strict ? throw new Misfit($"{what} is in the way of {E.Name}") : true)) edge.All.Remove(c);
            edge.Ring=strict;

            // From the doors on. What nobody gets to is left out.
            foreach (var j in b.Joins.Where(j=>j.B==-1 && j.From.Cells[0].Y==y)) fronts=fronts.Concat(j.From.Cells.Select(c=>(c,j.From.Side))).Distinct().ToArray();
            var starts=fronts.Select(f=>Dir.Step(f.Cell,f.Side)).Select(c=>(c.X,c.Z)).Where(edge.All.Contains).ToArray();
            if (starts.Length==0) throw new Misfit($"no door leads to {E.Name}");
            if (E.Storey=="ground") foreach (var f in fronts) for (int k=1;k<=d;k++) if (Dir.Step(f.Cell,f.Side,k) is var g && edge.All.Contains((g.X,g.Z))) edge.Gap.Add((g.X,g.Z));
            bool Outer((int X,int Z) c) => (from dx in new[] {-1,0,1} from dz in new[] {-1,0,1} select (c.X+dx,c.Z+dz)).Any(n=>!edge.All.Contains(n) && !house.Contains(n));
            while (true)
            {
                edge.Rail=edge.All.Where(Outer).ToHashSet();
                var walk=edge.All.Where(c=>!edge.Rail.Contains(c)).ToHashSet();
                var seen=starts.Where(walk.Contains).ToHashSet(); var next=new Queue<(int X,int Z)>(seen);
                while (next.TryDequeue(out var c)) foreach (var s in Steps) if (walk.Contains((c.X+s.X,c.Z+s.Z)) && seen.Add((c.X+s.X,c.Z+s.Z))) next.Enqueue((c.X+s.X,c.Z+s.Z));
                var kept=edge.All.Where(c=>(from dx in new[] {-1,0,1} from dz in new[] {-1,0,1} select (c.X+dx,c.Z+dz)).Any(seen.Contains)).ToHashSet();
                edge.Walk=seen;
                if (kept.Count==edge.All.Count) break;
                if (strict) throw new Misfit($"{E.Name} does not go all the way around");
                edge.All=kept;
            }
            if (edge.Walk.Count<3) throw new Misfit($"there is no room for {E.Name}");
            foreach (var p in Doors)
                if (!b.Modules[p.Module].Port(b.Modules[p.Module].M[p.Port]) .Cells.Select(c=>Dir.Step(c,b.Modules[p.Module].M[p.Port].Side)).All(c=>edge.Walk.Contains((c.X,c.Z)))) throw new Misfit($"port {p.Port} of {b.Modules[p.Module].M.Name} does not lead to {E.Name}");
            edge.Gap.RemoveWhere(c=>!edge.All.Contains(c));
            foreach (var c in edge.All)
                if (walls.TryGetValue(c,out var w))
                {
                    edge.Looks[c]=w.Corner ? w.Sides[0] : Steps.Where(s=>w.Sides.Contains(s.Side)).OrderBy(s=>Enumerable.Range(1,d).First(k=>house.Contains((c.X-s.X*k,c.Z-s.Z*k)))).First().Side;
                    var far=w.Corner ? w.Sides : Steps.Where(s=>house.Contains((c.X-s.X*d,c.Z-s.Z*d)) && Enumerable.Range(1,d-1).All(k=>!house.Contains((c.X-s.X*k,c.Z-s.Z*k)))).Select(s=>s.Side).ToArray();
                    if (w.Corner && !Steps.Any(s=>w.Sides.Contains(s.Side) && !edge.All.Contains((c.X+s.X,c.Z+s.Z)) && !house.Contains((c.X+s.X,c.Z+s.Z)))) continue;
                    if (far.Length==0 || !w.Corner && w.Sides.Length>far.Length) continue; // Nearer to one of its walls than to the edge.
                    edge.Faces[c]=(far.Take(2).ToArray(),w.Corner);
                }
            Post(b,shared,edge,house);
            return edge;
        }

        // Posts stand at the corners and not too far apart between them, but not before a window or a door.
        void Post(Building b,Shared shared,Edge edge,HashSet<(int X,int Z)> house)
        {
            var busy=edge.Gap.ToHashSet();
            foreach (var (c,p) in b.Taken)
                if (c.Y<edge.Y+2 && (shared.Roles[p.Role].Light || shared.Roles[p.Role].Fill is "door"))
                    foreach (var s in Steps)
                        for (int k=1;k<=E.Deep+2 && !b.Modules.Any(m=>!m.M.Yard && m.Y<=c.Y && m.Ceiling>c.Y && m.Over(c.X+s.X*k,c.Z+s.Z*k));k++) busy.Add((c.X+s.X*k,c.Z+s.Z*k));
            bool Open((int X,int Z) c) => !edge.All.Contains(c) && !house.Contains(c);
            var ends=edge.Rail.Where(c=>Steps.Any(s=>Open((c.X+s.X,c.Z+s.Z)) && Dir.Turn(s.Side,1) is var t && Steps.First(q=>q.Side==t) is var u && Open((c.X+u.X,c.Z+u.Z)))).ToHashSet();
            edge.Posts=ends.Where(c=>!busy.Contains(c)).ToHashSet();
            foreach (var s in Steps)
            {
                var line=edge.Rail.Where(c=>Open((c.X+s.X,c.Z+s.Z))).ToHashSet();
                foreach (var row in line.GroupBy(c=>s.X!=0 ? c.X : c.Z))
                {
                    int U((int X,int Z) c) => s.X!=0 ? c.Z : c.X;
                    (int,int) C(int u) => s.X!=0 ? (row.Key,u) : (u,row.Key);
                    var us=row.Select(U).OrderBy(u=>u).ToArray();
                    for (int i=0;i<us.Length;)
                    {
                        int k=i; while (k+1<us.Length && us[k+1]==us[k]+1) k++;
                        int last=us[i]; int end=us[k];
                        while (end-last>E.Every)
                        {
                            // Even gaps look best: as far as it can go, and a little less when there is only a short rest.
                            int far=end-last<2*E.Every ? last+(end-last+1)/2 : last+E.Every;
                            int at=Enumerable.Range(0,2*E.Every).SelectMany(q=>new[] {far-q,far+q}).FirstOrDefault(u=>u>last+1 && u<end && !busy.Contains(C(u)),int.MinValue);
                            if (at==int.MinValue) break;
                            edge.Posts.Add(C(at)); last=at;
                        }
                        i=k+1;
                    }
                }
            }
        }

        // The parts of a balcony whose place is known.
        internal static void Build(Building b,Shared shared,Edge edge,Action<Put> set)
        {
            var e=edge.E; int y=edge.Y;
            void Put(Cell c,string role,string side="") { if (role!="" && !b.Taken.ContainsKey(c)) set(new(c,role,side)); }
            foreach (var (x,z) in edge.All.OrderBy(c=>c.X).ThenBy(c=>c.Z))
            {
                bool post=edge.Posts.Contains((x,z)) && (e.Roof!="" || e.Rail=="");
                if (y>0 || e.Floor!="") Put(new(x,y-1,z),e.Floor);
                if (post) for (int h=0;h<2;h++) Put(new(x,y+h,z),e.Post);
                else if (edge.Rail.Contains((x,z)) && !edge.Gap.Contains((x,z))) Put(new(x,y,z),e.Rail);
                // Its roof is nearly flat along the wall and comes down at the edge.
                if (e.Roof!="")
                {
                    if (!edge.Faces.TryGetValue((x,z),out var f)) Put(new(x,y+3,z),e.Roof,Dir.Back(edge.Looks[(x,z)]));
                    else if (!f.Corner && f.Sides.Length==1) Put(new(x,y+2,z),"roof",Dir.Back(f.Sides[0]));
                    else
                    {
                        // A corner. The outer cells of it look to one side, and only the last one to both.
                        var open=f.Corner ? Steps.Where(s=>f.Sides.Contains(s.Side) && !edge.All.Contains((x+s.X,z+s.Z))).Select(s=>s.Side).ToArray() : f.Sides;
                        if (open.Length==1) Put(new(x,y+2,z),"roof",Dir.Back(open[0]));
                        else Put(new(x,y+2,z),f.Corner ? "hip" : "valley",Roofs.Corner(Dir.Back(open[0]),Dir.Back(open[1])));
                    }
                }
                for (int h=0;h<(e.Roof!="" ? 4 : 2);h++) b.Keep.Add(new(x,y+h,z));
            }
            if (e.Under=="posts" && edge.Over==null)
                foreach (var (x,z) in edge.Posts)
                {
                    if (b.Modules.FirstOrDefault(m=>m.M.Closed && m.Y<y-1 && m.Y>=0 && m.Over(x,z) && !m.Rim(x,z)) is { } below) throw new Misfit($"a post of {e.Name} would stand in {below.M.Name}");
                    for (int h=y-2;!b.Land.Solid(new(x,h,z)) || b.Dug.Contains(new(x,h,z));h--)
                    {
                        if (b.Taken.TryGetValue(new(x,h,z),out var there))
                        {
                            if (shared.Roles[there.Role].Structure) break;
                            throw new Misfit($"a post of {e.Name} would stand on {there.Role}");
                        }
                        set(new(new(x,h,z),e.Post));
                    }
                }
            if (e.Under=="beams" && edge.Over==null)
                foreach (var s in Steps)
                    foreach (var row in edge.Walk.Where(c=>b.Taken.TryGetValue(new(c.X-s.X,y-2,c.Z-s.Z),out var w) && shared.Roles[w.Role].Fill=="solid" && b.Modules.Any(m=>m.Rim(c.X-s.X,c.Z-s.Z))).GroupBy(c=>s.X!=0 ? c.X : c.Z).ToArray())
                    {
                        var us=row.OrderBy(c=>s.X!=0 ? c.Z : c.X).ToArray(); int last=-99;
                        foreach (var c in us)
                        {
                            int u=s.X!=0 ? c.Z : c.X;
                            if (u-last<3 && c!=us[^1] || u==last+1) continue;
                            if (b.Taken.ContainsKey(new(c.X,y-2,c.Z))) continue;
                            set(new(new(c.X,y-2,c.Z),"logs",s.Side)); last=u;
                        }
                    }
        }
    }
}
