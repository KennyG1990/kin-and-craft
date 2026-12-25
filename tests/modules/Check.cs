using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // Whether people can live and work in a building. It looks only at what stands there in the end, not at how it was put
    // together. Every line says what is wrong and where.
    internal sealed class Check
    {
        readonly Building b; readonly Shared shared; readonly Blocks blocks;
        readonly List<string> wrong=new();
        internal List<string> Notes {get;}=new();
        internal List<(string Module,int Cells,int Wide,int High,int Deep)> Rooms {get;}=new();
        Dictionary<Cell,int> there; // Everywhere that somebody from outside gets to.
        Ground ground;

        Check(Building b,Shared shared,Blocks blocks) { this.b=b; this.shared=shared; this.blocks=blocks; }

        internal static Check Of(Building b,Shared shared,Blocks blocks) { var c=new Check(b,shared,blocks); c.All(); return c; }
        internal string[] Wrong => wrong.Distinct().ToArray();

        Role R(Put p) => shared.Roles[p.Role];
        void Bad(string what,Cell? at=null) => wrong.Add(at is { } c ? $"{what} at {c.X},{c.Y},{c.Z}" : what);

        internal Fill In(Cell c) => b.Taken.TryGetValue(c,out var p) ? R(p).In : c.Y>=0 || b.Dug.Contains(c) ? new(true,float.NaN) : new(false,1);
        bool Shut(Cell c,string face) => b.Taken.TryGetValue(c,out var p) ? R(p).Shuts(p.Side,face) : c.Y<0 && !b.Dug.Contains(c);

        // Everywhere that somebody gets to on foot, also through doors. The same steps as the villagers of the mod take.
        internal static Ways Walk(System.Func<Cell,Fill> fill,IEnumerable<(Cell At,string Side)> doors,Cell start,(int West,int North,int East,int South) edge)
        {
            var ground=new Ground(fill);
            var open=doors.GroupBy(d=>d.At).ToDictionary(d=>d.Key,d=>d.First().Side is "north" or "south");
            IEnumerable<Ways.Link> Links(Cell c)
            {
                float here=ground.Feet(c); if (float.IsNaN(here) && c==start) here=c.Y; // Whoever lies in bed can get up. (#349)
                foreach (var side in Ways.Sides(c).Where(s=>s.X>=edge.West && s.X<=edge.East && s.Z>=edge.North && s.Z<=edge.South))
                {
                    if (ground.Step(c,here,side.X-c.X,side.Z-c.Z) is { } next) { yield return new(next); continue; }
                    // A door can be a step higher or lower than the floor before it.
                    for (int up=-1;up<=1;up++)
                    {
                        var sill=side with {Y=side.Y+up};
                        if (!open.TryGetValue(sill,out bool along) || along!=(side.X==c.X)) continue;
                        float level=ground.Sill(sill);
                        if (Math.Abs(level-here)<=1 && ground.Step(sill,level,side.X-c.X,side.Z-c.Z) is { } far) yield return new(far,2,sill);
                    }
                }
            }
            return new(start,Links,40000);
        }

        internal static (int West,int North,int East,int South) Edge(Building b,int margin) =>
            (b.Taken.Keys.Min(c=>c.X)-margin,b.Taken.Keys.Min(c=>c.Z)-margin,b.Taken.Keys.Max(c=>c.X)+margin,b.Taken.Keys.Max(c=>c.Z)+margin);
        static readonly HashSet<string> ways=new() {"door","gate","biggate"};

        // Where somebody stands on this floor, also when it lies a little lower. Null when nobody can stand there.
        Cell? Stand(int x,int y,int z) => !float.IsNaN(ground.Feet(new(x,y,z))) && ground.Feet(new(x,y,z))-y<.3f ? new(x,y,z) :
            !float.IsNaN(ground.Feet(new(x,y-1,z))) && y-ground.Feet(new(x,y-1,z))<.3f ? new(x,y-1,z) : null;
        bool Reached(int x,int y,int z) => Stand(x,y,z) is { } c && there.ContainsKey(c);
        bool Reached(Cell c) => Reached(c.X,c.Y,c.Z);

        void All()
        {
            if (b.Taken.Count==0) { Bad("there is nothing"); return; }
            ground=new(In);
            var edge=Edge(b,4);
            var start=new Cell(edge.West,0,edge.North);
            there=Walk(In,b.Parts.Values.Where(p=>ways.Contains(p.Role)).Select(p=>(p.At,p.Side)),start,edge).Everywhere();

            Floors(); Doorways(); Stairs(); Things(); Stands(); Roof(); Closed(); Work();
        }

        // Every free cell of floor in every room.
        void Floors()
        {
            foreach (var m in b.Modules)
                for (int y=m.Y;y<m.Ceiling;y++)
                {
                    var lost=new List<Cell>(); int free=0;
                    foreach (var (x,z) in m.M.Ground.Select(g=>(g.X+m.X,g.Z+m.Z)))
                    {
                        if (Stand(x,y,z) is not { } c) continue;
                        bool on=b.Taken.TryGetValue(new(x,y-1,z),out var under) ? under.Role is "floor" or "path" or "soil" or "cobble" : y-1<0;
                        if (!on || under?.Role=="soil") continue;
                        free++;
                        if (!there.ContainsKey(c)) lost.Add(c);
                    }
                    if (lost.Count>0) Bad($"nobody gets to {lost.Count} of {free} free cells of {m.M.Name}, such as",lost[0]);
                }
        }

        void Doorways()
        {
            foreach (var j in b.Joins)
            {
                if (j.From.Kind is "stairs" or "palisade" or "path") continue;
                string between=$"{b.Modules[j.A].M.Name} and {(j.B<0 ? "the outside" : b.Modules[j.B].M.Name)}";
                foreach (var c in j.From.Cells)
                    foreach (string side in new[] {j.From.Side,Dir.Back(j.From.Side)})
                    {
                        var n=Dir.Step(c,side);
                        if (Stand(n.X,n.Y,n.Z)==null) Bad($"the doorway between {between} is blocked by {(b.Taken.TryGetValue(n,out var p) || b.Taken.TryGetValue(Dir.Step(n,"up"),out p) ? p.Role : "a drop")}",n);
                        else if (!Reached(n)) Bad($"nobody gets to the doorway between {between}",n);
                    }
                if (j.B<0)
                    foreach (var c in j.From.Cells) if (!Reached(Dir.Step(c,j.From.Side,2))) Bad($"there is no room in front of the door of {b.Modules[j.A].M.Name}",Dir.Step(c,j.From.Side,2));
            }
            foreach (var g in b.Parts.Values.Where(p=>p.Role=="biggate"))
                foreach (string side in new[] {g.Side,Dir.Back(g.Side)}) if (!Reached(Dir.Step(g.At,side))) Bad("nobody gets through the large gate",Dir.Step(g.At,side));
            if (b.Modules.Any(m=>m.M.Closed) && !b.Parts.Values.Any(p=>p.Role is "door" or "biggate")) Bad("no door leads into the building");
        }

        void Stairs()
        {
            foreach (var s in b.Parts.Values.Where(p=>p.Role=="stairs"))
            {
                var on=Dir.Step(s.At,"up");
                if (float.IsNaN(ground.Feet(on))) { Bad("nobody can stand on the stairs, there is no headroom",on); continue; }
                if (!there.ContainsKey(on)) { Bad("nobody gets onto the stairs",on); continue; }
                bool Next(int up,bool ahead) => Dir.All.Any(d=>(ahead ? d!=Dir.Back(s.Side) : d!=s.Side) && Dir.Step(on,d) is var n && Reached(n.X,n.Y+up,n.Z));
                if (!Next(-1,false)) Bad("the stairs do not start on a floor or a lower step",s.At);
                if (!Next(0,true) && !Next(1,true)) Bad("the stairs lead nowhere",s.At);
                // Room to rise to the next step.
                if (Next(1,true) && !Next(0,true) && !In(Dir.Step(on,"up",2)).Open) Bad("the stairs have no headroom",Dir.Step(on,"up",2));
            }
        }

        // Somebody can get to everything that is used, and to its front if it has one.
        void Things()
        {
            foreach (var p in b.Parts.Values)
            {
                var role=R(p);
                bool Near(Cell c) => Enumerable.Range(-1,role.Hangs ? 4 : 3).Any(d=>Reached(c.X,c.Y-d,c.Z));
                if (role.Use=="front" && !Near(Dir.Step(p.At,p.Side))) Bad($"nobody gets to the front of the {p.Role}",p.At);
                if (role.Use=="side" && !p.Takes(role).SelectMany(Ways.Sides).Any(Near)) Bad($"nobody gets to the {p.Role}",p.At);
                // People sit on chairs at a table, and nobody has to stand there.
                if (role.Use=="table" && !Ways.Sides(p.At).Any(c=>Near(c) || b.Taken.TryGetValue(c,out var a) && a.Role=="chair")) Bad("nobody gets to the table",p.At);
                if (role.Use=="crop" && !(from dx in Enumerable.Range(-2,5) from dz in Enumerable.Range(-2,5) where Math.Abs(dx)+Math.Abs(dz) is >0 and <3 select new Cell(p.At.X+dx,p.At.Y,p.At.Z+dz))
                    .Any(c=>Reached(c) && !(b.Taken.TryGetValue(c with {Y=c.Y-1},out var s) && s.Role=="soil"))) Bad($"nobody gets to the {p.Role} from a path",p.At);
                if (p.Role=="bloomery" && !(b.Taken.TryGetValue(Dir.Step(p.At,"up"),out var flue) && flue.Role=="flue")) Bad("the bloomery has no chimney",p.At);
            }
            foreach (var g in b.Modules.SelectMany(m=>m.M.Below.Where(p=>p.Role=="pit").Select(p=>m.To(p.At)))) Kiln(g);
            int beds=b.Parts.Values.Count(p=>p.Role=="bed");
            if (beds<b.People) Bad($"there are {beds} beds for {b.People} people");
        }

        // A pit kiln: earth or stone around it, a place to stand two cells away, a roof against the rain, and nothing that
        // burns next to its flame or next to the cells around the flame.
        void Kiln(Cell pit)
        {
            var flame=Dir.Step(pit,"up");
            if (!b.Dug.Contains(pit) || b.Taken.ContainsKey(flame)) { Bad("the kiln pit is not free",pit); return; }
            foreach (string d in Dir.All.Append("down")) if (!Shut(Dir.Step(pit,d),"up") && In(Dir.Step(pit,d)).Open) Bad("the kiln pit has an open side",Dir.Step(pit,d));
            if (!Dir.All.Any(d=>Reached(Dir.Step(flame,d)) && Reached(Dir.Step(flame,d,2)))) Bad("nobody can stand at the kiln pit",pit);
            if (!Enumerable.Range(1,12).Any(h=>b.Taken.TryGetValue(Dir.Step(flame,"up",h),out var r) && R(r).Structure)) Bad("rain falls into the kiln pit",pit);
            var six=Dir.All.Append("up").Append("down").ToArray();
            foreach (var c in six.Select(d=>Dir.Step(flame,d)).Append(flame).Where(c=>c!=pit).SelectMany(c=>six.Select(d=>Dir.Step(c,d))).Where(c=>c!=pit).Distinct())
                if (b.Taken.TryGetValue(c,out var p) && Burns(p)) { Bad($"the {p.Role} would catch fire from the kiln",c); break; }
        }
        bool Burns(Put p) => b.Style.Choices(R(p),p.Side=="" ? "north" : p.Side,p.Look).FirstOrDefault(blocks.Has) is { } code && blocks[code].Burns;
        bool Cool(Put p) => b.Style.Choices(R(p),p.Side=="" ? "north" : p.Side,p.Look).FirstOrDefault(blocks.Has) is { } code && blocks[code].Cool;

        // Nothing floats, and furniture stands on something or hangs on a wall.
        void Stands()
        {
            var seen=new HashSet<Put>();
            var queue=new Queue<Put>(b.Parts.Values.Where(p=>p.At.Y<=0 && (p.At.Y<0 || !b.Dug.Contains(Dir.Step(p.At,"down")))));
            foreach (var p in queue) seen.Add(p);
            while (queue.TryDequeue(out var p))
                foreach (var c in p.Takes(R(p)))
                {
                    void Go(Cell n) { if (b.Taken.TryGetValue(n,out var q) && seen.Add(q)) queue.Enqueue(q); }
                    foreach (string d in Dir.All.Append("up").Append("down")) Go(Dir.Step(c,d));
                    // Sloped roofs climb from edge to edge.
                    if (R(p).Fill is "slope" or "valley" or "cap") foreach (string d in Dir.All) { Go(Dir.Step(Dir.Step(c,d),"up")); Go(Dir.Step(Dir.Step(c,d),"down")); }
                }
            var loose=b.Parts.Values.Where(p=>!seen.Contains(p)).ToArray();
            if (loose.Length>0) Bad($"{loose.Length} parts float, such as {loose[0].Role}",loose[0].At);
            foreach (var p in b.Parts.Values.Where(p=>!R(p).Structure && R(p).Fill is not ("door" or "gate")))
            {
                if (R(p).Hangs)
                {
                    var wall=p.Side=="" ? Dir.Step(p.At,"up") : Dir.Step(p.At,Dir.Back(p.Side));
                    if (!Shut(wall,p.Side=="" ? "down" : p.Side)) Bad($"the {p.Role} hangs on nothing",p.At);
                    continue;
                }
                foreach (var c in p.Takes(R(p)).Select(c=>Dir.Step(c,"down")))
                    if (b.Taken.TryGetValue(c,out var under) ? R(under).Fill is not ("solid" or "low" or "thing" or "fence") : c.Y>=0 || b.Dug.Contains(c)) Bad($"the {p.Role} stands on nothing",c);
            }
        }

        // A roof covers rooms and nothing else, every room has one, and something carries it.
        void Roof()
        {
            var rooms=b.Modules.Where(m=>!m.M.Yard && m.Y>=0).ToArray();
            foreach (var p in b.Parts.Values.Where(p=>R(p).Fill is "slope" or "valley" or "cap" || p.Role=="deck"))
                if (!rooms.Any(m=>m.Y<=p.At.Y && (from dx in new[] {-1,0,1} from dz in new[] {-1,0,1} select (p.At.X+dx,p.At.Z+dz)).Any(c=>m.Over(c.Item1,c.Item2))))
                { Bad("the roof covers nothing",p.At); break; }
            foreach (var m in rooms)
            {
                var climbs=b.Joins.Where(j=>j.From.Kind=="stairs").SelectMany(j=>j.From.Cells).Where(c=>c.Y==m.Ceiling).Select(c=>(c.X,c.Z)).ToHashSet();
                var open=m.M.Ground.Select(g=>(X:g.X+m.X,Z:g.Z+m.Z)).Where(g=>!climbs.Contains(g) && !Enumerable.Range(m.Y+1,24).Any(y=>b.Taken.TryGetValue(new(g.X,y,g.Z),out var p) && R(p).Structure && y>=m.Ceiling-1)).ToArray();
                if (open.Length>0) Bad($"{open.Length} cells of {m.M.Name} have no roof, such as",new(open[0].X,m.Ceiling,open[0].Z));
                // Something carries the edge of a roof at least every five blocks.
                var held=m.M.Rim.Select(g=>(X:g.X+m.X,Z:g.Z+m.Z)).Where(g=>b.Taken.TryGetValue(new(g.X,m.Ceiling-1,g.Z),out var p) && R(p).Fill is "solid" or "slope").ToArray();
                var free=m.M.Rim.Select(g=>(X:g.X+m.X,Z:g.Z+m.Z)).Where(g=>!held.Any(h=>Math.Abs(h.X-g.X)+Math.Abs(h.Z-g.Z)<=3)).ToArray();
                if (free.Length>0) Bad($"nothing carries the roof of {m.M.Name}",new(free[0].X,m.Ceiling,free[0].Z));
            }
        }

        // Rooms, found in the same way as the game finds them: from cell to cell through every face that nothing closes.
        void Closed()
        {
            var seen=new HashSet<Cell>();
            var rooms=b.Modules.Where(m=>m.M.Closed).ToArray();
            var cellars=new HashSet<Placed>();
            int roof=b.Taken.Keys.Max(c=>c.Y);
            foreach (var m in rooms)
                foreach (var g in m.M.Ground.Where(g=>!m.M.Rim.Contains(g)).OrderBy(g=>g.X).ThenBy(g=>g.Z))
                {
                    var from=new Cell(g.X+m.X,m.Y,g.Z+m.Z);
                    if (b.Taken.TryGetValue(from,out var full) && (R(full).Structure || R(full).Fill=="door") || !seen.Add(from)) continue;
                    var room=new List<Cell>(); int cool=0,warm=0; Cell? leak=null;
                    var queue=new Queue<Cell>(new[] {from});
                    while (queue.TryDequeue(out var c))
                    {
                        room.Add(c);
                        if (c.Y>roof || !rooms.Any(r=>r.Over(c.X,c.Z))) { leak=c; break; }
                        foreach (string d in Dir.All.Append("up").Append("down"))
                        {
                            var n=Dir.Step(c,d); string back=d switch {"up"=>"down","down"=>"up",_=>Dir.Back(d)};
                            bool here=Shut(c,d);
                            if (here || Shut(n,back))
                            {
                                if (b.Taken.TryGetValue(here ? c : n,out var p) && !Cool(p)) warm++; else cool++;
                                continue;
                            }
                            if (seen.Add(n)) queue.Enqueue(n);
                        }
                    }
                    if (leak is { } hole) { Bad($"{m.M.Name} is not closed, there is a way out",hole); continue; }
                    var (w,h,d2)=(room.Max(c=>c.X)-room.Min(c=>c.X)+1,room.Max(c=>c.Y)-room.Min(c=>c.Y)+1,room.Max(c=>c.Z)-room.Min(c=>c.Z)+1);
                    Rooms.Add((m.M.Name,room.Count,w,h,d2));
                    bool large=w>14 || h>14 || d2>14;
                    if (large) Notes.Add("a room is larger than 14 blocks, so the game does not keep it warm");
                    var columns=room.GroupBy(c=>(c.X,c.Z)).Select(c=>c.MaxBy(r=>r.Y)).ToArray();
                    int sky=columns.Count(c=>Enumerable.Range(c.Y+1,Math.Max(0,roof-c.Y+1)).All(y=>!b.Taken.TryGetValue(c with {Y=y},out var p) && (y>=0 || b.Dug.Contains(c with {Y=y})) || p!=null && (R(p).Light || R(p).Fill=="open")));
                    if (m.M.Room=="cellar" && room.Max(c=>c.Y)<0)
                    {
                        cellars.Add(m);
                        bool small=w<=7 && h<=7 && d2<=7 || room.Count<=150 && h<=9 && w<=9 && d2<=9 && new[] {w,h,d2}.Count(n=>n>7)==1;
                        if (!small) Bad($"{m.M.Name} is too large for a cellar, {w} by {d2} and {h} high");
                        if (sky>0) Bad($"daylight falls into {m.M.Name}");
                        if (warm>=cool) Bad($"{m.M.Name} has {warm} warm faces of wood and only {cool} of stone or earth");
                    }
                    if (m.M.Room=="greenhouse")
                    {
                        if (large) Bad($"{m.M.Name} is too large for a greenhouse");
                        if (sky<=columns.Length-sky) Bad($"only {sky} of {columns.Length} columns of {m.M.Name} get daylight");
                    }
                }
            foreach (var m in rooms.Where(m=>m.M.Room=="cellar" && !cellars.Contains(m))) Bad($"no door keeps the warmth of the house out of {m.M.Name}");
        }

        static readonly Dictionary<string,(string Role,int Count)[]> others=new()
        {
            ["miller"]=new[] {("quern",1),("chest",2)}, ["weaver"]=new[] {("chest",2)}, ["carpenter"]=new[] {("chest",2)}, ["builder"]=new[] {("chest",1)}, ["gardener"]=new[] {("soil",6),("chest",1)}
        };
        internal static IEnumerable<string> Trades => Trade.All.Keys.Concat(others.Keys);

        // The mod itself says whether this is a complete workplace. One chest has the goods, and the others are empty.
        void Work()
        {
            if (b.Trade==null) return;
            if (others.TryGetValue(b.Trade,out var needs))
            {
                foreach (var (role,count) in needs) if (b.Parts.Values.Count(p=>p.Role==role)<count) Bad($"a {b.Trade} needs {count} {role}");
                return;
            }
            var trade=Trade.All[b.Trade];
            Site S(Cell c) => new(c.X,c.Y,c.Z,0);
            int Roof(Cell c) => Enumerable.Range(c.Y+1,30).FirstOrDefault(y=>b.Taken.TryGetValue(new(c.X,y,c.Z),out var p) && R(p).Shuts(p.Side,"down"),int.MaxValue);
            Part P(string kind,Cell c,Stock[] goods=null) => new(kind,S(c),null,goods) {Roof=Roof(c)};
            var chests=b.Parts.Values.Where(p=>p.Role=="chest").Select(p=>p.At).OrderBy(c=>c.X).ThenBy(c=>c.Z).ToArray();
            var rest=b.Parts.Values.Where(p=>p.Role is "anvil" or "firepit" or "forge" or "mold" or "oven" or "bloomery").Select(p=>P(p.Role,p.At))
                .Concat(b.Modules.SelectMany(m=>m.M.Below.Where(p=>p.Role=="pit").Select(p=>P("pit",Dir.Step(m.To(p.At),"up")))))
                .Concat(there.Keys.Where(c=>b.Modules.Any(m=>m.Over(c.X,c.Z))).Select(c=>P("floor",c))).Append(P("tree",new(-20,0,0))).ToArray();
            var goods=trade.Goods.Select(g=>new Stock("game:"+g.Code,g.Count==0 ? 1 : 99,999,g.Holds,99)).ToArray();
            var empty=Enumerable.Repeat(new Stock(null,0),16).ToArray();
            string why=chests.Length==0 ? "no chest" : null;
            foreach (var full in chests)
            {
                (var found,why)=TradePlaces.Find(S(full),trade,rest.Concat(chests.Select(c=>P("chest",c,c==full ? goods : empty))),s=>$"{s.X},{s.Y},{s.Z}");
                if (found!=null) return;
            }
            Bad($"no {b.Trade} can work here: {why}");
        }
    }
}
