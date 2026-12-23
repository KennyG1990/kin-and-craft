using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageTestSite
{
    // Builds what the live trials need: a bed, and a small pine with two chests or a smith's workshop.
    // It works only in the disposable world of this run.
    public sealed class Site : ModSystem
    {
        static readonly BlockPos tools = new(512061, 3, 512017, 0), store = new(512068, 3, 512017, 0),
            head = new(512064, 3, 512021, 0), tree = new(512064, 3, 512014, 0);

        public override void StartServerSide(ICoreServerAPI api)
        {
            api.ChatCommands.Create("testsite").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)
                .WithDescription("Prepare the village test site.").WithArgs(api.ChatCommands.Parsers.Word("op"))
                .HandleWith(args => Run(api, (string)args[0]));
        }

        static TextCommandResult Run(ICoreServerAPI api, string op)
        {
            string name = api.WorldManager.SaveGame.WorldName;
            if (!name.StartsWith("vs-live-test-", StringComparison.Ordinal) ||
                name != Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD") || api.World.AllOnlinePlayers.Length != 1)
                return TextCommandResult.Error("Only for a disposable test world.");
            return op switch
            {
                "build" => Build(api.World),
                "plant" => Plant(api.World),
                "clear" => Clear(api.World),
                "smithy" => Bed(api.World) ?? Smithy(api.World, new BlockPos(512076, 3, 512021, 0), (x, z) => (x, z), true),
                // The same workshop somewhere else and turned a quarter. The smith already carries the tools.
                "second" => Smithy(api.World, new BlockPos(512052, 3, 512030, 0), (x, z) => (-z, x), false),
                "wall" => Wall(api.World, true),
                "open" => Wall(api.World, false),
                _ => TextCommandResult.Error("Use build, plant, clear, smithy, second, wall or open.")
            };
        }

        static TextCommandResult Build(IWorldAccessor world)
        {
            var plan = new List<(BlockPos, string)> { (tools, "chest-south"), (store, "chest-south") };
            return Bed(world) ?? Place(world, plan, true) ?? Stock(world, tools, "axe-felling-copper:1") ?? Plant(world);
        }

        static TextCommandResult Bed(IWorldAccessor world) => Place(world, new()
            { (head, "bed-wood-head-south"), (head.SouthCopy(), "bed-wood-feet-south") }, true);

        // Everything is measured from the anvil.
        static TextCommandResult Smithy(IWorldAccessor world, BlockPos anvil, System.Func<int, int, (int X, int Z)> turn, bool withTools)
        {
            BlockPos At(int x, int z) { var (tx, tz) = turn(x, z); return anvil.AddCopy(tx, 0, tz); }
            BlockPos yard = At(-1, -8), bench = At(1, 0);
            var plan = new List<(BlockPos, string)>
            {
                (anvil, "anvil-copper"), (At(-2, 0), "forge"), (At(-2, -1), "ingotmold-blue-fired"), (At(-2, -2), "firepit-cold"),
                (yard, "chest-south"), (bench, "chest-south"), (At(2, -4), "chest-south")
            };
            return Place(world, plan, true) ??
                Stock(world, yard, "firewood:1 charcoal:10 nugget-nativecopper:20" + (withTools ? " firestarter:1 tongs:1 crucible-blue-fired:1" : "")) ??
                Stock(world, bench, "hammer-copper:1 stick:1") ?? TextCommandResult.Success("Site ready.");
        }

        // Stones on all sides of the first workshop's store chest, or none.
        static TextCommandResult Wall(IWorldAccessor world, bool closed)
        {
            var store = new BlockPos(512078, 3, 512017, 0);
            var stones = BlockFacing.HORIZONTALS.SelectMany(f => new[] { store.AddCopy(f), store.AddCopy(f).UpCopy() }).ToList();
            if (closed) return Place(world, stones.Select(p => (p, "rock-granite")).ToList(), false) ?? TextCommandResult.Success("Site ready.");
            foreach (var stone in stones) world.BlockAccessor.SetBlock(0, stone);
            return TextCommandResult.Success("Site ready.");
        }

        // One stack in each slot, in order.
        static TextCommandResult Stock(IWorldAccessor world, BlockPos at, string goods)
        {
            if (world.BlockAccessor.GetBlockEntity(at) is not IBlockEntityContainer box) return TextCommandResult.Error("No chest at " + at);
            int slot = 0;
            foreach (var (code, count) in goods.Split(' ').Select(g => (g.Split(':')[0], int.Parse(g.Split(':')[1]))))
            {
                var name = new AssetLocation("game", code);
                CollectibleObject item = (CollectibleObject)world.GetItem(name) ?? world.GetBlock(name);
                if (item == null || item.Id == 0) return TextCommandResult.Error("Unknown item " + code);
                box.Inventory[slot].Itemstack = new ItemStack(item, count);
                box.Inventory[slot++].MarkDirty();
            }
            world.BlockAccessor.GetBlockEntity(at).MarkDirty(true);
            return null;
        }

        // The tree is gone, and nobody gets any wood.
        static TextCommandResult Clear(IWorldAccessor world)
        {
            for (int y = 0; y < 5; y++)
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++) world.BlockAccessor.SetBlock(0, tree.AddCopy(x, y, z));
            return TextCommandResult.Success("Site ready.");
        }

        // Four logs with leaves around the top two.
        static TextCommandResult Plant(IWorldAccessor world)
        {
            var plan = new List<(BlockPos, string)>();
            for (int y = 0; y < 5; y++)
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                        if (x == 0 && z == 0 && y < 4) plan.Add((tree.AddCopy(0, y, 0), "log-grown-pine-ud"));
                        else if (y >= 2) plan.Add((tree.AddCopy(x, y, z), "leaves-grown1-pine"));
            return Place(world, plan, false) ?? TextCommandResult.Success("Site ready.");
        }

        static TextCommandResult Place(IWorldAccessor world, List<(BlockPos At, string Code)> plan, bool floor)
        {
            var map = world.BlockAccessor;
            foreach (var (at, code) in plan)
            {
                if (map.GetChunkAtBlockPos(at) == null) return TextCommandResult.Error("Not loaded " + at);
                if (map.GetBlock(at).Id != 0) return TextCommandResult.Error("Occupied " + at);
                if ((floor || at.Equals(tree)) && !map.GetBlock(at.DownCopy()).SideSolid[BlockFacing.UP.Index])
                    return TextCommandResult.Error("No floor under " + at);
                if (world.GetBlock(new AssetLocation("game", code)) is not { Id: > 0 }) return TextCommandResult.Error("Unknown block " + code);
            }
            foreach (var (at, code) in plan) map.SetBlock(world.GetBlock(new AssetLocation("game", code)).Id, at);
            var wrong = plan.FirstOrDefault(p => map.GetBlock(p.At).Code.Path != p.Code);
            return wrong.At == null ? null : TextCommandResult.Error("Could not place " + wrong.Code);
        }
    }
}
