using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageTestSite
{
    // Places one bed and one stocked chest for the live trials. It works only in the disposable world of this run.
    public sealed class Site : ModSystem
    {
        static readonly BlockPos chest = new(512064, 4, 512016, 0), head = new(512068, 4, 512020, 0);
        static readonly string[] tools = { "saw-copper", "chisel-copper", "hammer-copper" };

        public override void StartServerSide(ICoreServerAPI api)
        {
            api.ChatCommands.Create("testsite").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)
                .WithDescription("Prepare the village test site.").WithArgs(api.ChatCommands.Parsers.Word("op"))
                .HandleWith(args => Run(api, args.Caller.Player, (string)args[0]));
        }

        static TextCommandResult Run(ICoreServerAPI api, IPlayer player, string op)
        {
            var world = api.World;
            string name = api.WorldManager.SaveGame.WorldName;
            if (!name.StartsWith("vs-live-test-", StringComparison.Ordinal) ||
                name != Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD") || world.AllOnlinePlayers.Length != 1)
                return TextCommandResult.Error("Only for a disposable test world.");
            return op switch
            {
                "build" => Build(world),
                "restock" => Restock(world),
                _ => TextCommandResult.Error("Use build or restock.")
            };
        }

        static TextCommandResult Build(IWorldAccessor world)
        {
            var map = world.BlockAccessor;
            var foot = head.SouthCopy();
            foreach (var at in new[] { chest, head, foot })
            {
                if (map.GetChunkAtBlockPos(at) == null) return TextCommandResult.Error("Not loaded " + at);
                if (map.GetBlock(at).Id != 0 || map.GetBlock(at.UpCopy()).Id != 0) return TextCommandResult.Error("Occupied " + at);
                if (!map.GetBlock(at.DownCopy()).SideSolid[BlockFacing.UP.Index]) return TextCommandResult.Error("No floor under " + at);
            }
            foreach (var (at, code) in new[] { (chest, "chest-south"), (head, "bed-wood-head-south"), (foot, "bed-wood-feet-south") })
            {
                var block = world.GetBlock(new AssetLocation("game", code));
                if (block == null || block.Id == 0) return TextCommandResult.Error("Unknown block " + code);
                map.SetBlock(block.Id, at);
                if (map.GetBlock(at).Id != block.Id) return TextCommandResult.Error("Could not place " + code);
            }
            if (map.GetBlockEntity(chest) is not IBlockEntityContainer box) return TextCommandResult.Error("The chest has no storage.");
            for (int i = 0; i < tools.Length; i++)
            {
                var item = world.GetItem(new AssetLocation("game", tools[i]));
                if (item == null) return TextCommandResult.Error("Unknown item " + tools[i]);
                box.Inventory[i].Itemstack = new ItemStack(item);
            }
            return Restock(world);
        }

        // One fresh log, and an empty slot for the boards. The worn saw stays as it is.
        static TextCommandResult Restock(IWorldAccessor world)
        {
            var log = world.GetBlock(new AssetLocation("game:log-placed-oak-ud"));
            if (log == null || world.BlockAccessor.GetBlockEntity(chest) is not IBlockEntityContainer box || box.Inventory.Count != 16)
                return TextCommandResult.Error("Missing chest or log.");
            var slots = box.Inventory;
            if (slots.HasOpened(world.AllOnlinePlayers[0]) || !slots[3].Empty ||
                !slots[4].Empty && slots[4].Itemstack.Collectible.Code.ToString() != "game:plank-oak")
                return TextCommandResult.Error("The chest is not ready for another log.");
            slots[3].Itemstack = new ItemStack(log);
            slots[4].Itemstack = null;
            foreach (var slot in slots.Take(5)) slot.MarkDirty();
            world.BlockAccessor.GetBlockEntity(chest).MarkDirty(true);
            return TextCommandResult.Success("Site ready.");
        }
    }
}
