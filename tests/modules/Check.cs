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
        Dictionary<Cell,int> there; // Everywhere that somebody from outside gets to on foot.
        Dictionary<Cell,int> climb; // The same with ladders too. Villagers do not climb, so only stores may lie up there.
        Ground ground;

        Check(Building b,Shared shared,Blocks blocks) { this.b=b; this.shared=shared; this.blocks=blocks; }

        internal static Check Of(Building b,Shared shared,Blocks blocks) { var c=new Check(b,shared,blocks); c.All(); return c; }
        internal string[] Wrong => wrong.Distinct().ToArray();

        Role R(Put p) => shared.Roles[p.Role];
        void Bad(string what,Cell? at=null) => wrong.Add(at is { } c ? $"{what} at {c.X},{c.Y},{c.Z}" : what);

        internal Fill In(Cell c) => OnFoot.In(b,shared,c);
        bool Shut(Cell c,string face) => b.Taken.TryGetValue(c,out var p) ? R(p).Shuts(p.Side,face) : b.Natural(c);

        internal static Ways Walk(System.Func<Cell,Fill> fill,IEnumerable<(Cell At,string Side)> doors,Cell start,(int West,int North,int East,int South) edge,IReadOnlySet<Cell> ladders=null) => OnFoot.Walk(fill,doors,start,edge,ladders);
        internal static (int West,int North,int East,int South) Edge(Building b,int margin) => OnFoot.Edge(b,margin);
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
            if (b.Land!=Land.Plain)
            {
                // From one of the doors, if there is a way from there to the edge of the land.
                var fronts=b.Joins.Where(j=>j.B==-1).Select(j=>Dir.Step(j.From.Feet[0],j.From.Side)).Concat(b.Parts.Values.Where(p=>p.Role is "biggate" or "gate").Select(p=>Dir.Step(p.At,p.Side)))
                    .Concat(b.Modules.Where(m=>!m.M.Closed).SelectMany(m=>m.M.Rim.Select(g=>new Cell(g.X+m.X,m.Y,g.Z+m.Z)))).SelectMany(c=>new[] {c,Dir.Step(c,"down"),Dir.Step(c,"up")}).Where(c=>!float.IsNaN(ground.Feet(c)));
                if (fronts.Cast<Cell?>().FirstOrDefault(c=>OnFoot.Outside(b,shared,c.Value)) is not { } front) { Bad("nobody gets to this building from the land around it"); front=start; }
                start=front;
            }
            there=Walk(In,b.Parts.Values.Where(p=>ways.Contains(p.Role)).Select(p=>(p.At,p.Side)),start,edge).Everywhere();
            var ladders=b.Parts.Values.Where(p=>p.Role=="ladder").Select(p=>p.At).ToHashSet();
            climb=ladders.Count==0 ? there : Walk(In,b.Parts.Values.Where(p=>ways.Contains(p.Role)).Select(p=>(p.At,p.Side)),start,edge,ladders.Concat(b.Parts.Values.Where(p=>p.Role=="hatch").Select(p=>p.At)).ToHashSet()).Everywhere();
            foreach (var l in ladders.Where(l=>!ladders.Contains(Dir.Step(l,"down")))) if (!there.ContainsKey(l)) Bad("nobody gets to the foot of the ladder",l); else if (climb.Count==there.Count && !Top(l)) Bad("the ladder leads nowhere",l);
            // #569. A room below a trapdoor has a second way in, so both ends of its ladder can be reached without it. Then the ladder has to go all the way up.
            bool Top(Cell l)
            {
                while (ladders.Contains(Dir.Step(l,"up"))) l=Dir.Step(l,"up");
                return b.Taken.TryGetValue(Dir.Step(l,"up"),out var lid) && lid.Role=="hatch" && Dir.All.Any(d=>there.ContainsKey(Dir.Step(Dir.Step(Dir.Step(l,"up"),"up"),d)));
            }
            if (climb.Count>there.Count) Notes.Add("a loft can only be reached by a ladder, which villagers do not climb yet");

            Floors(); Floor(); Edges(); Doorways(); Stairs(); Things(); Stands(); Roof(); Closed(); Digging(); Deep(); Smoke(); Private(); Work();
            foreach (var (what,at) in Mills.Wrong(b,shared)) Bad(what,at);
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
                        bool on=b.Taken.TryGetValue(new(x,y-1,z),out var under) ? under.Role is "floor" or "woodfloor" or "stonefloor" or "path" or "soil" or "cobble" or "turf" or "earth" : b.Natural(new(x,y-1,z));
                        if (m.M.Covered && under?.Role=="turf" && !Enumerable.Range(y+1,24).Any(h=>b.Taken.TryGetValue(new(x,h,z),out var lid) && R(lid).Structure && (m.M.Roofs.Length>0 && h<m.Ceiling || R(lid).Fill is not ("slope" or "valley" or "cap")))) continue; // Grass on its roof (#786: ignore neighbour roof overhangs).
                        if (!on || under?.Role=="soil" || under==null && m.M.Spans) continue; // The bank under a bridge.
                        free++;
                        if (!climb.ContainsKey(c)) lost.Add(c);
                    }
                    if (lost.Count>0) Bad($"nobody gets to {lost.Count} of {free} free cells of {m.M.Name}, such as",lost[0]);
                }
        }

        // Boards or stones under everybody's feet, and only stones where a fire is.
        void Floor()
        {
            foreach (var m in b.Modules.Where(m=>m.M.Closed && m.M.Floor!="earth"))
                foreach (var c in there.Keys.Where(c=>m.Over(c.X,c.Z) && c.Y>=m.Y && c.Y<m.Ceiling).OrderBy(c=>c.X).ThenBy(c=>c.Z))
                {
                    var low=Dir.Step(c,"down");
                    if (Assembler.Floored && (b.Taken.TryGetValue(low,out var p) ? p.Role=="earth" : b.Natural(low))) { Bad($"the floor of {m.M.Name} is bare earth",c); break; }
                }
            foreach (var p in b.Parts.Values.Where(p=>p.Role is "woodfloor" or "stonefloor" && b.Land.Solid(p.At)))
                if (b.Taken.TryGetValue(Dir.Step(p.At,"up"),out var frame) && Assembler.Frame(shared,frame.Role)) { Bad($"a floor lies under a {frame.Role}, where no builder gets to",p.At); break; }
            foreach (var p in b.Parts.Values.Where(p=>p.Role is "floor" or "woodfloor" && Assembler.Hot(b,Dir.Step(p.At,"up")) && In(Dir.Step(p.At,"up")).Open).Take(1)) Bad("sparks would fall on boards",p.At);
        }

        // Balconies and everything else where somebody could fall: no open edge above a drop of more than one block. And people
        // get to the whole balcony, through a door from inside.
        void Edges()
        {
            var berths=b.Joins.Where(j=>j.B==-1 && j.From.Kind=="berth").SelectMany(j=>j.From.Cells).ToHashSet(); // #591. Open on purpose, for a bridge.
            foreach (var c in climb.Keys.Where(c=>!berths.Contains(c)).OrderBy(c=>c.Y).ThenBy(c=>c.X).ThenBy(c=>c.Z))
            {
                // Not on steps, and not where somebody would have to climb onto a wall or a pile of logs.
                // Nor out on the land, where it is as steep as it is.
                if (b.Taken.TryGetValue(Dir.Step(c,"down"),out var on) ? on.Role is not ("floor" or "woodfloor" or "stonefloor" or "deck" or "cobble" or "turf") && !b.Steps.Contains(on.At) && !b.Edges.Any(e=>e.Y==c.Y && e.Walk.Contains((c.X,c.Z))) :
                    !b.Modules.Any(m=>!m.M.Spans && m.Y<=c.Y && m.Ceiling>c.Y && m.Over(c.X,c.Z))) continue;
                float feet=ground.Feet(c);
                foreach (string d in Dir.All)
                {
                    var n=Dir.Step(c,d);
                    if (!In(n).Open || !In(Dir.Step(n,"up")).Open) continue;
                    int down=1; while (down<9 && In(n with {Y=n.Y-down}).Open) down++;
                    if (feet-(n.Y-down+1)>1.01f) { Bad($"an open edge, and a drop of {feet-(n.Y-down+1):0} blocks, beside",c); break; }
                }
            }
            foreach (var e in b.Edges)
            {
                var lost=e.Walk.Where(c=>!Reached(c.X,e.Y,c.Z)).ToArray();
                if (lost.Length>0) Bad($"nobody gets to {lost.Length} cells of {e.E.Name}, such as",new(lost[0].X,e.Y,lost[0].Z));
                foreach (var p in e.Posts.Where(_=>e.Over==null))
                    for (int y=e.Y+1;y>=e.Y-9 && !b.Natural(new(p.X,y,p.Z));y--)
                        if (b.Taken.TryGetValue(new(p.X,y,p.Z),out var post) && post.Role is "post" or "stone")
                            foreach (string d in Dir.All)
                                if (Enumerable.Range(1,e.E.Deep).Select(k=>Dir.Step(new(p.X,y,p.Z),d,k)).FirstOrDefault(n=>!In(n).Open,new(p.X,99,p.Z)) is var w && b.Taken.TryGetValue(w,out var seen) && (R(seen).Light || seen.Role=="door"))
                                    Bad($"a post of {e.E.Name} stands before a {seen.Role}",new(p.X,y,p.Z));
            }
        }

        void Doorways()
        {
            foreach (var j in b.Joins)
            {
                if (j.B==-1 && j.From.Kind=="path" && !Reached(Dir.Step(j.From.Feet[0],j.From.Side)) && !Reached(Dir.Step(Dir.Step(j.From.Feet[0],j.From.Side),"up")) && !Reached(Dir.Step(Dir.Step(j.From.Feet[0],j.From.Side),"down"))) Bad($"the path of {b.Modules[j.A].M.Name} leads nowhere",j.From.Feet[0]);
                if (j.From.Kind is "stairs" or "palisade" or "path") continue;
                string between=$"{b.Modules[j.A].M.Name} and {(j.B==-1 ? "the outside" : j.B<0 ? "a balcony" : b.Modules[j.B].M.Name)}";
                foreach (var c in j.From.Cells)
                    foreach (string side in j.B==-1 && j.From.Kind=="berth" ? new[] {Dir.Back(j.From.Side)} : new[] {j.From.Side,Dir.Back(j.From.Side)}) // The bridge is not there yet.
                    {
                        var n=Dir.Step(c,side);
                        if (Stand(n.X,n.Y,n.Z)==null) Bad($"the doorway between {between} is blocked by {(b.Taken.TryGetValue(n,out var p) || b.Taken.TryGetValue(Dir.Step(n,"up"),out p) ? p.Role : "a drop")}",n);
                        else if (!Reached(n)) Bad($"nobody gets to the doorway between {between}",n);
                    }
                if (j.B==-1 && j.From.Kind!="berth")
                    foreach (var c in j.From.Cells) if (Dir.Step(c,j.From.Side,2) is var f && !Reached(f) && !Reached(Dir.Step(f,"up")) && !Reached(Dir.Step(f,"down"))) Bad($"there is no room in front of the door of {b.Modules[j.A].M.Name}",Dir.Step(c,j.From.Side,2));
            }
            // The game sets a gate two wide, three high and two deep. The second row lies behind it and has to be free.
            foreach (var g in b.Parts.Values.Where(p=>p.Role=="biggate"))
                for (int w=0;w<2;w++)
                    for (int h=0;h<3;h++)
                        if (Dir.Step(Dir.Step(Dir.Step(g.At,Dir.Turn(g.Side,3),w),Dir.Back(g.Side)),"up",h) is var c && (b.Taken.ContainsKey(c) || !In(c).Open)) Bad("the large gate has no room behind it",c);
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
                bool Next(int up,bool ahead) => Dir.All.Any(d=>(ahead ? d!=Dir.Back(s.Side) : d!=s.Side) && Dir.Step(on,d) is var n && (Reached(n.X,n.Y+up,n.Z) || b.Taken.TryGetValue(n with {Y=n.Y+up},out var p) && p.Role=="door" && Reached(Dir.Step(p.At,d)))); // Also straight through a door.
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
                bool store=p.Role is "crate" or "barrel" or "vessel" or "hay" or "logs" or "boards";
                bool Near(Cell c) => Enumerable.Range(-1,role.Hangs ? 4 : 3).Any(d=>Reached(c.X,c.Y-d,c.Z) || store && Stand(c.X,c.Y-d,c.Z) is { } s && climb.ContainsKey(s));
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
            // #638. Pits that touch each other are for charcoal. Earth lies on them while it burns, so they need no roof.
            bool coal=Dir.All.Any(d=>b.Pits.Contains(Dir.Step(pit,d)));
            foreach (string d in Dir.All.Append("down").Where(d=>!b.Pits.Contains(Dir.Step(pit,d)))) if (!Shut(Dir.Step(pit,d),"up") && In(Dir.Step(pit,d)).Open) Bad("the kiln pit has an open side",Dir.Step(pit,d));
            if (!Dir.All.Any(d=>Reached(Dir.Step(flame,d)) && Reached(Dir.Step(flame,d,2)))) Bad("nobody can stand at the kiln pit",pit);
            if (!coal && !Enumerable.Range(1,12).Any(h=>b.Taken.TryGetValue(Dir.Step(flame,"up",h),out var r) && R(r).Structure)) Bad("rain falls into the kiln pit",pit);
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
            var queue=new Queue<Put>(b.Parts.Values.Where(p=>b.Natural(Dir.Step(p.At,"down")) || b.Land.Solid(p.At) && Dir.All.Append("up").Any(d=>b.Natural(Dir.Step(p.At,d)))));
            foreach (var p in queue) seen.Add(p);
            while (queue.TryDequeue(out var p))
                foreach (var c in p.Takes(R(p)))
                {
                    void Go(Cell n) { if (b.Taken.TryGetValue(n,out var q) && seen.Add(q)) queue.Enqueue(q); }
                    foreach (string d in Dir.All.Append("up").Append("down")) Go(Dir.Step(c,d));
                    // Sloped roofs climb from edge to edge.
                    if (R(p).Fill is "slope" or "valley" or "cap" or "slab") foreach (string d in Dir.All) { Go(Dir.Step(Dir.Step(c,d),"up")); Go(Dir.Step(Dir.Step(c,d),"down")); }
                }
            var loose=b.Parts.Values.Where(p=>!seen.Contains(p)).ToArray();
            if (loose.Length>0) Bad($"{loose.Length} parts float, such as {loose[0].Role}",loose[0].At);
            foreach (var p in b.Parts.Values.Where(p=>!R(p).Structure && R(p).Fill is not ("door" or "gate" or "hatch")))
            {
                if (R(p).Turns) continue; // See Mills.
                if (p.Role is "vines" or "vinetip") // #569. They hang on a wall or from each other. The game takes them away otherwise.
                {
                    if (!Shut(Dir.Step(p.At,Dir.Back(p.Side)),p.Side) && !(b.Taken.TryGetValue(Dir.Step(p.At,"up"),out var vine) && vine.Role=="vines")) Bad("the vines hang on nothing",p.At);
                    continue;
                }
                if (R(p).Hangs)
                {
                    var wall=p.Side=="" ? Dir.Step(p.At,"up") : Dir.Step(p.At,Dir.Back(p.Side));
                    if (!Shut(wall,p.Side=="" ? "down" : p.Side)) Bad($"the {p.Role} hangs on nothing",p.At);
                    continue;
                }
                foreach (var c in p.Takes(R(p)).Select(c=>Dir.Step(c,"down")))
                    if (p.Role=="lily" ? b.Taken.GetValueOrDefault(c)?.Role!="water" : b.Taken.TryGetValue(c,out var under) ? R(under).Fill is not ("solid" or "low" or "thing" or "fence") : !b.Natural(c)) Bad($"the {p.Role} stands on nothing",c);
            }
        }

        // A roof covers rooms and nothing else, every room has one, and something carries it.
        void Roof()
        {
            // A room in the rock has a roof only where the mountain does not reach. Everywhere else the mountain is its ceiling. (#568)
            var under=b.Modules.Where((m,i)=>!m.M.Yard && b.On[i]!="under").ToArray();
            var roofed=under.Where(m=>m.M.Storey!="rock" || m.M.Roofs.Length>0).Concat(b.Modules.Where(m=>m.M.Yard && m.M.Covered)).ToArray(); under=under.Where(m=>!m.M.Covered).ToArray(); // #542. Those that draw their own roof are looked at in Closed.
            foreach (var p in b.Parts.Values.Where(p=>R(p).Fill is "slope" or "valley" or "cap" || p.Role=="deck"))
                if (!roofed.Any(m=>m.Y<=p.At.Y && (from dx in new[] {-1,0,1} from dz in new[] {-1,0,1} select (p.At.X+dx,p.At.Z+dz)).Any(c=>m.Over(c.Item1,c.Item2))) && !b.Edges.Any(e=>e.All.Contains((p.At.X,p.At.Z))))
                { Bad("the roof covers nothing",p.At); break; }
            foreach (var m in under)
            {
                var climbs=b.Joins.Where(j=>j.From.Kind=="stairs").SelectMany(j=>j.From.Cells).Where(c=>c.Y==m.Ceiling).Select(c=>(c.X,c.Z)).ToHashSet();
                var open=m.M.Ground.Select(g=>(X:g.X+m.X,Z:g.Z+m.Z)).Where(g=>!climbs.Contains(g) && !Enumerable.Range(m.Y+1,24).Any(y=>b.Taken.TryGetValue(new(g.X,y,g.Z),out var p) && R(p).Structure && y>=m.Ceiling-1) && !b.Natural(new(g.X,m.Ceiling,g.Z))).ToArray();
                if (open.Length>0) Bad($"{open.Length} cells of {m.M.Name} have no roof, such as",new(open[0].X,m.Ceiling,open[0].Z));
                // Something carries the edge of a roof at least every five blocks.
                var held=m.M.Rim.Select(g=>(X:g.X+m.X,Z:g.Z+m.Z)).Where(g=>b.Taken.TryGetValue(new(g.X,m.Ceiling-1,g.Z),out var p) ? R(p).Fill is "solid" or "slope" : b.Natural(new(g.X,m.Ceiling-1,g.Z))).ToArray();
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
            int roof=Math.Max(b.Taken.Keys.Max(c=>c.Y),b.Modules.Max(m=>m.M.Ground.Max(g=>b.Land.Top(g.X+m.X,g.Z+m.Z))));
            foreach (var m in rooms)
                foreach (var from in Enumerable.Range(m.Y,m.M.High).SelectMany(y=>m.M.Ground.Where(g=>!m.M.Rim.Contains(g)).OrderBy(g=>g.X).ThenBy(g=>g.Z).Select(g=>new Cell(g.X+m.X,y,g.Z+m.Z))))
                {
                    if (b.Natural(from)) continue;
                    bool Hard(int y) => b.Taken.TryGetValue(new(from.X,y,from.Z),out var part) && R(part).Structure;
                    if (m.M.Covered && (!Enumerable.Range(from.Y+1,24).Any(Hard) || Enumerable.Range(m.Y+2,Math.Max(0,from.Y-m.Y-2)).Any(Hard))) continue; // Above the steps of its roof.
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
                    int sky=columns.Count(c=>Enumerable.Range(c.Y+1,Math.Max(0,roof-c.Y+1)).All(y=>!b.Taken.TryGetValue(c with {Y=y},out var p) && !b.Natural(c with {Y=y}) || p!=null && (R(p).Light || R(p).Fill=="open")));
                    if (m.M.Room=="cellar" && (m.M.Farm || room.All(b.Land.Solid))) // A cellar of a farm can lie in a heap of earth.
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

        // What happens to the ground: no water runs in, no gravel falls down, nobody digs into another building or right below one,
        // and a ceiling of rock has something under it that carries it.
        void Digging()
        {
            if (b.Land==Land.Plain) return;
            foreach (var c in b.Dug.Concat(b.Taken.Keys).Where(c=>b.Land.Built(c) || Enumerable.Range(1,2).Any(h=>b.Land.Built(Dir.Step(c,"up",h)))).Take(1)) Bad("this digs into another building, or right below one,",c);
            foreach (var c in b.Dug)
            {
                if (Dir.All.Append("up").Append("down").Select(d=>Dir.Step(c,d)).FirstOrDefault(n=>b.Land.Wet(n) && !b.Taken.ContainsKey(n)) is var wet && b.Land.Wet(wet)) { Bad("water runs in",wet); break; }
            }
            foreach (var m in b.Modules.Where(m=>!m.M.Yard))
                if (m.M.Ground.SelectMany(g=>Enumerable.Range(m.Y,m.M.High).Skip(m.M.Spans ? m.M.Level : 0).Select(y=>new Cell(g.X+m.X,y,g.Z+m.Z))).FirstOrDefault(c=>b.Land.Wet(c) && !b.Taken.ContainsKey(c)) is var flood && b.Land.Wet(flood) && !b.Taken.ContainsKey(flood)) Bad($"{m.M.Name} stands in water",flood);
            foreach (var c in b.Dug.Concat(b.Taken.Where(t=>!R(t.Value).Structure).Select(t=>t.Key)))
                if (Dir.Step(c,"up") is var over && b.Natural(over) && b.Land.Kind(over)=="gravel") { Bad("gravel would fall down",over); break; }
            // The game only lets rock cave in when that is switched on. It counts four solid blocks on top of each other as a support,
            // and hard rock stays up well to three blocks away from one.
            bool Solid(Cell c) => b.Taken.TryGetValue(c,out var p) ? R(p).Fill=="solid" : b.Natural(c);
            foreach (var c in b.Dug.Select(c=>Dir.Step(c,"up")).Where(c=>b.Natural(c) && b.Land.Rock(c)).OrderBy(c=>c.Y).ThenBy(c=>c.X).ThenBy(c=>c.Z))
                if (!(from dx in Enumerable.Range(-3,7) from dz in Enumerable.Range(-3,7) where dx*dx+dz*dz<=9 select new Cell(c.X+dx,c.Y,c.Z+dz)).Any(s=>Enumerable.Range(0,5).All(h=>Solid(Dir.Step(s,"down",h)))))
                { Bad("nothing carries the rock above",c); break; }
        }

        // How bright each free cell is at night, by the lamps of the building alone.
        Dictionary<Cell,int> Lit()
        {
            var light=new Dictionary<Cell,int>(); var queue=new PriorityQueue<Cell,int>();
            foreach (var p in b.Parts.Values) if (blocks.Has(Code(p)) && blocks[Code(p)].Light is var l and >0) { light[p.At]=l; queue.Enqueue(p.At,-l); }
            while (queue.TryDequeue(out var c,out int l))
                if (light[c]==-l && -l>1) foreach (string d in Dir.All.Append("up").Append("down"))
                    if (Dir.Step(c,d) is var n && !b.Natural(n) && !(b.Taken.TryGetValue(n,out var p) && R(p).Structure) && light.GetValueOrDefault(n)<-l-1) { light[n]=-l-1; queue.Enqueue(n,l+1); }
            return light;
        }
        internal static IReadOnlyDictionary<Cell,int> Lit(Building b,Shared shared,Blocks blocks) => new Check(b,shared,blocks).Lit();

        // Rooms in the mountain, and cellars: light enough that nothing comes out of the dark, and never only one way out when it is far.
        void Deep()
        {
            var deep=b.Modules.Where((m,i)=>b.On[i] is "rock" or "under").ToArray();
            if (deep.Length==0) return;
            var light=Lit();
            foreach (var m in deep)
            {
                var dark=there.Keys.Where(c=>m.Over(c.X,c.Z) && c.Y>=m.Y && c.Y<m.Ceiling && light.GetValueOrDefault(c)<8 && !(b.Taken.TryGetValue(Dir.Step(c,"down"),out var on) && on.Role=="stairs")).OrderBy(c=>c.X).ThenBy(c=>c.Z).ToArray();
                if (dark.Length>0) Bad($"{dark.Length} cells of {m.M.Name} are so dark that creatures can appear there, such as",dark[0]);
            }
            deep=deep.Where(m=>m.M.Storey=="rock").ToArray(); if (deep.Length==0) return;
            int ways=b.Joins.Count(j=>j.B==-1)+b.Parts.Values.Count(p=>p.Role=="biggate");
            int far=there.Where(t=>deep.Any(m=>m.Over(t.Key.X,t.Key.Z) && t.Key.Y>=m.Y && t.Key.Y<m.Ceiling)).Select(t=>t.Value).DefaultIfEmpty().Max();
            if (far>24 && ways<2 && deep.All(m=>m.M.Shafts.Length==0)) Bad($"the hall is {far} steps deep and has neither a second way out nor a shaft");
        }
        // The smoke of a fire goes up a chimney beside it or over it, out through an open side, or gathers high under a roof. An empty room
        // has no chimney yet, and its owner opens a window.
        void Smoke()
        {
            // A pit kiln smokes too. The smoke of a bloomery leaves at the top of its own short chimney, and has to get out from there.
            foreach (var p in b.Parts.Values.Where(p=>p.Role is "firepit" or "forge" or "oven" or "flue").Concat(b.Pits.Select(c=>new Put(Dir.Step(c,"up"),"kiln"))))
            {
                if (b.Modules.FirstOrDefault(m=>m.M.Closed && m.M.Category!="empty" && m.Over(p.At.X,p.At.Z) && p.At.Y>=m.Y && p.At.Y<m.Ceiling) is not { } room) continue;
                bool Flue(Cell c) => c!=p.At && b.Taken.TryGetValue(c,out var f) && f.Role is "chimney" or "flue";
                int up=1; while (up<20 && !(b.Taken.TryGetValue(Dir.Step(p.At,"up",up),out var lid) && R(lid).Structure) && !b.Natural(Dir.Step(p.At,"up",up))) up++;
                if ((from dx in new[] {-1,0,1} from dz in new[] {-1,0,1} select new Cell(p.At.X+dx,p.At.Y,p.At.Z+dz)).Any(Flue) || Flue(Dir.Step(p.At,"up",up)) || up>5 && b.On[b.Modules.IndexOf(room)] is not ("under" or "rock")) continue;
                Bad($"the smoke of the {(p.Role=="flue" ? "bloomery" : p.Role)} stays in {room.M.Name}",p.At);
            }
        }

        // Rooms that somebody only reaches through a room where others sleep. A room with beds and a fire is the whole home, where
        // everybody lives, and not a bedroom.
        internal static string[] Past(Building b)
        {
            bool Sleeps(int i) => b.Modules[i].M.Holds is var h && h.GetValueOrDefault("bed")>0 && h.GetValueOrDefault("firepit")==0;
            var seen=new HashSet<int>(); var next=new Queue<int>();
            void Go(int i) { if (i>=0 && seen.Add(i)) next.Enqueue(i); }
            for (int i=0;i<b.Modules.Count;i++) if (!b.Modules[i].M.Closed || b.Modules[i].M.Parts.Any(p=>p.Role=="biggate") || b.Joins.Any(j=>j.A==i && j.B<0)) Go(i);
            while (next.TryDequeue(out int i)) if (!Sleeps(i)) foreach (var j in b.Joins) if (j.A==i) Go(j.B); else if (j.B==i) Go(j.A);
            return Enumerable.Range(0,b.Modules.Count).Where(i=>!seen.Contains(i)).Select(i=>b.Modules[i].M.Name).ToArray();
        }
        void Private()
        {
            if (b.Private && Past(b) is { Length: >0 } past) Bad($"people walk through a bedroom to get to {string.Join(" and ",past)}");
        }
        string Code(Put p) => b.Style.Choices(R(p),p.Side=="" ? "north" : p.Side,p.Look).FirstOrDefault(blocks.Has) ?? "";

        static readonly Dictionary<string,(string Role,int Count)[]> others=new()
        {
            ["miller"]=new[] {("quern",1),("chest",2)}, ["weaver"]=new[] {("chest",2)}, ["carpenter"]=new[] {("chest",2)}, ["builder"]=new[] {("chest",1)}, ["gardener"]=new[] {("soil",6),("chest",1)},
            // #568. Trades that the mod does not know yet. This is what we think they need.
            ["woodcutter"]=new[] {("logs",3),("chest",1)}, ["butcher"]=new[] {("table",1),("chest",2)}, ["ropemaker"]=new[] {("chest",2)}, ["tanner"]=new[] {("barrel",2),("chest",2)},
            ["tailor"]=new[] {("table",1),("chest",2)}, ["guard"]=new[] {("rack",2)}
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
