using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VillageSample
{
    // One room that the village knows. Rows are its floor: x, y and z where a row begins, and how long it is.
    internal sealed class KnownRoom
    {
        public int Id {get;set;}
        public int[] Rows {get;set;}=Array.Empty<int>();
        public string Name {get;set;} // From the player, like the next three.
        public string Use {get;set;}
        public bool Keep {get;set;} // Nobody may use it.
        public double? Gone {get;set;} // Since when it is not there any more.
        public int High {get;set;}=3; // At its highest place. Shape knows it for every cell.
        [JsonIgnore] internal RoomShape Shape;
        [JsonIgnore] internal string[] Kinds=Array.Empty<string>(); // What it looks like.
        [JsonIgnore] internal HashSet<Cell> Floor=new();
        [JsonIgnore] internal bool Labelled => Name!=null || Use!=null || Keep;
        // What it is, and the player has the last word.
        [JsonIgnore] internal string Kind => Use ?? Kinds.FirstOrDefault();
        internal bool Is(string kind) => Use!=null ? Use==kind : Kinds.Contains(kind);

        internal void Take(RoomShape shape)
        {
            Shape=shape; Gone=null; Floor=shape.Floor; High=shape.High;
            var rows=new List<int>();
            foreach (var row in shape.Floor.GroupBy(c=>(c.Y,c.Z)).OrderBy(g=>g.Key))
                foreach (var part in row.Select(c=>c.X).OrderBy(x=>x).Select((x,n)=>(x,n)).GroupBy(p=>p.x-p.n)) rows.AddRange(new[] {part.First().x,row.Key.Y,row.Key.Z,part.Count()});
            Rows=rows.ToArray();
        }
        // Whether the air above a cell of its floor still belongs to it that high up. What stands on its roof does not.
        internal bool Over(Cell floor,int up) => Floor.Contains(floor) && up<(Shape!=null && Shape.Tall.TryGetValue(floor,out int tall) ? tall : High);
        internal void Remember()
        {
            Floor=new();
            for (int n=0;n+3<Rows.Length;n+=4) for (int x=0;x<Math.Min(Rows[n+3],64);x++) Floor.Add(new(Rows[n]+x,Rows[n+1],Rows[n+2]));
        }
    }

    internal sealed class KnownBuilding
    {
        public int Id {get;set;}
        public string Name {get;set;}
        public int[] Front {get;set;} // The front door, when the player chose one.
        public double? Gone {get;set;}
        public List<KnownRoom> Rooms {get;set;}=new();
        [JsonIgnore] internal BuildingShape Shape;
        [JsonIgnore] internal bool Labelled => Name!=null || Front!=null || Rooms.Any(r=>r.Labelled);
    }

    // #216 and #218. All buildings of a village with the labels of the player. It keeps them when somebody builds.
    internal sealed class MapBook
    {
        internal const double Patience=24; // Hours until the label of something that is gone is forgotten.
        internal const int LongestName=32;
        public int Next {get;set;}=1;
        public List<KnownBuilding> Buildings {get;set;}=new();

        internal static MapBook Read(byte[] saved)
        {
            MapBook book=null;
            try { if (saved!=null) book=JsonSerializer.Deserialize<MapBook>(saved); }
            catch (JsonException) { } // Labels can be given again. The village must open.
            book??=new();
            book.Buildings=(book.Buildings ?? new()).Where(b=>b?.Rooms!=null).ToList();
            foreach (var b in book.Buildings) { b.Rooms=b.Rooms.Where(r=>r?.Rows!=null).ToList(); foreach (var r in b.Rooms) r.Remember(); }
            return book;
        }
        internal byte[] Save() => JsonSerializer.SerializeToUtf8Bytes(this);

        // Puts what was found now in the place of what was known. Unseen says that a cell is too far away to be looked at.
        // True when something is different from before.
        internal bool Update(IReadOnlyList<BuildingShape> found,System.Func<BuildingShape,int,string[]> kinds,double hour,System.Func<Cell,bool> unseen=null)
        {
            string before=Told();
            // A building that is only partly in sight stays as it was. The part that was found now is no building of its own.
            var away=unseen==null ? new() : Buildings.Where(b=>b.Rooms.Any(r=>r.Floor.Any(unseen))).ToHashSet();
            var held=away.SelectMany(b=>b.Rooms).SelectMany(r=>r.Floor).ToHashSet();
            var shapes=found.Where(f=>!f.Rooms.Any(r=>r.Floor.Overlaps(held) || unseen!=null && r.Floor.Any(unseen))).ToArray();
            var old=Buildings.Where(b=>!away.Contains(b)).SelectMany(b=>b.Rooms.Select(r=>(Building:b,Room:r))).ToList();

            // Every room takes the number and the name of the one that it shares most of its floor with.
            var taken=new Dictionary<RoomShape,(KnownBuilding Building,KnownRoom Room)>(); var used=new HashSet<KnownRoom>();
            var where=new Dictionary<Cell,List<int>>();
            for (int n=0;n<old.Count;n++) foreach (var c in old[n].Room.Floor) { if (!where.TryGetValue(c,out var there)) where[c]=there=new(); there.Add(n); }
            foreach (var (shape,n,shared) in shapes.SelectMany(s=>s.Rooms).SelectMany(r=>r.Floor.Where(where.ContainsKey).SelectMany(c=>where[c]).GroupBy(n=>n).Select(g=>(Room:r,Old:g.Key,Shared:g.Count())))
                .Where(m=>m.Shared*2>Math.Min(m.Room.Floor.Count,old[m.Old].Room.Floor.Count))
                .OrderByDescending(m=>old[m.Old].Room.Labelled).ThenByDescending(m=>m.Shared).ThenBy(m=>m.Old).ToArray())
                if (!taken.ContainsKey(shape) && used.Add(old[n].Room)) taken[shape]=old[n];

            var now=new List<KnownBuilding>(); var given=new HashSet<KnownBuilding>();
            // A building stays the same one when it has most of the rooms of the old one.
            var claims=shapes.SelectMany(s=>s.Rooms.Where(taken.ContainsKey).GroupBy(r=>taken[r].Building).Select(g=>(Shape:s,Old:g.Key,Shared:g.Sum(r=>r.Floor.Count))))
                .OrderByDescending(c=>c.Old.Name!=null).ThenByDescending(c=>c.Shared).ThenBy(c=>c.Old.Id).ToArray();
            var owner=new Dictionary<BuildingShape,KnownBuilding>();
            foreach (var (shape,known,_) in claims) if (!owner.ContainsKey(shape) && given.Add(known)) owner[shape]=known;
            foreach (var shape in shapes)
            {
                var known=owner.TryGetValue(shape,out var same) ? same : new() {Id=Next++};
                var rooms=new List<KnownRoom>();
                for (int n=0;n<shape.Rooms.Count;n++)
                {
                    var room=taken.TryGetValue(shape.Rooms[n],out var last) ? last.Room : new() {Id=Next++};
                    room.Take(shape.Rooms[n]); room.Kinds=kinds(shape,n);
                    rooms.Add(room);
                }
                // A room with a label that is being rebuilt.
                rooms.AddRange(Waiting(known.Rooms.Where(r=>!used.Contains(r)),hour));
                known.Rooms=rooms; known.Shape=shape; known.Gone=null;
                now.Add(known);
            }
            foreach (var b in Buildings.Where(b=>!given.Contains(b)))
            {
                if (away.Contains(b)) { now.Add(b); continue; }
                b.Rooms=Waiting(b.Rooms.Where(r=>!used.Contains(r)),hour).ToList(); b.Shape=null; b.Gone??=hour;
                if (b.Labelled && b.Rooms.Count>0 && hour-b.Gone<Patience) now.Add(b);
            }
            Buildings=now.OrderBy(b=>b.Id).ToList();
            return Told()!=before;
        }

        static IEnumerable<KnownRoom> Waiting(IEnumerable<KnownRoom> rooms,double hour)
        {
            foreach (var r in rooms)
            {
                r.Gone??=hour; r.Shape=null;
                if (hour-r.Gone<Patience) yield return r; // Without its label too, so that the name of a building can come back.
            }
        }

        string Told() => string.Join(";",Buildings.Select(b=>$"{b.Id},{b.Name},{b.Gone!=null},{string.Join("+",b.Shape?.Gaps ?? new())},{string.Join("+",b.Shape?.Links.Where(l=>l.B<0).Select(l=>l.At) ?? Enumerable.Empty<Cell>())}:"+string.Join(",",b.Rooms.Select(r=>
            $"{r.Id} {r.Gone!=null} {string.Join("/",r.Kinds)} {string.Join(" ",r.Rows)} {string.Join(" ",r.Shape?.Things.OrderBy(t=>(t.At.X,t.At.Y,t.At.Z)) ?? Enumerable.Empty<(string,Cell)>())}"))));

        internal IEnumerable<(KnownBuilding Building,KnownRoom Room)> Standing => Buildings.Where(b=>b.Shape!=null).SelectMany(b=>b.Rooms.Where(r=>r.Shape!=null).Select(r=>(b,r)));

        // There was a room here, and nobody has looked at it since the world was opened.
        internal bool Unsure(Cell c) => Around(c,Buildings.SelectMany(b=>b.Rooms.Where(r=>r.Shape==null && r.Gone==null).Select(r=>(b,r))).ToArray())!=null;
        // The room that somebody is in, or that a thing stands in.
        internal (KnownBuilding Building,KnownRoom Room)? At(Cell c) => Around(c,Standing.ToArray());
        static (KnownBuilding Building,KnownRoom Room)? Around(Cell c,(KnownBuilding Building,KnownRoom Room)[] rooms)
        {
            for (int up=0;up<12;up++)
                foreach (var found in rooms) if (found.Room.Over(c with {Y=c.Y-up},up)) return found;
            foreach (var found in rooms) if (found.Room.Floor.Contains(c with {Y=c.Y+1})) return found; // A bed of soil is part of the floor.
            return null;
        }
        // Whether nobody may use what stands here. That also counts while the room is rebuilt, and before anybody looked at it.
        internal bool Kept(Cell c) => At(c) is { } here ? here.Room.Keep :
            Around(c,Buildings.SelectMany(b=>b.Rooms.Where(r=>r.Keep && r.Shape==null).Select(r=>(b,r))).ToArray())!=null;

        // What the player says. Empty takes a label away. Null when it is done, or why it cannot be.
        internal string Label(int id,string what,string value,System.Func<string,bool> known)
        {
            value=string.IsNullOrWhiteSpace(value) ? null : string.Join(' ',value.Split(default(char[]),StringSplitOptions.RemoveEmptyEntries));
            var building=Buildings.FirstOrDefault(b=>b.Id==id); var room=Buildings.SelectMany(b=>b.Rooms).FirstOrDefault(r=>r.Id==id);
            if (building==null && room==null) return "gone";
            if (what=="name")
            {
                if (value?.Length>LongestName || value?.Any(c=>char.IsControl(c) || c is '<' or '>')==true) return "name";
                if (building!=null) building.Name=value; else room.Name=value;
                return null;
            }
            if (what=="front")
            {
                if (building==null) return "gone";
                int[] place=value?.Split(' ').Select(n=>int.TryParse(n,out int at) ? at : int.MinValue).ToArray();
                if (place!=null && !Fronts.Of(building,_=>null,(0,0)).Any(w=>Fronts.Is(w,place))) return "gone";
                building.Front=place;
                return null;
            }
            if (room==null) return "gone";
            if (what=="use") { if (value!=null && !known(value)) return "use"; room.Use=value; return null; }
            if (what=="keep") { room.Keep=value=="yes"; return null; }
            return "use";
        }
    }
}
