using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VillageSample
{
    // One thing to put down, at its cell in the plan. A bed also takes the cell on its Side, and a door the one above.
    // Side is where a roof rises to, where the foot of a bed lies, and where a door or a chest faces. Look says which
    // kind of wall it is, such as the base or a corner.
    internal sealed record Piece(Cell At,string Role,string Side="",string Look="")
    {
        internal string Kind => Look=="" ? Role : Role+"."+Look;
        // #237. A floor lies one block deeper than what stands on it. The earth that was there comes out for it.
        internal bool Floor => Role is "woodfloor" or "stonefloor";
        // #287. A block of earth that is in the way, or that is missing under the house.
        internal bool Digs => Role=="dig";
        internal bool Ground => Digs || Role=="earth";
        // #199. A part of the old house that has to go for the new room. Look says what it was.
        internal bool Goes => Role==Growth.Role;
        internal bool Clears => Digs || Goes;
        // The ground first, then the walls and the roof, then the floor, and what stands on it at the end.
        internal int Stage => Digs ? -2 : Ground ? -1 : Goes || Material.Frame(Role) ? 0 : Floor ? 1 : Role=="winch" ? 3 : 2; // #627. As soon as the winch stands somebody pulls up what hangs there.
        internal bool Opens => Role is "door" or "gate" or "bars"; // Villagers walk through it when it stands.
        // #711. Hang high bars from temporary steps before fitting the winch from the ground.
        internal bool NeedsClearFloor => Last && Role!="bars";
        internal bool Last => Stage>0; // Put in when the house stands.
        // #238. Somebody can live there without it.
        internal bool Comfort => Stage>0 && Role is not ("door" or "bed" or "chest" or "firepit" or "manger" or "bars" or "winch");
        internal IEnumerable<Cell> Takes() => Role switch
        {
            "door" => new[] {At,At with {Y=At.Y+1}},
            "bed" or "manger" => new[] {At,Plan.Beside(At,Side)}, // A large trough lies as a bed does.
            _ => new[] {At}
        };
    }

    // #163. A building that a person designed. Each level is a map from above, north at the top, from the ground up.
    internal sealed class Plan
    {
        static readonly string[] sides={"north","east","south","west"};
        internal string Name {get;private init;}
        internal Piece[] Pieces {get;private init;}
        internal int Wide {get;private init;}
        internal int Deep {get;private init;}
        internal int High {get;private init;}
        internal Cell Corner {get;private init;}

        // #202. Only what goes into a room that stands already. Whoever does it starts and ends at the entrance.
        internal static Plan Of(string name,Piece[] things,Cell entrance)
        {
            var all=things.SelectMany(t=>t.Takes()).Append(entrance).ToArray();
            var corner=new Cell(all.Min(c=>c.X),all.Min(c=>c.Y),all.Min(c=>c.Z));
            return new() {Name=name, Pieces=things, Corner=corner, Wide=all.Max(c=>c.X)-corner.X+1, High=all.Max(c=>c.Y)-corner.Y+1, Deep=all.Max(c=>c.Z)-corner.Z+1,
                floor=things.SelectMany(t=>t.Takes()).ToArray()};
        }
        Cell[] floor;
        (Cell At,string Side)? exit; // The door that leads outside, when it is not the only one.
        // #238. What the style asks for, the best first: the kind of a part, and how that block lies in a chest.
        internal IReadOnlyDictionary<string,string[]> Style {get;private init;}=new Dictionary<string,string[]>();

        // #197. A house that a villager thought of, as text. Ground marks the cells inside its walls and under them.
        internal static string Draw(string name,Piece[] pieces,IEnumerable<Cell> ground,Cell exit,IReadOnlyDictionary<string,string[]> style=null,Cell[] yard=null,string[] rooms=null,Cell[] pits=null,string way=null,Cell[] tilth=null)
        {
            var floors=pieces.Where(p=>p.Floor).ToArray();
            var all=pieces.Except(floors).SelectMany(p=>p.Takes().Select(c=>(At:c,What:p))).ToArray();
            var inside=ground.ToArray();
            var cells=all.Select(a=>a.At).Concat(inside).Concat(floors.Select(f=>f.At)).ToArray(); // #875. A pavement may lie outside of the walls.
            var (x0,z0,x1,z1,y1)=(cells.Min(c=>c.X),cells.Min(c=>c.Z),cells.Max(c=>c.X),cells.Max(c=>c.Z),cells.Max(c=>c.Y));
            const string letters="#oDbc><|ABCEFGHIJKLMNOPQRSTUVWXYZadefghijklmnpqrstuvwxyz0123456789+-*=%&@!?;:,()[]{}^~";
            char Letter(int n) => n<letters.Length ? letters[n] : (char)(0x100+n-letters.Length); // Enough for everything in a large house.
            var signs=new Dictionary<string,char>();
            char[][] Map(char c) => Enumerable.Range(z0,z1-z0+1).Select(_=>Enumerable.Repeat(c,x1-x0+1).ToArray()).ToArray();
            var levels=Enumerable.Range(0,y1+1).Select(_=>Map('.')).ToArray();
            var map=Map('.');
            foreach (var c in inside) map[c.Z-z0][c.X-x0]='#';
            foreach (var f in floors) map[f.At.Z-z0][f.At.X-x0]=f.Role=="woodfloor" ? Boards : Paving;
            foreach (var (at,p) in all)
            {
                string what=p.Side=="" ? p.Kind : p.Kind+" "+p.Side;
                if (!signs.TryGetValue(what,out char sign)) signs[what]=sign=Letter(signs.Count);
                levels[at.Y][at.Z-z0][at.X-x0]=at==p.At ? sign : '"';
            }
            string[] Rows(char[][] m) => m.Select(r=>new string(r)).ToArray();
            return JsonSerializer.Serialize(new {name,signs=signs.ToDictionary(s=>s.Value.ToString(),s=>s.Key),levels=levels.Select(Rows),ground=Rows(map),exit=new[] {exit.X-x0,exit.Y,exit.Z-z0},
                style=(style ?? new Dictionary<string,string[]>()).Where(s=>pieces.Any(p=>p.Kind==s.Key || p.Role==s.Key)).ToDictionary(s=>s.Key,s=>s.Value),
                yard=(yard ?? Array.Empty<Cell>()).SelectMany(c=>new[] {c.X-x0,c.Z-z0}),rooms=rooms ?? Array.Empty<string>(),from=new[] {x0,z0},
                pits=pits?.Length>0 ? pits.SelectMany(c=>new[] {c.X-x0,c.Z-z0}) : null,way,tilth=tilth?.Length>0 ? tilth.SelectMany(c=>new[] {c.X-x0,c.Z-z0}) : null},new JsonSerializerOptions {DefaultIgnoreCondition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull});
        }

        // #311. The ground beside the house that nobody else builds on, so that it can grow. It may lie outside of the drawing.
        internal Cell[] Yard {get;private init;}=Array.Empty<Cell>();
        // #326. Where somebody digs one block deep for a kiln. It counts as work on the ground.
        internal Cell[] Pits {get;private init;}=Array.Empty<Cell>();
        // #486. The beds of a garden, in the ground. The builder leaves them alone.
        internal Cell[] Tilth {get;private init;}=Array.Empty<Cell>();
        internal Plan Bare => new() {Name=Name, Style=Style, Wide=Wide, Deep=Deep, High=High, Corner=Corner, Pits=Pits, Pieces=Pieces, floor=floor, exit=exit};
        // The rooms that it is made of, for whoever goes on with it, and where the drawing begins between them.
        internal string[] Rooms {get;private init;}=Array.Empty<string>();
        internal (int X,int Z) Begins {get;private init;}

        const char Boards='=', Paving='o'; // In the ground of a drawing.

        internal static Cell Beside(Cell c,string side) => Ways.Sides(c).ElementAt(Array.IndexOf(sides,side));

        internal static Plan Read(string json)
        {
            var file=JsonDocument.Parse(json).RootElement;
            var signs=file.GetProperty("signs").EnumerateObject().ToDictionary(s=>s.Name.Single(),s=>s.Value.GetString().Split(' '));
            var levels=file.GetProperty("levels").EnumerateArray().Select(l=>l.EnumerateArray().Select(r=>r.GetString()).ToArray()).ToArray();
            string name=file.GetProperty("name").GetString();
            int wide=levels[0][0].Length, deep=levels[0].Length;
            void Fair(bool ok,string what) { if (!ok) throw new FormatException($"The plan {name} {what}."); }
            Fair(levels.All(l=>l.Length==deep && l.All(r=>r.Length==wide)),"has levels of different sizes");
            var pieces=new List<Piece>();
            for (int y=0;y<levels.Length;y++)
                for (int z=0;z<deep;z++)
                    for (int x=0;x<wide;x++)
                    {
                        char sign=levels[y][z][x];
                        if (sign is '.' or '"') continue; // Nothing, or the other half of a bed or door.
                        Fair(signs.ContainsKey(sign),$"does not explain {sign}");
                        var kind=signs[sign][0].Split('.');
                        pieces.Add(new(new(x,y,z),kind[0],signs[sign].ElementAtOrDefault(1) ?? "",kind.ElementAtOrDefault(1) ?? ""));
                    }
            var taken=pieces.SelectMany(p=>p.Takes()).ToArray();
            Fair(taken.Distinct().Count()==taken.Length,"has two things in one place");
            Fair(taken.All(c=>c.X>=0 && c.X<wide && c.Y>=0 && c.Y<levels.Length && c.Z>=0 && c.Z<deep),"has something outside its edges");
            Fair(taken.Except(pieces.Select(p=>p.At)).All(c=>levels[c.Y][c.Z][c.X]=='"'),"does not mark the other half of a bed or door");
            string[] rows=null;
            if (file.TryGetProperty("ground",out var ground))
            {
                rows=ground.EnumerateArray().Select(r=>r.GetString()).ToArray();
                Fair(rows.Length==deep && rows.All(r=>r.Length==wide),"has ground of another size");
                for (int z=0;z<deep;z++) for (int x=0;x<wide;x++) if (rows[z][x] is Boards or Paving) pieces.Add(new(new(x,-1,z),rows[z][x]==Boards ? "woodfloor" : "stonefloor"));
            }
            int[] Numbers(string key) => file.TryGetProperty(key,out var list) ? list.EnumerateArray().Select(n=>n.GetInt32()).ToArray() : Array.Empty<int>();
            var plan=new Plan {Name=name,Pieces=pieces.ToArray(),Wide=wide,Deep=deep,High=levels.Length,Yard=Numbers("yard").Chunk(2).Select(c=>new Cell(c[0],0,c[1])).ToArray(),
                Pits=Numbers("pits").Chunk(2).Select(c=>new Cell(c[0],-1,c[1])).ToArray(),Tilth=Numbers("tilth").Chunk(2).Select(c=>new Cell(c[0],-1,c[1])).ToArray(),
                Rooms=file.TryGetProperty("rooms",out var rooms) ? rooms.EnumerateArray().Select(r=>r.GetString()).ToArray() : Array.Empty<string>(),Begins=Numbers("from") is { Length: 2 } from ? (from[0],from[1]) : default,
                Style=file.TryGetProperty("style",out var style) ? style.EnumerateObject().ToDictionary(s=>s.Name,s=>s.Value.EnumerateArray().Select(v=>v.GetString()).ToArray()) : new()};
            if (rows!=null)
            {
                plan.floor=(from z in Enumerable.Range(0,deep) from x in Enumerable.Range(0,wide) where rows[z][x]!='.' select new Cell(x,0,z)).ToArray();
            }
            if (file.TryGetProperty("exit",out var way) && way.EnumerateArray().Select(n=>n.GetInt32()).ToArray() is var e)
            {
                var door=pieces.FirstOrDefault(p=>p.Role=="door" && p.At==new Cell(e[0],e[1],e[2]));
                string open=file.TryGetProperty("way",out var towards) ? towards.GetString() : null; // Without a door.
                Fair(door!=null || open==Here || sides.Contains(open),"has no door at its exit");
                plan.exit=door!=null ? (door.At,door.Side) : (new(e[0],e[1],e[2]),open);
                // #626. Whoever builds a piece of the wall stands on the ground there, and on a slope that is higher than the lowest log.
                if (Ringwork.OfWall(name) || name=="fishpond") plan.floor=plan.floor?.Select(c=>c with {Y=e[1]}).ToArray();
            }
            return plan;
        }

        // #287. With the work that this place needs first, where the building has its place already. Below zero is a block of
        // earth to put there, and above zero one to take away, with the numbers of Footholds.
        internal Plan Levelled(int[] ground) => ground==null || ground.Length==0 ? this : new()
        {
            Name=Name, Style=Style, Wide=Wide, Deep=Deep, High=High, Corner=Corner, floor=Floor, exit=exit, Yard=Yard, Pits=Pits, Tilth=Tilth, Rooms=Rooms, Begins=Begins,
            Pieces=Pieces.Concat(ground.Select(n=>new Piece(Footholds.Place(this,-Math.Abs(n)),n>0 ? "dig" : "earth"))).ToArray()
        };

        internal Plan With(IEnumerable<Piece> more,string name=null) => new()
        {
            Name=name ?? Name, Style=Style, Wide=Wide, Deep=Deep, High=High, Corner=Corner, floor=Floor, exit=exit, Yard=Yard, Pits=Pits, Tilth=Tilth, Rooms=Rooms, Begins=Begins, Pieces=Pieces.Concat(more).ToArray()
        };

        // #454. Everything of it goes, and where boards or stones lie in the ground there is earth again.
        // Of packed earth nothing has to go.
        internal Plan Razed(string name,bool floor=true) => new()
        {
            Name=name, Style=Style, Wide=Wide, Deep=Deep, High=High, Corner=Corner, floor=Floor, exit=exit ?? Pieces.Where(p=>p.Role=="door").Select(p=>(p.At,p.Side)).First(),
            Pieces=Pieces.Where(p=>!p.Ground && !p.Goes && (floor || !p.Floor)).Select(Growth.Away).Concat(Pieces.Where(p=>floor && p.Floor).Select(p=>new Piece(p.At,"earth"))).ToArray()
        };

        // A quarter turn clockwise, seen from above.
        internal Plan Turned() => new()
        {
            Name=Name, Wide=Deep, Deep=Wide, High=High, Style=Style, Yard=Yard.Select(Turn).ToArray(), Pits=Pits.Select(Turn).ToArray(), Tilth=Tilth.Select(Turn).ToArray(), Rooms=Rooms, Begins=Begins,
            Pieces=Pieces.Select(p=>p with {At=Turn(p.At),Side=Turn(p.Side)}).ToArray(),
            floor=floor?.Select(Turn).ToArray(), exit=exit is { } e ? (Turn(e.At),Turn(e.Side)) : null
        };
        Cell Turn(Cell c) => new(Deep-1-c.Z,c.Y,c.X);
        static string Turn(string side) => Array.IndexOf(sides,side) is var n and >=0 ? sides[(n+1)%4] : side;
        // The same building with its corner here.
        // #343. On its ground, or on the one block around it.
        internal bool Beside(int x,int z) => x>=Corner.X-1 && x<=Corner.X+Wide && z>=Corner.Z-1 && z<=Corner.Z+Deep;
        internal Plan Moved(Cell to) => new() {Name=Name, Style=Style, Wide=Wide, Deep=Deep, High=High, Corner=to, Yard=Yard.Select(c=>Move(c,to)).ToArray(), Pits=Pits.Select(c=>Move(c,to)).ToArray(), Tilth=Tilth.Select(c=>Move(c,to)).ToArray(), Rooms=Rooms, Begins=Begins,
            Pieces=Pieces.Select(p=>p with {At=Move(p.At,to)}).ToArray(), floor=floor?.Select(c=>Move(c,to)).ToArray(), exit=exit is { } e ? (Move(e.At,to),e.Side) : null};
        static Cell Move(Cell c,Cell by) => new(c.X+by.X,c.Y+by.Y,c.Z+by.Z);
        internal Plan Turned(int quarters) => quarters==0 ? this : Turned().Turned(quarters-1);

        // The ground that the walls enclose, with the walls.
        internal Cell[] Floor
        {
            get
            {
                if (floor!=null) return floor;
                int low=Pieces.Where(p=>!p.Last).Min(p=>p.At.Y);
                var walls=Pieces.Where(p=>!p.Last && p.At.Y==low).Select(p=>p.At).ToArray();
                var (west,north)=(walls.Min(c=>c.X),walls.Min(c=>c.Z));
                return (from x in Enumerable.Range(west,walls.Max(c=>c.X)-west+1) from z in Enumerable.Range(north,walls.Max(c=>c.Z)-north+1)
                    select new Cell(x,low,z)).ToArray();
            }
        }
        internal const string Here="here"; // #540. As the way out: no door and no two steps, the builder starts right there, such as on the walk of a wall.
        internal bool Anywhere => exit is { Item2: Here };
        // The entrance cell and the direction it faces (door or explicit exit/way for doorless plans).
        internal (Cell At,string Side) Entry => exit ?? Pieces.Where(p=>p.Role=="door").Select(p=>(p.At,p.Side)).First();
        // Two steps in front of the door. That place stays free, and the builder starts and ends there.
        internal Cell[] Front
        {
            get
            {
                if (exit is { Item2: Here } start) return new[] {start.Item1,start.Item1};
                var (at,side)=Entry;
                var step=Beside(at,side);
                return new[] {step,Beside(step,side)};
            }
        }
        // Everything the house needs for itself.
        internal IEnumerable<Cell> Space => Pieces.Where(p=>!p.Floor && !p.Ground && !p.Goes).SelectMany(p=>p.Takes())
            .Concat(Floor.SelectMany(c=>new[] {c,c with {Y=c.Y+1},c with {Y=c.Y+2}})).Concat(Front.SelectMany(c=>new[] {c,c with {Y=c.Y+1}})).Distinct();
        internal Dictionary<string,int> Needs => Pieces.Where(p=>!p.Clears).GroupBy(p=>p.Role).ToDictionary(g=>g.Key,g=>g.Count());
    }

    // A building that is only thought through, to see whether somebody can build it on this ground.
    internal sealed class Rehearsal
    {
        readonly System.Func<Cell,Fill> ground;
        readonly System.Func<System.Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways> ways;
        readonly System.Func<Plan,System.Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways> turning; // Null: they look at it from one side only.
        readonly Dictionary<Cell,Fill> seen=new(), built=new();
        readonly List<Piece> doors=new();
        internal int Walks {get;private set;}
        // The parts that were built, as their numbers in the plan, and the blocks to stand on between them.
        internal int[] Order {get;private set;}

        internal System.Func<Piece,int> Rank {get;init;}=p=>p.Stage; // What comes first.
        readonly System.Predicate<Cell> free; // Where they may put a block to stand on.

        // #227. Somebody stands where these parts go. So many others come first, or as many as can.
        internal IReadOnlyCollection<Piece> Later {get;init;}
        internal int Wait {get;init;}
        internal static readonly int[] Waits={24,8,1};

        internal Rehearsal(System.Func<Cell,Fill> ground,System.Func<System.Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways> ways,System.Predicate<Cell> free=null)
        {
            this.ground=ground;
            this.ways=ways;
            this.free=free ?? (_=>true);
        }
        // #227. Many parts could come next just as well, and then it depends on the compass which one does. That decides whether they
        // get around a tall house to the end: what works when it looks north can fail when it looks east. So somebody who is stuck
        // looks at it from the other sides too. Ways is for a building that is turned.
        internal Rehearsal(System.Func<Cell,Fill> ground,System.Func<Plan,System.Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways> ways,System.Predicate<Cell> free=null)
            : this(ground,(System.Func<System.Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways>)null,free) => turning=ways;

        Fill In(Cell c)
        {
            if (built.TryGetValue(c,out var here)) return here;
            return seen.TryGetValue(c,out here) ? here : seen[c]=ground(c);
        }
        // Null when it can be built, or else what nobody gets to. How many are left then. Some parts may stand already.
        internal Piece Build(Plan plan,Cell exit,out int left,IEnumerable<Piece> standing=null,IEnumerable<Cell> steps=null)
        {
            exit=new Ground(In).Stand(exit);
            var (stand,high)=((standing ?? Array.Empty<Piece>()).ToArray(),(steps ?? Array.Empty<Cell>()).ToArray());
            var stuck=Try(plan,turning==null ? ways : (fill,more,from)=>turning(plan,fill,more,from),exit,out left,stand,high);
            for (int quarters=1;turning!=null && stuck!=null && quarters<4;quarters++)
                if (Turned(quarters,plan,exit,stand,high) is { } order) { Order=order; left=0; return null; }
            return stuck;
        }

        internal Ways From(Cell start) => ways(In,doors,start);

        // The order that somebody finds when everything is turned, or null.
        int[] Turned(int quarters,Plan plan,Cell exit,Piece[] standing,Cell[] steps)
        {
            var at=plan.Corner;
            Cell To(Cell c)
            {
                var (x,z,wide,deep)=(c.X-at.X,c.Z-at.Z,plan.Wide,plan.Deep);
                for (int n=0;n<quarters;n++) (x,z,wide,deep)=(deep-1-z,x,deep,wide);
                return new(x,c.Y-at.Y,z);
            }
            Cell Back(Cell c)
            {
                var (x,z,wide,deep)=quarters%2==0 ? (c.X,c.Z,plan.Wide,plan.Deep) : (c.X,c.Z,plan.Deep,plan.Wide);
                for (int n=0;n<quarters;n++) (x,z,wide,deep)=(z,wide-1-x,deep,wide);
                return new(x+at.X,c.Y+at.Y,z+at.Z);
            }
            var there=plan.Moved(new(-at.X,-at.Y,-at.Z)).Turned(quarters);
            var number=plan.Pieces.Select((p,n)=>(p,n)).ToDictionary(p=>p.p,p=>p.n);
            Piece[] Same(IEnumerable<Piece> pieces) => pieces?.Select(p=>there.Pieces[number[p]]).ToArray();
            var mind=new Rehearsal(c=>ground(Back(c)),(fill,more,from)=>turning(there,fill,more,from),c=>free(Back(c))) {Rank=p=>Rank(p with {At=Back(p.At)}),Later=Same(Later),Wait=Wait};
            if (mind.Build(there,To(exit),out _,Same(standing),steps.Select(To))!=null) return null;
            Walks=mind.Walks;
            return mind.Order.Select(n=>n<0 ? Footholds.Number(plan,Back(Footholds.Place(there,n))) : n).ToArray();
        }

        Piece Try(Plan plan,System.Func<System.Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways> ways,Cell exit,out int left,Piece[] standing,Cell[] steps)
        {
            var number=plan.Pieces.Select((p,n)=>(p,n)).ToDictionary(p=>p.p,p=>p.n);
            var order=standing.Select(p=>number[p]).ToList();
            var done=order.ToHashSet();
            doors.AddRange(standing.Where(p=>p.Opens));
            var work=new Construction(In,(fill,more,from)=>ways(fill,doors.Concat(more),from)) {Rank=Rank};
            var me=exit;
            var missing=plan.Pieces.Where((_,n)=>!done.Contains(n)).ToList();
            var high=new List<Cell>(steps); // What they stand on now.
            order.AddRange(high.Select(c=>Footholds.Number(plan,c)));
            HashSet<Cell> own=null;
            bool climbed=false;
            int wait=Later?.Count>0 ? Wait : 0;
            // What goes where one of those has to come away first waits with it.
            var held=(Later ?? Array.Empty<Piece>()).Where(p=>p.Clears).SelectMany(p=>p.Takes()).ToHashSet();
            var after=wait==0 ? null : plan.Pieces.Where(p=>Later.Contains(p) || !p.Clears && p.Takes().Any(held.Contains)).ToHashSet();
            void Go(Cell to) { if (me!=to) Walks++; me=to; }
            bool Down()
            {
                while (high.Count>0)
                {
                    if (work.Take(me,high,exit) is not { } off) return false;
                    Go(off.From);
                    built[off.What.At]=new(true,float.NaN);
                    high.Remove(off.What.At);
                    order.Add(Footholds.Number(plan,off.What.At));
                }
                return true;
            }
            while ((left=missing.Count)>0)
            {
                if (high.Count>0 && missing.All(p=>p.NeedsClearFloor) && !Down()) return missing[0];
                if (work.Next(me,wait>0 ? missing.Where(p=>!after.Contains(p)) : missing,exit) is not { } move)
                {
                    if (wait==Wait && wait>0) return missing[0]; // Nothing else can come before it.
                    if (wait>0) { wait=0; continue; }
                    var ready=work.Ready(missing).ToArray();
                    var stuck=ready.FirstOrDefault() ?? missing[0];
                    own??=plan.Pieces.Where(p=>!p.Clears).SelectMany(p=>p.Takes()).ToHashSet();
                    if (climbed || ready.Length==0 || stuck.NeedsClearFloor || !Down() || work.Climb(ready,exit,c=>!own.Contains(c) && free(c)) is not { } up) return stuck;
                    foreach (var step in up)
                    {
                        if (work.Next(me,new[] {Footholds.Piece(step)},exit) is not { } lay) return stuck;
                        Go(lay.From);
                        built[step]=Construction.Put(lay.What);
                        high.Add(step);
                        order.Add(Footholds.Number(plan,step));
                    }
                    climbed=true;
                    continue;
                }
                climbed=false;
                if (wait>0) wait--;
                Go(move.From);
                var put=Construction.Put(move.What);
                foreach (var cell in move.What.Takes()) built[cell]=put;
                if (move.What.Opens) doors.Add(move.What);
                missing.Remove(move.What);
                order.Add(number[move.What]);
            }
            if (!Down()) return plan.Pieces[^1];
            Order=order.ToArray();
            return null;
        }
    }

    // What to put down next, and from where. Someone builds from the ground up, without a ladder, and never closes
    // themself in. Fill says what each cell holds now, and ways gives everywhere they can go from a cell. Both are
    // asked again after every piece.
    internal sealed partial class Construction
    {
        // Everywhere they can go around a building, also when some more pieces stand. Gate: a door that somebody opens on that side, which are north,
        // east, south and west. This does not know the game, so that the checks walk by the same rules.
        static readonly (int X,int Z)[] Sides={(0,-1),(1,0),(0,1),(-1,0)};
        internal static Ways Around(Plan plan,System.Func<Cell,Fill> fill,IEnumerable<Piece> more,Cell from,float height=float.NaN,System.Func<Ground,Cell,float,int,(Cell At,Cell Exit)?> gate=null)
        {
            const int margin=6;
            var ground=new Ground(fill);
            var doors=more.Where(p=>p.Opens).ToDictionary(p=>p.At,p=>p.Side is "north" or "south");
            var (low,high)=(plan.Corner,new Cell(plan.Corner.X+plan.Wide,plan.Corner.Y+plan.High,plan.Corner.Z+plan.Deep));
            bool Inside(Cell c) => c.X>=low.X-margin && c.X<high.X+margin && c.Z>=low.Z-margin && c.Z<high.Z+margin && Math.Abs(c.Y-low.Y)<=plan.High+margin;
            var links=new List<Ways.Link>(4); // The same one for every cell.
            IEnumerable<Ways.Link> Links(Cell c)
            {
                links.Clear();
                float level=ground.Feet(c);
                if (float.IsNaN(level)) level=c==from && !float.IsNaN(height) ? height : c.Y;
                for (int n=0;n<4;n++)
                {
                    var (x,z)=Sides[n]; var side=new Cell(c.X+x,c.Y,c.Z+z);
                    if (!Inside(side)) continue;
                    if (ground.Step(c,level,x,z) is { } next) links.Add(new(next));
                    else if (doors.TryGetValue(side,out bool along) || level>c.Y+.75f && doors.TryGetValue(side=side with {Y=side.Y+1},out along)) // From a path up to the door.
                    {
                        var far=ground.Stand(new(2*side.X-c.X,side.Y,2*side.Z-c.Z));
                        if (along==(side.X==c.X) && !float.IsNaN(ground.Feet(far))) links.Add(new(far,2,side));
                    }
                    else if (gate?.Invoke(ground,c,level,n) is { } door) links.Add(new(door.Exit,2,door.At));
                }
                return links;
            }
            return new(from,Links,4000);
        }

        internal const float Arm=4.5f, Eye=1.6f; // As far as a player reaches.
        internal readonly record struct Move(Piece What,Cell From)
        {
            internal bool Away {get;init;} // A block that they stood on comes away.
        }
        internal System.Func<Piece,int> Rank {get;init;}=p=>p.Stage;
        readonly System.Func<Cell,Fill> fill;
        readonly System.Func<System.Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways> ways;

        internal Construction(System.Func<Cell,Fill> fill,System.Func<System.Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways> ways)
        {
            this.fill=fill;
            this.ways=ways;
        }

        // The pieces that can come now: the lowest level first, and only against something that already stands.
        internal IEnumerable<Piece> Ready(IEnumerable<Piece> missing)
        {
            var left=missing.ToArray();
            if (left.Length==0) return left;
            int stage=left.Min(Rank);
            var next=left.Where(p=>Rank(p)==stage).ToArray();
            if (next[0].Clears) // From the top.
            {
                next=next.Where(p=>p.Clears).ToArray();
                return next.Where(p=>p.At.Y==next.Max(n=>n.At.Y)).ToArray();
            }
            left=next.Where(p=>!p.Clears && Around(p.At).Any(c=>!fill(c).Clear)).ToArray();
            if (left.Length==0) left=next.Where(p=>!p.Clears && Material.Roof(p.Role) && Slope(p.At).Any(c=>!fill(c).Clear)).ToArray();
            if (left.Length==0) return left;
            int low=left.Min(p=>p.At.Y); // What hangs down from something higher has to wait for it.
            left=left.Where(p=>p.At.Y==low).ToArray();
            // A flat roof begins on the walls and closes in the middle. The other way round nobody gets to its edge any more.
            var edge=left.Where(p=>p.Role=="flatroof" && !fill(p.At with {Y=p.At.Y-1}).Open).ToArray();
            return edge.Length>0 ? edge : left;
        }
        // The next row of a roof is one higher or lower, and that is enough to hold on to.
        static IEnumerable<Cell> Slope(Cell c) => from y in new[] {-1,1} from x in new[] {-1,0,1} from z in new[] {-1,0,1} select new Cell(c.X+x,c.Y+y,c.Z+z);
        static IEnumerable<Cell> Around(Cell c) => Ways.Sides(c).Append(c with {Y=c.Y-1}).Append(c with {Y=c.Y+1});

        // #706. Where they get back to at the end. That is where they have stopped. When something in front of the building lies in their way, this can be a place where a part
        // of it goes, and then that part could never come. Then it is the nearest place to the front that stays free.
        internal Cell WayOut(Plan plan,Cell me,Cell front)
        {
            var goes=plan.Pieces.SelectMany(p=>p.Takes()).ToHashSet();
            bool Stays(Cell c) => !goes.Contains(c) && !goes.Contains(c with {Y=c.Y+1}) && !(plan.Pieces.Any(p=>p.Digs && p.At==c with {Y=c.Y-1}));
            if (Stays(me)) return me;
            var ground=new Ground(fill);
            int Off(Cell c) => Math.Abs(c.X-front.X)+Math.Abs(c.Y-front.Y)+Math.Abs(c.Z-front.Z);
            var near=ways(fill,Array.Empty<Piece>(),me).Nearest().Where(c=>Stays(c) && !float.IsNaN(ground.Feet(c))).ToArray();
            return near.Length==0 ? me : near.MinBy(Off);
        }

        // #706. Where the builder returns to after placing parts. If a missing part occupies where they stopped (or clears the block
        // under their feet, or they have no footing there), choose the nearest reachable clear cell to the front of the site.
        internal Cell Exit(Cell me,Cell front,IEnumerable<Piece> missing)
        {
            var left=missing as IReadOnlyCollection<Piece> ?? missing.ToArray();
            var taken=left.Where(p=>!p.Clears).SelectMany(p=>p.Takes()).ToHashSet();
            var cleared=left.Where(p=>p.Clears).Select(p=>p.At).ToHashSet();
            bool Clear(Cell c) => !taken.Contains(c) && !taken.Contains(c with {Y=c.Y+1}) && !cleared.Contains(c) && !cleared.Contains(c with {Y=c.Y-1});
            var ground=new Ground(fill);
            if (!float.IsNaN(ground.Feet(me)) && Clear(me)) return me;
            static long Dist2(Cell a,Cell b) { long dx=a.X-b.X, dy=a.Y-b.Y, dz=a.Z-b.Z; return dx*dx+dy*dy+dz*dz; }
            var best=ways(fill,Array.Empty<Piece>(),me).Everywhere()
                .Where(kv=>!float.IsNaN(ground.Feet(kv.Key)) && Clear(kv.Key))
                .OrderBy(kv=>Dist2(kv.Key,front)).ThenBy(kv=>kv.Value)
                .ThenBy(kv=>kv.Key.X).ThenBy(kv=>kv.Key.Y).ThenBy(kv=>kv.Key.Z)
                .Select(kv=>(Cell?)kv.Key).FirstOrDefault();
            return best ?? me;
        }

        // #876. Whether they still get from here to the place where they return to. Somebody else may have dug or built there since.
        internal bool Returns(Cell me,Cell exit) => me==exit || ways(fill,Array.Empty<Piece>(),me).To(exit)!=null;

        // The piece with the shortest way to it, or null. Afterwards they can still get to the exit.
        internal Move? Next(Cell me,IEnumerable<Piece> missing,Cell exit)
        {
            var ready=Ready(missing).ToList();
            var ground=new Ground(fill);
            foreach (var cell in ways(fill,Array.Empty<Piece>(),me).Nearest())
            {
                float feet=ground.Feet(cell);
                if (float.IsNaN(feet)) continue;
                foreach (var piece in ready.OrderBy(p=>Math.Abs(p.At.X-cell.X)+Math.Abs(p.At.Z-cell.Z)))
                {
                    if (piece.Takes().Any(t=>t==cell || t==cell with {Y=cell.Y+1} || t==cell with {Y=cell.Y-1}) || !Sees(cell,feet,piece.At)) continue;
                    var takes=piece.Takes().ToHashSet();
                    var put=Put(piece);
                    Fill Then(Cell c) => takes.Contains(c) ? put : fill(c);
                    if (!float.IsNaN(new Ground(Then).Feet(cell)) && ways(Then,new[] {piece},cell).To(exit)!=null && Frees(Then,new[] {piece},exit)) return new(piece,cell);
                }
            }
            return null;
        }

        // Nobody stands on a roof or on furniture. A wall can be climbed while it is one block high, and stairs always.
        internal static Fill Put(Piece piece) => piece.Clears ? new(true,float.NaN) : new(false,piece.Floor || Material.Firm(piece.Role) ? 1 : float.NaN);

        // From these feet the cell is in reach, and nothing stands in between.
        internal bool Sees(Cell stand,float feet,Cell cell)
        {
            // Seen from the cell where they stand, so that it is the same everywhere in the world.
            var eye=(X:.5f,Y:feet-stand.Y+Eye,Z:.5f);
            cell=new(cell.X-stand.X,cell.Y-stand.Y,cell.Z-stand.Z);
            var (dx,dy,dz)=(Gap(eye.X,cell.X),Gap(eye.Y,cell.Y),Gap(eye.Z,cell.Z));
            return dx*dx+dy*dy+dz*dz<=Arm*Arm && points.Any(p=>Clear(stand,eye,(cell.X+p.X,cell.Y+p.Y,cell.Z+p.Z),cell));
        }
        static float Gap(float eye,int from) => Math.Max(0,Math.Max(from-eye,eye-from-1));
        // The middle of a cell and of each of its faces.
        static readonly (float X,float Y,float Z)[] points={(.5f,.5f,.5f),(.5f,.02f,.5f),(.5f,.98f,.5f),(.02f,.5f,.5f),(.98f,.5f,.5f),(.5f,.5f,.02f),(.5f,.5f,.98f)};

        // It never asks at the corner of a cell itself. That one belongs to the cell on one side, and then somebody would see less to
        // the east than to the west. Nobody sees through between two blocks that touch there.
        bool Clear(Cell stand,(float X,float Y,float Z) a,(float X,float Y,float Z) b,Cell goal)
        {
            bool Free(int x,int y,int z) => fill(new(stand.X+x,stand.Y+y,stand.Z+z)).Clear;
            var last=new Cell(0,(int)MathF.Floor(a.Y),0);
            const int steps=64; // With 48 one of them lies on the edge of a cell four further, and which one that is depends on the compass.
            for (int n=0;n<steps;n++)
            {
                float t=(n+.5f)/steps;
                var at=new Cell((int)MathF.Floor(a.X+(b.X-a.X)*t),(int)MathF.Floor(a.Y+(b.Y-a.Y)*t),(int)MathF.Floor(a.Z+(b.Z-a.Z)*t));
                if (at.X!=last.X && at.Z!=last.Z && !Free(at.X,at.Y,last.Z) && !Free(last.X,at.Y,at.Z)) return false;
                if (at==goal) return true;
                if (!Free(at.X,at.Y,at.Z)) return false;
                last=at;
            }
            return true;
        }
    }
}
