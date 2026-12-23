using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VillageSample
{
    // One thing to put down, at its cell in the plan. A bed also takes the cell on its Side, and a door the one above.
    // Side is where a roof rises to, where the foot of a bed lies, and where a door or a chest faces.
    internal sealed record Piece(Cell At,string Role,string Side="")
    {
        internal bool Last => Role is not ("wall" or "window" or "roof" or "ridge" or "valley" or "hip"); // Put in when the house stands.
        internal IEnumerable<Cell> Takes() => Role switch
        {
            "door" => new[] {At,At with {Y=At.Y+1}},
            "bed" => new[] {At,Plan.Beside(At,Side)},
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

        // #197. A house that a villager thought of, as text. Ground marks the cells inside its walls and under them.
        internal static string Draw(string name,Piece[] pieces,IEnumerable<Cell> ground,Cell exit)
        {
            var all=pieces.SelectMany(p=>p.Takes().Select(c=>(At:c,What:p))).ToArray();
            var inside=ground.ToArray();
            var cells=all.Select(a=>a.At).Concat(inside).ToArray();
            var (x0,z0,x1,z1,y1)=(cells.Min(c=>c.X),cells.Min(c=>c.Z),cells.Max(c=>c.X),cells.Max(c=>c.Z),cells.Max(c=>c.Y));
            const string letters="#oDbc><|ABCEFGHIJKLMNOPQRSTUVWXYZadefghijklmnpqrstuvwxyz0123456789+-*=%&@!?;:,()[]{}^~";
            var signs=new Dictionary<string,char>();
            char[][] Map(char c) => Enumerable.Range(z0,z1-z0+1).Select(_=>Enumerable.Repeat(c,x1-x0+1).ToArray()).ToArray();
            var levels=Enumerable.Range(0,y1+1).Select(_=>Map('.')).ToArray();
            var map=Map('.');
            foreach (var c in inside) map[c.Z-z0][c.X-x0]='#';
            foreach (var (at,p) in all)
            {
                string what=p.Side=="" ? p.Role : p.Role+" "+p.Side;
                if (!signs.TryGetValue(what,out char sign)) signs[what]=sign=letters[signs.Count];
                levels[at.Y][at.Z-z0][at.X-x0]=at==p.At ? sign : '"';
            }
            string[] Rows(char[][] m) => m.Select(r=>new string(r)).ToArray();
            return JsonSerializer.Serialize(new {name,signs=signs.ToDictionary(s=>s.Value.ToString(),s=>s.Key),levels=levels.Select(Rows),ground=Rows(map),exit=new[] {exit.X-x0,exit.Y,exit.Z-z0}});
        }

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
                        pieces.Add(new(new(x,y,z),signs[sign][0],signs[sign].ElementAtOrDefault(1) ?? ""));
                    }
            var taken=pieces.SelectMany(p=>p.Takes()).ToArray();
            Fair(taken.Distinct().Count()==taken.Length,"has two things in one place");
            Fair(taken.All(c=>c.X>=0 && c.X<wide && c.Y>=0 && c.Y<levels.Length && c.Z>=0 && c.Z<deep),"has something outside its edges");
            Fair(taken.Except(pieces.Select(p=>p.At)).All(c=>levels[c.Y][c.Z][c.X]=='"'),"does not mark the other half of a bed or door");
            var plan=new Plan {Name=name,Pieces=pieces.ToArray(),Wide=wide,Deep=deep,High=levels.Length};
            if (file.TryGetProperty("ground",out var ground))
            {
                var rows=ground.EnumerateArray().Select(r=>r.GetString()).ToArray();
                plan.floor=(from z in Enumerable.Range(0,deep) from x in Enumerable.Range(0,wide) where rows[z][x]!='.' select new Cell(x,0,z)).ToArray();
            }
            if (file.TryGetProperty("exit",out var way) && way.EnumerateArray().Select(n=>n.GetInt32()).ToArray() is var e)
            {
                var door=pieces.FirstOrDefault(p=>p.Role=="door" && p.At==new Cell(e[0],e[1],e[2]));
                Fair(door!=null,"has no door at its exit");
                plan.exit=(door.At,door.Side);
            }
            return plan;
        }

        // A quarter turn clockwise, seen from above.
        internal Plan Turned() => new()
        {
            Name=Name, Wide=Deep, Deep=Wide, High=High,
            Pieces=Pieces.Select(p=>new Piece(Turn(p.At),p.Role,Turn(p.Side))).ToArray(),
            floor=floor?.Select(Turn).ToArray(), exit=exit is { } e ? (Turn(e.At),Turn(e.Side)) : null
        };
        Cell Turn(Cell c) => new(Deep-1-c.Z,c.Y,c.X);
        static string Turn(string side) => side=="" ? "" : sides[(Array.IndexOf(sides,side)+1)%4];
        // The same building with its corner here.
        internal Plan Moved(Cell to) => new() {Name=Name, Wide=Wide, Deep=Deep, High=High, Corner=to,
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
        // Two steps in front of the door. That place stays free, and the builder starts and ends there.
        internal Cell[] Front
        {
            get
            {
                var (at,side)=exit ?? Pieces.Where(p=>p.Role=="door").Select(p=>(p.At,p.Side)).First();
                var step=Beside(at,side);
                return new[] {step,Beside(step,side)};
            }
        }
        // Everything the house needs for itself.
        internal IEnumerable<Cell> Space => Pieces.SelectMany(p=>p.Takes())
            .Concat(Floor.SelectMany(c=>new[] {c,c with {Y=c.Y+1},c with {Y=c.Y+2}})).Concat(Front.SelectMany(c=>new[] {c,c with {Y=c.Y+1}})).Distinct();
        internal Dictionary<string,int> Needs => Pieces.GroupBy(p=>p.Role).ToDictionary(g=>g.Key,g=>g.Count());
    }

    // A building that is only thought through, to see whether somebody can build it on this ground.
    internal sealed class Rehearsal
    {
        readonly System.Func<Cell,Fill> ground;
        readonly System.Func<System.Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways> ways;
        readonly Dictionary<Cell,Fill> seen=new(), built=new();
        readonly List<Piece> doors=new();
        internal int Walks {get;private set;}
        // The parts that were built, as their numbers in the plan.
        internal int[] Order {get;private set;}

        internal Rehearsal(System.Func<Cell,Fill> ground,System.Func<System.Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways> ways)
        {
            this.ground=ground;
            this.ways=ways;
        }

        Fill In(Cell c)
        {
            if (built.TryGetValue(c,out var here)) return here;
            return seen.TryGetValue(c,out here) ? here : seen[c]=ground(c);
        }
        internal Ways From(Cell start) => ways(In,doors,start);

        // Null when it can be built, or else what nobody gets to. How many are left then. Some parts may stand already.
        internal Piece Build(Plan plan,Cell exit,out int left,IEnumerable<Piece> standing=null)
        {
            var number=plan.Pieces.Select((p,n)=>(p.At,n)).ToDictionary(p=>p.At,p=>p.n);
            var order=(standing ?? Array.Empty<Piece>()).Select(p=>number[p.At]).ToList();
            var done=order.ToHashSet();
            doors.AddRange((standing ?? Array.Empty<Piece>()).Where(p=>p.Role=="door"));
            var work=new Construction(In,(fill,more,from)=>ways(fill,doors.Concat(more),from));
            var me=exit;
            var missing=plan.Pieces.Where((_,n)=>!done.Contains(n)).ToList();
            while ((left=missing.Count)>0)
            {
                if (work.Next(me,missing,exit) is not { } move) return work.Ready(missing).FirstOrDefault() ?? missing[0];
                if (me!=move.From) Walks++;
                me=move.From;
                var put=Construction.Put(move.What);
                foreach (var cell in move.What.Takes()) built[cell]=put;
                if (move.What.Role=="door") doors.Add(move.What);
                missing.Remove(move.What);
                order.Add(number[move.What.At]);
            }
            Order=order.ToArray();
            return null;
        }
    }

    // What to put down next, and from where. Someone builds from the ground up, without a ladder, and never closes
    // themself in. Fill says what each cell holds now, and ways gives everywhere they can go from a cell. Both are
    // asked again after every piece.
    internal sealed class Construction
    {
        internal const float Arm=4.5f, Eye=1.6f; // As far as a player reaches.
        internal readonly record struct Move(Piece What,Cell From);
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
            if (left.Any(p=>!p.Last)) left=left.Where(p=>!p.Last).ToArray();
            if (left.Length==0) return left;
            int low=left.Min(p=>p.At.Y);
            return left.Where(p=>p.At.Y==low && Around(p.At).Any(c=>!fill(c).Open));
        }
        static IEnumerable<Cell> Around(Cell c) => Ways.Sides(c).Append(c with {Y=c.Y-1}).Append(c with {Y=c.Y+1});

        // The piece with the shortest way to it, or null. Afterwards they can still get to the exit.
        internal Move? Next(Cell me,IEnumerable<Piece> missing,Cell exit)
        {
            var ready=Ready(missing).ToList();
            var ground=new Ground(fill);
            foreach (var (cell,_) in ways(fill,Array.Empty<Piece>(),me).Everywhere().OrderBy(n=>n.Value).ThenBy(n=>n.Key.X).ThenBy(n=>n.Key.Z))
            {
                float feet=ground.Feet(cell);
                if (float.IsNaN(feet)) continue;
                foreach (var piece in ready.OrderBy(p=>Math.Abs(p.At.X-cell.X)+Math.Abs(p.At.Z-cell.Z)))
                {
                    if (piece.Takes().Any(t=>t==cell || t==cell with {Y=cell.Y+1}) || !Sees(cell,feet,piece.At)) continue;
                    var takes=piece.Takes().ToHashSet();
                    var put=Put(piece);
                    Fill Then(Cell c) => takes.Contains(c) ? put : fill(c);
                    if (!float.IsNaN(new Ground(Then).Feet(cell)) && ways(Then,new[] {piece},cell).To(exit)!=null) return new(piece,cell);
                }
            }
            return null;
        }

        // Nobody stands on a roof or on furniture. A wall can be climbed while it is one block high.
        internal static Fill Put(Piece piece) => new(false,piece.Role is "wall" or "window" ? 1 : float.NaN);

        // From these feet the cell is in reach, and nothing stands in between.
        internal bool Sees(Cell stand,float feet,Cell cell)
        {
            var eye=(X:stand.X+.5f,Y:feet+Eye,Z:stand.Z+.5f);
            var (dx,dy,dz)=(Gap(eye.X,cell.X),Gap(eye.Y,cell.Y),Gap(eye.Z,cell.Z));
            return dx*dx+dy*dy+dz*dz<=Arm*Arm && points.Any(p=>Clear(eye,(cell.X+p.X,cell.Y+p.Y,cell.Z+p.Z),cell));
        }
        static float Gap(float eye,int from) => Math.Max(0,Math.Max(from-eye,eye-from-1));
        // The middle of a cell and of each of its faces.
        static readonly (float X,float Y,float Z)[] points={(.5f,.5f,.5f),(.5f,.02f,.5f),(.5f,.98f,.5f),(.02f,.5f,.5f),(.98f,.5f,.5f),(.5f,.5f,.02f),(.5f,.5f,.98f)};

        bool Clear((float X,float Y,float Z) a,(float X,float Y,float Z) b,Cell goal)
        {
            const int steps=48;
            for (int n=0;n<=steps;n++)
            {
                float t=n/(float)steps;
                var at=new Cell((int)MathF.Floor(a.X+(b.X-a.X)*t),(int)MathF.Floor(a.Y+(b.Y-a.Y)*t),(int)MathF.Floor(a.Z+(b.Z-a.Z)*t));
                if (at==goal) return true;
                if (!fill(at).Open) return false;
            }
            return true;
        }
    }
}
