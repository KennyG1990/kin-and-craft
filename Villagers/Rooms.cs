using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #202. Somebody without a workplace makes one. They need an empty room, and a chest with everything for their
    // trade. They walk into the room, see how big it is and where the doors are, decide what goes where, and put it there.
    internal sealed partial class Membership
    {
        // True when they are on their way. False when there is nothing for them to do here.
        bool Furnish(Register v,Resident who,string duty,IPlayer owner)
        {
            if (Furnishing.For(duty) is not { } things) return false;
            if (who.GaveUp(duty) is { } reason) throw new InvalidOperationException(reason);
            if (!who.MayLookForRoom) return who.RoomProblem==null ? false : throw new InvalidOperationException(who.RoomProblem);
            who.RoomProblem=null;
            try { return FindRoom(v,who,duty,things,owner); }
            catch (InvalidOperationException e)
            {
                who.RoomProblem=e.Message; // They remember it until they look again.
                throw;
            }
        }

        bool FindRoom(Register v,Resident who,string duty,Furniture[] things,IPlayer owner)
        {
            string id=who.Read("identity"), name=Furnishing.Rooms[duty];
            foreach (var old in Unfinished(v).Where(b=>!v.History.Any(g=>g.Terms.Person==b.Person && !g.Released && (g.AwaitingReceipt || g.Current(Hour))))) Drop(old);
            v=Read();
            if (Unfinished(v).FirstOrDefault(b=>b.Person==id) is { } mine)
            {
                if (mine.Plan==duty && mine.Things.Length>0)
                    try { if (GoOn(v,who,mine,owner)) return true; }
                    catch (InvalidOperationException) when (Ready(v,who,duty,owner))
                    {
                        Drop(mine);
                        return false;
                    }
                else
                {
                    who.Refuse(mine.At,$"I could not have a proper look at the room at {Location(Block(mine.At))}"); // Something stopped them.
                    Drop(mine);
                }
                v=Read();
            }
            var needs=Furnishing.Pieces(things.Select((t,n)=>new Placed(t,(2*n,0),"south")),0);
            var walkable=new System.Lazy<System.Func<Site,bool>>(()=>who.Walkable(owner,v.Centre));
            // This costs little, and mostly there is none.
            var chest=ChestsWith(v,who,needs,new(),owner).FirstOrDefault(p=>walkable.Value(Place(p)));
            if (chest==null || Ready(v,who,duty,owner)) return false;

            // Not where a builder is still at work, and not where the player wants no workplace.
            var pending=Unfinished(v).ToArray();
            var sites=(v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Room && !b.Done).SelectMany(b=>Standing(b).Floor).ToHashSet();
            var kept=v.Buildings?.Where(b=>b.Kept(v.Id)).Concat(pending).Select(b=>b.Corner).ToArray() ?? Array.Empty<Cell>();
            var found=new List<(BlockPos At,Chamber Room)>();
            foreach (var (at,entity) in SettlementScan.Stations(api,v.Centre).ToArray())
                if (entity.GetBehavior<BEBehaviorDoor>() is { } door && at.Equals(door.Pos))
                    foreach (var side in BlockFacing.HORIZONTALS.Where(f=>f.Axis==door.facingWhenClosed.Axis))
                    {
                        var inside=at.AddCopy(side);
                        if (found.Any(f=>f.At.Y==inside.Y && f.Room.Floor.Contains((inside.X,inside.Z)))) continue;
                        if (Resident.RoomAt(api,inside,owner,chest) is { } room) found.Add((inside,room));
                    }
            // #219. A room that is meant for their trade comes first, and one that is meant for something else is not for them.
            Wish Said((BlockPos At,Chamber) f) => Wanted(new(f.At.X,f.At.Y,f.At.Z),duty);
            int least=things.Sum(t=>t.Bed ? 2 : 1)+2;
            // A room with more doors is one that others walk through. They take such a room last.
            var good=found.Where(f=>Said(f) is Wish.None or Wish.Better && f.Room.Floor.Count>=least && who.Refused(Place(f.At))==null &&
                    !f.Room.Floor.Any(c=>sites.Contains(new(c.X,f.At.Y,c.Z))) && !kept.Any(k=>k.Y==f.At.Y && f.Room.Floor.Contains((k.X,k.Z))))
                .OrderBy(f=>Said(f)!=Wish.Better).ThenBy(f=>f.Room.Doors.Count).ThenBy(f=>f.Room.Floor.Count).ThenBy(f=>who.Pos.SquareDistanceTo(f.At.X+.5,f.At.Y,f.At.Z+.5))
                .Select(f=>f.At).FirstOrDefault(p=>walkable.Value(Place(p)));
            if (good==null)
                throw new InvalidOperationException(found.Select(f=>who.Refused(Place(f.At))).FirstOrDefault(w=>w!=null) ??
                    $"The things for a {name} are in the chest at {Location(chest)}, but there is no empty room with a roof and a door");
            var home=new Building(Guid.NewGuid().ToString("N"),duty,id,Place(good),0,new()) {Things=Array.Empty<Piece>(),Places=new(),From=Place(chest)};
            who.CanFurnish(duty,chest,owner);
            Store(v,v.Build(home));
            who.StartFurnishing(duty,owner,home);
            Say(owner,$"{who.GetName()} looks at the room at {Location(good)}. It may become their {name}.");
            return true;
        }

        static IEnumerable<Building> Unfinished(Register v) => (v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Room && !b.Done);

        // Whether there is a workplace that somebody made for them.
        bool Ready(Register v,Resident who,string duty,IPlayer owner) =>
            who.Settle(duty,owner,v.Centre,new Chosen()).Places is { } ready && Trade.All[duty].Keeps.All(k=>ready.ContainsKey(k.Place));

        // The chests with all of this, the nearest first. What somebody else is going to take is not for them.
        IEnumerable<BlockPos> ChestsWith(Register v,Resident who,Piece[] needs,Dictionary<string,string> used,IPlayer owner)
        {
            string id=who.Read("identity");
            var taken=Others(id).Keys.Concat(Unfinished(v).Where(b=>b.Person!=id).Select(b=>b.From)).ToHashSet();
            return SettlementScan.Stations(api,v.Centre).Where(s=>s.Entity is BlockEntityGenericTypedContainer && !taken.Contains(Place(s.At)) && !KeptOut(Place(s.At))).Select(s=>s.At.Copy())
                .OrderBy(p=>who.Pos.SquareDistanceTo(p.X+.5,p.Y,p.Z+.5)).Where(p=>Resident.Storehouse(api.World,p,owner) is { } box && who.Holds(needs,used,box));
        }

        // They have decided already what goes where. False when they had better begin again.
        bool GoOn(Register v,Resident who,Building room,IPlayer owner)
        {
            var plan=Standing(room);
            var missing=Resident.Missing(api.World,room,plan);
            if (missing.Length==0) { Furnished(who,room); return true; }
            bool begun=missing.Length<plan.Pieces.Length;
            var chest=Block(room.From);
            var box=ChestAt(room.From,owner);
            if (box==null || !who.Holds(missing,room.Used,box))
            {
                // Somebody took the chest away, or something out of it.
                if (ChestsWith(v,who,missing,room.Used,owner).FirstOrDefault() is { } other)
                {
                    chest=other;
                    Keep(room=room with {From=Place(chest)});
                }
                else if (box==null && api.World.BlockAccessor.GetBlockEntity(chest) is IBlockEntityContainer) throw new InvalidOperationException(KeptOut(room.From) ? $"The things for my {plan.Name} are in the chest at {Location(chest)}, in a room that nobody may use" : $"I cannot open the chest at {Location(chest)}");
                else if (!begun) { Drop(room); return false; }
                else if (box==null) throw new InvalidOperationException($"The chest at {Location(chest)} with the things for my {plan.Name} is gone");
            }
            if (who.Hindered(room,plan,owner) is { } way)
            {
                if (!begun)
                {
                    who.Refuse(room.At,way);
                    Drop(room);
                }
                throw new InvalidOperationException(way);
            }
            if (who.Short(room,plan,chest,owner) is { } problem) throw new InvalidOperationException(problem);
            who.CanFurnish(room.Plan,chest,owner);
            who.StartFurnishing(room.Plan,owner,room);
            return true;
        }

        static BlockPos Block(Site at) => new(at.X,at.Y,at.Z,at.Dimension);

        void Drop(Building room)
        {
            var v=Read();
            Store(v,v with {Buildings=Building.Usable((v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Id!=room.Id).ToArray(),v.Centre)});
        }

        internal void Decided(Building room,Placed[] layout) => Keep(room with {Things=Furnishing.Pieces(layout,room.At.Y),
            Places=layout.ToDictionary(p=>p.What.Place,p=>new Site(p.At.X,room.At.Y,p.At.Z,room.At.Dimension))});

        internal void Unusable(Resident who,Building room,string why)
        {
            Drop(room);
            if (why!=null) who.Refuse(room.At,why);
        }

        internal void Furnished(Resident who,Building room)
        {
            Keep(room with {Done=true});
            string news=Settle(who,room.Plan,room.Places);
            if (api.World.PlayerByUid(Read().Owner) is { } owner)
                Say(owner,$"{who.GetName()} set up a {Furnishing.Rooms[room.Plan]} at {Location(new(room.At.X,room.At.Y,room.At.Z,room.At.Dimension))}. {news}".TrimEnd());
        }
    }

    public partial class Resident
    {
        const int Widest=14; // The game takes nothing bigger for a room.
        const int LookAgain=60000;
        long nextRoom;
        const int Change=300000;
        readonly Dictionary<Site,(string Why,long Until)> unfit=new();
        internal string RoomProblem;

        // Rooms that they looked at, and why those will not do. Somebody may change that, so they look again some time.
        internal void Refuse(Site room,string why) => unfit[room]=(why,World.ElapsedMilliseconds+Change);
        internal string Refused(Site room) => unfit.TryGetValue(room,out var last) && World.ElapsedMilliseconds<last.Until ? last.Why : null;

        // All of this takes a while, so they do not do it all the time.
        internal bool MayLookForRoom
        {
            get
            {
                if (World.ElapsedMilliseconds<nextRoom) return false;
                nextRoom=World.ElapsedMilliseconds+LookAgain;
                return true;
            }
        }

        internal bool Holds(Piece[] needs,Dictionary<string,string> used,IInventory chest) => Load.Of(needs,used,Contents(chest),StackOf).Lacks.Count==0;

        // Why nothing can be put down there now, or null.
        internal string Hindered(Building room,Plan plan,IPlayer owner)
        {
            var missing=Missing(World,room,plan);
            if (InTheWay(World,room,missing) is { } p)
                return $"{new ItemStack(World.BlockAccessor.GetBlock(p)).GetName()} at {Membership.DisplayLocation(World,p)} is in the way of the {plan.Name}";
            return missing.SelectMany(m=>m.Takes()).All(c=>MayBuild(World,new BlockPos(c.X,c.Y,c.Z,room.At.Dimension),owner)) ? null :
                $"The room at {Membership.DisplayLocation(World,Block(room.At))} belongs to somebody else";
        }
        static bool MayBuild(IWorldAccessor world,BlockPos p,IPlayer owner) => world.Claims.TestAccess(owner,p,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted;

        // The empty room around this cell, or null. It has walls, a roof and a door, the owner may build there, and nobody
        // put anything into it but light, and the chest that they take the things from.
        internal static Chamber RoomAt(ICoreAPI api,BlockPos start,IPlayer owner,BlockPos chest=null)
        {
            var map=api.World.BlockAccessor;
            if (!Footing(map,start) || api.ModLoader.GetModSystem<RoomRegistry>()?.GetRoomForPosition(start) is not {ExitCount: 0} air) return null;
            HashSet<(int X,int Z)> floor=new() {(start.X,start.Z)}, doors=new();
            var next=new Queue<BlockPos>();
            next.Enqueue(start);
            while (next.TryDequeue(out var here))
                foreach (var side in BlockFacing.HORIZONTALS)
                {
                    var at=here.AddCopy(side);
                    if (floor.Contains((at.X,at.Z))) continue;
                    if (map.GetChunkAtBlockPos(at)==null) return null;
                    if (map.GetBlockEntity(at)?.GetBehavior<BEBehaviorDoor>()!=null) { doors.Add((at.X,at.Z)); continue; }
                    if (!at.Equals(chest) && (Furnished(at) || Furnished(at.UpCopy()))) return null;
                    if (!Footing(map,at)) continue;
                    floor.Add((at.X,at.Z));
                    if (floor.Max(c=>c.X)-floor.Min(c=>c.X)>=Widest || floor.Max(c=>c.Z)-floor.Min(c=>c.Z)>=Widest) return null;
                    next.Enqueue(at);
                }
            return doors.Count>0 && floor.All(c=>MayBuild(api.World,new BlockPos(c.X,start.Y,c.Z,start.dimension),owner)) ? new(floor,doors) : null;

            // Something that somebody put into the room: a table, a shelf on the wall, a picture. A pillar and a carpet are none.
            bool Furnished(BlockPos p)
            {
                var block=map.GetBlock(p);
                var (entity,l)=(map.GetBlockEntity(p),air.Location);
                if (block is BlockBed || entity is IBlockEntityContainer || StationKind(entity)!=null) return true;
                if (block.Id==0 || block.Replaceable>=6000 || block.LightHsv[2]>0 || p.X<l.X1 || p.X>l.X2 || p.Y<l.Y1 || p.Y>l.Y2 || p.Z<l.Z1 || p.Z>l.Z2) return false;
                return air.Contains(p) && (entity!=null || block.GetCollisionBoxes(map,p)?.Length>0);
            }
        }

        // They put their own tools into the chest first, because they need their hands.
        internal void CanFurnish(string duty,BlockPos chest,IPlayer owner)
        {
            if (CannotStart(duty) is { } busy) throw new InvalidOperationException(busy);
            var box=Storehouse(World,chest,owner) ?? throw new InvalidOperationException($"I cannot open the chest at {Membership.DisplayLocation(World,chest)}");
            int tools=Carrier()?.Inventory is { } pack ? pack.Count(s=>!s.Empty) : throw new InvalidOperationException("I have no pack");
            if (box.Count(s=>s.Empty)<tools)
                throw new InvalidOperationException($"I want to put my tools into the chest at {Membership.DisplayLocation(World,chest)} for now. It needs {tools} free slots");
        }

        internal void StartFurnishing(string duty,IPlayer owner,Building room)
        {
            var chest=Block(room.From);
            var pack=Carrier().Inventory;
            GetUp();
            var batch=new BuilderBatch {Trade=duty,Ticket=NewTicket(),Stage="look",Slots=Array.Empty<int>(),Pack=pack,SupplyPos=chest,SitePos=Block(room.At),House=room.Id,
                Supply=Storehouse(World,chest,owner)};
            AssignDuty(batch.SitePos,owner,duty);
            aside=null;
            builderBatch=batch;
            Begin(batch,duty,owner,$"Going to look at a room for my {Furnishing.Rooms[duty]}");
        }

        // They stand in the room and look around. True when they know what goes where.
        bool LookAround(Execution a,BuilderBatch b,Membership service,IPlayer owner,float dt)
        {
            var (room,_)=service.House(b.House);
            Write("activity",$"Thinking about where everything goes in my {Furnishing.Rooms[b.Trade]}");
            Pos.Yaw+=dt*1.2f;
            if (room.Things.Length>0) return a.Time>=1.5f; // They only see how far they are.
            if (b.Thought==null)
            {
                var chamber=RoomAt(Api,b.SitePos,owner,b.SupplyPos);
                var things=Furnishing.For(b.Trade);
                if (chamber==null)
                {
                    // Nothing to remember: they see from afar when it is empty again.
                    service.Unusable(this,room,null);
                    throw new InvalidOperationException($"This is no empty room any more. I need another one for my {Furnishing.Rooms[b.Trade]}");
                }
                b.Thought=Task.Run(()=>Furnishing.Plan(chamber,things));
            }
            if (a.Time<5 || !b.Thought.IsCompleted) return false;
            var (layout,problem)=b.Thought.GetAwaiter().GetResult();
            b.Thought=null;
            if (layout==null)
            {
                service.Unusable(this,room,$"{problem.TrimEnd('.')}. I need another one for my {Furnishing.Rooms[b.Trade]}");
                throw new InvalidOperationException(Refused(room.At));
            }
            service.Decided(room,layout);
            return true;
        }
    }
}
