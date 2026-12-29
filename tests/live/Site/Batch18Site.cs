using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageTestSite
{
    public sealed partial class Site : ModSystem
    {
        static readonly BlockPos b18Supply = new(512060, 3, 512014, 0),
            b18Bed = new(512060, 3, 512022, 0);

        static void ClearChest(IBlockAccessor map, BlockPos pos)
        {
            if (map.GetBlockEntity(pos) is not IBlockEntityContainer box || box.Inventory == null) return;
            foreach (var s in box.Inventory) { s.Itemstack = null; s.MarkDirty(); }
            (box as BlockEntity)?.MarkDirty(true);
        }

        static void SetFertileBed(IWorldAccessor world, BlockPos pos)
        {
            var map = world.BlockAccessor;
            var soil = world.GetBlock(new AssetLocation("game", "soil-medium-none"))
                ?? throw new InvalidOperationException("Missing soil-medium-none block.");
            var farmland = world.GetBlock(new AssetLocation("game", "farmland-dry-" + soil.Variant["fertility"]));
            if (farmland == null || farmland.Id == 0)
                throw new InvalidOperationException("Missing farmland block for soil-medium-none.");
            map.SetBlock(farmland.Id, pos);
            if (map.GetBlockEntity(pos) is not BlockEntityFarmland be)
                throw new InvalidOperationException($"Missing BlockEntityFarmland at {pos}.");
            be.OnCreatedFromSoil(soil, null);
            map.MarkBlockDirty(pos);
        }

        static void SetDepletedBed(IWorldAccessor world, BlockPos pos)
        {
            var map = world.BlockAccessor;
            var depleted = world.GetBlock(new AssetLocation("game", "farmland-dry-verylow"));
            if (depleted == null || depleted.Id == 0) return;
            map.SetBlock(depleted.Id, pos);
            map.MarkBlockDirty(pos);
        }

        static TextCommandResult Batch18Depleted(ICoreServerAPI api)
        {
            ResetWorldEntities(api, killAllVillages: true);
            var world = api.World;
            var map = world.BlockAccessor;
            ClearRegion(world, 512050, 512076, 3, 10, 512010, 512028);

            var stone = world.GetBlock(new AssetLocation("game", "rock-granite"));
            for (int x = 512050; x <= 512076; x++)
                for (int z = 512010; z <= 512028; z++)
                    map.SetBlock(stone.Id, new BlockPos(x, 2, z, 0));

            var plan = new List<(BlockPos At, string Code)> { (b18Supply, "chest-south") };
            plan.AddRange(BedPlan(b18Bed));
            if (Place(world, plan, false) is { } err) return err;
            ClearChest(map, b18Supply);

            SetDepletedBed(world, new BlockPos(512062, 2, 512016, 0));
            SetDepletedBed(world, new BlockPos(512063, 2, 512016, 0));
            return TextCommandResult.Success("Site ready.");
        }

        static void ResetRetry(IServerWorldAccessor world)
        {
            foreach (var r in world.LoadedEntities.Values.Where(e => e.Alive && e.GetType().Name == "Resident"))
            {
                (r.GetType().GetField("failed", AllFlags)?.GetValue(r) as System.Collections.IDictionary)?.Clear();
                r.GetType().GetField("nextLook", AllFlags)?.SetValue(r, 0L);
                r.WatchedAttributes.SetDouble("village:finished", -100);
            }
        }

        static TextCommandResult Batch18Wake(ICoreServerAPI api)
        {
            ResetRetry(api.World);
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch18Mixed(ICoreServerAPI api)
        {
            var world = api.World;
            var map = world.BlockAccessor;
            ClearChest(map, b18Supply);

            // Keep (512062, 2, 512016) depleted; clear (512063) back to stone so field is clean.
            var stone = world.GetBlock(new AssetLocation("game", "rock-granite"));
            map.SetBlock(stone.Id, new BlockPos(512063, 2, 512016, 0));
            map.SetBlock(0, new BlockPos(512062, 3, 512016, 0));
            SetDepletedBed(world, new BlockPos(512062, 2, 512016, 0));

            // 4 reachable fertile medium-soil beds.
            for (int x = 512064; x <= 512067; x++)
            {
                map.SetBlock(0, new BlockPos(x, 3, 512016, 0));
                SetFertileBed(world, new BlockPos(x, 2, 512016, 0));
            }

            // 1 fertile medium-soil bed walled off on all 4 cardinal sides (unreachable).
            var walled = new BlockPos(512070, 2, 512016, 0);
            map.SetBlock(0, walled.UpCopy());
            SetFertileBed(world, walled);
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                map.SetBlock(stone.Id, new BlockPos(walled.X + dx, 3, walled.Z + dz, 0));
                map.SetBlock(stone.Id, new BlockPos(walled.X + dx, 4, walled.Z + dz, 0));
            }

            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch18SurvivalReplant(ICoreServerAPI api)
        {
            var world = api.World;
            var map = world.BlockAccessor;
            var target = new BlockPos(512064, 3, 512016, 0);
            string cropPath = map.GetBlock(target)?.Code?.Path ?? "";
            string[] parts = cropPath.Split('-');
            string kind = parts.Length >= 2 && parts[0] == "crop" ? parts[1] : "turnip";
            map.SetBlock(0, target);
            map.MarkBlockDirty(target);
            ClearChest(map, b18Supply);
            if (Stock(world, b18Supply, $"seeds-{kind}:4") is { } err) return err;
            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch18Status(ICoreServerAPI api)
        {
            var world = api.World;
            var map = world.BlockAccessor;

            var chest = new Dictionary<string, int>(StringComparer.Ordinal);
            if (map.GetBlockEntity(b18Supply) is IBlockEntityContainer box && box.Inventory != null)
            {
                foreach (var s in box.Inventory)
                {
                    if (s.Empty) continue;
                    string path = s.Itemstack.Collectible.Code?.Path ?? "";
                    chest[path] = chest.GetValueOrDefault(path) + s.StackSize;
                }
            }

            var crops = new Dictionary<string, string>(StringComparer.Ordinal);
            var beds = new Dictionary<string, float[]>(StringComparer.Ordinal);
            for (int x = 512062; x <= 512070; x++)
            {
                var blk = map.GetBlock(new BlockPos(x, 3, 512016, 0));
                string path = blk?.Code?.Path ?? "";
                if (path.StartsWith("crop-", StringComparison.Ordinal))
                    crops[$"{x},3,512016"] = path;
                if (map.GetBlockEntity(new BlockPos(x, 2, 512016, 0)) is BlockEntityFarmland land)
                    beds[x.ToString()] = land.Nutrients.ToArray();
            }

            var residents = new List<object>();
            foreach (var r in world.LoadedEntities.Values.Where(e => e.Alive && e.GetType().Name == "Resident"))
            {
                var pack = new Dictionary<string, int>(StringComparer.Ordinal);
                var carrier = r.GetType().GetMethod("Carrier", AllFlags)?.Invoke(r, null);
                var inv = carrier?.GetType().GetProperty("Inventory")?.GetValue(carrier) as IInventory;
                if (inv != null)
                {
                    foreach (var s in inv)
                    {
                        if (s.Empty) continue;
                        string path = s.Itemstack.Collectible.Code?.Path ?? "";
                        pack[path] = pack.GetValueOrDefault(path) + s.StackSize;
                    }
                }
                var wa = r.WatchedAttributes;
                residents.Add(new
                {
                    name = r.GetName(),
                    trade = wa.GetString("village:trade"),
                    job = wa.GetString("village:job"),
                    activity = wa.GetString("village:activity"),
                    lacking = wa.GetString("village:lacking"),
                    farmerProblem = wa.GetString("village:farmerProblem"),
                    pack
                });
            }

            return TextCommandResult.Success(JsonSerializer.Serialize(new { chest, crops, beds, residents }));
        }
    }
}
