using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace VillageTestCountry
{
    // Makes a new disposable world an ordinary survival world with hills, forests and ore, always the same one.
    // The editor stays open with flat worlds, and it cannot ask for another kind. So this has to be the first mod
    // of the game that creates the world. The world stays the same when it is opened again without this mod.
    public sealed class Country : ModSystem
    {
        const int Seed = 165165;

        // Before any other mod reads the settings of the world.
        public override double ExecuteOrder() => -1000;
        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;

        public override void StartPre(ICoreAPI any)
        {
            var api = (ICoreServerAPI)any;
            var save = api.WorldManager.SaveGame;
            if (!save.WorldName.StartsWith("vs-live-test-", StringComparison.Ordinal) ||
                save.WorldName != Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD"))
                throw new InvalidOperationException("Only for a disposable test world.");
            if (!save.IsNew) return;
            var style = api.ModLoader.GetMod("survival").WorldConfig.PlayStyles.Single(s => s.Code == "surviveandbuild");
            save.PlayStyle = style.Code;
            save.WorldType = style.WorldType;
            save.Seed = Seed;
            // One after the other. Together they are refused when the world already has one of another kind.
            foreach (var setting in (ITreeAttribute)style.WorldConfig.ToAttribute()) save.WorldConfiguration[setting.Key] = setting.Value;
            api.Logger.Notification("Village test country: {0}, seed {1}", save.WorldType, save.Seed);
        }
    }
}
