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
        PassageRoute ambientRoute;
        IPlayer ambientOwner;
        float ambientClock;
        float ambientTravelTime;
        float ambientPause;
        float ambientGreetCooldown;
        int ambientPhase;
        bool ambientMoving;
        bool ambientVisitingPeer;
        string ambientLabel;
        string activeManagedAnim;
        readonly WayMemory wayMemory = new();

        void CheckWayWake()
        {
            if (wayMemory.Failures <= 0) return;
            var pos = Pos.AsBlockPos;
            wayMemory.NoteMoved(pos.X, pos.Y, pos.Z);
            long latest = WayMemory.LatestNearbyDirty(pos.X, pos.Y, pos.Z, Village.DirtyChunks);
            if (!wayMemory.TryWake(Environment.TickCount64, latest)) return;
            ambientPause = 0;
            ambientClock = 1.5f;
            if (dayRoute != null)
            {
                dayRoute.Pause = 0;
                dayRoute.Lost = false;
                dayRoute.Surveyed = false;
            }
            bedPause = 0;
            bedPatience = Soon;
        }

        /// <summary>Cancels any in-flight ambient movement, doorway crossing, or gesture immediately.</summary>
        internal void StopAmbient()
        {
            bool hadMove = ambientMoving || ambientRoute != null;
            CloseAmbientDoorIfOpen();
            ambientRoute = null;
            ambientOwner = null;
            ambientMoving = false;
            ambientVisitingPeer = false;
            ambientToBed = false;
            ambientLabel = null;
            ambientClock = -4; // What they have just finished can be read for a moment before they go for a stroll.
            ambientTravelTime = 0;
            ambientPause = 0;
            if (hadMove && path != null) Halt();
            if (Read("ambient") != "") Write("ambient", "");
        }

        void CloseAmbientDoorIfOpen()
        {
            var g = ambientRoute?.Gate;
            if (g is { Crossing: true, OpenedHere: true } && ambientOwner != null &&
                AuthorizedDoor(g, ambientOwner) && !Occupied(g))
            {
                InteractDoor(g, ambientOwner, false);
            }
        }

        void CancelAmbientMove() => CancelAmbientMove(false);
        void CancelAmbientMove(bool unreachable)
        {
            CloseAmbientDoorIfOpen();
            ambientRoute = null;
            ambientOwner = null;
            ambientMoving = false;
            ambientVisitingPeer = false;
            ambientToBed = false;
            ambientLabel = null;
            ambientTravelTime = 0;
            if (unreachable)
            {
                var p = Pos.AsBlockPos;
                ambientPause = wayMemory.Fail(Environment.TickCount64, p.X, p.Y, p.Z);
                ambientClock = 0;
            }
            else ambientPause = 2.0f;
            if (path != null) Halt();
        }

        void ArriveAmbient()
        {
            if (path != null) Halt();
            if (ambientToBed && BesideBed(ambientRoute.Site)) bedPause = 0;
            wayMemory.Reset();
            ambientRoute = null;
            ambientMoving = false;
            ambientToBed = false;
            ambientLabel = null;
            ambientTravelTime = 0;
            ambientPause = 2.5f;
            if (ambientVisitingPeer && World.GetNearestEntity(Pos.XYZ, 4, 3, e => e is Resident { Alive: true } && e != this) is Resident peer) { Beside(peer); if (this is Child) OurVillage?.Found(this, peer); }
            Write("ambient", ambientVisitingPeer ? "balanced-nod" : "balanced-idlelook");
            ambientVisitingPeer = false;
        }

        internal bool IsUnderRoof()
        {
            var pos = Pos.AsBlockPos;
            return SettlementScan.IsEnclosedShelter(World.BlockAccessor, pos.X, pos.Y, pos.Z, pos.dimension);
        }

        bool AmbientAtTarget(BlockPos site) =>
            site != null && Pos.Dimension == site.dimension &&
            Pos.SquareDistanceTo(site.X + .5, site.InternalY, site.Z + .5) <= 0.36;

        BlockPos ResolveWalkableTarget(BlockPos target)
        {
            if (target == null) return null;
            if (Footing(target)) return target.Copy();
            var faces = BlockFacing.HORIZONTALS.OrderBy(f =>
                Pos.SquareDistanceTo(target.X + f.Normali.X + .5, target.Y, target.Z + f.Normali.Z + .5));
            foreach (var face in faces)
            {
                var cell = target.AddCopy(face);
                if (Footing(cell)) return cell;
            }
            return null;
        }

        IPlayer NearestVisitor(double maxDistSq)
        {
            IPlayer best = null;
            double bestDist = maxDistSq;
            foreach (var player in World.AllOnlinePlayers)
            {
                var ent = player?.Entity;
                if (ent == null || !ent.Alive || ent.Pos.Dimension != Pos.Dimension) continue;
                double d = ent.Pos.SquareDistanceTo(Pos.X, Pos.Y, Pos.Z);
                if (d <= bestDist)
                {
                    bestDist = d;
                    best = player;
                }
            }
            return best;
        }

        void FacePoint(Vec3d target, float dt)
        {
            float targetYaw = (float)Math.Atan2(target.X - Pos.X, target.Z - Pos.Z);
            float delta = GameMath.AngleRadDistance(ServerPos.Yaw, targetYaw);
            float step = GameMath.Clamp(delta, -4.5f * dt, 4.5f * dt);
            float next = (ServerPos.Yaw + step) % GameMath.TWOPI;
            if (next < 0) next += GameMath.TWOPI;
            ServerPos.Yaw = next;
            Pos.Yaw = next;
            BodyYawServer = next;
            BodyYaw = next;
        }

        void SyncAnimation(bool sleeping)
        {
            if (!Alive)
            {
                if (Read("animCode") != "") Write("animCode", "");
                if (Read("animAdd") != "") Write("animAdd", "");
                return;
            }
            bool walking = path != null || climb != null || dayRoute?.Gate != null || ambientMoving;
            var (code, additive) = SettlementLogic.ResolveAnimation(
                Read("job"), Read("decision"), Read("activity"), Read("ambient"), sleeping, walking);
            if (walking && (foe != null || flight && threat != null)) (code, additive) = ("balanced-run", false);
            else if (code.EndsWith("-attack", StringComparison.Ordinal)) additive = true; // Again and again, as long as it lasts.
            if (Read("animCode") != code) Write("animCode", code);
            string addFlag = additive ? "1" : "";
            if (Read("animAdd") != addFlag) Write("animAdd", addFlag);
        }

        // #390. Whoever is slow runs for their life like everybody else.
        float Hurry => foe != null ? 1.7f : !flight ? .8f : threat == null ? 1f : 1.7f / (float)Math.Min(1, Nature.Walk);

        // One step further on their way, when they walk about, to bed or away from something.
        void AmbientWalk(float dt, Membership authority)
        {
            if (authority == null || !authority.LivingEnabled && !ambientToBed && !Guest && !flight && foe == null && tends == null && Keeps == null)
            {
                StopAmbient();
                return;
            }
            ambientTravelTime += dt;
            if (ambientTravelTime > 30f + (ambientRoute?.Length ?? 0) || ambientRoute == null)
            {
                CancelAmbientMove();
                return;
            }
            ambientOwner ??= authority.ResolveOwner();
            if (ambientOwner == null)
            {
                CancelAmbientMove();
                return;
            }
            var peers = ((ICoreServerAPI)Api).World.LoadedEntities.Values
                .OfType<Resident>()
                .Where(r => !ReferenceEquals(r, this) && r.Alive)
                .ToArray();
            ambientRoute.Time += dt;
            if (PassageStep(ambientRoute, ambientOwner, dt, "ambient", why => { ambientEnd = why; CancelAmbientMove(true); }, peers))
                return;
            if (!string.IsNullOrEmpty(ambientLabel) && Read("activity") != ambientLabel)
                Write("activity", ambientLabel);
            if (ambientToBed ? BesideBed(ambientRoute.Site) : AmbientAtTarget(ambientRoute.Site))
            {
                ArriveAmbient();
                return;
            }
            if (path != null)
            {
                path.OnGameTick(dt);
                return;
            }
            // #342. For somebody who only walks about: the game's search would jump down into a hole, and there is no way back.
            if (!ambientToBed && !flight && foe == null && !Guest)
            {
                // Whoever stands on the edge of something never gets to look. They go on after a moment, and do not stand there for ever.
                if (!ambientRoute.Surveyed && ambientTravelTime < 3) return;
                if (ambientRoute.Lost) { CancelAmbientMove(true); return; }
            }
            if ((ambientToBed ? Bedside(ambientOwner, ambientRoute.Site) : ambientRoute.Site) is not { } spot)
            {
                CancelAmbientMove(true);
                return;
            }
            var candidate = new Walker(this);
            var dest = new Vec3d(spot.X + .5, spot.InternalY, spot.Z + .5);
            path = candidate;
            if (OwnWay(ambientRoute.Missed) && !(ambientRoute.Lost && ambientRoute.Missed == 0) && ClearApproach(spot, spot, ambientOwner, ambientRoute.Missed > 0) is { } way)
            {
                void Fail()
                {
                    if (path != candidate) return;
                    Halt();
                    ambientRoute.Missed++;
                }
                candidate.FollowRoute(way, Hurry * Stride, flight ? .2f : .10f, ArriveAmbient, Fail);
                if (!candidate.Active && path == candidate) Fail();
                return;
            }
            if (!candidate.NavigateTo_Async(dest, Hurry * Stride, .35f, ArriveAmbient, () => CancelAmbientMove(true), () => CancelAmbientMove(true),
                    searchDepth: 1024) && path == candidate)
            {
                CancelAmbientMove(true);
            }
            return;
        }

        void AmbientTick(float dt, Membership authority)
        {
            CheckWayWake();
            if (BedTime(dt, authority)) return;
            if (ambientGreetCooldown > 0) ambientGreetCooldown = Math.Max(0, ambientGreetCooldown - dt);
            if (InTalk && !ambientToBed)
            {
                if (ambientMoving) StopAmbient();
                if (NearestVisitor(36) is { } speaker) FacePoint(speaker.Entity.Pos.XYZ, dt);
                return;
            }

            if (tends is { Helpless: false } && Beside(tends, 5)) tends.Await(this);
            if (Playmate is { } mate && Beside(mate, 5)) mate.Await(this); // #545
            if (Awaits(dt)) return;
            if (ambientMoving) { AmbientWalk(dt, authority); return; }
            if (Tend(dt, authority)) return; // #460
            if (Eat(authority, dt)) return; // #386
            if (Enjoy(authority, dt)) return; // #545

            bool living = authority?.LivingEnabled == true || authority != null && Guest;
            var cal = World.Calendar;
            double tod = cal.HourOfDay;
            double dayLen = Math.Max(1.0, cal.HoursPerDay);
            bool night = tod >= dayLen * 0.79 || tod < dayLen * 0.25;
            var weather = Api.ModLoader.GetModSystem<WeatherSystemBase>();
            bool raining = (weather?.GetPrecipitation(ServerPos.XYZ) ?? 0f) > 0.1f;
            bool coming = Guest && Read("coming") != ""; // They walk on to the middle, also in the rain.
            bool rounds = Guards && !Guest && authority != null && (Now != TimeFor.Leisure || Stays || Read("duty") != ""); // A guard is out by night and in the rain. In their free hours only when nobody else is there.
            bool preferShelter = (night || raining) && !rounds;

            var visitor = NearestVisitor(30.25);
            if (!living)
            {
                ambientPause = Math.Max(0, ambientPause - dt);
                if (visitor != null) FacePoint(visitor.Entity.Pos.XYZ, dt);
                return;
            }

            if (visitor != null && !(preferShelter && !IsUnderRoof() || coming))
            {
                FacePoint(visitor.Entity.Pos.XYZ, dt);
                if (ambientGreetCooldown <= 0 && ambientClock >= 0)
                {
                    Write("ambient", "balanced-greet");
                    Write("activity", "Greeting a visitor");
                    ambientGreetCooldown = (float)Math.Max(6, 8 / Math.Max(.01, Nature.Greet)); // #465. The greeting takes 4.5 s. With less they never do anything else beside a player.
                    ambientPause = 3.0f;
                    ambientClock = 0;
                    return;
                }
            }

            if (ambientPause > 0)
            {
                ambientPause -= dt;
                if (ambientPause <= 0 && Read("ambient") != "") Write("ambient", "");
                if (wayMemory.Failures > 0 || !(preferShelter && !IsUnderRoof()) || coming) return;
                ambientPause = 0;
            }
            wayMemory.NoteMoved(Pos.AsBlockPos.X, Pos.AsBlockPos.Y, Pos.AsBlockPos.Z);

            ambientClock += dt;
            if (ambientClock < 1.5f) return;
            ambientClock = 0;
            ambientPhase++;

            // Gate duty has priority. Supply the first home on idle daytime
            // turns only. The bedtime gate check must never dispatch an errand.
            if (!coming && !Guest && authority.ResolveOwner() is { } present)
            {
                if (AtTheGate(authority, present)) return;
                if (!night && present.WorldData?.CurrentGameMode==EnumGameMode.Survival &&
                    !authority.Alone && authority.FirstSupplies(this, present)) return;
            }

            if (preferShelter && IsUnderRoof() && !coming)
            {
                Write("activity", night ? "Resting indoors" : "Waiting out the rain");
                Write("ambient", (ambientPhase & 1) == 0 ? "balanced-watching" : "");
                return;
            }

            var owner = authority.ResolveOwner();
            var snapOwner = owner ?? World.AllOnlinePlayers.FirstOrDefault();
            var snap = snapOwner == null ? null : authority.GetSettlementSnapshot(snapOwner);
            var selfPos = Pos.AsBlockPos;
            var peerCoords = ((ICoreServerAPI)Api).World.LoadedEntities.Values
                .OfType<Resident>()
                .Where(r => !ReferenceEquals(r, this) && r.Alive && r.Pos.Dimension == Pos.Dimension)
                .Select(r => (r.Pos.AsBlockPos.X, r.Pos.AsBlockPos.Y, r.Pos.AsBlockPos.Z))
                .ToArray();
            int seed = (Read("identity")?.GetHashCode() ?? (int)EntityId) ^ (ambientPhase * 7919);
            var chosen = coming ? null : SettlementLogic.ChooseAmbientDestination(
                snap, preferShelter, selfPos.X, selfPos.Y, selfPos.Z, seed, peerCoords);
            // A young village has nothing to look at yet.
            if (chosen == null && Guest && owner != null && Toward(coming, preferShelter) is { } about && !AmbientAtTarget(about))
            {
                ambientOwner = owner;
                ambientVisitingPeer = false;
                ambientLabel = coming ? "Coming to the village" : "Strolling the village";
                ambientRoute = new PassageRoute { Site = about };
                ambientMoving = true;
                ambientTravelTime = 0;
                Write("ambient", "");
                Write("activity", ambientLabel);
                return;
            }

            // #285. Every other walk goes to the baby.
            if (!coming && (ambientPhase & 1) == 0 && authority.Baby(this) is { } baby && ResolveWalkableTarget(baby.Pos.AsBlockPos) is { } cradle && !AmbientAtTarget(cradle))
            {
                ambientOwner = owner;
                ambientVisitingPeer = false;
                ambientLabel = "Looking after " + baby.GetName();
                ambientRoute = new PassageRoute { Site = cradle };
                ambientMoving = true;
                ambientTravelTime = 0;
                Write("ambient", "");
                Write("activity", ambientLabel);
                return;
            }

            // #461. A child that lacks something goes to somebody.
            if (!coming && !preferShelter && authority.Wanted(this) is { } to && ResolveWalkableTarget(to.Who.Pos.AsBlockPos) is { } there && !AmbientAtTarget(there))
            {
                ambientOwner = owner;
                ambientVisitingPeer = true;
                ambientLabel = to.Why;
                ambientRoute = new PassageRoute { Site = there };
                authority.Asks(this, to.Who);
                ambientMoving = true;
                ambientTravelTime = 0;
                Write("ambient", "");
                Write("activity", ambientLabel);
                return;
            }

            if (rounds && Lamplight(authority, owner) is { } light) // #526
            {
                ambientOwner = owner;
                ambientVisitingPeer = false;
                ambientLabel = light.Says;
                ambientRoute = new PassageRoute { Site = light.To };
                ambientMoving = true;
                ambientTravelTime = 0;
                Write("ambient", "");
                Write("activity", ambientLabel);
                return;
            }

            // #436. A door or a gate that they have left open. A herd does not wait for the morning.
            if (!coming && authority.Ajar(this, preferShelter) is { } door &&
                BlockFacing.HORIZONTALS.Select(f => door.AddCopy(f)).Where(Footing).OrderBy(p => Pos.SquareDistanceTo(p.X + .5, p.Y, p.Z + .5)).FirstOrDefault() is { } beside && !AmbientAtTarget(beside))
            {
                ambientOwner = owner;
                ambientVisitingPeer = false;
                ambientLabel = "Going to shut a gate";
                ambientRoute = new PassageRoute { Site = beside };
                ambientMoving = true;
                ambientTravelTime = 0;
                Write("ambient", "");
                Write("activity", ambientLabel);
                return;
            }

            if (rounds && NextCorner(snap) is { } post)
            {
                ambientOwner = owner;
                ambientVisitingPeer = false;
                ambientLabel = Weary ? "Keeping watch, worn out" : "Keeping watch";
                ambientRoute = new PassageRoute { Site = post };
                ambientMoving = true;
                ambientTravelTime = 0;
                Write("ambient", "");
                Write("activity", ambientLabel);
                return;
            }

            if (chosen is { } destCell)
            {
                var raw = new BlockPos(destCell.X, destCell.Y, destCell.Z, snap.Dimension);
                var walkPos = ResolveWalkableTarget(raw);
                bool far = SettlementLogic.Outside(snap, selfPos.X, selfPos.Y, selfPos.Z); // Out there it is not safer to wait.
                if (walkPos != null && !AmbientAtTarget(walkPos) && !authority.Shunned(walkPos.X, walkPos.Z) && !authority.UnderFire(Pos.XYZ, walkPos) && (preferShelter || far || !authority.Shunned(Pos.X, Pos.Z)) && !authority.BuildingSite(walkPos))
                {
                    bool visiting = !preferShelter && peerCoords.Any(p => p.X == destCell.X && p.Y == destCell.Y && p.Z == destCell.Z);
                    ambientOwner = owner;
                    ambientVisitingPeer = visiting;
                    ambientLabel = Doing(preferShelter ? "Seeking shelter" : visiting ? "Visiting a villager" : far ? "Walking back to the village" : "Strolling the village");
                    ambientRoute = new PassageRoute { Site = walkPos };
                    ambientMoving = true;
                    ambientTravelTime = 0;
                    Write("ambient", "");
                    Write("activity", ambientLabel);
                    return;
                }
            }

            Write("ambient", SettlementLogic.AmbientIdleAnimations[Math.Abs(ambientPhase) % SettlementLogic.AmbientIdleAnimations.Count]);
            if (preferShelter) Write("activity", night ? "Resting indoors" : "Waiting out the rain");
        }
    }
}
