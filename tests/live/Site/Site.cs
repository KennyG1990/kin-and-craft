using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageTestSite
{
    // Places a bed, two chests and a small pine for the live trials. It works only in the disposable world of this run.
    public sealed class Site : ModSystem
    {
        static readonly BlockPos tools = new(512061, 4, 512017, 0), store = new(512068, 4, 512017, 0),
            head = new(512064, 4, 512021, 0), tree = new(512064, 4, 512014, 0);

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
                _ => TextCommandResult.Error("Use build or plant.")
            };
        }

        static TextCommandResult Build(IWorldAccessor world)
        {
            var plan = new List<(BlockPos, string)>
            {
                (tools, "chest-south"), (store, "chest-south"), (head, "bed-wood-head-south"), (head.SouthCopy(), "bed-wood-feet-south")
            };
            if (Place(world, plan, true) is { } problem) return problem;
            var axe = world.GetItem(new AssetLocation("game:axe-felling-copper"));
            if (axe == null || world.BlockAccessor.GetBlockEntity(tools) is not IBlockEntityContainer box)
                return TextCommandResult.Error("Missing axe or chest.");
            box.Inventory[0].Itemstack = new ItemStack(axe);
            box.Inventory[0].MarkDirty();
            world.BlockAccessor.GetBlockEntity(tools).MarkDirty(true);
            return Plant(world);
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
