using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // What is in one cell, as far as rooms go. Furniture does not close a room, and a door always does.
    internal enum Stuff { Air, Thing, Wall, Door, Stairs, Ladder, Fence, Gate }

    // The world as the finder sees it. Faces are north, east, south, west, up and down, from 0 to 5.
    // Open: nothing but the sky is over a cell. Sun: daylight falls into it from above, also through glass.
    // Cools: a wall that keeps a cellar cold. Name: what a piece of furniture is, such as "bed".
    internal sealed record View(System.Func<Cell,Stuff> At,System.Func<Cell,bool> Open,System.Func<Cell,bool> Sun,System.Func<Cell,bool> Cools,System.Func<Cell,string> Name)
    {
        static readonly (int X,int Y,int Z)[] faces={(0,0,-1),(1,0,0),(0,0,1),(-1,0,0),(0,1,0),(0,-1,0)};
        internal static Cell To(Cell c,int face,int far=1) => new(c.X+faces[face].X*far,c.Y+faces[face].Y*far,c.Z+faces[face].Z*far);
        internal static int Back(int face) => face>3 ? 9-face : face^2;
        internal static Cell Up(Cell c,int n=1) => c with {Y=c.Y+n};
        // Air goes through it.
        internal bool Airy(Cell c) => At(c) is Stuff.Air or Stuff.Thing or Stuff.Ladder or Stuff.Fence or Stuff.Gate;
        // The cells beside it, also a step higher or lower.
        internal static IEnumerable<Cell> Beside(Cell c) => Enumerable.Range(0,4).SelectMany(f=>new[] {0,1,-1}.Select(y=>Up(To(c,f),y)));
    }

    // Where a room is not closed. What is roof, wall or door.
    internal sealed record Gap(string What,Cell At);

    // Closed has walls and a roof. Roofless has walls that are at least as high as a person. A shelter is only a roof, and a yard only a fence.
    internal enum Cover { Closed, Roofless, Shelter, Yard }

    // One room: every cell of its floor, also below furniture, and what stands or hangs in it.
    internal sealed class RoomShape
    {
        internal Cover Cover;
        internal HashSet<Cell> Floor=new();
        internal List<(string Name,Cell At)> Things=new();
        internal Dictionary<Cell,int> Tall=new(); // How high it is over each cell of the floor.
        internal int Air, High, Lit, Cool, Warm; // Lit: how many columns get daylight from above. Cool and Warm count the faces of its walls.
        internal (int X,int Z) Size => (Floor.Max(c=>c.X)-Floor.Min(c=>c.X)+1,Floor.Max(c=>c.Z)-Floor.Min(c=>c.Z)+1);
        internal int Count(string name) => Things.Count(t=>t.Name==name);
        // A cell near the middle, always the same one.
        internal Cell Middle { get { double x=Floor.Average(c=>c.X), z=Floor.Average(c=>c.Z); return Floor.OrderBy(c=>(c.X-x)*(c.X-x)+(c.Z-z)*(c.Z-z)).ThenBy(c=>c.X).ThenBy(c=>c.Z).ThenBy(c=>c.Y).First(); } }
    }

    // A way from one room into another, or outside when B is -1. Kind is door, doorway, stairs or ladder.
    // Out is where somebody stands who comes from outside.
    internal sealed record RoomLink(int A,int B,string Kind,Cell At,Cell? Out=null);

    // Rooms that somebody gets to without going outside.
    internal sealed class BuildingShape
    {
        internal List<RoomShape> Rooms=new();
        internal List<RoomLink> Links=new();
        internal List<Gap> Gaps=new();
        internal int Stairs(int room) => Links.Count(l=>(l.A==room || l.B==room) && l.Kind=="stairs");
        internal int Outside(int room) => Links.Count(l=>(l.A==room && l.B<0 || l.B==room && l.A<0) && l.Kind=="door");
        internal int Doors(int room) => Links.Count(l=>(l.A==room || l.B==room) && l.Kind!="ladder");
    }

    // #216. Finds the rooms behind doors. It starts at a door and follows the air until walls, floor and roof close it.
    // The game counts a house with open doorways as one room. Here every doorway, floor and flight of stairs parts it.
    internal sealed class RoomFinder
    {
        internal const int Reach=40;
        const int Most=12000, Holes=6, Yard=24;
        readonly View view;
        readonly HashSet<Cell> wide=new(); // The same for a roof that is too wide for one shelter.
        readonly HashSet<Cell> nowhere=new(); // Open ground, so that a field is not looked at once for each of its beds.
        internal RoomFinder(View view) { this.view=view; }

        sealed class Space { internal HashSet<Cell> Air=new(); internal Cover Cover; internal List<Gap> Gaps=new(); }

        bool Passable(Cell c) => view.At(c) is Stuff.Air or Stuff.Thing or Stuff.Ladder || view.At(c) == Stuff.Stairs && view.Airy(View.Up(c));
        Cell StepIn(Cell c) => view.At(c) == Stuff.Stairs ? View.Up(c) : c;

        // Every building that these doors and gates lead into, and every shelter or yard around one of the things.
        internal List<BuildingShape> Find(IEnumerable<Cell> doors,IEnumerable<Cell> things=null)
        {
            var spaces=new List<Space>(); var outside=new HashSet<Cell>(); var sides=new Dictionary<Cell,(int A,int B)>();
            int At(Cell c,bool shelter=false)
            {
                if (!view.Airy(c) || view.At(c) is Stuff.Fence or Stuff.Gate) return -1;
                int known=spaces.FindIndex(s=>s.Air.Contains(c));
                if (known>=0) return known;
                if (!shelter && outside.Contains(c)) return -1;
                if ((shelter ? Shelter(c) : Closed(c)) is not { } space) { if (!shelter) outside.Add(c); return -1; }
                // Through a hole in a wall the porch and the room behind it are one space. Then the one with fewer holes is right.
                if (space.Gaps.Count>0 && spaces.FindIndex(s=>s.Air.Overlaps(space.Air)) is >=0 and var same)
                {
                    if (spaces[same].Gaps.Count<=space.Gaps.Count) { outside.Add(c); return -1; }
                    spaces[same]=space; return same;
                }
                spaces.Add(space);
                return spaces.Count-1;
            }
            foreach (var door in doors.Distinct().OrderBy(d=>d.X).ThenBy(d=>d.Z).ThenBy(d=>d.Y).ToArray())
                if (Through(door) is { } f) sides[door]=(At(StepIn(View.To(door,f))),At(StepIn(View.To(door,View.Back(f)))));
            foreach (var thing in (things ?? Enumerable.Empty<Cell>()).Distinct().OrderBy(d=>d.X).ThenBy(d=>d.Z).ThenBy(d=>d.Y)) At(thing,true);
            // A door can also lead into a shelter.
            foreach (var (door,(a,b)) in sides.ToArray())
            {
                int f=Through(door).Value;
                int Known(Cell c) => spaces.FindIndex(s=>s.Air.Contains(c));
                sides[door]=(a<0 ? Known(StepIn(View.To(door,f))) : a,b<0 ? Known(StepIn(View.To(door,View.Back(f)))) : b);
            }

            // Spaces with a door between them are one building.
            var group=Enumerable.Range(0,spaces.Count).ToArray();
            int Root(int n) { while (group[n]!=n) n=group[n]; return n; }
            foreach (var (a,b) in sides.Values) if (a>=0 && b>=0) { int p=Root(a), q=Root(b); group[Math.Max(p,q)]=Math.Min(p,q); }
            var found=new List<BuildingShape>();
            foreach (var part in Enumerable.Range(0,spaces.Count).GroupBy(Root).OrderBy(g=>g.Key))
            {
                var b=new BuildingShape(); var of=new Dictionary<Cell,int>(); var stairOf=new Dictionary<Cell,int[]>(); // Which room a cell of floor belongs to.
                foreach (int n in part) { b.Gaps.AddRange(spaces[n].Gaps); Split(spaces[n],b,of,stairOf); }
                foreach (var (door,(s,t)) in sides.Where(d=>d.Value.A>=0 && part.Contains(d.Value.A) || d.Value.B>=0 && part.Contains(d.Value.B)))
                {
                    var rooms=View.Beside(door).Where(of.ContainsKey).Select(c=>of[c]).Distinct().OrderBy(r=>r).ToList();
                    int f=Through(door).Value;
                    Cell? free=s<0 ? View.To(door,f) : t<0 ? View.To(door,View.Back(f)) : null;
                    if (rooms.Count==0 || free==null && rooms.Count<2)
                    {
                        foreach (var c in View.Beside(door))
                            if (stairOf.TryGetValue(c,out var via))
                            {
                                var candidates=via.Where(r=>b.Rooms[r].Floor.Count>0).ToArray();
                                if (candidates.Length==0) continue;
                                int pick=candidates.OrderBy(r=>b.Rooms[r].Floor.Min(p=>Math.Abs(p.X-door.X)+Math.Abs(p.Z-door.Z)+Math.Abs(p.Y-door.Y))).ThenByDescending(r=>b.Rooms[r].Floor.Count).ThenBy(r=>ShapeKey(b.Rooms[r].Floor),StringComparer.Ordinal).ThenBy(r=>r).First();
                                if (!rooms.Contains(pick)) rooms.Add(pick);
                            }
                    }
                    if (rooms.Count>0) b.Links.Add(new(rooms[0],free!=null || rooms.Count<2 ? -1 : rooms[1],"door",door,free!=null || rooms.Count<2 ? free : null));
                }
                Prune(b);
                if (b.Rooms.Count>0) found.Add(b);
            }
            return found;
        }

        // The way through a door or gate: a wall or a fence is on two sides of it, and nothing on the other two.
        int? Through(Cell door)
        {
            bool Free(int f) => Passable(View.To(door,f));
            int f=Free(0) && Free(2) ? Free(1) && Free(3) ? -1 : 0 : Free(1) && Free(3) ? 1 : -1;
            return f<0 ? null : f;
        }

        // ---- Spaces

        // Under the open sky, and not just below a hole in a roof.
        bool Free(Cell c) => view.Open(c) && Enumerable.Range(0,4).All(f=>view.Open(View.To(c,f)) && view.Open(View.To(c,f,2)));

        Space Closed(Cell start)
        {
            var holes=new HashSet<Cell>(); var gaps=new List<Gap>();
            while (!Free(start) && holes.Count<=Holes)
            {
                var (air,way)=Fill(start,holes);
                if (way==null) return air.Count<Math.Max(2,12*gaps.Count) ? null : new() {Air=air,Gaps=gaps};
                // The hole is where nothing gets out any more when it is closed, or else the narrowest place on the way.
                int Walls(Cell c) => Enumerable.Range(0,6).Count(f=>!view.Airy(View.To(c,f)));
                bool Plugs(int n) { holes.Add(way[n]); bool shut=Fill(start,holes).Way==null; holes.Remove(way[n]); return shut; }
                var steps=Enumerable.Range(1,way.Count-1).Where(Plugs).ToArray();
                int hole=(steps.Length>0 ? steps : Enumerable.Range(0,way.Count)).OrderByDescending(n=>Walls(way[n])).ThenByDescending(n=>n).First();
                if (hole==0 || !holes.Add(way[hole])) break;
                var at=way[hole];
                gaps.Add(new(Enumerable.Range(0,4).Count(f=>!view.Airy(View.To(at,f)))>2 ? "roof" : !view.Airy(View.Up(at,-1)) && view.Airy(View.Up(at)) ? "door" : "wall",at));
            }
            return Fenced(start,Reach);
        }

        // Everything that air gets to from here, or the way that it takes to the outside.
        (HashSet<Cell> Air,List<Cell> Way) Fill(Cell start,HashSet<Cell> holes)
        {
            var from=new Dictionary<Cell,Cell> {[start]=start}; var next=new Queue<Cell>(from.Keys);
            while (next.TryDequeue(out var c))
                for (int f=0;f<6;f++)
                {
                    var n=View.To(c,f);
                    if (holes.Contains(n) || from.ContainsKey(n) || !view.Airy(n)) continue;
                    from[n]=c;
                    if (from.Count>Most || Math.Abs(n.X-start.X)>Reach || Math.Abs(n.Z-start.Z)>Reach || Free(n))
                    {
                        var way=new List<Cell> {n};
                        while (way[^1]!=start) way.Add(from[way[^1]]);
                        way.Reverse();
                        return (null,way);
                    }
                    next.Enqueue(n);
                }
            return (from.Keys.ToHashSet(),null);
        }

        bool Ground(Cell c) => view.At(c) is Stuff.Air or Stuff.Thing or Stuff.Ladder && !view.Airy(View.Up(c,-1)) && view.At(View.Up(c,-1)) is not (Stuff.Door or Stuff.Fence or Stuff.Gate);

        // What somebody can walk to under the sky without passing a door or a gate. A yard, or a room without its roof.
        Space Fenced(Cell start,int most)
        {
            for (int n=0;n<2 && !Ground(start);n++) start=View.Up(start,-1);
            if (!Ground(start) || nowhere.Contains(start)) return null;
            var seen=new HashSet<Cell> {start}; var next=new Queue<Cell>(seen); int walls=0, fences=0, inner=0, outer=0;
            var stones=new List<(Cell At,int Walls,int Inner,int Outer)>(); // What stands in the way, to be counted when the whole place is known.
            int west=start.X, east=west, north=start.Z, south=north;
            while (next.TryDequeue(out var c))
            {
                for (int f=0;f<4;f++)
                {
                    var n=View.To(c,f);
                    var step=view.At(n) is Stuff.Fence or Stuff.Gate ? default(Cell?) : new[] {0,1,-1,-2}.Select(y=>(Cell?)View.Up(n,y)).FirstOrDefault(s=>Ground(s.Value) && view.Airy(View.Up(s.Value)) && (s.Value.Y<=c.Y || view.Airy(View.Up(c,2))));
                    int within=0, beyond=0;
                    if (!view.Airy(n) || view.At(n)==Stuff.Door) // Is there a room behind this wall, or the world?
                        foreach (var behind in new[] {View.To(c,f,2),View.To(c,f,3)}) if (view.Airy(behind)) { if (view.Open(behind)) beyond++; else within++; break; }
                    if (view.At(n)==Stuff.Door) { walls++; inner+=within; outer+=beyond; continue; }
                    if (step is not { } s)
                    {
                        if (!view.Airy(n) || !view.Airy(View.Up(n))) stones.Add((n,1,within,beyond)); else if (view.At(n) is Stuff.Fence or Stuff.Gate) fences++; else { nowhere.UnionWith(seen); return null; } // It goes down here.
                        continue;
                    }
                    if (within+beyond>0) stones.Add((n,0,within,beyond));
                    if (!seen.Add(s)) continue;
                    (west,east,north,south)=(Math.Min(west,s.X),Math.Max(east,s.X),Math.Min(north,s.Z),Math.Max(south,s.Z));
                    if (east-west>=Yard || south-north>=Yard || seen.Count>Yard*Yard/2) { nowhere.UnionWith(seen); return null; }
                    next.Enqueue(s);
                }
            }
            if (seen.Count<4) return null;
            // #862. A basin or a post that stands in the place is no wall of it, and the sky behind it is not the world outside.
            // It is in the middle, or the place goes around it on two sides or more. A wall has it on one side only.
            foreach (var (at,w,i,o) in stones)
                if (!(at.X>west && at.X<east && at.Z>north && at.Z<south) && Enumerable.Range(0,4).Count(f=>seen.Contains(View.To(at,f)))<2) { walls+=w; inner+=i; outer+=o; }
            // A court has rooms on all sides, and a gallery has a railing. Neither of them waits for a roof.
            var space=new Space {Cover=walls>fences*3 && outer*10>=inner ? Cover.Roofless : seen.Count(view.Open)*4<seen.Count ? Cover.Shelter : Cover.Yard};
            foreach (var c in seen) for (int y=0;y<3 && view.Airy(View.Up(c,y));y++) space.Air.Add(View.Up(c,y));
            if (space.Cover==Cover.Roofless) space.Gaps.Add(new("roof",View.Up(start,2)));
            return space;
        }

        // A roof without walls all around, or else the yard that somebody put this into.
        Space Shelter(Cell start)
        {
            var foot=start; for (int n=0;n<2 && !Ground(foot);n++) foot=View.Up(foot,-1);
            if (wide.Contains(foot)) return null;
            if (Closed(start) is { } space) return space;
            start=foot;
            if (!Ground(start) || view.Open(start)) return null;
            // The overhang of a roof belongs to nothing.
            bool Edge(Cell c) => view.At(c)!=Stuff.Thing && Enumerable.Range(0,4).Any(f=>view.Airy(View.To(c,f)) && view.Open(View.To(c,f)));
            var seen=new HashSet<Cell> {start}; var next=new Queue<Cell>(seen);
            int minX=start.X, maxX=start.X, minZ=start.Z, maxZ=start.Z;
            while (next.TryDequeue(out var c))
                foreach (var n in View.Beside(c).Where(n=>Ground(n) && !view.Open(n) && !Edge(n)))
                {
                    if (!seen.Add(n)) continue;
                    if (n.X<minX) minX=n.X; if (n.X>maxX) maxX=n.X;
                    if (n.Z<minZ) minZ=n.Z; if (n.Z>maxZ) maxZ=n.Z;
                    int narrow=Math.Min(maxX-minX+1,maxZ-minZ+1), broad=Math.Max(maxX-minX+1,maxZ-minZ+1);
                    // #597. Long narrow open workshops (e.g. climbing kilns) reach up to Reach on their long axis,
                    // while forests and caves sprawl wide in both directions or exceed the shelter area cap.
                    if (broad>Reach || (narrow>14 && (Math.Abs(n.X-start.X)>14 || Math.Abs(n.Z-start.Z)>14)) || seen.Count>360) { wide.UnionWith(seen); return null; }
                    next.Enqueue(n);
                }
            if (seen.Count<4) return null;
            space=new() {Cover=Cover.Shelter};
            foreach (var c in seen) for (int y=0;y<9 && view.Airy(View.Up(c,y));y++) space.Air.Add(View.Up(c,y));
            return space;
        }

        // ---- Rooms

        static string ShapeKey(HashSet<Cell> floor)
        {
            if (floor.Count==0) return "";
            int minX=floor.Min(c=>c.X), minY=floor.Min(c=>c.Y), minZ=floor.Min(c=>c.Z);
            var rel=floor.Select(c=>new Cell(c.X-minX,c.Y-minY,c.Z-minZ)).ToArray();
            int maxX=rel.Max(c=>c.X), maxZ=rel.Max(c=>c.Z);
            string best=null;
            for (int mirror=0;mirror<2;mirror++)
                for (int rot=0;rot<4;rot++)
                {
                    var pts=new (int Y,int X,int Z)[rel.Length];
                    for (int i=0;i<rel.Length;i++)
                    {
                        int x=mirror==0 ? rel[i].X : maxX-rel[i].X, z=rel[i].Z, w=maxX, d=maxZ;
                        for (int t=0;t<rot;t++) { (x,z)=(d-z,x); (w,d)=(d,w); }
                        pts[i]=(rel[i].Y,x,z);
                    }
                    Array.Sort(pts);
                    var sb=new System.Text.StringBuilder(pts.Length*6);
                    foreach (var p in pts) sb.Append(p.Y).Append(',').Append(p.X).Append(',').Append(p.Z).Append(';');
                    string s=sb.ToString();
                    if (best==null || string.CompareOrdinal(s,best)<0) best=s;
                }
            return best;
        }

        void Split(Space space,BuildingShape b,Dictionary<Cell,int> of,Dictionary<Cell,int[]> stairOf)
        {
            bool In(Cell c) => space.Air.Contains(c);
            // Where somebody could stand, or where a thing stands. What lies on a table is not on the floor.
            var plan=space.Air.Where(c=>Ground(c) && (In(View.Up(c)) || view.At(c)==Stuff.Thing)).ToHashSet();
            var steps=plan.Where(c=>view.At(View.Up(c,-1))==Stuff.Stairs).ToHashSet();
            plan.ExceptWith(steps);
            // Where stairs turn a corner, the place in between is a part of them.
            foreach (var c in plan.Where(c=>View.Beside(c).Count(steps.Contains)>1 && !View.Beside(c).Any(plan.Contains)).ToArray()) { steps.Add(c); plan.Remove(c); }
            int High(Cell c) { int n=0; while (In(View.Up(c,n))) n++; return n; }

            // A gap in a wall, up to three wide, with something over it. Or a gap of one between two wider places.
            var ways=new HashSet<Cell>();
            if (space.Cover is Cover.Closed or Cover.Roofless)
                foreach (var c in plan)
                    foreach (int along in new[] {0,1}) // The wall runs in this direction.
                    {
                        if (ways.Contains(c)) break;
                        int back=View.Back(along), across=1-along;
                        var run=new List<Cell> {c};
                        var a=View.To(c,along); while (plan.Contains(a) && run.Count<4) { run.Add(a); a=View.To(a,along); }
                        var z=View.To(c,back); while (plan.Contains(z) && run.Count<4) { run.Add(z); z=View.To(z,back); }
                        if (run.Count>3 || run.Any(r=>view.At(r)==Stuff.Thing) || view.At(a)==Stuff.Door || view.At(z)==Stuff.Door) continue;
                        var fore=run.Select(r=>View.To(r,across)).ToArray(); var aft=run.Select(r=>View.To(r,View.Back(across))).ToArray();
                        if (!fore.All(plan.Contains) || !aft.All(plan.Contains)) continue;
                        int high=run.Max(High);
                        bool lintel=high<fore.Min(High) && high<aft.Min(High);
                        bool Wider(Cell s) => plan.Contains(View.To(s,along)) || plan.Contains(View.To(s,back));
                        if (lintel || run.Count==1 && Wider(fore[0]) && Wider(aft[0])) ways.UnionWith(run);
                    }

            int first=b.Rooms.Count;
            foreach (var c in plan.Except(ways).OrderBy(c=>c.Y).ThenBy(c=>c.X).ThenBy(c=>c.Z))
            {
                if (of.ContainsKey(c)) continue;
                int number=b.Rooms.Count; var floor=new HashSet<Cell>(); var next=new Queue<Cell>(); next.Enqueue(c); of[c]=number;
                while (next.TryDequeue(out var here))
                {
                    floor.Add(here);
                    foreach (var n in View.Beside(here)) if (plan.Contains(n) && !ways.Contains(n) && of.TryAdd(n,number)) next.Enqueue(n);
                }
                b.Rooms.Add(new() {Cover=space.Cover,Floor=floor});
            }
            // Doorways and stairs between the rooms. A gap that leads back into the same room is a part of it.
            foreach (var (cells,kind) in new[] {(ways,"doorway"),(steps,"stairs")})
            {
                var left=cells.ToHashSet(); var gaps=new List<(List<Cell> Part,int[] Rooms)>();
                while (left.Count>0)
                {
                    var part=new List<Cell>(); var next=new Queue<Cell>(); var begin=left.OrderBy(l=>l.X).ThenBy(l=>l.Z).ThenBy(l=>l.Y).First(); left.Remove(begin); next.Enqueue(begin);
                    while (next.TryDequeue(out var c)) { part.Add(c); foreach (var n in View.Beside(c)) if (left.Remove(n)) next.Enqueue(n); }
                    var rooms=part.SelectMany(View.Beside).Where(of.ContainsKey).Select(n=>of[n]).Where(r=>r>=first).Distinct().OrderBy(r=>r).ToArray();
                    gaps.Add((part,rooms));
                }
                var one=new Dictionary<int,int>(); int Now(int r) { while (one.TryGetValue(r,out int n)) r=n; return r; }
                // Behind a gap there may be only a nook, such as the place for a shelf. And a row of pillars parts nothing.
                // #606. Choose the next pair by intrinsic geometry and rotation-invariant graph context — never by room number or scan order.
                (int Min, int Max) Span(int r) => (Math.Min(b.Rooms[r].Size.X, b.Rooms[r].Size.Z), Math.Max(b.Rooms[r].Size.X, b.Rooms[r].Size.Z));
                for (bool more=kind=="doorway";more;)
                {
                    more=false;
                    var groups=gaps.Select(g=>(Part:g.Part,Rooms:g.Rooms.Select(Now).Distinct().OrderBy(r=>r).ToArray())).Where(g=>g.Rooms.Length==2)
                        .GroupBy(g=>(A:g.Rooms[0],B:g.Rooms[1])).ToArray();
                    if (groups.Length==0) break;
                    var degrees=new Dictionary<int,int>();
                    foreach (var g in groups)
                    {
                        degrees[g.Key.A]=degrees.GetValueOrDefault(g.Key.A)+1;
                        degrees[g.Key.B]=degrees.GetValueOrDefault(g.Key.B)+1;
                    }
                    var shapeKey=new Dictionary<int,string>();
                    var wl=new Dictionary<int,int>();
                    var initSigs=new Dictionary<int,string>();
                    foreach (int r in degrees.Keys)
                    {
                        string sk=ShapeKey(b.Rooms[r].Floor);
                        shapeKey[r]=sk;
                        initSigs[r]=$"{b.Rooms[r].Floor.Count}:{degrees[r]}:{sk}";
                    }
                    int AssignRanks(Dictionary<int,string> sigs)
                    {
                        var sorted=sigs.Values.Distinct(StringComparer.Ordinal).OrderBy(s=>s,StringComparer.Ordinal).ToList();
                        var map=new Dictionary<string,int>(sorted.Count,StringComparer.Ordinal);
                        for (int i=0;i<sorted.Count;i++) map[sorted[i]]=i;
                        foreach (int r in sigs.Keys) wl[r]=map[sigs[r]];
                        return sorted.Count;
                    }
                    int prevColors=AssignRanks(initSigs);
                    int rounds=Math.Min(degrees.Count,16);
                    for (int round=0;round<rounds;round++)
                    {
                        var nextSigs=new Dictionary<int,string>(degrees.Count);
                        foreach (int r in degrees.Keys)
                        {
                            var adj=new List<string>();
                            foreach (var g in groups)
                            {
                                int other=g.Key.A==r ? g.Key.B : g.Key.B==r ? g.Key.A : -1;
                                if (other>=0) adj.Add($"{wl[other]}:{g.Count()}:{g.Sum(p=>p.Part.Count)}");
                            }
                            adj.Sort(StringComparer.Ordinal);
                            nextSigs[r]=$"{wl[r]}|{string.Join(",",adj)}";
                        }
                        int colors=AssignRanks(nextSigs);
                        if (colors==prevColors && round>0) break;
                        prevColors=colors;
                    }
                    var best=groups.Select(pair=>
                    {
                        int a=pair.Key.A, z=pair.Key.B;
                        int ca=b.Rooms[a].Floor.Count, cz=b.Rooms[z].Floor.Count;
                        int da=degrees.GetValueOrDefault(a), dz=degrees.GetValueOrDefault(z);
                        var sa=Span(a); var sz=Span(z);
                        int cmp=ca!=cz ? ca.CompareTo(cz) : da!=dz ? da.CompareTo(dz) : sa.Min!=sz.Min ? sa.Min.CompareTo(sz.Min) : sa.Max!=sz.Max ? sa.Max.CompareTo(sz.Max) : wl[a]!=wl[z] ? wl[a].CompareTo(wl[z]) : string.CompareOrdinal(shapeKey[a],shapeKey[z]);
                        var (small,large)=cmp<=0 ? (a,z) : (z,a);
                        return (Small:small,Large:large,SCount:b.Rooms[small].Floor.Count,SDeg:degrees.GetValueOrDefault(small),
                            LCount:b.Rooms[large].Floor.Count,LDeg:degrees.GetValueOrDefault(large),GapCount:pair.Count(),GapCells:pair.Sum(p=>p.Part.Count),SSpan:Span(small));
                    })
                    .Where(p=>p.SCount<=3 || p.GapCount>=3)
                    .OrderBy(p=>p.SCount).ThenBy(p=>p.SDeg).ThenByDescending(p=>p.LCount).ThenByDescending(p=>p.LDeg)
                    .ThenByDescending(p=>p.GapCount).ThenByDescending(p=>p.GapCells).ThenBy(p=>p.SSpan.Min).ThenBy(p=>p.SSpan.Max)
                    .ThenBy(p=>wl[p.Small]).ThenBy(p=>wl[p.Large])
                    .ThenBy(p=>shapeKey[p.Small],StringComparer.Ordinal).ThenBy(p=>shapeKey[p.Large],StringComparer.Ordinal)
                    .FirstOrDefault();
                    if (best.SCount==0) break;
                    foreach (var c in b.Rooms[best.Small].Floor) { of[c]=best.Large; b.Rooms[best.Large].Floor.Add(c); }
                    b.Rooms[best.Small].Floor.Clear(); one[best.Small]=best.Large; more=true;
                }
                foreach (var (part,between) in gaps)
                {
                    var rooms=between.Select(Now).Distinct().OrderBy(r=>r).ToArray();
                    if (rooms.Length==1) foreach (var c in part) { of[c]=rooms[0]; b.Rooms[rooms[0]].Floor.Add(c); }
                    if (kind=="stairs" && rooms.Length>0) foreach (var c in part) stairOf[c]=rooms;
                    for (int i=1;i<rooms.Length;i++) b.Links.Add(new(rooms[0],rooms[i],kind,part[0]));
                }
            }
            foreach (var foot in space.Air.Where(c=>view.At(c)==Stuff.Ladder && view.At(View.Up(c,-1))!=Stuff.Ladder))
            {
                var climb=new List<Cell> {foot}; while (view.At(View.Up(climb[^1]))==Stuff.Ladder) climb.Add(View.Up(climb[^1]));
                climb.Add(View.Up(climb[^1]));
                var rooms=climb.SelectMany(c=>Enumerable.Range(0,4).Select(f=>View.To(c,f)).Append(c)).Where(of.ContainsKey).Select(c=>of[c]).Where(r=>r>=first).Distinct().OrderBy(r=>r).ToArray();
                for (int i=1;i<rooms.Length;i++) b.Links.Add(new(rooms[0],rooms[i],"ladder",foot));
            }
            foreach (var room in b.Rooms.Skip(first))
                foreach (var f in room.Floor)
                {
                    int high=High(f);
                    room.Tall[f]=high; room.Air+=high; room.High=Math.Max(room.High,high);
                    if (view.Sun(View.Up(f,high-1))) room.Lit++;
                    for (int y=0;y<high;y++)
                    {
                        var c=View.Up(f,y);
                        if (view.At(c)==Stuff.Thing && view.Name(c) is { } name) room.Things.Add((name,c));
                        for (int s=0;s<4;s++) if (!In(View.To(c,s))) { if (view.Cools(View.To(c,s))) room.Cool++; else room.Warm++; }
                    }
                    foreach (var c in new[] {View.Up(f,-1),View.Up(f,high)}) { if (view.Cools(c)) room.Cool++; else room.Warm++; }
                    if (view.Name(View.Up(f,-1)) is { } soil) room.Things.Add((soil,View.Up(f,-1)));
                    // A hole in the floor, where a potter fires.
                    if (view.At(f)==Stuff.Air && Enumerable.Range(0,4).All(s=>!view.Airy(View.To(f,s)) && room.Floor.Contains(View.Up(View.To(f,s))))) room.Things.Add(("pit",f));
                }
        }

        // Nobody gets to the top of a cupboard or of an inner wall, so that is no room.
        static void Prune(BuildingShape b)
        {
            var reached=b.Rooms.Any(r=>r.Cover is Cover.Shelter or Cover.Yard) && b.Links.Count==0 ? Enumerable.Range(0,b.Rooms.Count).Where(n=>b.Rooms[n].Floor.Count>3).ToHashSet()
                : b.Links.Where(l=>l.Kind=="door").SelectMany(l=>new[] {l.A,l.B}).Where(r=>r>=0).ToHashSet();
            for (int before=-1;before!=reached.Count;) { before=reached.Count; foreach (var l in b.Links) if (l.B>=0 && (reached.Contains(l.A) || reached.Contains(l.B))) { reached.Add(l.A); reached.Add(l.B); } }
            var keep=reached.Where(r=>b.Rooms[r].Floor.Count>1).OrderBy(r=>r).ToArray();
            var number=keep.Select((r,n)=>(r,n)).ToDictionary(k=>k.r,k=>k.n);
            b.Links=b.Links.Where(l=>number.ContainsKey(l.A) && (l.B<0 || number.ContainsKey(l.B))).Select(l=>l with {A=number[l.A],B=l.B<0 ? -1 : number[l.B]}).ToList();
            b.Rooms=keep.Select(r=>b.Rooms[r]).ToList();
        }
    }
}
