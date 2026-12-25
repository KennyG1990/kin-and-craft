using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // What the window asks for, and what it gets. The server only says what stands there and who uses it. Names of rooms and
    // of what is missing are put into words where the player reads them.
    internal sealed record MapRequest(int Revision,int Id=0,string What=null,string Value=null,string Of=null);
    internal sealed record MapLack(string What,int Have,int Need,bool Over);
    internal sealed record MapSpot(string What,int X,int Y,int Z);
    internal sealed record MapWish(string Kind,MapLack[] Lacks);
    internal sealed record MapRoom(int Id,string Name,string Use,bool Keep,string[] Kinds,string Cover,int[] Rows,MapSpot[] Things,string[] Lives,string[] Works,int Beds,MapLack[] Lacks,MapWish[] Nearly);
    // A door that leads outside, the side of the room that it is on, and what is in front of it.
    internal sealed record MapDoor(int X,int Y,int Z,int Room,string Side,int OutX,int OutZ);
    // The first one of the doors is the front door. Picked says that the player chose it.
    internal sealed record MapBuilding(int Id,string Name,MapRoom[] Rooms,MapSpot[] Ways,MapSpot[] Gaps,MapDoor[] Doors,bool Picked);
    internal sealed record MapReply(int Revision,string Village,MapBuilding[] Buildings,string[] Uses,string Problem=null,bool Mine=true,string Id=null)
    {
        internal const string Same="same";
    }

    // #214. The village knows its buildings. It looks at them again when a block changes, beside the game.
    internal sealed partial class Membership
    {
        string MapKey => Kept("map");
        const int LookEvery=4000, LookAnyway=60000;
        MapBook book; RoomKinds roomKinds;
        Task<(List<BuildingShape> Found,HashSet<(int,int)> Sight)> looking;
        volatile bool blocksChanged=true;
        long nextMapLook, lastMapLook=-LookAnyway; double lookTime;
        internal int MapRevision {get; private set;}

        internal RoomKinds RoomKinds => roomKinds ??= new(api.Assets.Get("villagersample:config/villagerrooms.json").ToText());
        internal MapBook Map => book ??= MapBook.Read(save.GetData(MapKey));

        internal void BlocksChanged(Vec3i chunk,EnumChunkDirtyReason reason)
        {
            if (blocksChanged || reason==EnumChunkDirtyReason.NewlyCreated || roster?.Centre is not { } c) return;
            const int size=GlobalConstants.ChunkSize;
            if (Math.Abs(chunk.X*size+size/2-c.X)<=SettlementLogic.HorizontalRadius+size && Math.Abs(chunk.Z*size+size/2-c.Z)<=SettlementLogic.HorizontalRadius+size) blocksChanged=true;
        }

        internal void LookAtBuildings()
        {
            try
            {
                if (looking is { IsCompleted: true } done)
                {
                    looking=null;
                    var (found,sight)=done.GetAwaiter().GetResult();
                    Learn(found,sight);
                }
                long now=api.World.ElapsedMilliseconds;
                if (looking!=null && now-lastMapLook>LookAnyway)
                {
                    looking=null;
                    api.Logger.Warning("The village got no answer for a minute after it looked at its buildings. It looks again.");
                }
                if (looking!=null || now<nextMapLook || !blocksChanged && now-lastMapLook<LookAnyway) return;
                if (Read() is not { } v || Rights(v)==null || api.World.BlockAccessor.GetChunkAtBlockPos(Block(v.Centre))==null) return; // Nobody is near it.
                blocksChanged=false; nextMapLook=now+LookEvery; lastMapLook=now;
                looking=Survey(v);
            }
            catch (Exception e)
            {
                nextMapLook=api.World.ElapsedMilliseconds+LookAnyway;
                api.Logger.Warning("The village could not look at its buildings: {0}",e);
            }
        }

        Task<(List<BuildingShape>,HashSet<(int,int)>)> Survey(Register v)
        {
            var doors=new List<Cell>(); var things=new List<Cell>(); var swing=new HashSet<Cell>();
            foreach (var (at,entity) in SettlementScan.Stations(api,v.Centre))
            {
                var c=new Cell(at.X,at.Y,at.Z);
                if (entity.GetBehavior<BEBehaviorDoor>() is { } door)
                {
                    if (!at.Equals(door.Pos)) continue;
                    doors.Add(c);
                    for (int right=0;right<door.doorBh.width;right++) for (int back=1;back<door.doorBh.width;back++) for (int up=0;up<door.doorBh.height;up++)
                    {
                        var there=door.getAdjacentOffset(right,back,up);
                        swing.Add(new(c.X+there.X,c.Y+there.Y,c.Z+there.Z));
                    }
                }
                else if (entity is BlockEntityFarmland) things.Add(View.Up(c));
                else if (RoomKinds.Place(RoomKinds.Name(api.World.BlockAccessor.GetBlock(at).Code?.Path))) things.Add(c);
            }
            int dimension=v.Centre.Dimension; var kinds=RoomKinds; var map=api.World.GetLockFreeBlockAccessor();
            var sight=InSight(dimension,doors.Concat(things).Concat(Map.Buildings.SelectMany(b=>b.Rooms).SelectMany(r=>r.Floor)));
            return Task.Run(()=>
            {
                var watch=System.Diagnostics.Stopwatch.StartNew();
                var found=new RoomFinder(new MapSurvey(map,kinds,dimension,swing).View).Find(doors,things);
                lookTime=watch.Elapsed.TotalMilliseconds;
                if (found.Count==0 && doors.Count>0) api.Logger.VerboseDebug("The village sees no building behind {0} doors, with {1} things around.",doors.Count,things.Count);
                return (found,sight);
            });
        }

        // The columns of chunks that can be looked at now. The game packs a chunk that nobody used for a while, and
        // beside the game a packed one reads as air. A house would be gone, and later its names too.
        internal HashSet<(int,int)> InSight(int dimension,IEnumerable<Cell> cells)
        {
            const int size=GlobalConstants.ChunkSize, wide=RoomFinder.Reach/size+1;
            var map=api.World.BlockAccessor; var near=cells.ToArray(); var sight=new HashSet<(int,int)>();
            if (near.Length==0) return sight;
            int low=Math.Max(0,near.Min(c=>c.Y)-size)/size, high=Math.Min(map.MapSizeY-1,near.Max(c=>c.Y)+size)/size;
            foreach (var (x,z) in near.Select(c=>(X:c.X/size,Z:c.Z/size)).Distinct().SelectMany(c=>Enumerable.Range(-wide,2*wide+1).SelectMany(x=>Enumerable.Range(-wide,2*wide+1).Select(z=>(c.X+x,c.Z+z)))).Distinct().ToArray())
            {
                bool all=true;
                for (int y=low;y<=high && all;y++)
                    if (map.GetChunk(x,y+dimension*GlobalConstants.DimensionSizeInChunks,z) is { } chunk) Open(chunk); else all=false;
                if (all) sight.Add((x,z));
            }
            return sight;
        }

        // Beside the game new land reads as air too, until the game has packed it once. The land is there, only nobody told.
        internal static void Open(IWorldChunk chunk)
        {
            chunk.Unpack_ReadOnly();
            if (!ReferenceEquals(chunk.MaybeBlocks,chunk.Data)) chunk.GetType().GetProperty("MaybeBlocks")?.SetValue(chunk,chunk.Data);
        }

        void Learn(List<BuildingShape> found,HashSet<(int,int)> sight)
        {
            if (Read() is not { } v) return;
            bool Seen(int x,int z) => sight.Contains((x/GlobalConstants.ChunkSize,z/GlobalConstants.ChunkSize));
            bool changed=Map.Update(found,(shape,n)=>RoomKinds.Of(shape,n,Life(shape.Rooms[n],v)),Hour,c=>!Seen(c.X-2,c.Z-2) || !Seen(c.X+2,c.Z+2) || !Seen(c.X-2,c.Z+2) || !Seen(c.X+2,c.Z-2));
            if (!changed) return;
            save.StoreData(MapKey,Map.Save());
            MapRevision++;
            api.Logger.VerboseDebug("The village knows {0} buildings with {1} rooms. Looking took {2:0} ms beside the game.",found.Count,found.Sum(f=>f.Rooms.Count),lookTime);
        }

        // What lies in the chests of a room, and what hangs on its racks.
        RoomLife Life(RoomShape room,Register v)
        {
            int wood=0, material=0, weapons=0;
            foreach (var (name,at) in room.Things)
            {
                bool rack=name=="rack";
                if (!rack && !RoomKinds.Groups["storage"].Contains(name) || api.World.BlockAccessor.GetBlockEntity(new BlockPos(at.X,at.Y,at.Z,v.Centre.Dimension)) is not IBlockEntityContainer {Inventory: { } slots}) continue;
                var codes=slots.Where(s=>!s.Empty).Select(s=>s.Itemstack.Collectible).ToArray();
                if (rack) { if (codes.Any(c=>c.Tool is EnumTool.Sword or EnumTool.Spear or EnumTool.Bow or EnumTool.Club or EnumTool.Shield or EnumTool.Mace or EnumTool.Halberd or EnumTool.Javelin)) weapons++; continue; }
                int logs=codes.Count(c=>c.Code.Path.StartsWith("log-") || c.Code.Path.StartsWith("firewood"));
                int parts=codes.Count(c=>new[] {"plank","cobble","stonebrick","brick-","claybrick","supportbeam","slantedroofing","daub","drystone","mortar","glasspane"}.Any(c.Code.Path.StartsWith));
                if (logs*2>codes.Length) wood++; else if (parts*2>codes.Length) material++;
            }
            return new(null,0,wood,material,weapons);
        }

        string PersonName(Register v,string id) => Loaded(id)?.GetName() ?? v.Home(id)?.Name;

        // Who sleeps and who works in every room.
        (Dictionary<int,List<string>> Lives,Dictionary<int,List<string>> Works) Users(Register v)
        {
            var lives=new Dictionary<int,List<string>>(); var works=new Dictionary<int,List<string>>();
            void Add(Dictionary<int,List<string>> to,Site at,string id)
            {
                if (at==null || at.Dimension!=v.Centre.Dimension || Map.At(new(at.X,at.Y,at.Z)) is not { } found || PersonName(v,id) is not { } name) return;
                if (!to.TryGetValue(found.Room.Id,out var names)) to[found.Room.Id]=names=new();
                if (!names.Contains(name)) names.Add(name);
            }
            foreach (var g in v.History.Where(g=>!g.Released && !g.AwaitingReceipt && g.Current(Hour))) Add(lives,g.Terms.Bed,g.Terms.Person);
            foreach (var w in v.Workplaces ?? Array.Empty<Workshop>()) Add(works,w.Sign().At,w.Person);
            return (lives,works);
        }

        internal MapReply Answer(IPlayer player,MapRequest ask)
        {
            if (Read() is not { } v) return new(0,null,Array.Empty<MapBuilding>(),Array.Empty<string>(),"village");
            // Everybody can look. Those who do not manage the village change nothing.
            bool mine=Manages(v,player);
            string problem=ask.What!=null && !mine ? "owner" : null;
            if (ask.What!=null && mine)
            {
                problem=Map.Label(ask.Id,ask.What,ask.Value,RoomKinds.Names.Contains);
                if (problem==null) { save.StoreData(MapKey,Map.Save()); MapRevision++; }
            }
            // Somebody can move in without a block changing. When nothing is new, a long answer is not needed.
            var (lives,works)=Users(v);
            int now=HashCode.Combine(MapRevision,mine,string.Join(";",lives.Concat(works).Select(u=>u.Key+string.Join(",",u.Value))));
            if (ask.What==null && ask.Revision==now) return new(now,null,null,null,MapReply.Same);
            return new(now,v.Name,Map.Buildings.Where(b=>b.Shape!=null).Select(b=>Show(b,v,lives,works)).ToArray(),RoomKinds.Names.ToArray(),problem,mine,v.Id);
        }

        MapBuilding Show(KnownBuilding b,Register v,Dictionary<int,List<string>> lives,Dictionary<int,List<string>> works)
        {
            static MapLack[] Told(IEnumerable<Lack> lacks) => lacks.Select(l=>new MapLack(l.What,l.Have,l.Need,l.Over)).ToArray();
            string[] Of(Dictionary<int,List<string>> who,int id) => who.TryGetValue(id,out var names) ? names.ToArray() : Array.Empty<string>();
            var rooms=b.Shape.Rooms.Select((shape,n)=>
            {
                var r=b.Rooms.First(k=>k.Shape==shape); var life=Life(shape,v);
                return new MapRoom(r.Id,r.Name,r.Use,r.Keep,r.Kinds,shape.Cover.ToString().ToLowerInvariant(),r.Rows,shape.Things.Select(t=>new MapSpot(t.Name,t.At.X,t.At.Y,t.At.Z)).ToArray(),
                    Of(lives,r.Id),Of(works,r.Id),shape.Count("bed"),r.Use==null ? Array.Empty<MapLack>() : Told(RoomKinds.Missing(r.Use,b.Shape,n,life)),
                    RoomKinds.Nearly(b.Shape,n,life).Take(2).Select(k=>new MapWish(k.Kind,Told(k.Lacks))).ToArray());
            }).ToArray();
            var doors=WaysInto(b,v.Centre);
            return new(b.Id,b.Name,rooms,b.Shape.Links.Select(l=>new MapSpot(l.Kind,l.At.X,l.At.Y,l.At.Z)).ToArray(),b.Shape.Gaps.Select(g=>new MapSpot(g.What,g.At.X,g.At.Y,g.At.Z)).ToArray(),
                doors.Select(d=>new MapDoor(d.At.X,d.At.Y,d.At.Z,d.Room.Id,d.Out.Z<d.At.Z ? "north" : d.Out.X>d.At.X ? "east" : d.Out.Z>d.At.Z ? "south" : d.Out.X<d.At.X ? "west" : "open",d.Out.X,d.Out.Z)).ToArray(),
                doors.Count>0 && Fronts.Is(doors[0],b.Front));
        }

        internal IReadOnlyList<WayIn> WaysInto(KnownBuilding b,Site middle) => Fronts.Of(b,RoomKinds.Group,(middle.X,middle.Z));

        // #219. What the player calls the room at a place, for everything that villagers say. Empty when it has no name.
        string Called(Site at) => at==null || Map.At(new(at.X,at.Y,at.Z)) is not { } found ? "" : found.Room.Name is { } room ? " in "+room :
            found.Building.Name is { } house ? $" in the {MapText.Kind(found.Room.Kind).ToLowerInvariant()} of {house}" : "";

        // The room that a trade works in.
        static readonly Dictionary<string,string> workrooms=new()
        {
            ["smith"]="smithy", ["glass"]="glassworks", ["potter"]="pottery", ["cook"]="kitchen", ["baker"]="bakery", ["mill"]="mill", ["carpentry"]="carpentersshop", ["weave"]="weaversroom", ["arborist"]="woodstore", ["breeder"]="animalpen"
        };

        // What the player said about the room at a place. Better is a room that is meant for this trade.
        // Closed is one that is meant for something else, and Kept is one that nobody may use.
        internal enum Wish { None, Better, Closed, Kept }
        // Things can lie in the chest of a storeroom for every trade.
        internal Wish Wanted(Cell at,string duty,bool chest=false)
        {
            if (Map.Kept(at)) return Wish.Kept;
            if (Map.At(at)?.Room is not { } room || chest && RoomKinds.Groups["storage"].Contains(room.Use)) return Wish.None;
            return room.Use==null || !workrooms.TryGetValue(duty,out string mine) ? Wish.None : room.Use==mine ? Wish.Better : Wish.Closed;
        }

        // Nobody takes anything out of such a room or brings something there.
        internal bool KeptOut(Site at) => Map.Kept(new(at.X,at.Y,at.Z));

        // map, room, room name <text>, room use <kind>, room keep, room free, building name <text>
        string MapCommand(IPlayer who,Register v,string[] words)
        {
            var (lives,works)=Users(v);
            string Told(KnownBuilding b) => MapText.Title(Show(b,v,lives,works));
            if (words[0]=="map")
            {
                if (looking!=null || blocksChanged && lastMapLook<0) return "The village is looking at its buildings. Ask again in a moment.";
                var all=Map.Buildings.Where(b=>b.Shape!=null).ToArray();
                return all.Length==0 ? "There are no buildings here." : string.Join("\n",all.Select(b=>$"{Told(b)}: "+string.Join(", ",b.Rooms.Where(r=>r.Shape!=null).Select(r=>
                    (r.Name!=null ? r.Name+", " : "")+MapText.Kind(r.Kind)+(r.Keep ? " (keep out)" : "")+$" {r.Floor.Count}"))+string.Concat(b.Shape.Gaps.Select(g=>$". {MapText.Gap(g.What)} at {Location(new(g.At.X,g.At.Y,g.At.Z,v.Centre.Dimension))}"))+"."));
            }
            var at=who.Entity.Pos.AsBlockPos;
            var found=Map.At(new(at.X,at.Y,at.Z));
            Require(found!=null,"You are in no room that the village knows.");
            var (building,room)=found.Value;
            if (words.Length>1)
            {
                string rest=string.Join(' ',words.Skip(2));
                bool house=words[0]=="building";
                Require(!house || words[1] is "name" or "front","Enter /villagepact building name and what you want to call it, or /villagepact building front beside a door.");
                if (words[1]=="front" && rest!="auto")
                {
                    double Off(WayIn w) => Math.Abs(w.At.X-at.X)+Math.Abs(w.At.Z-at.Z)+2*Math.Abs(w.At.Y-at.Y);
                    var door=WaysInto(building,v.Centre).OrderBy(Off).FirstOrDefault();
                    Require(door!=null && Off(door)<=3,"Stand inside, beside a door that leads out.");
                    rest=$"{door.At.X} {door.At.Y} {door.At.Z}";
                }
                string problem=words[1] switch
                {
                    "name" => Map.Label(house ? building.Id : room.Id,"name",rest,RoomKinds.Names.Contains),
                    "front" when house => Map.Label(building.Id,"front",rest=="auto" ? null : rest,RoomKinds.Names.Contains),
                    "use" when !house => Map.Label(room.Id,"use",rest,RoomKinds.Names.Contains),
                    "keep" or "free" when !house => Map.Label(room.Id,"keep",words[1]=="keep" ? "yes" : null,RoomKinds.Names.Contains),
                    _ => "word"
                };
                Require(problem!="use","There are these rooms: "+string.Join(", ",RoomKinds.Names)+".");
                Require(problem!="name",$"A name has at most {MapBook.LongestName} letters, without < and >.");
                Require(problem==null,"You can name a room, or use it, keep it and free it.");
                save.StoreData(MapKey,Map.Save()); MapRevision++;
            }
            var told=Show(building,v,lives,works); var here=told.Rooms.First(r=>r.Id==room.Id);
            return $"{MapText.Title(told)}. {MapText.Room(here)}.{string.Concat(MapText.About(here).Select(l=>" "+l))}"+
                (words[0]=="building" && told.Doors.Length>0 ? $" {MapText.Front(told)}" : "");
        }
    }

    // The words for buildings and rooms, for both sides.
    internal static class MapText
    {
        internal static string Kind(string kind) => Lang.Get("villagersample:room-"+(kind ?? "none"));
        internal static string Gap(string what) => Lang.Get("villagersample:gap-"+what);
        static string And(IReadOnlyList<string> names) => names.Count<2 ? names.FirstOrDefault() ?? "" : Lang.Get("villagersample:map-and",string.Join(", ",names.Take(names.Count-1)),names[^1]);

        // The name from the player, or else who lives or works there, or what it is.
        internal static string Title(MapBuilding b)
        {
            if (b.Name!=null) return b.Name;
            var lives=b.Rooms.SelectMany(r=>r.Lives).Distinct().ToArray();
            var works=b.Rooms.SelectMany(r=>r.Works).Distinct().ToArray();
            if (lives.Length is >0 and <4) return Lang.Get("villagersample:map-house-of",And(lives));
            var main=b.Rooms.Where(r=>r.Kinds.Length>0 || r.Use!=null).OrderByDescending(r=>r.Rows.Where((_,n)=>n%4==3).Sum()).FirstOrDefault();
            if (lives.Length==0 && works.Length==0 && b.Rooms.Any(r=>r.Beds>0)) return Lang.Get("villagersample:map-house-empty"); // #453
            if (b.Rooms.Any(r=>r.Beds>0) && b.Rooms.Length>1) return Lang.Get("villagersample:map-house");
            return works.Length==1 && main?.Works.Length==1 ? Lang.Get("villagersample:map-place-of",works[0],Kind(What(main)).ToLowerInvariant()) : Kind(What(main));
        }
        // A door, by the room behind it and the side that it is on.
        internal static string Door(MapBuilding b,MapDoor d) => Lang.Get("villagersample:map-door",Room(b.Rooms.First(r=>r.Id==d.Room)),Lang.Get("villagersample:map-side-"+d.Side));
        internal static string Front(MapBuilding b) => Lang.Get("villagersample:map-front-is",Door(b,b.Doors[0]));
        internal static string What(MapRoom r) => r==null ? null : r.Use ?? r.Kinds.FirstOrDefault();
        internal static string Room(MapRoom r) => r.Name!=null ? $"{r.Name} ({Kind(What(r)).ToLowerInvariant()})" : Kind(What(r));

        internal static string Lack(MapLack l) => l.Over ? Lang.Get("villagersample:lack-over",Thing(l.What,2)) : l.What is "walls" or "roof" ? Lang.Get("villagersample:lack-"+l.What) :
            Lang.HasTranslation("villagersample:need-"+l.What) ? Lang.Get("villagersample:need-"+l.What,l.Need,l.Have) : Lang.Get("villagersample:lack",l.Need-l.Have,Thing(l.What,l.Need-l.Have));
        static string Thing(string what,int count) => Lang.Get("villagersample:thing-"+what.Replace(' ','-')+(count==1 ? "" : "-many"));

        internal static IEnumerable<string> Users(string[] lives,string[] works,int beds)
        {
            if (lives.Length>0) yield return Lang.Get(lives.Length==1 ? "villagersample:map-lives" : "villagersample:map-live",And(lives));
            if (beds>lives.Length) yield return Lang.Get(beds-lives.Length==1 ? "villagersample:map-bed" : "villagersample:map-beds",beds-lives.Length);
            if (works.Length>0) yield return Lang.Get(works.Length==1 ? "villagersample:map-works" : "villagersample:map-work",And(works));
        }

        // Everything else about a room, a line each.
        internal static IEnumerable<string> About(MapRoom r)
        {
            if (r.Use==null && r.Kinds.Length>1) yield return Lang.Get("villagersample:map-also",And(r.Kinds.Skip(1).Select(k=>Kind(k).ToLowerInvariant()).ToArray()));
            if (r.Keep) yield return Lang.Get("villagersample:map-kept");
            foreach (string line in Users(r.Lives,r.Works,r.Beds)) yield return line;
            if (r.Lacks.Length>0) yield return Lang.Get("villagersample:map-lacks",Kind(r.Use).ToLowerInvariant(),And(r.Lacks.Select(Lack).ToArray()));
            else foreach (var wish in r.Nearly) yield return Lang.Get("villagersample:map-wish",And(wish.Lacks.Select(Lack).ToArray()),Kind(wish.Kind).ToLowerInvariant());
        }
    }
}
