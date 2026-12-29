using System;
using System.IO;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageTestCoast
{
    // For pictures and trials in the editor. Makes a new disposable world the coast of fishpond.py, with the same seed and the same share of sea, so that the bays which that trial has found are here, too.
    // /coast <file> puts down blocks: each line has a code and a place. It has to be the first mod of the game that creates the world, as Country.cs.
    public sealed class Coast : ModSystem
    {
        const int Seed = 4711;
        public override double ExecuteOrder() => -1000;
        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;

        public override void StartPre(ICoreAPI any)
        {
            var api = (ICoreServerAPI)any;
            var save = api.WorldManager.SaveGame;
            if (!save.WorldName.StartsWith("vs-live-test-", StringComparison.Ordinal) || save.WorldName != Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD")) throw new InvalidOperationException("Only for a disposable test world.");
            if (!save.IsNew) return;
            var style = api.ModLoader.GetMod("survival").WorldConfig.PlayStyles.Single(s => s.Code == "surviveandbuild");
            save.PlayStyle = style.Code;
            save.WorldType = style.WorldType;
            save.Seed = Seed;
            foreach (var setting in (ITreeAttribute)style.WorldConfig.ToAttribute()) save.WorldConfiguration[setting.Key] = setting.Value;
            save.WorldConfiguration.SetString("landcover", "0.5");
            save.WorldConfiguration.SetString("oceanscale", "0.5");
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            api.ChatCommands.Create("coast").WithDescription("Puts down blocks from a file").RequiresPrivilege("controlserver").WithArgs(api.ChatCommands.Parsers.OptionalAll("file")).HandleWith(args =>
            {
                int count = 0;
                foreach (var line in File.ReadAllLines(((string)args[0]).Trim()))
                {
                    var w = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (w.Length != 4) continue;
                    var at = new BlockPos(int.Parse(w[1]), int.Parse(w[2]), int.Parse(w[3]), 0); var block = api.World.GetBlock(new AssetLocation(w[0]));
                    if (block == null) return TextCommandResult.Error("No block " + w[0]);
                    if (block.ForFluidsLayer || w[0] == "game:air") { api.World.BlockAccessor.SetBlock(0, at); if (block.Id != 0) api.World.BlockAccessor.SetBlock(block.Id, at, BlockLayersAccess.Fluid); }
                    else api.World.BlockAccessor.SetBlock(block.Id, at);
                    count++;
                }
                return TextCommandResult.Success("Put down " + count);
            });
        }
    }
}
