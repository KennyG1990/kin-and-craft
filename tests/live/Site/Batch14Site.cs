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
        static readonly BlockPos b14PotterSupply = new(512062, 3, 512014, 0),
            b14PotterPit = new(512066, 2, 512014, 0),
            b14PotterStore = new(512070, 3, 512014, 0),
            b14GlassSupply = new(512054, 3, 512014, 0),
            b14GlassBloomery = new(512056, 3, 512014, 0),
            b14GlassStore = new(512058, 3, 512014, 0),
            b14Quern = new(512060, 3, 512018, 0),
            b14Firepit = new(512064, 3, 512020, 0),
            b14Bed1 = new(512062, 3, 512022, 0),
            b14Bed2 = new(512066, 3, 512022, 0);

        static TextCommandResult Batch14Setup(ICoreServerAPI api)
        {
            ResetWorldEntities(api, killAllVillages: true);
            var world = api.World;
            var map = world.BlockAccessor;
            ClearRegion(world, 512046, 512080, 3, 12, 512008, 512030);

            // Rebuild stone floor at y=2 and clear any stale pit.
            var stone = world.GetBlock(new AssetLocation("game", "rock-granite"));
            for (int x = 512046; x <= 512080; x++)
                for (int z = 512008; z <= 512030; z++)
                    map.SetBlock(stone.Id, new BlockPos(x, 2, z, 0));

            var plan = new List<(BlockPos At, string Code)>
            {
                (b14PotterSupply, "chest-south"),
                (b14PotterStore, "chest-south"),
                (b14GlassSupply, "chest-south"),
                (b14GlassBloomery, "bloomerybase-north"),
                (b14GlassBloomery.UpCopy(), "bloomerychimney"),
                (b14GlassStore, "chest-south"),
                (b14Quern, "quern-granite"),
                (b14Firepit, "firepit-cold"),
            };
            plan.AddRange(BedPlan(b14Bed1));
            plan.AddRange(BedPlan(b14Bed2));

            // Sheltered stone roof over the potter pit kiln (flame cell at y=3).
            for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                    plan.Add((b14PotterPit.AddCopy(x, 5, z), "rock-granite"));

            // Corner pillars away from flame neighbours so the roof looks natural and stays non-combustible.
            for (int y = 3; y <= 6; y++)
            {
                plan.Add((b14PotterPit.AddCopy(-2, y - 2, -2), "rock-granite"));
                plan.Add((b14PotterPit.AddCopy(2, y - 2, -2), "rock-granite"));
            }

            if (Place(world, plan, false) is { } err) return err;
            map.SetBlock(0, b14PotterPit);

            // Scenario 1 stocks: blue clay for 1 priority bowl + fire clay for 10 firebricks + 14 bricks in glass supply = 24 total.
            if (Stock(world, b14PotterSupply, "clay-blue:4 clay-fire:48 drygrass:32 stick:32 firewood:16 firestarter:1") is { } e1) return e1;
            if (Stock(world, b14PotterStore, "-") is { } e2) return e2;
            if (Stock(world, b14GlassSupply, "burnedbrick-fire:14 ore-quartz:4 charcoal:2 firestarter:1 pickaxe-copper:1") is { } e3) return e3;
            if (Stock(world, b14GlassStore, "-") is { } e4) return e4;

            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch14SynthSetup(ICoreServerAPI api)
        {
            var world = api.World;
            var map = world.BlockAccessor;
            map.SetBlock(0, b14PotterPit);
            var fireBlock = world.GetBlock(new AssetLocation("game", "firepit-cold"));
            map.SetBlock(fireBlock.Id, b14Firepit);

            // Clear all four chests cleanly before loading Scenario 2 stocks.
            foreach (var pos in new[] { b14PotterSupply, b14PotterStore, b14GlassSupply, b14GlassStore })
            {
                if (map.GetBlockEntity(pos) is IBlockEntityContainer box && box.Inventory != null)
                {
                    foreach (var s in box.Inventory) { s.Itemstack = null; s.MarkDirty(); }
                    (box as BlockEntity)?.MarkDirty(true);
                }
            }

            // Glassmaker has 16 firebricks (deficit = 8 -> 32 clay-fire -> 4 synth batches -> 4 flint + 5 charcoal needed, stocked with 6).
            if (Stock(world, b14PotterSupply, "clay-blue:32 flint:4 charcoal:6 drygrass:16 stick:16 firewood:8 firestarter:1") is { } e1) return e1;
            if (Stock(world, b14PotterStore, "bowl-blue-fired:1") is { } e2) return e2;
            if (Stock(world, b14GlassSupply, "burnedbrick-fire:16 ore-quartz:4 charcoal:2 firestarter:1 pickaxe-copper:1") is { } e3) return e3;

            return TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Batch14Status(ICoreServerAPI api)
        {
            var world = api.World;
            var map = world.BlockAccessor;
            string[] tracked = {
                "burnedbrick-fire", "rawbrick-fire", "clay-fire", "clay-blue", "clay-red",
                "flint", "calcined-flint", "powder-flint", "charcoal", "bowl-blue-fired"
            };
            var totals = tracked.ToDictionary(k => k, _ => 0, StringComparer.Ordinal);
            var byChest = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);

            void CountInv(string label, IInventory inv)
            {
                var d = new Dictionary<string, int>(StringComparer.Ordinal);
                if (inv != null)
                {
                    foreach (var s in inv)
                    {
                        if (s.Empty) continue;
                        string path = s.Itemstack.Collectible.Code?.Path ?? "";
                        d[path] = d.GetValueOrDefault(path) + s.StackSize;
                        if (totals.ContainsKey(path)) totals[path] += s.StackSize;
                    }
                }
                byChest[label] = d;
            }

            CountInv("potterSupply", (map.GetBlockEntity(b14PotterSupply) as IBlockEntityContainer)?.Inventory);
            CountInv("potterStore", (map.GetBlockEntity(b14PotterStore) as IBlockEntityContainer)?.Inventory);
            CountInv("glassSupply", (map.GetBlockEntity(b14GlassSupply) as IBlockEntityContainer)?.Inventory);
            CountInv("glassStore", (map.GetBlockEntity(b14GlassStore) as IBlockEntityContainer)?.Inventory);

            object kilnState = null;
            var kilnBe = map.GetBlockEntity(b14PotterPit);
            if (kilnBe is BlockEntityPitKiln pk)
            {
                kilnState = new
                {
                    kind = "pitkiln",
                    lit = pk.Lit,
                    burnHoursLeft = Math.Max(0, pk.BurningUntilTotalHours - world.Calendar.TotalHours),
                    item = pk.Inventory[0].Empty ? "" : pk.Inventory[0].Itemstack.Collectible.Code?.Path,
                    count = pk.Inventory[0].Empty ? 0 : pk.Inventory[0].StackSize
                };
                if (!pk.Inventory[0].Empty && totals.ContainsKey(pk.Inventory[0].Itemstack.Collectible.Code?.Path ?? ""))
                    totals[pk.Inventory[0].Itemstack.Collectible.Code.Path] += pk.Inventory[0].StackSize;
            }
            else if (kilnBe is BlockEntityGroundStorage gs)
            {
                kilnState = new
                {
                    kind = "groundstorage",
                    lit = false,
                    burnHoursLeft = 0.0,
                    item = gs.Inventory[0].Empty ? "" : gs.Inventory[0].Itemstack.Collectible.Code?.Path,
                    count = gs.Inventory[0].Empty ? 0 : gs.Inventory[0].StackSize
                };
                if (!gs.Inventory[0].Empty && totals.ContainsKey(gs.Inventory[0].Itemstack.Collectible.Code?.Path ?? ""))
                    totals[gs.Inventory[0].Itemstack.Collectible.Code.Path] += gs.Inventory[0].StackSize;
            }

            object fireState = null;
            if (map.GetBlockEntity(b14Firepit) is BlockEntityFirepit fp)
            {
                fireState = new
                {
                    burning = fp.IsBurning,
                    input = fp.inputSlot.Empty ? "" : $"{fp.inputSlot.Itemstack.Collectible.Code?.Path}:{fp.inputSlot.StackSize}",
                    output = fp.outputSlot.Empty ? "" : $"{fp.outputSlot.Itemstack.Collectible.Code?.Path}:{fp.outputSlot.StackSize}",
                    fuel = fp.fuelSlot.Empty ? "" : $"{fp.fuelSlot.Itemstack.Collectible.Code?.Path}:{fp.fuelSlot.StackSize}",
                    temp = Math.Round(fp.InputStackTemp, 1)
                };
                foreach (var sl in new[] { fp.inputSlot, fp.outputSlot })
                    if (!sl.Empty && totals.ContainsKey(sl.Itemstack.Collectible.Code?.Path ?? ""))
                        totals[sl.Itemstack.Collectible.Code.Path] += sl.StackSize;
            }

            var residents = new List<object>();
            foreach (var r in world.LoadedEntities.Values.Where(e => e.Alive && e.GetType().Name == "Resident"))
            {
                var packDict = new Dictionary<string, int>(StringComparer.Ordinal);
                var invProp = r.GetType().GetMethod("Carrier", AllFlags)?.Invoke(r, null);
                var inv = invProp?.GetType().GetProperty("Inventory")?.GetValue(invProp) as IInventory;
                if (inv != null)
                {
                    foreach (var s in inv)
                    {
                        if (s.Empty) continue;
                        string path = s.Itemstack.Collectible.Code?.Path ?? "";
                        packDict[path] = packDict.GetValueOrDefault(path) + s.StackSize;
                        if (totals.ContainsKey(path)) totals[path] += s.StackSize;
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
                    potterOrder = wa.GetString("village:potterOrder"),
                    potterProblem = wa.GetString("village:potterProblem"),
                    orders = wa.GetInt("village:orders"),
                    pack = packDict
                });
            }

            return TextCommandResult.Success(JsonSerializer.Serialize(new
            {
                totals,
                byChest,
                kiln = kilnState,
                firepit = fireState,
                residents
            }));
        }
    }
}
