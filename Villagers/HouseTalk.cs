using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #195. Asking a builder for a house, and showing them the place. The same rules as for the commands.
    internal sealed partial class Membership
    {
        const int Pointing = 24; // So far away the door can be from the player.
        sealed record PlaceCheck(string Key, long StartedAt, Task<(int[] Order, Cell? Stuck, long DoneAt, int BlockStamp)> Work, int ClaimStamp);
        readonly Dictionary<string, PlaceCheck> placeChecks = new();
        readonly Dictionary<string, long> placingUntil = new();

        void PrunePlaceChecks(long tick)
        {
            bool AliveHere(string uid) => api.World.AllOnlinePlayers.Any(p => p.PlayerUID == uid && p.Entity?.Alive == true);
            foreach (string uid in placeChecks.Where(kv => !AliveHere(kv.Key) ||
                (kv.Value.Work.IsCompleted ? tick - (kv.Value.Work.IsCompletedSuccessfully ? kv.Value.Work.Result.DoneAt : kv.Value.StartedAt) >= 20000 : tick - kv.Value.StartedAt >= 30000)).Select(kv => kv.Key).ToArray())
            {
                placeChecks.Remove(uid);
                placingUntil.Remove(uid);
            }
            foreach (string uid in placingUntil.Where(kv => tick >= kv.Value || !AliveHere(kv.Key)).Select(kv => kv.Key).ToArray())
                placingUntil.Remove(uid);
            foreach (string uid in chosenHouses.Keys.Where(uid => !AliveHere(uid)).ToArray())
                chosenHouses.Remove(uid);
            foreach (string uid in outlineEnds.Keys.Where(uid => !AliveHere(uid) || tick >= outlineEnds[uid]).Select(uid => uid).ToArray())
                outlineEnds.Remove(uid);
        }

        internal bool Placing
        {
            get
            {
                long tick = Environment.TickCount64;
                PrunePlaceChecks(tick);
                return placeChecks.Values.Any(p => !p.Work.IsCompleted) || placingUntil.Values.Any(until => tick < until);
            }
        }

        // While the player shows the place, the builder may be anywhere in the village.
        static bool Shows(PactRequest request) => request.Action is "place" or "noplace" or "build";

        // What this builder has to finish, their own house first. They take over from somebody who does not live here any more.
        Building Unfinished(Register v, string person) => v.Buildings?.Where(b => !b.Done && !b.Quit && !b.Room && (b.Person == person || v.Active(b.Person, Hour) == null))
            .OrderBy(b => b.Person != person).ThenBy(b => !b.Asked).FirstOrDefault();

        int ClaimsStamp(int dim, Plan plan, LandClaim[] claims, IPlayer owner)
        {
            var box = PlanBox(plan);
            var h = new HashCode();
            h.Add(claims.Length);
            h.Add(owner?.PlayerUID ?? "");
            h.Add(owner?.HasPrivilege(Vintagestory.API.Server.Privilege.buildblocks) == true);
            var pos = new BlockPos(dim);
            int y0 = Math.Max(0, box.MinY), y1 = Math.Min(api.World.BlockAccessor.MapSizeY - 1, box.MaxY - 1);
            foreach (var claim in claims)
                foreach (var area in claim.Areas ?? Enumerable.Empty<Cuboidi>())
                {
                    if (!area.Intersects(box)) continue;
                    h.Add(area.MinX); h.Add(area.MinY); h.Add(area.MinZ);
                    h.Add(area.MaxX); h.Add(area.MaxY); h.Add(area.MaxZ);
                    int sy = Math.Clamp(Math.Max(y0, area.MinY), area.MinY, Math.Max(area.MinY, Math.Min(y1, area.MaxY - 1)));
                    pos.Set(Math.Max(box.MinX, area.MinX), sy, Math.Max(box.MinZ, area.MinZ));
                    h.Add(owner != null && api.World.Claims.TestAccess(owner, pos, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted);
                }
            return h.ToHashCode();
        }

        static int BlockStamp(IBlockAccessor map, int dim, Plan plan)
        {
            var box = PlanBox(plan);
            var h = new HashCode();
            var pos = new BlockPos(dim);
            int y0 = Math.Max(0, box.MinY), y1 = Math.Min(map.MapSizeY - 1, box.MaxY - 1);
            for (int x = box.MinX; x < box.MaxX; x++)
                for (int z = box.MinZ; z < box.MaxZ; z++)
                    for (int y = y0; y <= y1; y++)
                    {
                        pos.Set(x, y, z);
                        int id = map.GetBlock(pos).Id;
                        h.Add(id);
                        if (id == 0) h.Add(map.GetBlock(pos, BlockLayersAccess.Fluid).Id);
                    }
            return h.ToHashCode();
        }

        System.Predicate<Cell> AsyncClear(IBlockAccessor lockFreeMap, int dim, Plan plan, LandClaim[] claims, IPlayer owner)
        {
            if (owner == null) return _ => false;
            bool globalOk = owner.HasPrivilege(Vintagestory.API.Server.Privilege.buildblocks);
            var frontPos = new BlockPos(plan.Front[1].X, plan.Front[1].Y, plan.Front[1].Z, dim);
            if (claims.Length == 0)
                return globalOk && api.World.Claims.TestAccess(owner, frontPos, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted
                    ? c => !Resident.Built(lockFreeMap, new BlockPos(c.X, c.Y, c.Z, dim))
                    : _ => false;
            var box = PlanBox(plan);
            var flip = new HashSet<Cell>();
            var at = new BlockPos(dim);
            int y0 = Math.Max(0, box.MinY), y1 = Math.Min(api.World.BlockAccessor.MapSizeY, box.MaxY);
            foreach (var claim in claims)
                foreach (var area in claim.Areas ?? Enumerable.Empty<Cuboidi>())
                {
                    if (!area.Intersects(box)) continue;
                    int x0 = Math.Max(box.MinX, area.MinX), x1 = Math.Min(box.MaxX, area.MaxX);
                    int ay0 = Math.Max(y0, area.MinY), ay1 = Math.Min(y1, area.MaxY);
                    int z0 = Math.Max(box.MinZ, area.MinZ), z1 = Math.Min(box.MaxZ, area.MaxZ);
                    for (int x = x0; x < x1; x++)
                        for (int z = z0; z < z1; z++)
                            for (int y = ay0; y < ay1; y++)
                            {
                                at.Set(x, y, z);
                                bool granted = api.World.Claims.TestAccess(owner, at, EnumBlockAccessFlags.BuildOrBreak) == EnumWorldAccessResponse.Granted;
                                if (granted != globalOk) flip.Add(new Cell(x, y, z));
                            }
                }
            return c => (globalOk ? !flip.Contains(c) : flip.Contains(c)) && !Resident.Built(lockFreeMap, new BlockPos(c.X, c.Y, c.Z, dim));
        }

        // Null if it is not about a house.
        (string State, string Text)? AskBuilder(IPlayer who, Resident person, PactRequest request, Register v, string[] replies)
        {
            if (request.Action == "noplace")
            {
                if (May(v,who,Right.Build)) { placeChecks.Remove(who.PlayerUID); placingUntil.Remove(who.PlayerUID); Outline(who, null); }
                return ("done", "");
            }
            if (!Shows(request) && request.Action is not ("house" or "ownhouse" or "room" or "progress" or "stophouse")) return null;
            Require(replies.Contains(Shows(request) || request.Action == "ownhouse" ? "house" : request.Action), "That is not possible now.");
            if (request.Action == "house") return ("plans", string.Join(";", Plans.OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value.Name)));
            if (request.Action == "ownhouse")
            {
                Require(int.TryParse(request.Ticket, out int people) && people is >= 1 and <= MostPeople, "I do not know what you mean.");
                ThinkOfHome(v, person, people, Runs, asked: true);
                return ("done", "Give me a moment. I will tell you what I have in mind, and where it will stand.");
            }
            if (request.Action == "room")
            {
                if (string.IsNullOrEmpty(request.Ticket)) return ("homes", Homes(who, v));
                ThinkOfRoom(v, person, v.Buildings?.FirstOrDefault(b => b.Id == request.Ticket && Extends(b)) ?? throw new InvalidOperationException("Nobody can add a room to that house."), asked: true);
                return ("done", "Give me a moment. I will look at the house, and at the ground beside it.");
            }
            if (Shows(request))
            {
                var timed = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                long tickNow = Environment.TickCount64;
                PrunePlaceChecks(tickNow);
                var house = Wished(who, v, request.Ticket) with { Person = request.Person };
                var plan = Standing(house);
                var owner = As(who, v);
                int dim = v.Centre.Dimension;
                string key = $"{v.Id}:{house.Plan}:{house.At.X},{house.At.Y},{house.At.Z}:{house.Turn}";
                string StuckMessage(Cell stuck) => $"The ground around the {plan.Name} is too steep or not free. Nobody could build the part at {Location(new BlockPos(stuck.X, stuck.Y, stuck.Z, dim))}.";
                if (request.Action == "place") placingUntil[who.PlayerUID] = tickNow + 5000;
                string fast = FastHindrance(v, owner, plan);
                if (request.Action == "place")
                {
                    chosenHouses.Remove(who.PlayerUID);
                    if (fast != null)
                    {
                        placeChecks.Remove(who.PlayerUID);
                        Outline(who, plan, false);
                        return ("hindered", fast);
                    }
                    var claims = IntersectingClaims(PlanBox(plan));
                    int claimStamp = ClaimsStamp(dim, plan, claims, owner);
                    if (placeChecks.TryGetValue(who.PlayerUID, out var cur) && cur.Key == key)
                    {
                        if (!cur.Work.IsCompleted) return ("checking", "");
                        if (cur.Work.IsCompletedSuccessfully && cur.ClaimStamp == claimStamp)
                        {
                            var (_, stuck, doneAt, blockStamp) = cur.Work.Result;
                            long maxAge = stuck == null ? 5000 : 1500;
                            if (tickNow - doneAt < maxAge && blockStamp == BlockStamp(api.World.BlockAccessor, dim, plan))
                            {
                                Outline(who, plan, stuck == null);
                                return (stuck == null ? "fits" : "hindered", stuck is { } cell ? StuckMessage(cell) : "");
                            }
                        }
                    }
                    // #243. Show the outline immediately and rehearse the build order off the server tick thread.
                    Outline(who, plan, true);
                    InSight(dim, plan.Space);
                    var map = api.World.GetLockFreeBlockAccessor();
                    var fill = Resident.FillOf(map, dim);
                    var free = AsyncClear(map, dim, plan, claims, owner);
                    var exit = plan.Front[1];
                    var task = Task.Run(() =>
                    {
                        int baseStamp = BlockStamp(map, dim, plan);
                        var mind = new Rehearsal(fill, (f, more, from) => Resident.SiteWays(plan, f, more, from), free);
                        if (mind.Build(plan, exit, out _) is { } stuck)
                            return ((int[])null, (Cell?)stuck.At, Environment.TickCount64, baseStamp);
                        return (mind.Order, (Cell?)null, Environment.TickCount64, baseStamp);
                    });
                    placeChecks[who.PlayerUID] = new PlaceCheck(key, tickNow, task, claimStamp);
                    return ("checking", "");
                }
                placeChecks.TryGetValue(who.PlayerUID, out var ready);
                placeChecks.Remove(who.PlayerUID);
                placingUntil.Remove(who.PlayerUID);
                Require(fast == null, fast);
                int[] order = null;
                string problem = null;
                var buildClaims = IntersectingClaims(PlanBox(plan));
                if (ready != null && ready.Key == key && ready.Work.IsCompletedSuccessfully &&
                    ready.ClaimStamp == ClaimsStamp(dim, plan, buildClaims, owner) &&
                    ready.Work.Result.Order != null && tickNow - ready.Work.Result.DoneAt < 15000 &&
                    ready.Work.Result.BlockStamp == BlockStamp(api.World.BlockAccessor, dim, plan))
                {
                    order = ready.Work.Result.Order;
                    api.Logger.VerboseDebug("Villagers: AskBuilder build reused cached order for {0}.", house.Plan);
                }
                else
                    problem = Hindrance(v, owner, plan, ref order);
                Require(problem == null, problem);
                Outline(who, null);
                Store(v, v.Build(house with { Order = order, Asked = Runs && !Alone }));
                return ("done", Begin(who, person, house.Id));
                }
                finally
                {
                    if (timed.ElapsedMilliseconds > 20)
                        api.Logger.VerboseDebug("Villagers: AskBuilder {0} main-thread work took {1} ms.", request.Action, timed.ElapsedMilliseconds);
                }
            }
            var given = Unfinished(v, request.Person);
            if (request.Action == "stophouse")
            {
                Require(!Opened(given), "The old roof is open already. Let me finish the new room first.");
                return ("done", (given.Was == null ? "All right. What stands already is yours." : "All right. The house stays as it is now.") + (GiveUp(v, given) ? " I only take away what I stood on." : ""));
            }
            var drawn = Standing(given);
            // Of a new room only what was not there before.
            var had = given.Was == null ? new() : Drawn(given.Was).Pieces.Select(p => (p.At, p.Role)).ToHashSet();
            int all = drawn.Pieces.Count(p => !had.Contains((p.At, p.Role))), stand = Math.Max(0, all - Resident.Missing(api.World, given, drawn).Length);
            string now = stand == 0 ? $"Nothing of the {drawn.Name} stands yet." : $"{stand} of {all} parts of the {drawn.Name} stand.";
            if (given.Why?.Length > 0) now += $" I like it there: {Settling.Told(given.Why)}.";
            return ("done", now + " " + (person.OpenOrder != null ? "I am working on it." : Begin(who, person, given?.Id)));
        }

        // A place is written as: plan x y z side
        Building Wished(IPlayer who, Register v, string place)
        {
            var words = (place ?? "").Split(' ');
            var at = new int[3];
            Require(words.Length == 5 && Plans.ContainsKey(words[0]) && Enumerable.Range(0, 3).All(n => int.TryParse(words[n + 1], out at[n])) &&
                BlockFacing.HORIZONTALS.Any(f => f.Code == words[4]), "I do not know what you mean.");
            var door = new BlockPos(at[0], at[1], at[2], who.Entity.Pos.Dimension);
            Require(who.Entity.Pos.SquareDistanceTo(door.X + .5, door.Y, door.Z + .5) <= Pointing * Pointing, "That is too far away. Come closer.");
            return HouseAt(v, words[0], door, words[4]);
        }

        // They begin now, or say why not. The house is planned, so they look again later without being asked.
        string Begin(IPlayer who, Resident person, string houseId = null)
        {
            if (person.OpenOrder != null) return "I will begin after the work I have now.";
            if (person.Tired("builder")) return "I am too tired now. I will go on after a night's sleep.";
            string prev = startingHouseId;
            startingHouseId = houseId;
            try { return TakeOrder(who, Read(), person, "builder").Said; }
            catch (InvalidOperationException e)
            {
                person.Lacking(e.Message); // So they do not say it a second time.
                return $"{e.Message.TrimEnd('.')}. I will look again from time to time.";
            }
            finally { startingHouseId = prev; }
        }
    }
}
