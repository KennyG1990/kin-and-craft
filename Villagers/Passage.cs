using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Essentials;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        class PassageRoute
        {
            internal BlockPos Site;
            internal (BlockPos Site, BlockPos At)? Face; // The side of this site where they have to stand, if only one will do.
            internal IPlayer Rights;
            internal float Pause; // Before they look again for a way that wasn't there.
            internal Passage Gate;
            internal bool Surveyed, Lost; // Lost: there is no way at the moment.
            internal int Crossings, Counted, Before, Again; // Again: how often the ground at a door had changed on the way.
            internal int Missed; // How often they did not get there, when they only walk about.
            internal int Length; // Of the whole way, in steps. A long way takes longer.
            internal Cell[] Along; // The places where they come along, for somebody who runs from something.
            internal float Time;
        }

        sealed class Passage
        {
            internal BlockPos Entry, At, Exit;
            internal BlockFacing Direction, Facing;
            internal Leaf Door;
            internal bool InitiallyOpen, Crossing, OpenedHere, Reserved, Queued, Back; // Back: they are stepping away from it.
            internal float Wait;
            internal int Missed;
            internal Vec3d Aim; // Where they walk while somebody is after them.
        }

        // #242. What opens for them: a door, or a gate in a fence. A door is kept by the world. A gate is only a block, with its
        // state in its name. Two gates that a player opens together are two of these, and one is enough to walk through.
        internal sealed class Leaf
        {
            readonly IWorldAccessor world; readonly BlockPos at; readonly BEBehaviorDoor door; readonly string kind;
            Leaf(IWorldAccessor world, BlockPos at, BEBehaviorDoor door, string kind) => (this.world, this.at, this.door, this.kind) = (world, at.Copy(), door, kind);

            // The one at this place, or null.
            internal static Leaf At(IWorldAccessor world, BlockPos at)
            {
                var block = world.BlockAccessor.GetBlock(at);
                if (block.Id == 0) return null;
                if (world.BlockAccessor.GetBlockEntity(at)?.GetBehavior<BEBehaviorDoor>() is { } door) return at.Equals(door.Pos) ? new(world, at, door, null) : null;
                return IsGate(block) ? new(world, at, null, Kind(block)) : null;
            }
            internal static bool IsGate(Block block) => block is BlockFenceGate or BlockFenceGateRoughHewn;
            // Its wood and the direction, whether it is open or not.
            static string Kind(Block block) => block.CodeWithVariant("state", "closed")?.Path;

            BlockBaseDoor Gate => world.BlockAccessor.GetBlock(at) as BlockBaseDoor;
            internal BlockFacing Facing => door != null ? door.facingWhenClosed : Gate?.GetDirection();
            internal bool Opened => door != null ? door.Opened : Gate?.IsOpened() == true;

            // Still the same one, and nothing that belongs to a story, breaks or needs a lever.
            internal bool Usable(System.Func<BlockPos, bool> allowed)
            {
                var block = world.BlockAccessor.GetBlock(at);
                if (block.Code?.Domain != "game" || !allowed(at)) return false;
                if (door == null) return IsGate(block) && Kind(block) == kind;
                return block.Code.Path.StartsWith("door-solid-", StringComparison.Ordinal)
                    && block.Attributes["breakOnTriggerChance"].AsFloat(0) == 0
                    && Same && door.doorBh.handopenable && door.doorBh.width == 1 && door.doorBh.height == 2
                    && door.LeftDoor == null && door.RightDoor == null && door.StoryLockedCode == null
                    && world.BlockAccessor.GetBlockEntity(at)?.GetBehavior<BEBehaviorDoorBarLock>() == null
                    && allowed(at.UpCopy());
            }
            internal bool Same => door == null ? Kind(world.BlockAccessor.GetBlock(at)) == kind :
                ReferenceEquals(BlockBehaviorDoor.getDoorAt(world, at), door) && ReferenceEquals(BlockBehaviorDoor.getDoorAt(world, at.UpCopy()), door);

            internal bool Turn(IPlayer owner, BlockFacing face, bool open)
            {
                var block = world.BlockAccessor.GetBlock(at);
                if (door != null)
                    block.OnBlockInteractStart(world, owner, new BlockSelection { Position = at.Copy(), Block = block, Face = face, HitPosition = new Vec3d(.5,.5,.5) });
                else if (IsGate(block) && world.GetBlock(block.CodeWithVariant("state", open ? "opened" : "closed")) is { Id: > 0 } turned)
                {
                    // The game would turn the gate beside it as well, and somebody else can be standing there.
                    world.BlockAccessor.ExchangeBlock(turned.Id, at);
                    world.PlaySoundAt(AssetLocation.Create(block.Attributes?["triggerSound"].AsString("sounds/block/door") ?? "sounds/block/door", block.Code.Domain), at.X + .5, at.Y + .5, at.Z + .5);
                }
                return Same && Opened == open;
            }
        }

        const int Doors = 12; // On one way. More of them look like walking in circles.

        // On the ground or in an open doorway, and not halfway up a step.
        bool Standing => Doorway() != null || BlockBehaviorDoor.getDoorAt(World, Pos.AsBlockPos)?.Opened == true ||
            BlockBehaviorDoor.getDoorAt(World, Pos.AsBlockPos.UpCopy())?.Opened == true ||
            Math.Abs(Level(Pos.AsBlockPos) - Pos.Y) < .1;

        // #309. The door or gate that has been shut while they stand in its doorway, or null.
        (Leaf Door, BlockPos At)? Doorway()
        {
            foreach (var at in new[] { Pos.AsBlockPos, Pos.AsBlockPos.UpCopy() })
                if (Leaf.At(World, at) is { Opened: false } door) return (door, at);
            return null;
        }

        // The same as something to pass, when it is between them and the next cell. Whoever ran inside does not open it to go further in.
        Passage OutOfDoorway(BlockPos next, IPlayer owner)
        {
            if (Doorway() is not { } own) return null;
            var here = Pos.AsBlockPos;
            var dir = BlockFacing.FromNormal(new Vec3i(next.X - here.X, 0, next.Z - here.Z));
            if (dir == null || own.Door.Facing.Axis != dir.Axis) return null;
            double Along(double x, double z) => x * dir.Normali.X + z * dir.Normali.Z;
            var shut = World.BlockAccessor.GetBlock(own.At).GetCollisionBoxes(World.BlockAccessor, own.At) ?? Array.Empty<Cuboidf>();
            if (!shut.Any(b => Along(own.At.X + (b.X1 + b.X2) / 2, own.At.Z + (b.Z1 + b.Z2) / 2) > Along(Pos.X, Pos.Z))) return null;
            var gate = new Passage { Entry = here, At = own.At, Exit = next, Door = own.Door, Direction = dir, Facing = own.Door.Facing };
            return AuthorizedDoor(gate, owner) ? gate : null;
        }

        // The threshold can be lower than the door, on a slab or a path.
        bool InDoorway(Passage gate) => InDoorway(gate,Pos.AsBlockPos);
        static bool InDoorway(Passage gate, BlockPos p) => p.Equals(gate.At) || p.Equals(gate.At.DownCopy());

        bool Allowed(Leaf door, IPlayer owner)
        {
            var locks = Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>();
            return door.Usable(p => World.Claims.TestAccess(owner, p, EnumBlockAccessFlags.Use) ==
                EnumWorldAccessResponse.Granted && locks != null && locks.GetReinforcment(p)?.Locked != true &&
                !locks.IsLockedForInteract(p, owner));
        }

        bool AuthorizedDoor(Passage g, IPlayer owner)
        {
            return Allowed(g.Door, owner) && g.Door.Facing == g.Facing && g.Door.Opened == (g.InitiallyOpen || g.OpenedHere)
                && (g.Entry.X == g.At.X && g.Entry.Z == g.At.Z || !float.IsNaN(Level(g.Entry))) && !float.IsNaN(Level(g.Exit));
        }

        bool InteractDoor(Passage g, IPlayer owner, bool open) => g.Door.Turn(owner, open ? g.Direction.Opposite : g.Direction, open);

        bool HoldsDoor(BlockPos at) =>
            (dayRoute?.Gate is { Reserved: true } d && d.At.Equals(at)) ||
            (action?.Gate is { Reserved: true } e && e.At.Equals(at)) ||
            (ambientRoute?.Gate is { Reserved: true } m && m.At.Equals(at));

        // #670. Whoever waits right at a door has a shoulder in the doorway, and the one whose turn it is waits for that. So they step back from
        // it, half a block. True while they do that.
        bool StepBack(Passage g, float dt)
        {
            bool alongZ = g.Direction.Axis == EnumAxis.Z; int way = alongZ ? g.Direction.Normali.Z : g.Direction.Normali.X;
            double before = -way * (alongZ ? Pos.Z - g.At.Z - .5 : Pos.X - g.At.X - .5), beside = Math.Abs(alongZ ? Pos.X - g.At.X - .5 : Pos.Z - g.At.Z - .5); // From the middle of the doorway.
            // Only who stands right in front of it. From round a corner a straight step back leads anywhere.
            if (before > .55 + CollisionBox.XSize / 2 || before < 0 || beside > .5 + CollisionBox.XSize / 2 || float.IsNaN(Level(g.Entry))) { g.Back = false; return false; }
            if (g.Back && path != null) { path.OnGameTick(dt); return true; }
            Halt();
            var walk = path = new Walker(this);
            double to = (alongZ ? g.At.Z : g.At.X) + .5 - way * 1.1, y = g.Entry.InternalY + Level(g.Entry) - g.Entry.Y;
            g.Back = walk.WalkTowards(alongZ ? new Vec3d(Pos.X, y, to) : new Vec3d(to, y, Pos.Z), Stride, .09f, Halt, Halt);
            return g.Back;
        }

        bool PassageStep(Execution a, IPlayer owner, float dt)
        {
            IEnumerable<Resident> peers = Api is ICoreServerAPI sapi
                ? sapi.World.LoadedEntities.Values.OfType<Resident>()
                : null;
            Action<string> fail = a.Engine.Survey != null && a.Intent?.Offer.Verb == "walk"
                ? ObstructWalk
                : Decline;
            return PassageStep(a, owner, dt, a.Intent.Token, fail, peers);
        }

        // #325. Somebody, and not what lies there. A door closes over that, and nobody would ever pick it up.
        // #387. Something fast that is right behind them reaches into the doorway from beside it. Nobody waits for that before
        // they go through. The door closes only when nothing is in it, because whoever is in a door walks through it.
        bool Occupied(Passage g, bool includeSelf = false) =>
            World.GetIntersectingEntities(g.At, new[] { new Cuboidf(0,0,0,1,2,1) },
                e => e is EntityAgent { Alive: true } && (includeSelf || !ReferenceEquals(e, this)) &&
                     !(flight && !g.Crossing && ReferenceEquals(e, chaser) && Hunt.Faster(e) && !InDoorway(g, e.Pos.AsBlockPos)) &&
                     !e.Code.Path.StartsWith("butterfly", StringComparison.Ordinal)).Length != 0;

        // Called only after the grant has been withdrawn. Never finish a
        // crossing or interact under the former grant, even to close the door.
        internal string InterruptPassage(IPlayer owner, System.Func<BlockPos,string> location)
        {
            // Halt immediately. Keep the surveyed door until the server tick
            // has checked the position and token against the pending journey.
            if (dayRoute!=null) Halt();
            if (dayRoute?.Gate is not { } gate) return "";
            if (!gate.Crossing) return "";
            if (owner.Entity.Pos.Dimension!=gate.At.dimension || !AuthorizedDoor(gate,owner))
                return " Door state uncertain. Check the workshop entrance.";
            string where=location(gate.At);
            return Occupied(gate, includeSelf: true)
                ? $" The door at {where} is open and occupied. Clear the doorway before closing it."
                : $" The door at {where} is still open. Check the entrance.";
        }

        internal BlockPos WithdrawalStop(DayIntent step, BlockPos origin, BlockPos destination, IPlayer owner)
        {
            Halt();
            if (dayRoute?.Gate is { Crossing:true } gate)
            {
                if (dayToken==step.Token && gate.Reserved && dayRoute.Site.Equals(destination) &&
                    InDoorway(gate) && MountedOn==null && gate.Door.Opened &&
                    owner.Entity.Pos.Dimension==gate.At.dimension && AuthorizedDoor(gate,owner))
                    return gate.At.Copy();
            }
            else if (MountedOn==null && Adjacent(origin)) return null;
            throw new InvalidOperationException("Unverified position during interrupted travel.");
        }

        // #394. An open door stands in its doorway and leaves a strip that is hardly wider than they are. Whoever is pushed aside there by
        // a wolf presses against the door and does not get through. So they aim for the middle of what is free: sideways first, then on.
        // Far is on the other side of the door. The first one is where they walk now.
        (Vec3d Now, Vec3d Far) Through(Passage g, Vec3d beyond)
        {
            bool alongZ=g.Direction.Axis==EnumAxis.Z;
            double lo=0, hi=1;
            foreach (var b in World.BlockAccessor.GetBlock(g.At).GetCollisionBoxes(World.BlockAccessor,g.At) ?? Array.Empty<Cuboidf>())
            {
                double from=alongZ ? b.X1 : b.Z1, to=alongZ ? b.X2 : b.Z2;
                if (to<=.5) lo=Math.Max(lo,to); else if (from>=.5) hi=Math.Min(hi,from);
            }
            double middle=(alongZ ? g.At.X : g.At.Z)+(lo+hi)/2, spare=(hi-lo-CollisionBox.XSize)/2, aside=Math.Abs((alongZ ? Pos.X : Pos.Z)-middle);
            double past=alongZ ? (Pos.Z-g.At.Z-.5)*g.Direction.Normali.Z : (Pos.X-g.At.X-.5)*g.Direction.Normali.X;
            var far=alongZ ? new Vec3d(middle,beyond.Y,beyond.Z) : new Vec3d(beyond.X,beyond.Y,middle);
            return (past<-.5 && aside>Math.Max(.1,spare*.8) ? alongZ ? new Vec3d(middle,Pos.Y,Pos.Z) : new Vec3d(Pos.X,Pos.Y,middle) : far,far);
        }

        const string PastTheDoor="Unable to reach the other side of the door", InTheDoor="Doorway occupied";
        bool PassageStep(PassageRoute a, IPlayer owner, float dt, string token,
            Action<string> fail, IEnumerable<Resident> peers, Action<BlockPos> report=null)
        {
            a.Rights = owner;
            if (!a.Surveyed)
            {
                // Look for the way as soon as they stand somewhere, and check it for doors.
                if (a.Pause > 0 || !Standing) return false;
                var found = Survey(a.Site, a.Face is { } side && side.Site.Equals(a.Site) ? side.At : null, owner);
                a.Lost = found == null;
                a.Gate = found?.Gate;
                // Each door adds the way behind it, however often they look for it.
                if (a.Crossings != a.Counted) a.Before = a.Crossings == 0 ? 0 : a.Length;
                a.Counted = a.Crossings;
                a.Length = a.Before + (found?.Length ?? 0);
                a.Along = found?.Along;
                a.Surveyed = true;
                if (a.Gate != null) Halt();
            }
            var g = a.Gate;
            if (g == null) return false;
            // #490. Somebody has laid a path there since they looked, so they look again.
            if (!g.Reserved && !g.Crossing && a.Again < 3 && (float.IsNaN(Level(g.Exit)) || !(g.Entry.X == g.At.X && g.Entry.Z == g.At.Z) && float.IsNaN(Level(g.Entry))))
            {
                a.Again++;
                a.Gate = null;
                a.Surveyed = false;
                return false;
            }
            // #71. Reserve the approach as well as the opening. A closed door
            // stops two native paths at the same spot. Only the server tick
            // owns these transient routes, and only within this shared day.
            // #469. A door belongs to whoever is beside it first. Until then they walk on, and others go through meanwhile.
            bool inside = !g.Crossing && InDoorway(g); // Nobody else gets through before they are out of it.
            bool ours = peers == null || g.Reserved || inside || Pos.SquareDistanceTo(g.Entry.X + .5, g.Entry.InternalY, g.Entry.Z + .5) < 9;
            if (peers != null && !g.Reserved && ours)
            {
                if (!inside) foreach (var peer in peers)
                    if (peer != this && peer.Alive && peer.HoldsDoor(g.At))
                    {
                        if (!StepBack(g, dt) && path != null) Halt();
                        g.Queued = true;
                        Write("activity","Waiting for the workshop door");
                        return true;
                    }
                // A peer may have opened and closed this same door on our way
                // here. Confirm its identity and facing before taking a turn.
                Latch(g);
                if (g.Back) Halt(); // They do not walk away from it any more.
                g.Back = false;
                g.Reserved = true;
            }
            if (a.Crossings >= Doors || a.Time > (a is Execution ? 45 : 25) + a.Length || !(ours ? AuthorizedDoor(g, owner) : Allowed(g.Door, owner)))
            {
                fail("Door unavailable, changed or restricted");
                return true;
            }
            void WaitForClearance()
            {
                Halt();
                Write("activity", "Waiting for a clear doorway");
                AskForRoom(new[] { g.At });
                if ((g.Wait += dt) <= 5) return;
                World.Logger.Warning("Village doorway {0} occupied by {1}", g.At,
                    string.Join(",", World.GetIntersectingEntities(g.At, new[] { new Cuboidf(0,0,0,1,2,1) },
                        e => e.Alive).Select(e => $"{e.Code}@{e.Pos.XYZ}")));
                report?.Invoke(g.At);
                fail(InTheDoor);
            }
            // A previous traveller can lose permission while still inside
            // the doorway. Releasing a reservation doesn't clear their body.
            if (peers != null && ours && !g.Crossing)
            {
                if (Occupied(g))
                {
                    WaitForClearance();
                    return true;
                }
                g.Wait = 0;
            }
            var target = g.Crossing ? g.Exit : g.Entry;
            var point = new Vec3d(target.X + .5, target.InternalY + Level(target) - target.Y, target.Z + .5);
            var aim = point;
            if (flight && g.Crossing)
            {
                (aim, point) = Through(g, point);
                if (path != null && g.Aim?.SquareDistanceTo(aim) > .01) Halt();
            }
            // The worker's own selection box can still overlap the threshold at .29.
            if (!inside && Pos.SquareDistanceTo(point.X, point.Y, point.Z) > .0256)
            {
                if (path != null) path.OnGameTick(dt);
                else
                {
                    Write("activity", flight ? ambientLabel : g.Crossing ? "Crossing the doorway" : "Approaching the door");
                    var walk = path = new Walker(this);
                    void Fail()
                    {
                        if (path != walk) return;
                        // A long flight of stairs can look like being stuck. Go on from here.
                        if (++g.Missed < 4) Halt();
                        else fail(PastTheDoor);
                    }
                    bool moving;
                    if (g.Crossing)
                        moving = walk.WalkTowards(g.Aim = aim, flight ? Hurry * Stride : Stride, .09f, Halt, Fail);
                    else if ((OwnWay(g.Missed) || !Footing(Pos.AsBlockPos)) && ClearApproach(g.At, g.Entry, owner, g.Missed > 0) is { } way)
                        moving = Follow(walk, way, Fail);
                    else
                        moving = walk.NavigateTo_Async(point, Stride, .09f, Halt, Fail, Fail, searchDepth: 4096);
                    if (!moving && path == walk) Fail();
                }
                return true;
            }
            Halt();
            if (Occupied(g))
            {
                WaitForClearance();
                return true;
            }
            if (!g.InitiallyOpen && g.Door.Opened == g.Crossing && !InteractDoor(g, owner, !g.Crossing))
            {
                fail("Door interaction unconfirmed. Check the door.");
                return true;
            }
            World.Logger.Notification("Village passage {0} {1} at {2}, actor {3}, open {4}, originally open {5}",
                token, g.Crossing ? "exit" : "entry", g.At, Pos.XYZ, g.Door.Opened, g.InitiallyOpen);
            if (g.Crossing)
            {
                a.Crossings++;
                if (g.OpenedHere) OurVillage?.HasShut(g.At);
                a.Gate = null;
                a.Surveyed = false;
            }
            else
            {
                g.OpenedHere = !g.InitiallyOpen;
                if (g.OpenedHere) OurVillage?.HasOpened(g.At);
                g.Crossing = true;
                g.Wait = 0;
            }
            return true;
        }
    }
}
