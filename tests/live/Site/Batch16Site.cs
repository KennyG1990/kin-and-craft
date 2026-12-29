using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageTestSite
{
    public sealed partial class Site : ModSystem
    {
        static long b16R1Id, b16R2Id;
        static double b16MinY = 999.0;
        static readonly BlockPos b16SingleDoor = new(512064, 3, 512019, 0),
            b16GateAnchor = new(512064, 3, 512016, 0),
            b16BridgeDoor = new(512080, 6, 512019, 0);
        static int[] b16GateLeafXs = { 512064, 512065 };

        static TextCommandResult PlaceShutDoor(IWorldAccessor world, IPlayer player, BlockPos at, string code, out BEBehaviorDoor door)
        {
            door = null;
            var block = world.GetBlock(new AssetLocation("game", code));
            if (block == null) return TextCommandResult.Error("Missing block: " + code);
            var own = player.Entity.Pos;
            var sel = new BlockSelection { Position = at, Face = BlockFacing.UP, HitPosition = new Vec3d(own.X - at.X, 0, own.Z - at.Z - 1) };
            string err = "";
            if (!block.TryPlaceBlock(world, player, new ItemStack(block), sel, ref err))
                return TextCommandResult.Error($"Could not place {code} at {at}: {err}");
            door = world.BlockAccessor.GetBlockEntity(at)?.GetBehavior<BEBehaviorDoor>();
            if (door == null) return TextCommandResult.Error($"No BEBehaviorDoor for {code} at {at}.");
            if (door.facingWhenClosed.Axis != EnumAxis.Z)
                return TextCommandResult.Error($"{code} at {at} faces {door.facingWhenClosed.Axis}, expected Z.");
            EnsureClosed(world, player, door);
            return door.Opened ? TextCommandResult.Error($"{code} at {at} failed to close.") : null;
        }

        static void EnsureClosed(IWorldAccessor world, IPlayer player, BEBehaviorDoor door)
        {
            if (door == null || !door.Opened) return;
            var b = world.BlockAccessor.GetBlock(door.Pos);
            b.OnBlockInteractStart(world, player, new BlockSelection { Position = door.Pos.Copy(), Block = b, Face = door.facingWhenClosed, HitPosition = new Vec3d(0.5, 0.5, 0.5) });
        }

        static TextCommandResult Batch16DoorSetup(ICoreServerAPI api, IPlayer player)
        {
            ResetWorldEntities(api, killAllVillages: true);
            var world = api.World;
            var map = world.BlockAccessor;
            ClearRegion(world, 512046, 512090, 3, 12, 512004, 512032);
            b16R1Id = 0;
            b16R2Id = 0;
            b16MinY = 999.0;

            var cobble = world.GetBlock(new AssetLocation("game", "cobblestone-granite"));
            var plan = new List<(BlockPos At, string Code)>();

            // Structure 1: 7x5 single shut door room (door at 512064,3,512019 facing Z).
            for (int x = 512061; x <= 512067; x++)
                for (int z = 512019; z <= 512023; z++)
                {
                    bool wall = x == 512061 || x == 512067 || z == 512019 || z == 512023;
                    bool gap = x == 512064 && z == 512019;
                    for (int y = 3; y <= 5; y++)
                        if (wall && !(gap && y <= 4))
                            plan.Add((new BlockPos(x, y, z, 0), "cobblestone-granite"));
                    plan.Add((new BlockPos(x, 6, z, 0), "planks-oak-ns"));
                }

            // Structure 2: 2-wide shut 2x3 gate courtyard (opening x=512063..512065, z=512016).
            for (int x = 512058; x <= 512070; x++)
                for (int z = 512008; z <= 512016; z++)
                {
                    bool wall = x == 512058 || x == 512070 || z == 512008 || z == 512016;
                    bool gap = z == 512016 && x is >= 512063 and <= 512065;
                    for (int y = 3; y <= 6; y++)
                        if (wall && !(gap && y <= 5))
                            plan.Add((new BlockPos(x, y, z, 0), "cobblestone-granite"));
                }

            // Structure 3: Elevated 1-block-wide cliff bridge (x=512080, feet y=6) with 3-block drops on both sides.
            for (int z = 512013; z <= 512025; z++)
            {
                bool landing = z <= 512015 || z >= 512023;
                int x0 = landing ? 512079 : 512080;
                int x1 = landing ? 512081 : 512080;
                for (int x = x0; x <= x1; x++)
                    for (int y = 3; y <= 5; y++)
                        plan.Add((new BlockPos(x, y, z, 0), "cobblestone-granite"));
            }
            for (int x = 512079; x <= 512081; x++)
                for (int y = 6; y <= 8; y++)
                    if (!(x == 512080 && y <= 7))
                        plan.Add((new BlockPos(x, y, 512019, 0), "cobblestone-granite"));

            var err = Bed(world, new BlockPos(512054, 3, 512026, 0))
                ?? Bed(world, new BlockPos(512056, 3, 512026, 0))
                ?? Place(world, plan, false);
            if (err != null) return err;

            err = PlaceShutDoor(world, player, b16SingleDoor, "door-solid-oak", out _);
            if (err != null) return err;

            err = PlaceShutDoor(world, player, b16GateAnchor, "door-2x3gate-oak", out var large);
            if (err != null) return err;
            if (large.doorBh.width != 2 || large.doorBh.height != 3)
                return TextCommandResult.Error($"Expected 2x3 gate, got {large.doorBh.width}x{large.doorBh.height}.");

            var leafXs = new List<int>();
            foreach (int gx in new[] { 512063, 512064, 512065 })
            {
                if (BlockBehaviorDoor.getDoorAt(world, new BlockPos(gx, 3, 512016, 0)) == null)
                {
                    for (int y = 3; y <= 5; y++) map.SetBlock(cobble.Id, new BlockPos(gx, y, 512016, 0));
                }
                else leafXs.Add(gx);
            }
            b16GateLeafXs = leafXs.Count == 2 ? leafXs.ToArray() : new[] { 512064, 512065 };

            err = PlaceShutDoor(world, player, b16BridgeDoor, "door-solid-oak", out _);
            if (err != null) return err;

            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult StartPairCross(ICoreServerAPI api, BlockPos doorPos, Vec3d pos1, Vec3d pos2, BlockPos goal, object extra = null)
        {
            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            var residents = api.World.LoadedEntities.Values
                .Where(e => e.Alive && resType.IsInstanceOfType(e))
                .OrderBy(e => e.EntityId)
                .ToArray();
            if (residents.Length < 2) return TextCommandResult.Error($"Need 2 live residents, found {residents.Length}.");

            var villages = VillageAsm.GetType("VillageSample.Villages", true)
                .GetMethod("Of", AllFlags, null, new[] { typeof(ICoreServerAPI) }, null)
                .Invoke(null, new object[] { api });
            var mem = ((System.Collections.IEnumerable)villages.GetType().GetProperty("Founded", AllFlags).GetValue(villages))
                ?.Cast<object>().FirstOrDefault();
            if (mem == null) return TextCommandResult.Error("No founded village.");

            var door = api.World.BlockAccessor.GetBlockEntity(doorPos)?.GetBehavior<BEBehaviorDoor>();
            if (door == null) return TextCommandResult.Error($"No door at {doorPos}.");
            EnsureClosed(api.World, api.World.AllOnlinePlayers.FirstOrDefault(), door);
            bool doorOpenedBefore = door.Opened;

            var r1 = residents[0];
            var r2 = residents[1];
            var stopAmbient = resType.GetMethod("StopAmbient", AllFlags);
            var goTo = resType.GetMethod("GoTo", AllFlags);
            if (goTo == null) return TextCommandResult.Error("Missing Resident.GoTo.");

            foreach (var (r, pos) in new[] { (r1, pos1), (r2, pos2) })
            {
                stopAmbient?.Invoke(r, null);
                r.TeleportTo(pos);
                r.Pos.Motion.Set(0, 0, 0);
            }

            b16R1Id = r1.EntityId;
            b16R2Id = r2.EntityId;
            b16MinY = Math.Min(r1.Pos.Y, r2.Pos.Y);

            goTo.Invoke(r1, new[] { goal, "Crossing door", mem });
            goTo.Invoke(r2, new[] { goal, "Crossing door", mem });

            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                r1Id = b16R1Id,
                r2Id = b16R2Id,
                doorOpenedBefore,
                gateLeaves = b16GateLeafXs,
                extra
            }));
        }

        static TextCommandResult Batch16JamSingle(ICoreServerAPI api) =>
            StartPairCross(api, b16SingleDoor,
                new Vec3d(512064.20, 3.05, 512018.85),
                new Vec3d(512064.80, 3.05, 512018.85),
                new BlockPos(512064, 3, 512021, 0));

        static TextCommandResult Batch16JamGate(ICoreServerAPI api) =>
            StartPairCross(api, b16GateAnchor,
                new Vec3d(b16GateLeafXs[0] + 0.5, 3.05, 512017.15),
                new Vec3d(b16GateLeafXs[1] + 0.5, 3.05, 512017.15),
                new BlockPos(b16GateLeafXs[0], 3, 512012, 0));

        static TextCommandResult Batch16JamBridge(ICoreServerAPI api)
        {
            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            var villagesType = VillageAsm.GetType("VillageSample.Villages", true);
            var villages = villagesType
                .GetMethod("Of", AllFlags, null, new[] { typeof(ICoreServerAPI) }, null)
                .Invoke(null, new object[] { api });
            var mem = ((System.Collections.IEnumerable)villages.GetType().GetProperty("Founded", AllFlags).GetValue(villages))
                ?.Cast<object>().FirstOrDefault();
            if (mem == null) return TextCommandResult.Error("No founded village.");
            var owner = (IPlayer)mem.GetType().GetMethod("ResolveOwner", AllFlags).Invoke(mem, null);

            var rProbe = api.World.LoadedEntities.Values.FirstOrDefault(e => e.Alive && resType.IsInstanceOfType(e));
            if (rProbe == null) return TextCommandResult.Error("Missing live resident.");

            var leafType = resType.GetNestedType("Leaf", AllFlags);
            var leaf = leafType?.GetMethod("At", AllFlags)?.Invoke(null, new object[] { api.World, b16BridgeDoor });
            if (leaf == null) return TextCommandResult.Error($"No Leaf at {b16BridgeDoor}.");
            var facing = (BlockFacing)leafType.GetProperty("Facing", AllFlags).GetValue(leaf);

            var passType = resType.GetNestedType("Passage", AllFlags);
            var passage = Activator.CreateInstance(passType, true);
            passType.GetField("Entry", AllFlags).SetValue(passage, new BlockPos(512080, 6, 512018, 0));
            passType.GetField("At", AllFlags).SetValue(passage, b16BridgeDoor.Copy());
            passType.GetField("Exit", AllFlags).SetValue(passage, new BlockPos(512080, 6, 512020, 0));
            passType.GetField("Door", AllFlags).SetValue(passage, leaf);
            passType.GetField("Direction", AllFlags).SetValue(passage, BlockFacing.SOUTH);
            passType.GetField("Facing", AllFlags).SetValue(passage, facing);

            var stepBackPoint = resType.GetMethod("StepBackPoint", AllFlags);
            if (stepBackPoint == null) return TextCommandResult.Error("Missing Resident.StepBackPoint.");

            rProbe.TeleportTo(new Vec3d(512080.72, 6.0, 512018.85));
            var straight = stepBackPoint.Invoke(rProbe, new object[] { passage, owner });

            rProbe.TeleportTo(new Vec3d(512081.05, 6.0, 512018.85));
            var offset = stepBackPoint.Invoke(rProbe, new object[] { passage, owner });

            bool straightOk = false, fallbackOk = false;
            double? straightX = null, straightY = null, offsetX = null, offsetY = null;
            if (straight is ValueTuple<double, double, double> s)
            {
                straightX = s.Item1;
                straightY = s.Item2;
                straightOk = s.Item1 >= 512080.0 && s.Item1 < 512081.0 && s.Item2 >= 5.9;
            }
            if (offset is ValueTuple<double, double, double> o)
            {
                offsetX = o.Item1;
                offsetY = o.Item2;
                fallbackOk = o.Item1 >= 512080.25 && o.Item1 <= 512080.75 && o.Item2 >= 5.9;
            }

            return StartPairCross(api, b16BridgeDoor,
                new Vec3d(512080.50, 6.05, 512018.85),
                new Vec3d(512080.50, 6.05, 512018.15),
                new BlockPos(512080, 6, 512023, 0),
                new { straightOk, straightX, straightY, probeCenterFallbackOk = fallbackOk, offsetX, offsetY });
        }

        static TextCommandResult Batch16JamStatus(ICoreServerAPI api)
        {
            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            var movingField = resType.GetField("ambientMoving", AllFlags);
            object Info(long id)
            {
                var e = api.World.GetEntityById(id);
                if (e == null) return new { alive = false, x = 0.0, y = 0.0, z = 0.0, activity = "", moving = false };
                if (e.Pos.Y < b16MinY) b16MinY = e.Pos.Y;
                return new
                {
                    alive = e.Alive,
                    x = Math.Round(e.Pos.X, 2),
                    y = Math.Round(e.Pos.Y, 2),
                    z = Math.Round(e.Pos.Z, 2),
                    activity = ReadAttr(e, "activity"),
                    moving = movingField != null && (bool)movingField.GetValue(e)
                };
            }
            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                r1 = Info(b16R1Id),
                r2 = Info(b16R2Id),
                minY = Math.Round(b16MinY, 2)
            }));
        }
    }
}
