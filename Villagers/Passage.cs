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
            internal Passage Gate;
            internal bool Surveyed;
            internal int Crossings;
            internal float Time;
        }

        sealed class Passage
        {
            internal BlockPos Entry, At, Exit;
            internal BlockFacing Direction, Facing;
            internal BEBehaviorDoor Door;
            internal bool InitiallyOpen, Crossing, OpenedHere, Reserved, Queued;
            internal float Wait;
        }

        bool Footing(BlockPos p)
        {
            var map = World.BlockAccessor;
            return map.GetChunkAtBlockPos(p) != null && map.GetBlock(p).Id == 0 &&
                map.GetBlock(p.UpCopy()).Id == 0 && map.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index];
        }

        bool StandingFloor(BlockPos p) => Footing(p) ||
            (World.BlockAccessor.GetChunkAtBlockPos(p) != null &&
             World.BlockAccessor.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index] &&
             BlockBehaviorDoor.getDoorAt(World, p)?.Opened == true);

        // A small same-floor survey identifies the first threshold on a route to a work face.
        // Keep the engine's ordinary 3D path search for stairs, terrain and longer detours.
        Passage Survey(BlockPos site, IPlayer owner)
        {
            var start = Pos.AsBlockPos;
            if (start.Y != site.Y || !StandingFloor(start)) return null;
            var queue = new PriorityQueue<(BlockPos Cell, Passage First, int Cost), int>();
            var best = new Dictionary<BlockPos, int> { [start] = 0 };
            queue.Enqueue((start, null, 0), 0);
            // #37. The return trip across the 34 x 34 village visits over 800
            // cells before the supply face. Include the whole footprint with
            // a margin for side paths, without scanning open terrain forever.
            const int surveyLimit = 1536;
            while (queue.Count > 0 && best.Count < surveyLimit)
            {
                var (cell, first, cost) = queue.Dequeue();
                if (cost > best[cell]) continue;
                if (Math.Abs(cell.X - site.X) + Math.Abs(cell.Z - site.Z) == 1) return first;
                foreach (var dir in BlockFacing.HORIZONTALS)
                {
                    var next = cell.AddCopy(dir);
                    var gate = first;
                    int steps = 1;
                    if (!Footing(next))
                    {
                        var door = World.BlockAccessor.GetBlockEntity(next)?.GetBehavior<BEBehaviorDoor>();
                        if (door == null || door.facingWhenClosed.Axis != dir.Axis) continue;
                        var exit = next.AddCopy(dir);
                        var crossing = new Passage { Entry = cell, At = next, Exit = exit, Door = door,
                            Direction = dir, Facing = door.facingWhenClosed, InitiallyOpen = door.Opened };
                        if (!AuthorizedDoor(crossing, owner)) continue;
                        gate ??= crossing;
                        next = exit;
                        steps = 2;
                    }
                    int nextCost = cost + steps;
                    if (best.TryGetValue(next, out int old) && old <= nextCost) continue;
                    best[next] = nextCost;
                    queue.Enqueue((next, gate, nextCost), nextCost);
                }
            }
            return null;
        }

        bool AuthorizedDoor(Passage g, IPlayer owner)
        {
            var map = World.BlockAccessor;
            var at = g.At;
            var door = g.Door;
            var block = map.GetBlock(at);
            var locks = Api.ModLoader.GetModSystem<ModSystemBlockReinforcement>();
            bool Allowed(BlockPos p) => World.Claims.TestAccess(owner, p, EnumBlockAccessFlags.Use) ==
                EnumWorldAccessResponse.Granted && locks != null && locks.GetReinforcment(p)?.Locked != true &&
                !locks.IsLockedForInteract(p, owner);
            return block.Code.Domain == "game" && block.Code.Path.StartsWith("door-solid-", StringComparison.Ordinal)
                && block.Attributes["breakOnTriggerChance"].AsFloat(0) == 0
                && ReferenceEquals(BlockBehaviorDoor.getDoorAt(World, at), door)
                && ReferenceEquals(BlockBehaviorDoor.getDoorAt(World, at.UpCopy()), door)
                && door.doorBh.handopenable && door.doorBh.width == 1 && door.doorBh.height == 2
                && door.LeftDoor == null && door.RightDoor == null && door.StoryLockedCode == null
                && door.facingWhenClosed == g.Facing && door.Opened == (g.InitiallyOpen || g.OpenedHere)
                && map.GetBlockEntity(at)?.GetBehavior<BEBehaviorDoorBarLock>() == null
                && Allowed(at) && Allowed(at.UpCopy()) && Footing(g.Entry) && Footing(g.Exit);
        }

        bool InteractDoor(Passage g, IPlayer owner, bool open)
        {
            var block = World.BlockAccessor.GetBlock(g.At);
            var selection = new BlockSelection { Position = g.At.Copy(), Block = block,
                Face = open ? g.Direction.Opposite : g.Direction, HitPosition = new Vec3d(.5,.5,.5) };
            block.OnBlockInteractStart(World, owner, selection);
            return ReferenceEquals(BlockBehaviorDoor.getDoorAt(World, g.At), g.Door) && g.Door.Opened == open;
        }

        bool HoldsDoor(BlockPos at) =>
            (dayRoute?.Gate is { Reserved: true } d && d.At.Equals(at)) ||
            (action?.Gate is { Reserved: true } e && e.At.Equals(at)) ||
            (ambientRoute?.Gate is { Reserved: true } m && m.At.Equals(at));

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

        bool Occupied(Passage g, bool includeSelf = false) =>
            World.GetIntersectingEntities(g.At, new[] { new Cuboidf(0,0,0,1,2,1) },
                e => e.Alive && (includeSelf || !ReferenceEquals(e, this)) &&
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
                    Pos.AsBlockPos.Equals(gate.At) && MountedOn==null && gate.Door.Opened &&
                    owner.Entity.Pos.Dimension==gate.At.dimension && AuthorizedDoor(gate,owner))
                    return gate.At.Copy();
            }
            else if (MountedOn==null && Adjacent(origin)) return null;
            throw new InvalidOperationException("Unverified position during interrupted travel.");
        }

        bool PassageStep(PassageRoute a, IPlayer owner, float dt, string token,
            Action<string> fail, IEnumerable<Resident> peers, Action<BlockPos> report=null)
        {
            if (!a.Surveyed)
            {
                // #37. A worker arriving from a lower road has no same-floor
                // route yet. Let native traversal handle the step, then check
                // for a door before it walks the remaining path.
                var here = Pos.AsBlockPos;
                if (here.Y != a.Site.Y || !StandingFloor(here)) return false;
                a.Gate = Survey(a.Site, owner);
                a.Surveyed = true;
                if (a.Gate != null) Halt();
            }
            var g = a.Gate;
            if (g == null) return false;
            // #71. Reserve the approach as well as the opening. A closed door
            // stops two native paths at the same spot. Only the server tick
            // owns these transient routes, and only within this shared day.
            if (peers != null && !g.Reserved)
            {
                foreach (var peer in peers)
                    if (peer != this && peer.Alive && peer.HoldsDoor(g.At))
                    {
                        g.Queued = true;
                        Write("activity","Waiting for the workshop door");
                        return true;
                    }
                // A peer may have opened and closed this same door while we
                // waited. Confirm its identity and facing before taking a turn.
                if (g.Queued) g.InitiallyOpen = g.Door.Opened;
                g.Reserved = true;
            }
            if (a.Crossings >= 4 || a.Time > (a is Execution ? 45 : 25) || !AuthorizedDoor(g, owner))
            {
                fail("Door unavailable, changed or restricted");
                return true;
            }
            void WaitForClearance()
            {
                Halt();
                Write("activity", "Waiting for a clear doorway");
                if ((g.Wait += dt) <= 3) return;
                World.Logger.Warning("Village doorway {0} occupied by {1}", g.At,
                    string.Join(",", World.GetIntersectingEntities(g.At, new[] { new Cuboidf(0,0,0,1,2,1) },
                        e => e.Alive).Select(e => $"{e.Code}@{e.Pos.XYZ}")));
                report?.Invoke(g.At);
                fail("Doorway occupied");
            }
            // A previous traveller can lose permission while still inside
            // the doorway. Releasing a reservation doesn't clear their body.
            if (peers != null && !g.Crossing)
            {
                if (Occupied(g))
                {
                    WaitForClearance();
                    return true;
                }
                g.Wait = 0;
            }
            var target = g.Crossing ? g.Exit : g.Entry;
            var point = new Vec3d(target.X + .5, target.InternalY, target.Z + .5);
            // The worker's own selection box can still overlap the threshold at .29.
            if (Pos.SquareDistanceTo(point.X, point.Y, point.Z) > .0256)
            {
                if (path != null) path.OnGameTick(dt);
                else
                {
                    Write("activity", g.Crossing ? "Crossing the doorway" : "Approaching the door");
                    var walk = path = new WaypointsTraverser(this);
                    void Fail()
                    {
                        if (path == walk) fail("Unable to reach the other side of the door");
                    }
                    bool moving;
                    if (g.Crossing)
                        moving = walk.WalkTowards(point, .035f, .09f, Halt, Fail);
                    else if (!Footing(Pos.AsBlockPos) && ClearApproach(g.At, g.Entry) is { } stepOff)
                        moving = walk.WalkTowards(new Vec3d(stepOff.X + .5, stepOff.InternalY, stepOff.Z + .5), .035f, .10f, Halt, Fail);
                    else
                        moving = walk.NavigateTo_Async(point, .035f, .09f, Halt, Fail, Fail, searchDepth: 4096);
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
            if (!g.InitiallyOpen && !InteractDoor(g, owner, !g.Crossing))
            {
                fail("Door interaction unconfirmed. Check the door.");
                return true;
            }
            World.Logger.Notification("Village passage {0} {1} at {2}, actor {3}, open {4}, originally open {5}",
                token, g.Crossing ? "exit" : "entry", g.At, Pos.XYZ, g.Door.Opened, g.InitiallyOpen);
            if (g.Crossing)
            {
                a.Crossings++;
                a.Gate = null;
                a.Surveyed = false;
            }
            else
            {
                g.OpenedHere = !g.InitiallyOpen;
                g.Crossing = true;
                g.Wait = 0;
            }
            return true;
        }
    }
}
