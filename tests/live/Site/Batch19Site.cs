using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text.Json;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageTestSite
{
    public sealed partial class Site : ModSystem
    {
        static readonly BlockPos b19Supply = new(512056, 3, 512023, 0),
            b19Bed = new(512066, 3, 512023, 0),
            b19Corner = new(512054, 3, 512010, 0);
        static string b19HouseId;

        static TextCommandResult Batch19Setup(ICoreServerAPI api)
        {
            ResetWorldEntities(api, killAllVillages: true);
            b19HouseId = null;
            var world = api.World;
            var map = world.BlockAccessor;
            ClearRegion(world, 512046, 512078, 3, 18, 512004, 512032);

            var stone = world.GetBlock(new AssetLocation("game", "rock-granite"));
            for (int x = 512046; x <= 512078; x++)
                for (int z = 512004; z <= 512032; z++)
                    map.SetBlock(stone.Id, new BlockPos(x, 2, z, 0));

            var plan = new List<(BlockPos At, string Code)> { (b19Supply, "chest-south") };
            plan.AddRange(BedPlan(b19Bed));
            if (Place(world, plan, false) is { } err) return err;
            ClearChest(map, b19Supply);
            return TextCommandResult.Success("Site ready.");
        }

        static string ReadResAttr(Vintagestory.API.Common.Entities.Entity e, string key) =>
            (string)e.GetType().GetMethod("Read", AllFlags)?.Invoke(e, new object[] { key }) ?? "";

        static object ActiveMembership(ICoreServerAPI api)
        {
            var villagesType = VillageAsm.GetType("VillageSample.Villages", true);
            var villages = villagesType.GetMethod("Of", AllFlags, null, new[] { typeof(ICoreServerAPI) }, null).Invoke(null, new object[] { api });
            if (villages == null) return null;
            var founded = villagesType.GetProperty("Founded", AllFlags)?.GetValue(villages) as System.Collections.IEnumerable;
            if (founded != null)
                foreach (var m in founded) return m;
            return null;
        }

        static TextCommandResult Batch19Plan(ICoreServerAPI api)
        {
            var mem = ActiveMembership(api) ?? throw new InvalidOperationException("No active village found.");
            var memType = mem.GetType();
            var builder = api.World.LoadedEntities.Values.FirstOrDefault(e => e.Alive && e.GetType().Name == "Resident" &&
                string.Equals(ReadResAttr(e, "trade"), "Builder", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("No hired Builder found.");
            var owner = api.World.AllOnlinePlayers.FirstOrDefault()
                ?? throw new InvalidOperationException("No online player found.");

            // Load ModuleBooks and extract rammed-draw-gate + wall-rammed-earth style.
            var booksTask = (Task)memType.GetMethod("ModuleBooks", AllFlags).Invoke(mem, null);
            booksTask.GetAwaiter().GetResult();
            var books = booksTask.GetType().GetProperty("Result", AllFlags).GetValue(booksTask);
            var booksType = books.GetType();
            var modules = booksType.GetProperty("Modules", AllFlags).GetValue(books);
            var module = modules.GetType().GetProperty("Item").GetValue(modules, new object[] { "rammed-draw-gate" });
            if (module == null) throw new InvalidOperationException("Missing rammed-draw-gate module.");

            var wallsEnum = (System.Collections.IEnumerable)booksType.GetProperty("Walls", AllFlags).GetValue(books);
            object style = null;
            foreach (var entry in wallsEnum)
            {
                var st = entry.GetType().GetField("Item2").GetValue(entry);
                if ((string)st.GetType().GetField("Name", AllFlags).GetValue(st) == "wall-rammed-earth")
                {
                    style = st;
                    break;
                }
            }
            if (style == null) throw new InvalidOperationException("Missing wall-rammed-earth style.");
            var lyingObj = style.GetType().GetProperty("Lying", AllFlags).GetValue(style);
            var shared = booksType.GetProperty("Shared", AllFlags).GetValue(books);
            var rolesDict = (System.Collections.IDictionary)shared.GetType().GetField("Roles", AllFlags).GetValue(shared);
            var choicesMethod = style.GetType().GetMethod("Choices", AllFlags);

            var cellType = VillageAsm.GetType("VillageSample.Cell", true);
            var pieceType = VillageAsm.GetType("VillageSample.Piece", true);
            var planType = VillageAsm.GetType("VillageSample.Plan", true);
            var codesType = VillageAsm.GetType("VillageSample.Codes", true);
            var ringworkType = VillageAsm.GetType("VillageSample.Ringwork", true);
            var siteType = VillageAsm.GetType("VillageSample.Site", true);
            var buildingType = VillageAsm.GetType("VillageSample.Building", true);
            var wallPartType = VillageAsm.GetType("VillageSample.WallPart", true);
            var wallType = VillageAsm.GetType("VillageSample.Wall", true);
            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            var fillType = VillageAsm.GetType("VillageSample.Fill", true);
            var waysType = VillageAsm.GetType("VillageSample.Ways", true);
            var rehearsalType = VillageAsm.GetType("VillageSample.Rehearsal", true);
            var groundType = VillageAsm.GetType("VillageSample.Ground", true);

            object MakeCell(int x, int y, int z) => Activator.CreateInstance(cellType, x, y, z);
            int CellX(object c) => (int)cellType.GetProperty("X", AllFlags).GetValue(c);
            int CellY(object c) => (int)cellType.GetProperty("Y", AllFlags).GetValue(c);
            int CellZ(object c) => (int)cellType.GetProperty("Z", AllFlags).GetValue(c);

            // Lower half of rammed-draw-gate: y = 0, 1, 2, 3 (matching Walk=5, Full=true).
            var modParts = (System.Collections.IEnumerable)module.GetType().GetField("Parts", AllFlags).GetValue(module);
            var worldPieces = new List<object>();
            var rawFrom = MakeCell(512061, 3, 512019);
            int minX = CellX(rawFrom), minY = CellY(rawFrom), minZ = CellZ(rawFrom);
            foreach (var p in modParts)
            {
                var pAt = p.GetType().GetProperty("At", AllFlags).GetValue(p);
                int py = CellY(pAt);
                if (py >= 4) continue;
                int wx = b19Corner.X + CellX(pAt), wy = b19Corner.Y + py, wz = b19Corner.Z + CellZ(pAt);
                minX = Math.Min(minX, wx); minY = Math.Min(minY, wy); minZ = Math.Min(minZ, wz);
                string role = (string)p.GetType().GetProperty("Role", AllFlags).GetValue(p);
                string side = (string)p.GetType().GetProperty("Side", AllFlags).GetValue(p);
                string look = (string)p.GetType().GetProperty("Look", AllFlags).GetValue(p);
                worldPieces.Add(Activator.CreateInstance(pieceType, MakeCell(wx, wy, wz), role, side, look));
            }

            var cornerCell = MakeCell(minX, minY, minZ);
            var cornerSite = Activator.CreateInstance(siteType, minX, minY, minZ, 0);
            var relFrom = MakeCell(CellX(rawFrom) - minX, CellY(rawFrom) - minY, CellZ(rawFrom) - minZ);
            var relArr = Array.CreateInstance(pieceType, worldPieces.Count);
            for (int i = 0; i < worldPieces.Count; i++)
            {
                var p = worldPieces[i];
                var pAt = pieceType.GetProperty("At", AllFlags).GetValue(p);
                var relAt = MakeCell(CellX(pAt) - minX, CellY(pAt) - minY, CellZ(pAt) - minZ);
                relArr.SetValue(Activator.CreateInstance(pieceType, relAt,
                    pieceType.GetProperty("Role", AllFlags).GetValue(p),
                    pieceType.GetProperty("Side", AllFlags).GetValue(p),
                    pieceType.GetProperty("Look", AllFlags).GetValue(p)), i);
            }

            var groundArr = Array.CreateInstance(cellType, 1);
            groundArr.SetValue(relFrom, 0);
            string wallGateName = (string)ringworkType.GetField("WallGate", AllFlags).GetValue(null);
            string here = (string)planType.GetField("Here", AllFlags).GetValue(null);
            string drawing = (string)planType.GetMethod("Draw", AllFlags).Invoke(null, new object[]
            {
                wallGateName, relArr, groundArr, relFrom, lyingObj, null, null, null, here, null
            });
            var barePlan = planType.GetMethod("Read", AllFlags).Invoke(null, new object[] { drawing });
            var plan = planType.GetMethod("Moved", AllFlags).Invoke(barePlan, new object[] { cornerCell });
            var planPieces = (Array)planType.GetProperty("Pieces", AllFlags).GetValue(plan);

            // Pre-place masonry pieces (everything except bars and winch).
            var fullMethod = codesType.GetMethod("Full", AllFlags);
            var map = api.World.BlockAccessor;
            var standingList = new List<object>();
            for (int i = 0; i < planPieces.Length; i++)
            {
                var p = planPieces.GetValue(i);
                string role = (string)pieceType.GetProperty("Role", AllFlags).GetValue(p);
                if (role is "bars" or "winch") continue;
                string side = (string)pieceType.GetProperty("Side", AllFlags).GetValue(p);
                string look = (string)pieceType.GetProperty("Look", AllFlags).GetValue(p);
                var roleDef = rolesDict[role] ?? throw new InvalidOperationException($"Unknown role '{role}'.");
                var choices = (string[])choicesMethod.Invoke(style, new[] { roleDef, side, look });
                if (choices == null || choices.Length == 0)
                    throw new InvalidOperationException($"No block choices in wall-rammed-earth for '{role}' ({look}, {side}).");
                string fullCode = (string)fullMethod.Invoke(null, new object[] { choices[0] });
                var block = api.World.GetBlock(new AssetLocation(fullCode));
                if (block == null || block.Id == 0)
                    throw new InvalidOperationException($"Failed to resolve block '{fullCode}' for {role} ({look}, {side}).");
                var pAt = pieceType.GetProperty("At", AllFlags).GetValue(p);
                var bp = new BlockPos(CellX(pAt), CellY(pAt), CellZ(pAt), 0);
                map.SetBlock(block.Id, bp);
                map.MarkBlockDirty(bp);
                standingList.Add(p);
            }

            string builderId = ReadResAttr(builder, "identity");
            var tempHouse = Activator.CreateInstance(buildingType, Guid.NewGuid().ToString("N"), wallGateName, builderId, cornerSite, 0, new Dictionary<string, string>());
            buildingType.GetProperty("Drawing", AllFlags).SetValue(tempHouse, drawing);
            buildingType.GetProperty("Land", AllFlags).SetValue(tempHouse, true);

            var missingArr = (Array)resType.GetMethod("Missing", AllFlags).Invoke(null, new object[] { api.World, tempHouse, plan });
            int barsMissing = 0, winchMissing = 0;
            var barYs = new List<int>();
            foreach (var m in missingArr)
            {
                string role = (string)pieceType.GetProperty("Role", AllFlags).GetValue(m);
                var mAt = pieceType.GetProperty("At", AllFlags).GetValue(m);
                if (role == "bars") { barsMissing++; barYs.Add(CellY(mAt)); }
                else if (role == "winch") winchMissing++;
                else throw new InvalidOperationException($"Unexpected missing piece role '{role}' at {CellX(mAt)},{CellY(mAt)},{CellZ(mAt)}.");
            }
            if (missingArr.Length != 13 || barsMissing != 12 || winchMissing != 1)
                throw new InvalidOperationException($"Expected 13 missing pieces (12 bars + 1 winch), got {missingArr.Length} ({barsMissing} bars, {winchMissing} winch).");

            // Run the REAL production Rehearsal with turning delegate wrapping Resident.SiteWays.
            var lfMap = api.World.GetLockFreeBlockAccessor();
            var fill = resType.GetMethod("FillOf", AllFlags).Invoke(null, new object[] { lfMap, 0 });
            var free = resType.GetMethod("Clear", AllFlags, null, new[] { typeof(IWorldAccessor), typeof(IBlockAccessor), siteType, typeof(IPlayer) }, null).Invoke(null, new object[] { api.World, lfMap, cornerSite, owner });

            var fillFuncType = typeof(System.Func<,>).MakeGenericType(cellType, fillType);
            var piecesEnumType = typeof(IEnumerable<>).MakeGenericType(pieceType);
            var gateDelegateType = typeof(System.Func<,,,,>).MakeGenericType(groundType, cellType, typeof(float), typeof(BlockFacing),
                typeof(Nullable<>).MakeGenericType(typeof(ValueTuple<,>).MakeGenericType(cellType, cellType)));
            var siteWaysMethod = resType.GetMethod("SiteWays", AllFlags);
            var pPlan = Expression.Parameter(planType, "p");
            var pFill = Expression.Parameter(fillFuncType, "f");
            var pMore = Expression.Parameter(piecesEnumType, "more");
            var pFrom = Expression.Parameter(cellType, "from");
            var callSiteWays = Expression.Call(siteWaysMethod, pPlan, pFill, pMore, pFrom,
                Expression.Constant(float.NaN), Expression.Constant(null, gateDelegateType));
            var turningDelegateType = typeof(System.Func<,,,,>).MakeGenericType(planType, fillFuncType, piecesEnumType, cellType, waysType);
            var turning = Expression.Lambda(turningDelegateType, callSiteWays, pPlan, pFill, pMore, pFrom).Compile();

            var rehearsalCtor = rehearsalType.GetConstructor(AllFlags, null,
                new[] { fillFuncType, turningDelegateType, typeof(Predicate<>).MakeGenericType(cellType) }, null)
                ?? throw new InvalidOperationException("Missing Rehearsal turning constructor.");
            var mind = rehearsalCtor.Invoke(new[] { fill, turning, free });

            var frontArr = (Array)planType.GetProperty("Front", AllFlags).GetValue(plan);
            var exitCell = frontArr.GetValue(1);
            var standingArr = Array.CreateInstance(pieceType, standingList.Count);
            for (int i = 0; i < standingList.Count; i++) standingArr.SetValue(standingList[i], i);

            var buildArgs = new object[] { plan, exitCell, 0, standingArr, null };
            var stuck = rehearsalType.GetMethod("Build", AllFlags).Invoke(mind, buildArgs);
            int left = (int)buildArgs[2];
            if (stuck != null || left != 0)
                throw new InvalidOperationException($"Rehearsal failed: left={left} stuck={stuck}");

            int[] order = (int[])rehearsalType.GetProperty("Order", AllFlags).GetValue(mind);
            bool footholdsInOrder = order.Any(n => n < 0);
            int maxBarPos = -1, lastFootholdPos = -1, winchPos = -1;
            for (int idx = 0; idx < order.Length; idx++)
            {
                int n = order[idx];
                if (n < 0) { lastFootholdPos = idx; continue; }
                string role = (string)pieceType.GetProperty("Role", AllFlags).GetValue(planPieces.GetValue(n));
                if (role == "bars") maxBarPos = idx;
                else if (role == "winch") winchPos = idx;
            }
            bool winchAfterBars = winchPos > maxBarPos && maxBarPos >= 0;
            bool winchAfterSteps = winchPos > lastFootholdPos;

            // Register 1-part Wall in TheirWall so WallRows returns (part.Rows(), true) if Rethink runs.
            var firstArr = new int[planPieces.Length];
            for (int i = 0; i < planPieces.Length; i++)
                firstArr[i] = (int)pieceType.GetProperty("Stage", AllFlags).GetValue(planPieces.GetValue(i));
            var wallPart = Activator.CreateInstance(wallPartType, 0, wallGateName, cornerSite, drawing, Array.Empty<int>(), Array.Empty<int>());
            wallPartType.GetProperty("Kit", AllFlags).SetValue(wallPart, "rammed-earth-wall");
            wallPartType.GetProperty("Along", AllFlags).SetValue(wallPart, 0);
            wallPartType.GetProperty("First", AllFlags).SetValue(wallPart, firstArr);
            var wpArr = Array.CreateInstance(wallPartType, 1);
            wpArr.SetValue(wallPart, 0);
            var wall = Activator.CreateInstance(wallType, new object[] { wpArr });
            memType.GetProperty("TheirWall", AllFlags).SetValue(mem, wall);

            string houseId = Guid.NewGuid().ToString("N");
            var house = Activator.CreateInstance(buildingType, houseId, wallGateName, builderId, cornerSite, 0, new Dictionary<string, string>());
            buildingType.GetProperty("Drawing", AllFlags).SetValue(house, drawing);
            buildingType.GetProperty("Order", AllFlags).SetValue(house, order);
            buildingType.GetProperty("Land", AllFlags).SetValue(house, true);
            memType.GetMethod("Keep", AllFlags).Invoke(mem, new[] { house });
            b19HouseId = houseId;

            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                plannedPieces = planPieces.Length,
                missingCount = missingArr.Length,
                barsCount = barsMissing,
                winchCount = winchMissing,
                footholdsInOrder,
                winchAfterBars,
                winchAfterSteps,
                winchPos,
                maxBarPos,
                lastFootholdPos,
                barYs = barYs.Distinct().OrderBy(y => y).ToArray()
            }));
        }

        static TextCommandResult Batch19Status(ICoreServerAPI api)
        {
            var map = api.World.BlockAccessor;
            var bars = new List<object>();
            var winches = new List<object>();
            for (int x = 512054; x <= 512068; x++)
                for (int y = 3; y <= 11; y++)
                    for (int z = 512010; z <= 512018; z++)
                    {
                        var pos = new BlockPos(x, y, z, 0);
                        var blk = map.GetBlock(pos);
                        string code = blk?.Code?.ToString() ?? "";
                        if (code.StartsWith("kinandcraft:gatebars-", StringComparison.Ordinal))
                            bars.Add(new { x, y, z, code });
                        else if (code.StartsWith("kinandcraft:gatewinch-", StringComparison.Ordinal))
                        {
                            var be = map.GetBlockEntity(pos);
                            var t = be?.GetType();
                            winches.Add(new
                            {
                                x, y, z, code,
                                known = be != null && (bool)t.GetProperty("Known", AllFlags).GetValue(be),
                                up = be != null && (bool)t.GetProperty("Up", AllFlags).GetValue(be),
                                down = be != null && (bool)t.GetProperty("Down", AllFlags).GetValue(be),
                                barred = be != null && (bool)t.GetProperty("Barred", AllFlags).GetValue(be),
                                raised = be != null ? (int)t.GetProperty("Raised", AllFlags).GetValue(be) : 0,
                                wants = be != null ? (string)t.GetProperty("Wants", AllFlags).GetValue(be) : "",
                                stuck = be != null ? (string)t.GetProperty("Stuck", AllFlags).GetValue(be) : ""
                            });
                        }
                    }

            int passageSteps = 0;
            for (int x = 512060; x <= 512062; x++)
                for (int y = 3; y <= 6; y++)
                    for (int z = 512010; z <= 512019; z++)
                    {
                        string path = map.GetBlock(new BlockPos(x, y, z, 0))?.Code?.Path ?? "";
                        if (path.StartsWith("cob-", StringComparison.Ordinal) || path == "packeddirt")
                            passageSteps++;
                    }

            bool houseDone = false;
            int missingCount = -1, stepsCount = -1;
            var mem = ActiveMembership(api);
            if (mem != null && b19HouseId != null)
            {
                var memType = mem.GetType();
                var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(mem, null);
                var buildings = reg?.GetType().GetProperty("Buildings", AllFlags)?.GetValue(reg) as System.Collections.IEnumerable;
                object house = null;
                if (buildings != null)
                    foreach (var b in buildings)
                        if ((string)b.GetType().GetProperty("Id", AllFlags).GetValue(b) == b19HouseId)
                        { house = b; break; }
                if (house != null)
                {
                    houseDone = (bool)house.GetType().GetProperty("Done", AllFlags).GetValue(house);
                    var plan = memType.GetMethod("Standing", AllFlags).Invoke(mem, new[] { house });
                    var resType = VillageAsm.GetType("VillageSample.Resident", true);
                    missingCount = ((Array)resType.GetMethod("Missing", AllFlags).Invoke(null, new[] { api.World, house, plan })).Length;
                    stepsCount = ((Array)resType.GetMethod("Steps", AllFlags).Invoke(null, new[] { api.World, house, plan })).Length;
                }
            }

            object builderInfo = null;
            var builder = api.World.LoadedEntities.Values.FirstOrDefault(e => e.Alive && e.GetType().Name == "Resident" &&
                string.Equals(ReadResAttr(e, "trade"), "Builder", StringComparison.OrdinalIgnoreCase));
            if (builder != null)
            {
                var wa = builder.WatchedAttributes;
                builderInfo = new
                {
                    name = builder.GetName(),
                    job = wa.GetString("village:job"),
                    activity = wa.GetString("village:activity"),
                    problem = wa.GetString("village:builderProblem"),
                    result = wa.GetString("village:result"),
                    unsettled = wa.GetString("village:unsettled")
                };
            }

            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                houseDone, missingCount, stepsCount, passageSteps, bars, winches, builder = builderInfo
            }));
        }

        static TextCommandResult Batch19GateOp(ICoreServerAPI api, string op)
        {
            var map = api.World.BlockAccessor;
            BlockEntity winch = null;
            for (int x = 512054; x <= 512068 && winch == null; x++)
                for (int y = 3; y <= 6 && winch == null; y++)
                    for (int z = 512010; z <= 512018 && winch == null; z++)
                    {
                        var pos = new BlockPos(x, y, z, 0);
                        if (map.GetBlock(pos)?.Code?.ToString().StartsWith("kinandcraft:gatewinch-", StringComparison.Ordinal) == true)
                            winch = map.GetBlockEntity(pos);
                    }
            if (winch == null) throw new InvalidOperationException("No built gate winch found.");
            var owner = api.World.AllOnlinePlayers.FirstOrDefault()
                ?? throw new InvalidOperationException("No online player found.");
            var wt = winch.GetType();
            switch (op)
            {
                case "raise":
                {
                    string err = (string)wt.GetMethod("Ask", AllFlags).Invoke(winch, new object[] { "up", owner });
                    if (err != null) throw new InvalidOperationException("Ask(up) failed: " + err);
                    wt.GetMethod("Crank", AllFlags).Invoke(winch, new object[] { 20f });
                    break;
                }
                case "lower":
                {
                    string err = (string)wt.GetMethod("Ask", AllFlags).Invoke(winch, new object[] { "down", owner });
                    if (err != null) throw new InvalidOperationException("Ask(down) failed: " + err);
                    break;
                }
                case "bar":
                {
                    string err = (string)wt.GetMethod("Bar", AllFlags).Invoke(winch, new object[] { (bool?)true, owner, owner });
                    if (err != null) throw new InvalidOperationException("Bar(true) failed: " + err);
                    break;
                }
                default:
                    throw new InvalidOperationException("Unknown batch19 gate op: " + op);
            }
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch19EmptyYard(ICoreServerAPI api)
        {
            ClearChest(api.World.BlockAccessor, new BlockPos(512060, 3, 512026, 0));
            return TextCommandResult.Success("Site ready.");
        }
    }
}
