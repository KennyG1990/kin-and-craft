using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageTestSite
{
    public sealed partial class Site : ModSystem
    {
        static object batch13CampMem, batch13CharcoalMem, batch13PitMem;
        static bool batch13CharcoalStripped;
        static long batch13PitRunnerId, batch13PitFoeId;
        static double batch13PitMinY = 999.0;

        static readonly BlockPos b13Trunk = new(512054, 3, 512024, 0),
            b13Heap = new(512056, 3, 512024, 0),
            b13ArborStore = new(512058, 3, 512024, 0),
            b13CampFire = new(512064, 3, 512025, 0),
            b13CookMain = new(512068, 3, 512028, 0),
            b13CookSupply = new(512071, 3, 512026, 0),
            b13CookStore = new(512069, 3, 512025, 0),
            b13CookOther = new(512065, 3, 512025, 0),
            b13SmithAnvil = new(512078, 3, 512028, 0),
            b13SmithYard = new(512077, 3, 512020, 0),
            b13SmithBench = new(512079, 3, 512028, 0),
            b13SmithStore = new(512080, 3, 512024, 0),
            b13GlassMain = new(512046, 3, 512028, 0),
            b13GlassSupply = new(512049, 3, 512026, 0),
            b13GlassStore = new(512047, 3, 512025, 0);

        static readonly BlockPos b13GlassVMain = new(512054, 3, 512028, 0),
            b13GlassVSupply = new(512057, 3, 512026, 0),
            b13GlassVStore = new(512055, 3, 512025, 0),
            b13GlassVOther = new(512051, 3, 512025, 0),
            b13GlassVTrunk = new(512060, 3, 512021, 0),
            b13GlassVHeap = new(512070, 3, 512021, 0);

        static readonly string HearthPlanJson =
            "{\"name\":\"hearth\",\"signs\":{\"#\":\"chimney\",\"=\":\"boards\",\"F\":\"firepit\"},\"levels\":[[\"####\",\"=F#.\",\"####\"]],\"exit\":[3,0,1],\"way\":\"east\"}";

        static object MakeSiteObj(BlockPos p) =>
            Activator.CreateInstance(VillageAsm.GetType("VillageSample.Site", true), p.X, p.Y, p.Z, p.dimension);

        static TextCommandResult ErrOf(TextCommandResult r) => r == null || r.Status == EnumCommandStatus.Success ? null : r;

        static void ClearRegion(IWorldAccessor world, int x0, int x1, int y0, int y1, int z0, int z1)
        {
            var map = world.BlockAccessor;
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    for (int y = y0; y <= y1; y++)
                        map.SetBlock(0, new BlockPos(x, y, z, 0));
        }

        static void ClearChestSlots(IWorldAccessor world, BlockPos p)
        {
            if (world.BlockAccessor.GetBlockEntity(p) is not IBlockEntityContainer box) return;
            foreach (var slot in box.Inventory)
            {
                slot.Itemstack = null;
                slot.MarkDirty();
            }
            world.BlockAccessor.GetBlockEntity(p).MarkDirty(true);
        }

        static int CountChestCode(IWorldAccessor world, BlockPos p, string codeOrPrefix, bool prefix = false)
        {
            if (world.BlockAccessor.GetBlockEntity(p) is not IBlockEntityContainer box) return 0;
            return box.Inventory
                .Where(s => !s.Empty && s.Itemstack.Collectible.Code is { Path: { } path } &&
                    (prefix ? path.StartsWith(codeOrPrefix, StringComparison.Ordinal) : path == codeOrPrefix))
                .Sum(s => s.StackSize);
        }

        static int EmptyChestSlots(IWorldAccessor world, BlockPos p) =>
            (world.BlockAccessor.GetBlockEntity(p) as IBlockEntityContainer)?.Inventory.Count(s => s.Empty) ?? -1;

        static void ResetWorldEntities(ICoreServerAPI api, bool killAllVillages = true)
        {
            api.ModLoader.GetModSystem<WeatherSystemServer>().OverridePrecipitation = 0f;
            var settingsType = VillageAsm.GetType("VillageSample.Settings", true);
            settingsType.GetProperty("Enabled", AllFlags).SetValue(settingsType.GetProperty("Now", AllFlags).GetValue(null), true);

            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            foreach (var e in api.World.LoadedEntities.Values.Where(e =>
                e.Alive && (resType.IsInstanceOfType(e) || e.Code?.Path?.StartsWith("drifter-", StringComparison.Ordinal) == true)).ToArray())
                e.Die(EnumDespawnReason.Removed);

            if (killAllVillages)
            {
                var save = api.WorldManager.SaveGame;
                var villagesType = VillageAsm.GetType("VillageSample.Villages", true);
                villagesType.GetMethod("Retire", AllFlags)?.Invoke(null, new object[] { api });
                var openTable = villagesType.GetField("open", AllFlags)?.GetValue(null);
                openTable?.GetType().GetMethod("Remove", new[] { typeof(ISaveGame) })?.Invoke(openTable, new object[] { save });

                string campPrefix = (string)VillageAsm.GetType("VillageSample.Founder", true).GetField("Itself", AllFlags)?.GetValue(null) ?? "village:";
                foreach (var claim in api.World.Claims.All.Where(c => c.OwnedByPlayerUid?.StartsWith(campPrefix, StringComparison.Ordinal) == true).ToArray())
                    api.World.Claims.Remove(claim);

                foreach (string domain in new[] { "kinandcraft", "villagersample" })
                    foreach (string key in new[] { "villages", "camps" })
                        if (save.GetData(domain + ":" + key) != null)
                            save.StoreData(domain + ":" + key, null);

                string[] slotKeys = { "membership", "arrivals", "laid", "vacant", "map", "families", "wall", "board", "mines", "doors", "paths", "stairs", "people" };
                for (int i = 0; i < 6; i++)
                {
                    string suffix = i == 0 ? "" : ":" + i;
                    foreach (string domain in new[] { "kinandcraft", "villagersample" })
                        foreach (string key in slotKeys)
                            if (save.GetData(domain + ":" + key + suffix) != null)
                                save.StoreData(domain + ":" + key + suffix, null);
                }
            }
        }

        static Entity FindLiveResident(ICoreServerAPI api, string tradeTitle)
        {
            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            return api.World.LoadedEntities.Values.FirstOrDefault(e =>
                e.Alive && resType.IsInstanceOfType(e) &&
                string.Equals((string)resType.GetMethod("Read", AllFlags).Invoke(e, new object[] { "trade" }), tradeTitle, StringComparison.OrdinalIgnoreCase));
        }

        static string ReadAttr(Entity e, string key)
        {
            if (e == null) return "";
            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            return (string)resType.GetMethod("Read", AllFlags).Invoke(e, new object[] { key }) ?? "";
        }

        static object FindWorkshop(object reg, string duty)
        {
            var arr = reg.GetType().GetProperty("Workplaces", AllFlags).GetValue(reg) as System.Collections.IEnumerable;
            if (arr == null) return null;
            foreach (var w in arr)
                if ((string)w.GetType().GetProperty("Duty", AllFlags).GetValue(w) == duty)
                    return w;
            return null;
        }

        static void SuppressShelters(object mem, double hoursAhead = 48.0)
        {
            var memType = mem.GetType();
            double hourNow = (double)memType.GetProperty("Hour", AllFlags).GetValue(mem);
            var shDict = (System.Collections.IDictionary)memType.GetField("sheltered", AllFlags).GetValue(mem);
            foreach (string planName in new[] { "wall", "kiln", "garden", "store", "pen", "glasshouse" })
                shDict[planName] = hourNow + hoursAhead;
        }

        static TextCommandResult BuildSleepHall(IWorldAccessor world, IPlayer player, BlockPos[] beds)
        {
            var plan = new List<(BlockPos At, string Code)>();
            int x0 = beds.Min(b => b.X) - 1, x1 = beds.Max(b => b.X) + 1;
            int z0 = beds[0].Z - 1, z1 = beds[0].Z + 3;
            int doorX = (x0 + x1) / 2;
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    bool wall = x == x0 || x == x1 || z == z0 || z == z1;
                    bool doorHole = x == doorX && z == z1;
                    for (int y = 3; y <= 5; y++)
                        if (wall && !(doorHole && y <= 4))
                            plan.Add((new BlockPos(x, y, z, 0), "cobblestone-granite"));
                    plan.Add((new BlockPos(x, 6, z, 0), "planks-oak-ns"));
                }
            foreach (var b in beds)
                if (Bed(world, b) is { } bErr) return bErr;
            if (Place(world, plan, false) is { } pErr) return pErr;
            if (Hang(world, player, new BlockPos(doorX, 3, z1, 0)) is { } dErr) return dErr;
            return null;
        }

        static void ReleaseResidentOrder(Entity who, string keyPrefix)
        {
            if (who == null) return;
            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            var endMethod = resType.GetMethod("EndExecution", AllFlags);
            if (endMethod != null)
            {
                endMethod.Invoke(who, new object[] { who, null });
            }
            else
            {
                var a = resType.GetField("action", AllFlags).GetValue(who);
                var eng = a?.GetType().GetField("Engine", AllFlags)?.GetValue(a) as IDisposable;
                eng?.Dispose();
                resType.GetField("action", AllFlags).SetValue(who, null);
            }
            resType.GetMethod("ForgetOrder", AllFlags)?.Invoke(who, null);
            string key = (string)resType.GetField("Key", AllFlags)?.GetValue(null) ?? "village:";
            who.WatchedAttributes.RemoveAttribute(key + "finished");
            resType.GetField("nextLook", AllFlags)?.SetValue(who, 0L);
            (resType.GetField("failed", AllFlags)?.GetValue(who) as System.Collections.IDictionary)?.Clear();
            if (!string.IsNullOrEmpty(keyPrefix))
                resType.GetMethod("Write", AllFlags).Invoke(who, new object[] { keyPrefix + "Order", "" });
            resType.GetMethod("Write", AllFlags).Invoke(who, new object[] { "unsettled", "" });
            resType.GetMethod("Write", AllFlags).Invoke(who, new object[] { "job", "done" });
        }

        static void ClearResidentPack(Entity who)
        {
            if (who == null) return;
            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            var carrier = resType.GetMethod("Carrier", AllFlags)?.Invoke(who, null);
            var inv = carrier?.GetType().GetProperty("Inventory", AllFlags)?.GetValue(carrier) as InventoryBase;
            if (inv == null) return;
            foreach (var s in inv)
            {
                s.Itemstack = null;
                s.MarkDirty();
            }
            carrier.GetType().GetMethod("storeInv", AllFlags)?.Invoke(carrier, null);
        }

        // === #657 & #658: Unfinished firepit hearths reserve firewood across porridge; smith bench craft does not block trunk part craft ===
        static void UseSurvivalPlayStyle(ICoreServerAPI api)
        {
            if (api.WorldManager.CurrentPlayStyle is { } ps) ps.Code = "surviveandbuild";
        }

        static TextCommandResult Batch13HearthSetup(ICoreServerAPI api, IPlayer player)
        {
            UseSurvivalPlayStyle(api);
            ResetWorldEntities(api, killAllVillages: true);
            var world = api.World;
            ClearRegion(world, 512036, 512086, 3, 10, 511998, 512038);

            var beds = new[]
            {
                new BlockPos(512058, 3, 512018, 0),
                new BlockPos(512060, 3, 512018, 0),
                new BlockPos(512062, 3, 512018, 0),
                new BlockPos(512064, 3, 512018, 0),
                new BlockPos(512066, 3, 512018, 0)
            };
            var err = BuildSleepHall(world, player, beds)
                ?? Place(world, new() { (b13Trunk, "chest-south"), (b13Heap, "chest-east") }, true)
                ?? ErrOf(Workplace(world, "cook", b13CookMain))
                ?? ErrOf(Smithy(world, b13SmithAnvil, (x, z) => (x, z), true));
            if (err != null) return err;

            ClearChestSlots(world, b13CookSupply);
            ClearChestSlots(world, b13CookStore);
            ClearChestSlots(world, b13CookOther);
            ClearChestSlots(world, b13SmithYard);
            ClearChestSlots(world, b13SmithStore);
            if (Stock(world, b13CookSupply, "claypot-blue-fired:1 bowl-blue-fired:2 grain-spelt:8 firestarter:1") is { } csErr) return csErr;
            if (Stock(world, b13SmithYard, "- charcoal:10 nugget-nativecopper:20 firestarter:1 tongs:1 crucible-blue-fired:1") is { } syErr) return syErr;
            if (Stock(world, b13SmithStore, "stone-granite:1 stick:1") is { } ssErr) return ssErr;
            if (Stock(world, b13Trunk, "log-placed-oak-ud:16 saw-copper:1") is { } tErr) return tErr;

            // Settle camp on b13CookMain so the village has one firepit (cook uses b13CookMain + b13CookSupply + b13CookStore).
            // Members(reg) grants are admitted asynchronously over subsequent WatchOwn/TakeIn ticks, so hearth1/hearth2 are added in Batch13HearthCheck once builder is admitted.
            batch13CampMem = SettleTestCamp(api, "Hearthvale", b13CookMain,
                new[] { ("builder", "female"), ("cook", "male"), ("smith", "female"), ("arborist", "male") },
                beds, b13Trunk, b13Heap);
            SuppressShelters(batch13CampMem);

            var memType = batch13CampMem.GetType();
            double hourNow = (double)memType.GetProperty("Hour", AllFlags).GetValue(batch13CampMem);
            memType.GetField("nextHouse", AllFlags).SetValue(batch13CampMem, hourNow + 48.0);
            memType.GetField("nextAhead", AllFlags).SetValue(batch13CampMem, hourNow + 48.0);

            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch13HearthCheck(ICoreServerAPI api, IPlayer player)
        {
            if (batch13CampMem == null) return TextCommandResult.Error("batch13_hearth_setup has not run.");
            var memType = batch13CampMem.GetType();
            var readMethod = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null);
            var reg = readMethod.Invoke(batch13CampMem, null);
            var campOwner = (IPlayer)(memType.GetMethod("ResolveOwner", AllFlags).Invoke(batch13CampMem, null) ?? player);
            var cook = FindLiveResident(api, "Cook");
            var smith = FindLiveResident(api, "Smith");
            var builder = FindLiveResident(api, "Builder");
            var arborist = FindLiveResident(api, "Arborist");
            var cookHome = FindWorkshop(reg, "cook");
            var smithHome = FindWorkshop(reg, "smith");
            var members = (Array)memType.GetMethod("Members", AllFlags).Invoke(batch13CampMem, new[] { reg });
            string builderId = null;
            foreach (var g in members)
            {
                var terms = g.GetType().GetProperty("Terms").GetValue(g);
                if ((string)terms.GetType().GetProperty("Duty").GetValue(terms) == "builder")
                {
                    builderId = (string)terms.GetType().GetProperty("Person").GetValue(terms);
                    break;
                }
            }
            if (cook == null || smith == null || builder == null || arborist == null ||
                cookHome == null || smithHome == null || string.IsNullOrEmpty(builderId))
                return TextCommandResult.Error("Waiting for Hearthvale residents and workplaces.");

            // Release any live settle/craft orders that started while waiting for all residents to join.
            ReleaseResidentOrder(cook, "cook");
            ReleaseResidentOrder(smith, "smith");
            ReleaseResidentOrder(builder, "builder");
            ReleaseResidentOrder(arborist, "arborist");
            ClearResidentPack(cook);
            ClearResidentPack(smith);
            ClearResidentPack(builder);
            ClearResidentPack(arborist);

            ClearChestSlots(api.World, b13CookSupply);
            Stock(api.World, b13CookSupply, "claypot-blue-fired:1 bowl-blue-fired:2 grain-spelt:8 firestarter:1");
            ClearChestSlots(api.World, b13Trunk);
            Stock(api.World, b13Trunk, "firewood:8 log-placed-oak-ud:16 saw-copper:1");

            var bType = VillageAsm.GetType("VillageSample.Building", true);
            var buildMethod = reg.GetType().GetMethod("Build", AllFlags, null, new[] { bType }, null);
            var storeMethod = memType.GetMethod("Store", AllFlags, null, new[] { reg.GetType(), reg.GetType() }, null);
            reg = readMethod.Invoke(batch13CampMem, null);
            var existingHearths = ((System.Collections.IEnumerable)reg.GetType().GetProperty("Buildings", AllFlags).GetValue(reg))
                ?.Cast<object>().Where(b => (string)bType.GetProperty("Plan").GetValue(b) == "hearth").ToArray() ?? Array.Empty<object>();
            if (existingHearths.Length < 2)
            {
                var emptyUsed = new Dictionary<string, string>();
                object MakeHearthBuilding(int x, int z)
                {
                    var b = Activator.CreateInstance(bType, Guid.NewGuid().ToString("N"), "hearth", builderId,
                        Activator.CreateInstance(VillageAsm.GetType("VillageSample.Site", true), x, 3, z, 0), 0, emptyUsed);
                    bType.GetProperty("Drawing").SetValue(b, HearthPlanJson);
                    bType.GetProperty("Land").SetValue(b, false);
                    return b;
                }
                var r2 = buildMethod.Invoke(reg, new[] { MakeHearthBuilding(512040, 512004) });
                var r3 = buildMethod.Invoke(r2, new[] { MakeHearthBuilding(512040, 512010) });
                storeMethod.Invoke(batch13CampMem, new[] { reg, r3 });
                reg = readMethod.Invoke(batch13CampMem, null);
            }

            int hearthFirewood = (int)memType.GetMethod("HearthFirewood", AllFlags).Invoke(batch13CampMem, new[] { reg });
            int trunkFirewood = CountChestCode(api.World, b13Trunk, "firewood");
            var cookErrand = memType.GetMethod("ErrandFor", AllFlags).Invoke(batch13CampMem, new[] { reg, cook, "cook", cookHome, campOwner, null });

            // Toggle Land=true on hearth1 while testing Provide so live ticks never race.
            var blds = ((System.Collections.IEnumerable)reg.GetType().GetProperty("Buildings", AllFlags).GetValue(reg))
                .Cast<object>().Where(b => (string)bType.GetProperty("Plan").GetValue(b) == "hearth").ToArray();
            bType.GetProperty("Land").SetValue(blds[0], true);
            var regWithLand = buildMethod.Invoke(reg, new[] { blds[0] });
            storeMethod.Invoke(batch13CampMem, new[] { reg, regWithLand });
            reg = readMethod.Invoke(batch13CampMem, null);

            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            var campToolsType = VillageAsm.GetType("VillageSample.CampTools", true);
            var actionsType = VillageAsm.GetType("VillageSample.Society+Actions", true);
            var parcelType = VillageAsm.GetType("VillageSample.Parcel", true);
            var smithPlaces = new Dictionary<string, BlockPos> { ["goods"] = b13SmithBench, ["tools"] = b13SmithBench, ["store"] = b13SmithStore };
            var smithJob = actionsType.GetMethod("MakeJob", AllFlags).Invoke(null, new object[] { "smith", Guid.NewGuid().ToString("N") });
            var parcelArr = Array.CreateInstance(parcelType, 1);
            parcelArr.SetValue(Activator.CreateInstance(parcelType, "game:nugget-nativecopper", 1, "copper nuggets", null), 0);
            resType.GetMethod("StartAside", AllFlags).Invoke(smith, new object[] { smithJob, campOwner, smithPlaces, parcelArr, null, "hammer-copper", false });

            var smithOrder = resType.GetProperty("OpenOrder", AllFlags).GetValue(smith);
            bool smithUnblocked = smithOrder != null && !(bool)campToolsType.GetMethod("IsMakingAtChest", AllFlags)
                .Invoke(null, new[] { "hammer-copper", MakeSiteObj(b13SmithBench), MakeSiteObj(b13Trunk), false });

            // Invoke Provide on builder; trunk has log-placed-oak-ud + saw-copper and hearth1 needs boards (= planks-oak-ud).
            bool provideStarted = (bool)memType.GetMethod("Provide", AllFlags).Invoke(batch13CampMem, new[] { reg, builder, "builder", null, campOwner, false });
            var builderOrder = resType.GetProperty("OpenOrder", AllFlags).GetValue(builder);
            string builderMakes = builderOrder?.GetType().GetProperty("Makes", AllFlags)?.GetValue(builderOrder) as string ?? "";

            // Now builder holds active trunk craft: verify second crafter sees trunk locked via IsMakingAtChest.
            var builderGoodsSite = builderOrder == null ? null : ((System.Collections.IDictionary)builderOrder.GetType().GetProperty("Places", AllFlags).GetValue(builderOrder))["goods"];
            bool trunkLockWorks = builderOrder != null && (bool)campToolsType.GetMethod("IsMakingAtChest", AllFlags)
                .Invoke(null, new[] { builderMakes, builderGoodsSite, MakeSiteObj(b13Trunk), false });

            ReleaseResidentOrder(smith, "smith");
            ReleaseResidentOrder(builder, "builder");
            ClearResidentPack(smith);
            ClearResidentPack(builder);
            var bldsAfter = ((System.Collections.IEnumerable)reg.GetType().GetProperty("Buildings", AllFlags).GetValue(reg))
                .Cast<object>().Where(b => (string)bType.GetProperty("Plan").GetValue(b) == "hearth").ToArray();
            bType.GetProperty("Land").SetValue(bldsAfter[0], false);
            bType.GetProperty("Land").SetValue(bldsAfter[1], false);
            var regRestored = buildMethod.Invoke(reg, new[] { bldsAfter[0] });
            regRestored = buildMethod.Invoke(regRestored, new[] { bldsAfter[1] });
            storeMethod.Invoke(batch13CampMem, new[] { reg, regRestored });
            ClearChestSlots(api.World, b13Trunk);
            Stock(api.World, b13Trunk, "firewood:8 log-placed-oak-ud:16 saw-copper:1");

            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                hearthFirewood,
                trunkFirewood,
                cookErrandNull = cookErrand == null,
                smithUnblocked,
                provideStarted,
                builderMakes,
                trunkLockWorks
            }));
        }

        static TextCommandResult Batch13HearthExcess(ICoreServerAPI api, IPlayer player)
        {
            if (batch13CampMem == null) return TextCommandResult.Error("batch13_hearth_setup has not run.");
            // Add 4 firewood to first available slot of trunk (12 total = 8 reserved + 4 free).
            if (api.World.BlockAccessor.GetBlockEntity(b13Trunk) is not IBlockEntityContainer trunkBox)
                return TextCommandResult.Error("Missing trunk chest.");
            var emptySlot = trunkBox.Inventory.FirstOrDefault(s => s.Empty);
            if (emptySlot == null) return TextCommandResult.Error("No empty slot in trunk chest.");
            var fwItem = (CollectibleObject)api.World.GetItem(new AssetLocation("game", "firewood")) ?? api.World.GetBlock(new AssetLocation("game", "firewood"));
            emptySlot.Itemstack = new ItemStack(fwItem, 4);
            emptySlot.MarkDirty();
            api.World.BlockAccessor.GetBlockEntity(b13Trunk).MarkDirty(true);

            var memType = batch13CampMem.GetType();
            var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(batch13CampMem, null);
            var campOwner = (IPlayer)(memType.GetMethod("ResolveOwner", AllFlags).Invoke(batch13CampMem, null) ?? player);
            var cook = FindLiveResident(api, "Cook");
            var cookHome = FindWorkshop(reg, "cook");
            var cookErrand = memType.GetMethod("ErrandFor", AllFlags).Invoke(batch13CampMem, new[] { reg, cook, "cook", cookHome, campOwner, null });
            int errandCount = 0;
            if (cookErrand != null)
            {
                var goods = cookErrand.GetType().GetProperty("Goods", AllFlags).GetValue(cookErrand) as Array;
                if (goods != null && goods.Length > 0)
                    errandCount = (int)goods.GetValue(0).GetType().GetProperty("Count", AllFlags).GetValue(goods.GetValue(0));
            }
            int trunkFirewood = CountChestCode(api.World, b13Trunk, "firewood");
            if (cook != null)
            {
                var resType = VillageAsm.GetType("VillageSample.Resident", true);
                string key = (string)resType.GetField("Key", AllFlags)?.GetValue(null) ?? "village:";
                cook.WatchedAttributes.RemoveAttribute(key + "finished");
                resType.GetField("nextLook", AllFlags)?.SetValue(cook, 0L);
                (resType.GetField("failed", AllFlags)?.GetValue(cook) as System.Collections.IDictionary)?.Clear();
            }
            ClearChestSlots(api.World, b13SmithYard);
            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                trunkFirewood,
                cookHasErrand = cookErrand != null,
                errandCount,
                cookStoreEmpty = CountChestCode(api.World, b13CookStore, "bowl-blue-meal")
            }));
        }

        // === #660: First-minute unloaded chunk guard in Membership.Wooded / Bare ===
        static TextCommandResult Batch13Wooded60Check(ICoreServerAPI api, IPlayer player)
        {
            UseSurvivalPlayStyle(api);
            var memType = VillageAsm.GetType("VillageSample.Membership", true);
            var mem = Activator.CreateInstance(memType, AllFlags, null, new object[] { api, api.WorldManager.SaveGame, 98 }, null);
            var farCenter = new BlockPos(513600, 3, 513600, 0);
            bool chunkLoaded = api.World.BlockAccessor.GetMapChunkAtBlockPos(farCenter) != null;

            var regType = VillageAsm.GetType("VillageSample.Register", true);
            var siteObj = MakeSiteObj(farCenter);
            var reg = regType.GetMethod("Found", AllFlags).Invoke(null, new object[]
            {
                api.WorldManager.SaveGame.SavegameIdentifier,
                player.PlayerUID,
                "UnloadedCheck",
                siteObj
            });

            bool wooded = (bool)memType.GetMethod("Wooded", AllFlags).Invoke(mem, new[] { reg });
            bool bare = (bool)memType.GetMethod("Bare", AllFlags, null, new[] { regType, typeof(IPlayer) }, null).Invoke(mem, new[] { reg, player });
            long woodStarted = (long)memType.GetField("woodStarted", AllFlags).GetValue(mem);

            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                chunkLoaded,
                wooded,
                bare,
                woodStartedValid = woodStarted >= 0
            }));
        }

        // === #685: 4 empty slots in full timber chest triggers Ahead with 43 logs & 358 grass; 5 empty slots waits ===
        static TextCommandResult Batch13Ahead685Setup(ICoreServerAPI api, IPlayer player)
        {
            if (batch13CampMem == null) return TextCommandResult.Error("batch13_hearth_setup has not run.");
            var world = api.World;
            var memType = batch13CampMem.GetType();
            var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(batch13CampMem, null);

            // Remove hearth test buildings so camp can evaluate next house cleanly.
            var bType = VillageAsm.GetType("VillageSample.Building", true);
            var emptyBlds = Array.CreateInstance(bType, 0);
            var cleanedReg = reg.GetType().GetMethod("WithBuildings", AllFlags)?.Invoke(reg, new object[] { emptyBlds });
            if (cleanedReg == null)
            {
                // Register record with {} preserves everything except Buildings = empty.
                var forget = memType.GetMethod("Forget", AllFlags, null, new[] { bType }, null);
                var curBlds = ((System.Collections.IEnumerable)reg.GetType().GetProperty("Buildings", AllFlags).GetValue(reg))?.Cast<object>().ToArray() ?? Array.Empty<object>();
                foreach (var b in curBlds) forget?.Invoke(batch13CampMem, new[] { b });
                reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(batch13CampMem, null);
            }
            else
            {
                memType.GetMethod("Store", AllFlags, null, new[] { reg.GetType(), reg.GetType() }, null).Invoke(batch13CampMem, new[] { reg, cleanedReg });
                reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(batch13CampMem, null);
            }

            if (Place(world, new() { (b13ArborStore, "chest-south") }, true) is { } err) return err;
            ClearChestSlots(world, b13ArborStore);
            ClearChestSlots(world, b13Trunk);
            ClearChestSlots(world, b13Heap);
            if (Stock(world, b13Trunk, "saw-copper:1 axe-felling-copper:1") is { } s1) return s1;

            // Plant nearby trees & tallgrass patches so Wooded=true and Patch(tallgrass) != null.
            if (PlantOne(world, new BlockPos(512050, 3, 512011, 0)) is { } t1) return t1;
            if (PlantOne(world, new BlockPos(512072, 3, 512011, 0)) is { } t2) return t2;
            var grassBlock = world.Blocks.FirstOrDefault(b => b.Code?.Domain == "game" &&
                b.Code.Path.StartsWith("tallgrass-", StringComparison.Ordinal) && !b.Code.Path.Contains("eaten"));
            if (grassBlock != null)
                for (int x = 512055; x <= 512058; x++)
                    world.BlockAccessor.SetBlock(grassBlock.Id, new BlockPos(x, 3, 512013, 0));

            // Bind arborist store chest explicitly to b13ArborStore and clear prior treeless/wood cache.
            var arborist = FindLiveResident(api, "Arborist");
            var builder = FindLiveResident(api, "Builder");
            if (arborist == null) return TextCommandResult.Error("No live Arborist.");
            ReleaseResidentOrder(arborist, "arborist");
            ReleaseResidentOrder(builder, "builder");
            ClearResidentPack(arborist);
            ClearResidentPack(builder);

            var resType = VillageAsm.GetType("VillageSample.Resident", true);
            resType.GetMethod("Write", AllFlags).Invoke(arborist, new object[] { "treeless", "" });
            memType.GetField("wood", AllFlags).SetValue(batch13CampMem, (0L, false));

            string arborId = ReadAttr(arborist, "identity");
            var siteType = VillageAsm.GetType("VillageSample.Site", true);
            var dictType = typeof(Dictionary<,>).MakeGenericType(typeof(string), siteType);
            var typedDict = Activator.CreateInstance(dictType);
            dictType.GetMethod("set_Item").Invoke(typedDict, new[] { "store", MakeSiteObj(b13ArborStore) });
            var shopType = VillageAsm.GetType("VillageSample.Workshop", true);
            var arborShop = Activator.CreateInstance(shopType, arborId, arborist.GetName(), "arborist", typedDict);
            var regWithShop = reg.GetType().GetMethod("Settle", AllFlags).Invoke(reg, new[] { arborShop });
            memType.GetMethod("Store", AllFlags, null, new[] { reg.GetType(), reg.GetType() }, null).Invoke(batch13CampMem, new[] { reg, regWithShop });

            // Put 43 logs (1 stack) + 358 drygrass (6 stacks) + 4 filler sticks = 11/16 slots used -> 5 empty slots.
            string pack11 = "log-placed-pine-ud:43 drygrass:64 drygrass:64 drygrass:64 drygrass:64 drygrass:64 drygrass:38 stick:1 stick:1 stick:1 stick:1";
            if (Stock(world, b13ArborStore, pack11) is { } pErr) return pErr;

            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch13Ahead685Check(ICoreServerAPI api, IPlayer player)
        {
            UseSurvivalPlayStyle(api);
            if (batch13CampMem == null) return TextCommandResult.Error("batch13_ahead685_setup has not run.");
            var memType = batch13CampMem.GetType();
            var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(batch13CampMem, null);
            var members = (Array)memType.GetMethod("Members", AllFlags).Invoke(batch13CampMem, new[] { reg });
            var builder = FindLiveResident(api, "Builder");
            var arborist = FindLiveResident(api, "Arborist");
            if (builder == null) return TextCommandResult.Error("No live Builder.");

            if (arborist != null)
                VillageAsm.GetType("VillageSample.Resident", true).GetMethod("Write", AllFlags).Invoke(arborist, new object[] { "treeless", "" });
            memType.GetField("wood", AllFlags).SetValue(batch13CampMem, (0L, false));
            ReleaseResidentOrder(builder, "builder");
            var campOwner = (IPlayer)(memType.GetMethod("ResolveOwner", AllFlags).Invoke(batch13CampMem, null) ?? player);

            int emptyBefore = EmptyChestSlots(api.World, b13ArborStore);
            bool aheadWith5 = (bool)memType.GetMethod("Ahead", AllFlags).Invoke(batch13CampMem, new[] { reg, members, builder, campOwner, 1 });

            // Fill 1 more slot -> 4 empty slots remaining!
            if (api.World.BlockAccessor.GetBlockEntity(b13ArborStore) is IBlockEntityContainer box)
            {
                var emptySlot = box.Inventory.FirstOrDefault(s => s.Empty);
                var stick = api.World.GetItem(new AssetLocation("game", "stick"));
                emptySlot.Itemstack = new ItemStack(stick, 1);
                emptySlot.MarkDirty();
                api.World.BlockAccessor.GetBlockEntity(b13ArborStore).MarkDirty(true);
            }

            int emptyAfter = EmptyChestSlots(api.World, b13ArborStore);
            bool aheadWith4 = (bool)memType.GetMethod("Ahead", AllFlags).Invoke(batch13CampMem, new[] { reg, members, builder, campOwner, 1 });

            // Clear house cooldown while keeping wall suppressed so WantRoofs actually plans ahead!
            memType.GetField("nextHouse", AllFlags).SetValue(batch13CampMem, 0.0);
            memType.GetField("nextAhead", AllFlags).SetValue(batch13CampMem, 0.0);
            SuppressShelters(batch13CampMem);
            memType.GetMethod("WantRoofs", AllFlags).Invoke(batch13CampMem, new[] { reg });
            bool homeThinkingStarted = memType.GetField("homeThinking", AllFlags).GetValue(batch13CampMem) != null;

            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                emptyBefore,
                aheadWith5,
                emptyAfter,
                aheadWith4,
                homeThinkingStarted
            }));
        }

        // === #671: Smith & Glassmaker charcoal exclusion & missing primary ore gating ===
        static TextCommandResult Batch13CharcoalSetup(ICoreServerAPI api, IPlayer player)
        {
            UseSurvivalPlayStyle(api);
            ResetWorldEntities(api, killAllVillages: true);
            batch13CharcoalStripped = false;
            var world = api.World;
            ClearRegion(world, 512036, 512086, 3, 10, 511998, 512038);

            var beds = new[] { new BlockPos(512062, 3, 512021, 0), new BlockPos(512064, 3, 512021, 0), new BlockPos(512066, 3, 512021, 0) };
            var err = Bed(world, beds[0]) ?? Bed(world, beds[1]) ?? Bed(world, beds[2])
                ?? Place(world, new() { (b13Trunk, "chest-south"), (b13Heap, "chest-east"), (b13CampFire, "firepit-cold") }, true)
                ?? ErrOf(Smithy(world, b13SmithAnvil, (x, z) => (x, z), true))
                ?? ErrOf(Workplace(world, "glass", b13GlassMain));
            if (err != null) return err;

            ClearChestSlots(world, b13SmithYard);
            ClearChestSlots(world, b13SmithStore);
            ClearChestSlots(world, b13GlassSupply);
            ClearChestSlots(world, b13GlassStore);
            ClearChestSlots(world, b13Heap);
            ClearChestSlots(world, b13Trunk);

            // Stock BOTH smith yard (including copper) and glass supply (including quartz) BEFORE settling so TradePlaces binds BOTH "store" chests!
            if (Stock(world, b13SmithYard, "firewood:1 charcoal:10 nugget-nativecopper:20 firestarter:1 tongs:1 crucible-blue-fired:1") is { } e1) return e1;
            if (Stock(world, b13SmithStore, "charcoal:10 stone-granite:1") is { } e2) return e2;
            if (Stock(world, b13GlassSupply, "pickaxe-copper:1 ore-quartz:8 charcoal:4 firestarter:1") is { } e3) return e3;
            if (Stock(world, b13GlassStore, "stone-granite:1 stick:1") is { } e4) return e4;
            if (Stock(world, b13Heap, "charcoal:10") is { } e5) return e5;

            batch13CharcoalMem = SettleTestCamp(api, "Forgevale", b13CampFire,
                new[] { ("smith", "female"), ("glass", "male"), ("cook", "female") },
                beds, b13Trunk, b13Heap);
            SuppressShelters(batch13CharcoalMem);
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch13CharcoalCheck(ICoreServerAPI api, IPlayer player, int phase)
        {
            if (batch13CharcoalMem == null) return TextCommandResult.Error("batch13_charcoal_setup has not run.");
            var memType = batch13CharcoalMem.GetType();
            var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(batch13CharcoalMem, null);
            var smith = FindLiveResident(api, "Smith");
            var glass = FindLiveResident(api, "Glassmaker");
            var smithHome = FindWorkshop(reg, "smith");
            var glassHome = FindWorkshop(reg, "glass");
            if (smith == null || glass == null || smithHome == null || glassHome == null)
                return TextCommandResult.Error("Waiting for Smith and Glassmaker.");

            var smithPlaces = (System.Collections.IDictionary)smithHome.GetType().GetProperty("Places", AllFlags).GetValue(smithHome);
            var glassPlaces = (System.Collections.IDictionary)glassHome.GetType().GetProperty("Places", AllFlags).GetValue(glassHome);
            if (!smithPlaces.Contains("store") || !glassPlaces.Contains("store"))
                return TextCommandResult.Error("Waiting for smith and glassmaker store chests to bind.");

            if (phase == 1 && !batch13CharcoalStripped)
            {
                batch13CharcoalStripped = true;
                ReleaseResidentOrder(smith, "smith");
                ReleaseResidentOrder(glass, "glass");
                ClearResidentPack(smith);
                ClearResidentPack(glass);
                if (api.World.BlockAccessor.GetBlockEntity(b13GlassMain) is BlockEntityBloomery blm &&
                    typeof(BlockEntityBloomery).GetField("bloomeryInv", AllFlags)?.GetValue(blm) is InventoryBase blmInv)
                {
                    foreach (var s in blmInv) { s.Itemstack = null; s.MarkDirty(); }
                    blm.MarkDirty(true);
                }
                ClearChestSlots(api.World, b13SmithYard);
                ClearChestSlots(api.World, b13SmithBench);
                ClearChestSlots(api.World, b13SmithStore);
                ClearChestSlots(api.World, b13GlassSupply);
                ClearChestSlots(api.World, b13GlassStore);
                ClearChestSlots(api.World, b13Heap);
                Stock(api.World, b13SmithYard, "firewood:1 - - firestarter:1 tongs:1 crucible-blue-fired:1");
                Stock(api.World, b13SmithBench, "hammer-copper:1 stick:1");
                Stock(api.World, b13SmithStore, "charcoal:10 stone-granite:1");
                Stock(api.World, b13GlassSupply, "pickaxe-copper:1 - - firestarter:1");
                Stock(api.World, b13GlassStore, "stone-granite:1 stick:1");
                Stock(api.World, b13Heap, "charcoal:10");
            }
            else if (phase == 2)
            {
                // Add quartz to glass supply and remove charcoal from common heap -> charcoal exists ONLY in bound b13SmithStore!
                ClearChestSlots(api.World, b13Heap);
                ClearChestSlots(api.World, b13GlassSupply);
                Stock(api.World, b13GlassSupply, "pickaxe-copper:1 ore-quartz:8 - firestarter:1");
            }
            else if (phase == 3)
            {
                // Restore charcoal to common heap while bound b13SmithStore still holds charcoal:10!
                Stock(api.World, b13Heap, "charcoal:10");
                ReleaseResidentOrder(glass, "glass");
                ClearResidentPack(glass);
                var resType = VillageAsm.GetType("VillageSample.Resident", true);
                resType.GetMethod("Ask", AllFlags)?.Invoke(glass, null);
            }

            var campOwner = (IPlayer)(memType.GetMethod("ResolveOwner", AllFlags).Invoke(batch13CharcoalMem, null) ?? player);
            var smithErr = memType.GetMethod("ErrandFor", AllFlags).Invoke(batch13CharcoalMem, new[] { reg, smith, "smith", smithHome, campOwner, null });
            var glassErr = memType.GetMethod("ErrandFor", AllFlags).Invoke(batch13CharcoalMem, new[] { reg, glass, "glass", glassHome, campOwner, null });
            string glassFrom = null;
            if (glassErr != null)
            {
                var fromSite = glassErr.GetType().GetProperty("From", AllFlags).GetValue(glassErr);
                int fx = (int)fromSite.GetType().GetProperty("X").GetValue(fromSite);
                glassFrom = fx == b13Heap.X ? "heap" : fx == b13SmithStore.X ? "smith" : "other:" + fx;
            }
            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                phase,
                smithStoreBound = smithPlaces.Contains("store"),
                glassStoreBound = glassPlaces.Contains("store"),
                smithErrandNull = smithErr == null,
                glassErrandNull = glassErr == null,
                glassFrom,
                glassSupplyCharcoal = CountChestCode(api.World, b13GlassSupply, "charcoal"),
                smithStoreCharcoal = CountChestCode(api.World, b13SmithStore, "charcoal")
            }));
        }

        // === #675 (36 starting bricks + <12 stop hoarding) & #673 / #683 (dead glassmaker recovery + phrasing + rebuild) ===
        static TextCommandResult Batch13Glass36Check(ICoreServerAPI api)
        {
            var gpType = VillageAsm.GetType("VillageSample.GlassParts", true);
            int startingBricks = (int)gpType.GetField("StartingFirebricks", AllFlags).GetValue(null);
            int spareBricks = (int)VillageAsm.GetType("VillageSample.Glazing", true).GetField("Spares", AllFlags).GetValue(null);

            ResetWorldEntities(api, killAllVillages: true);
            ClearRegion(api.World, 512054, 512076, 3, 7, 512016, 512028);
            var b1 = new BlockPos(512062, 3, 512021, 0);
            var fire = new BlockPos(512064, 3, 512018, 0);
            var tr = new BlockPos(512060, 3, 512021, 0);
            var hp = new BlockPos(512070, 3, 512021, 0);
            var err = Bed(api.World, b1) ?? Place(api.World, new() { (fire, "firepit-cold"), (tr, "chest-south"), (hp, "chest-east") }, true);
            if (err != null) return err;

            var mem = SettleTestCamp(api, "BrickCheck", fire, new[] { ("glass", "male") }, new[] { b1 }, tr, hp);
            var useType = VillageAsm.GetType("VillageSample.Library.Use", true);
            var craft = Activator.CreateInstance(useType, "glassworks", new[] { ("bloomery", 1), ("chest", 2) });
            mem.GetType().GetMethod("Bring", AllFlags, null, new[] { useType }, null).Invoke(mem, new[] { craft });

            var villages = VillageAsm.GetType("VillageSample.Villages", true).GetMethod("Of", AllFlags, null, new[] { typeof(ICoreServerAPI) }, null).Invoke(null, new object[] { api });
            var reg = mem.GetType().GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(mem, null);
            var camp = villages.GetType().GetMethod("CampOf", AllFlags).Invoke(villages, new[] { reg.GetType().GetProperty("Id").GetValue(reg) });
            var packs = camp.GetType().GetProperty("Packs", AllFlags).GetValue(camp) as System.Collections.IDictionary;
            int campFirebricks = packs != null && packs.Contains("burnedbrick-fire") ? Convert.ToInt32(packs["burnedbrick-fire"]) : 0;
            int campBase = packs != null && packs.Contains("bloomerybase-north") ? Convert.ToInt32(packs["bloomerybase-north"]) : 0;
            int campChimney = packs != null && packs.Contains("bloomerychimney") ? Convert.ToInt32(packs["bloomerychimney"]) : 0;
            int totalBrickEquivalent = campFirebricks + campBase * 8 + campChimney * 4;

            return TextCommandResult.Success(JsonSerializer.Serialize(new { startingBricks, spareBricks, campBase, campChimney, campFirebricks, totalBrickEquivalent }));
        }

        static TextCommandResult Batch13GlassLowSetup(ICoreServerAPI api)
        {
            UseSurvivalPlayStyle(api);
            ResetWorldEntities(api, killAllVillages: true);
            var world = api.World;
            ClearRegion(world, 512040, 512084, 3, 10, 512004, 512038);

            var bed1 = new BlockPos(512062, 3, 512021, 0);
            var bed2 = new BlockPos(512064, 3, 512021, 0);
            var fire = new BlockPos(512064, 3, 512018, 0);
            var err = Bed(world, bed1) ?? Bed(world, bed2)
                ?? Place(world, new() { (fire, "firepit-cold"), (b13GlassVTrunk, "chest-south"), (b13GlassVHeap, "chest-east") }, true)
                ?? ErrOf(Workplace(world, "glass", b13GlassVMain))
                ?? ErrOf(Workplace(world, "baker", new BlockPos(512072, 3, 512014, 0)));
            if (err != null) return err;

            ClearChestSlots(world, b13GlassVSupply);
            ClearChestSlots(world, b13GlassVStore);
            ClearChestSlots(world, b13GlassVOther);
            ClearChestSlots(world, b13GlassVHeap);
            ClearChestSlots(world, new BlockPos(512075, 3, 512012, 0));
            ClearChestSlots(world, new BlockPos(512073, 3, 512011, 0));
            ClearChestSlots(world, new BlockPos(512069, 3, 512011, 0));
            // Put <12 firebricks (9) in supply; defer stocking baker's store with quartz/charcoal until Batch13GlassLowArm breaks the bloomery.
            if (Stock(world, b13GlassVSupply, "firestarter:1 pickaxe-copper:1 burnedbrick-fire:9") is { } s1) return s1;
            if (Stock(world, b13GlassVHeap, "ore-quartz:8 charcoal:6 pickaxe-copper:1") is { } s2) return s2;
            if (Stock(world, new BlockPos(512073, 3, 512011, 0), "stone-granite:1") is { } s3) return s3;
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch13GlassLowArm(ICoreServerAPI api)
        {
            var villages = VillageAsm.GetType("VillageSample.Villages", true).GetMethod("Of", AllFlags, null, new[] { typeof(ICoreServerAPI) }, null).Invoke(null, new object[] { api });
            var founded = ((System.Collections.IEnumerable)villages.GetType().GetProperty("Founded", AllFlags).GetValue(villages))?.Cast<object>().ToArray();
            if (founded == null || founded.Length == 0) return TextCommandResult.Error("No founded village yet.");
            var mem = founded[0];
            var memType = mem.GetType();
            var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(mem, null);
            if (FindWorkshop(reg, "glass") == null || FindWorkshop(reg, "baker") == null)
                return TextCommandResult.Error("Waiting for glassmaker and baker workplace bindings.");

            memType.GetMethod("RememberBloomery", AllFlags).Invoke(mem, new[] { MakeSiteObj(b13GlassVMain) });
            api.World.BlockAccessor.SetBlock(0, b13GlassVMain.UpCopy());
            api.World.BlockAccessor.SetBlock(0, b13GlassVMain);
            ClearChestSlots(api.World, new BlockPos(512073, 3, 512011, 0));
            if (Stock(api.World, new BlockPos(512073, 3, 512011, 0), "ore-quartz:8 charcoal:6 stone-granite:1") is { } err) return err;
            return TextCommandResult.Success("Armed broken bloomery.");
        }

        static TextCommandResult Batch13GlassLowStatus(ICoreServerAPI api)
        {
            var villages = VillageAsm.GetType("VillageSample.Villages", true).GetMethod("Of", AllFlags, null, new[] { typeof(ICoreServerAPI) }, null).Invoke(null, new object[] { api });
            var founded = ((System.Collections.IEnumerable)villages.GetType().GetProperty("Founded", AllFlags).GetValue(villages))?.Cast<object>().ToArray();
            var mem = founded != null && founded.Length > 0 ? founded[0] : null;
            var glass1 = FindLiveResident(api, "Glassmaker");
            string lacking = ReadAttr(glass1, "lacking");
            bool canWorkGlass = true;
            if (mem != null && glass1 != null)
            {
                var memType = mem.GetType();
                var reg = memType.GetMethod("Read", AllFlags, null, Type.EmptyTypes, null).Invoke(mem, null);
                var home = FindWorkshop(reg, "glass");
                var owner = memType.GetMethod("ResolveOwner", AllFlags).Invoke(mem, null);
                if (home != null && owner != null)
                    canWorkGlass = (bool)memType.GetMethod("CanWorkGlass", AllFlags).Invoke(mem, new[] { reg, glass1, home, owner });
            }
            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                canWorkGlass,
                lacking,
                supplyQuartz = CountChestCode(api.World, b13GlassVSupply, "ore-quartz"),
                supplyCharcoal = CountChestCode(api.World, b13GlassVSupply, "charcoal")
            }));
        }

        static TextCommandResult Batch13GlassDeadSetup(ICoreServerAPI api)
        {
            UseSurvivalPlayStyle(api);
            var world = api.World;
            var map = world.BlockAccessor;
            var bBase = world.GetBlock(new AssetLocation("game", "bloomerybase-north"));
            var bChimney = world.GetBlock(new AssetLocation("game", "bloomerychimney"));
            map.SetBlock(bBase.Id, b13GlassVMain);
            map.SetBlock(bChimney.Id, b13GlassVMain.UpCopy());
            if (map.GetBlockEntity(b13GlassVMain) is BlockEntityBloomery be)
            {
                var invField = typeof(BlockEntityBloomery).GetField("bloomeryInv", AllFlags);
                if (invField?.GetValue(be) is IInventory inv && inv.Count >= 3)
                {
                    inv[0].Itemstack = null;
                    inv[1].Itemstack = null;
                    var glassItem = (CollectibleObject)world.GetBlock(new AssetLocation("game", "glass-plain")) ?? world.GetItem(new AssetLocation("game", "glass-plain"));
                    inv[2].Itemstack = new ItemStack(glassItem, 2);
                    inv[0].MarkDirty(); inv[1].MarkDirty(); inv[2].MarkDirty();
                    be.MarkDirty(true);
                }
            }
            // Remove extra quartz/charcoal from heap/supply temporarily so baker focuses on ClearOldFurnace, keeping pickaxe in heap.
            ClearChestSlots(world, b13GlassVSupply);
            ClearChestSlots(world, b13GlassVStore);
            ClearChestSlots(world, b13GlassVHeap);
            ClearChestSlots(world, b13GlassVOther);
            Stock(world, b13GlassVHeap, "pickaxe-copper:1");

            var glass1 = FindLiveResident(api, "Glassmaker");
            if (glass1 == null) return TextCommandResult.Error("No live glassmaker to kill.");
            glass1.Die(EnumDespawnReason.Death, new DamageSource { Type = EnumDamageType.SlashingAttack });
            return TextCommandResult.Success("Killed glassmaker over cold non-empty bloomery.");
        }

        static TextCommandResult Batch13GlassDeadStatus(ICoreServerAPI api)
        {
            var baker = FindLiveResident(api, "Baker");
            var glass2 = FindLiveResident(api, "Glassmaker");
            int storedGlass = CountChestCode(api.World, b13GlassVStore, "glass-plain")
                + CountChestCode(api.World, b13GlassVHeap, "glass-plain")
                + CountChestCode(api.World, b13GlassVOther, "glass-plain")
                + CountChestCode(api.World, b13GlassVTrunk, "glass-plain")
                + CountChestCode(api.World, new BlockPos(512075, 3, 512012, 0), "glass-plain")
                + CountChestCode(api.World, new BlockPos(512073, 3, 512011, 0), "glass-plain")
                + CountChestCode(api.World, new BlockPos(512069, 3, 512011, 0), "glass-plain")
                + CountChestCode(api.World, b13GlassVSupply, "glass-plain");
            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                bloomeryPresent = api.World.BlockAccessor.GetBlockEntity(b13GlassVMain) is BlockEntityBloomery,
                bakerActivity = ReadAttr(baker, "activity"),
                bakerMemory = ReadAttr(baker, "memory"),
                glass2Activity = ReadAttr(glass2, "activity"),
                glass2Memory = ReadAttr(glass2, "memory"),
                storedGlass,
                glassStoreGlass = CountChestCode(api.World, b13GlassVStore, "glass-plain")
            }));
        }

        static TextCommandResult Batch13GlassPrepHire2(ICoreServerAPI api)
        {
            var world = api.World;
            ClearChestSlots(world, b13GlassVStore);
            ClearChestSlots(world, b13GlassVHeap);
            ClearChestSlots(world, b13GlassVSupply);
            if (Stock(world, b13GlassVSupply, "firestarter:1 pickaxe-copper:1 burnedbrick-fire:24 ore-quartz:8 charcoal:4") is { } sErr) return sErr;
            return TextCommandResult.Success("Site ready for glass2.");
        }

        // === #705: Raised stone/earth plateau with open steep pit + walkable ramp opposite drifter ===
        static TextCommandResult Batch13PitSetup(ICoreServerAPI api)
        {
            ResetWorldEntities(api, killAllVillages: true);
            batch13PitRunnerId = 0;
            batch13PitFoeId = 0;
            batch13PitMinY = 999.0;

            var world = api.World;
            var map = world.BlockAccessor;
            ClearRegion(world, 512016, 512056, 3, 18, 512046, 512084);
            var cobble = world.GetBlock(new AssetLocation("game", "cobblestone-granite"));
            var soil = world.GetBlock(new AssetLocation("game", "soil-medium-none"));

            // Solid plateau x=512018..512054, z=512048..512080, top surface y=9 (feet at y=10).
            for (int x = 512018; x <= 512054; x++)
                for (int z = 512048; z <= 512080; z++)
                    for (int y = 3; y <= 9; y++)
                        map.SetBlock(y == 9 ? soil.Id : cobble.Id, new BlockPos(x, y, z, 0));

            // Open pit x=512022..512030, z=512060..512068 dug down to floor y=4 (feet y=5 -> 5 blocks below plateau!).
            for (int x = 512022; x <= 512030; x++)
                for (int z = 512060; z <= 512068; z++)
                    for (int y = 5; y <= 10; y++)
                        map.SetBlock(0, new BlockPos(x, y, z, 0));

            // Cleanly flush plateau top without artificial raised rim; feet y=10 -> pit floor feet y=5 (5-block natural drop).
            // Walkable 1-block step ramp on east side of pit (z=512064, x=512030..512034 -> y=5..9 solid top = 6..10 feet)!
            for (int step = 0; step < 5; step++)
            {
                int rx = 512030 + step;
                int topY = 5 + step; // 5, 6, 7, 8, 9
                for (int y = 4; y <= topY; y++)
                    map.SetBlock(y == topY ? soil.Id : cobble.Id, new BlockPos(rx, y, 512064, 0));
                for (int y = topY + 1; y <= 10; y++)
                    map.SetBlock(0, new BlockPos(rx, y, 512064, 0));
            }

            var bed1 = new BlockPos(512045, 10, 512064, 0);
            var fire = new BlockPos(512045, 10, 512062, 0);
            var chest1 = new BlockPos(512047, 10, 512064, 0);
            var heap = new BlockPos(512047, 10, 512062, 0);
            var err = Bed(world, bed1) ?? Place(world, new() { (fire, "firepit-cold"), (chest1, "chest-south"), (heap, "chest-east") }, true);
            if (err != null) return err;

            batch13PitMem = SettleTestCamp(api, "Pitwatch", fire, new[] { ("cook", "female") }, new[] { bed1 }, chest1, heap);
            var runner = FindLiveResident(api, "Cook");
            if (runner != null)
            {
                runner.TeleportTo(new Vec3d(512036.5, 10.1, 512064.5));
                batch13PitRunnerId = runner.EntityId;
                batch13PitMinY = runner.Pos.Y;
            }
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch13PitSpawnFoe(ICoreServerAPI api)
        {
            var runner = api.World.GetEntityById(batch13PitRunnerId);
            if (runner != null)
            {
                runner.TeleportTo(new Vec3d(512036.5, 10.1, 512064.5));
                batch13PitMinY = runner.Pos.Y;
            }
            var foeType = api.World.GetEntityType(new AssetLocation("game", "drifter-normal"));
            var foe = api.World.ClassRegistry.CreateEntity(foeType);
            foe.ServerPos.SetPos(new Vec3d(512041.5, 10.1, 512064.5));
            foe.Pos.SetFrom(foe.ServerPos);
            api.World.SpawnEntity(foe);
            batch13PitFoeId = foe.EntityId;
            return TextCommandResult.Success(JsonSerializer.Serialize(new { runnerId = batch13PitRunnerId, foeId = batch13PitFoeId }));
        }

        static TextCommandResult Batch13PitStatus(ICoreServerAPI api)
        {
            var runner = api.World.GetEntityById(batch13PitRunnerId);
            if (runner == null) return TextCommandResult.Error("No pit runner.");
            if (runner.Pos.Y < batch13PitMinY) batch13PitMinY = runner.Pos.Y;

            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                alive = runner.Alive,
                x = Math.Round(runner.Pos.X, 1),
                y = Math.Round(runner.Pos.Y, 1),
                z = Math.Round(runner.Pos.Z, 1),
                minY = Math.Round(batch13PitMinY, 1),
                activity = ReadAttr(runner, "activity")
            }));
        }

        static TextCommandResult Batch13WalkerHazard(ICoreServerAPI api)
        {
            var runner = api.World.GetEntityById(batch13PitRunnerId) as EntityAgent;
            if (runner == null) return TextCommandResult.Error("No pit runner.");
            // Remove foe first, place runner on north rim edge (512026.5, 10.0, 512059.5) overlooking open pit x=512022..512030 z=512060..512068, and probe Walker.HazardAhead!
            if (batch13PitFoeId != 0 && api.World.GetEntityById(batch13PitFoeId) is { Alive: true } foe)
                foe.Die(EnumDespawnReason.Removed);
            runner.TeleportTo(new Vec3d(512026.5, 10.0, 512059.5));

            var walkerType = VillageAsm.GetType("VillageSample.Walker", true);
            var walker = Activator.CreateInstance(walkerType, AllFlags, null, new object[] { runner }, null);
            var targetField = typeof(Vintagestory.Essentials.WaypointsTraverser).GetField("target", AllFlags)
                ?? walkerType.BaseType.GetField("target", AllFlags);
            var hazardMethod = walkerType.GetMethod("HazardAhead", AllFlags);

            targetField.SetValue(walker, new Vec3d(512026.5, 10.0, 512063.5)); // South into 5-block drop pit
            bool dropHazard = (bool)hazardMethod.Invoke(walker, new object[] { (512026.5, 512059.5) });

            targetField.SetValue(walker, new Vec3d(512026.5, 10.0, 512052.5)); // North along flat plateau
            bool flatHazard = (bool)hazardMethod.Invoke(walker, new object[] { (512026.5, 512059.5) });

            var courseType = VillageAsm.GetType("VillageSample.Course", true);
            float normal = 4.0f;
            float slowed = (float)courseType.GetMethod("HazardSpeed", AllFlags).Invoke(null, new object[] { normal, true });
            float fast = (float)courseType.GetMethod("HazardSpeed", AllFlags).Invoke(null, new object[] { normal, false });

            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                dropHazard,
                flatHazard,
                slowed,
                fast
            }));
        }
    }
}
