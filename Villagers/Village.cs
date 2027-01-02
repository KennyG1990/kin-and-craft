using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    public class Village : ModSystem
    {
        public override bool ShouldLoad(ICoreAPI api) => !OldId.Twice(api);

        // #558. Other mods ask from Start on whether they are switched on.
        public override void StartPre(ICoreAPI api)
        {
            if (api is ICoreServerAPI world) OldId.Read(world);
            if (api is ICoreServerAPI server) { Settings.Load(server); LinkedMods.Decide(server); } else LinkedMods.Hear(api);
        }

        public override void Start(ICoreAPI api)
        {
            CampBeds.Keep(api);
            // #707. A saved world names the class of everybody in it. The name that comes last is the one that is written.
            foreach (string id in new[] {OldId.Was,OldId.Is})
            {
                api.RegisterEntity(id+".Resident", typeof(Resident));
                api.RegisterEntity(id+".Child", typeof(Child));
                api.RegisterBlockEntityClass(id+".GateWinch", typeof(GateWinch));
            }
            api.RegisterEntityBehaviorClass("kinandcraft.wolf", typeof(EntityBehaviorVillageWolf));
            Vintagestory.GameContent.AiTaskRegistry.Register<AiTaskVillageHunt>("kinandcraft.hunt");
            Vintagestory.GameContent.AiTaskRegistry.Register<AiTaskVillageBite>("kinandcraft.bite");
            api.RegisterBlockClass("kinandcraft.HiringBoard", typeof(BlockHiringBoard));
            api.RegisterBlockClass("kinandcraft.GateBars", typeof(BlockGateBars));
            api.RegisterBlockClass("kinandcraft.GateWinch", typeof(BlockGateWinch));
            api.RegisterBlockClass("kinandcraft.PondWall", typeof(BlockPondWall)); // #697
            api.RegisterBlockClass("kinandcraft.FishGate", typeof(BlockFishGate));
            api.RegisterBlockEntityClass("kinandcraft.FishGate", typeof(FishGate));
            api.RegisterBlockClass("kinandcraft.PondAlgae", typeof(BlockPondAlgae));
            api.Event.OnTestBlockAccess += (IPlayer who, BlockSelection at, EnumBlockAccessFlags what, ref string claimant, EnumWorldAccessResponse said) => BlockHiringBoard.Reads(api, at, what, said);
        }

        // Read when an arrival is created. Reopening a world must not replace earned energy.
        internal static int ArrivalEnergy(ICoreAPI api, string person)
        {
            var asset = api.Assets.TryGet(new AssetLocation("kinandcraft:config/arrivals.json"));
            try
            {
                var token = asset?.ToObject<JObject>()?[person];
                if (token?.Type == JTokenType.Integer && int.TryParse(token.ToString(), out var energy)
                    && energy is >= 0 and <= 100) return energy;
            }
            catch (Newtonsoft.Json.JsonException) { }
            api.Logger.Warning("Missing or invalid starting energy for {0} in arrivals.json. Using 90.", person);
            return 90;
        }

        Conversation conversation;
        internal VillageWindow window;
        Handbook handbook;
        ICoreServerAPI server;
        WildlifeHost wildlife;
        EnclaveHost enclaves;
        bool ended;
        internal void Open(Resident person) => conversation?.Open(person);
        internal BoardWindow board;
        internal void Read(Site at) => board?.Open(at);
        public override void StartClientSide(ICoreClientAPI api)
        {
            TradeShelf.Load(api);
            conversation = new Conversation(api);
            window = new VillageWindow(api, conversation.About);
            board = new BoardWindow(api);
            handbook = new Handbook(api);
        }

        public override void Dispose()
        {
            if (server != null && !ended)
            {
                ended = true;
                wildlife?.Dispose();
                wildlife = null;
                enclaves?.Dispose();
                enclaves = null;
                Villages.Retire(server);
                // On quit the game disposes mods before its final save. Let work in flight finish, record
                // it now, and stay subscribed so that save has it whichever comes first.
                var ending = System.Threading.Tasks.Task.Run(Society.ResidentClock.Release);
                var wildlifeEnding = System.Threading.Tasks.Task.Run(Society.WildlifeClock.Release);
                var enclaveEnding = System.Threading.Tasks.Task.Run(Society.EnclaveClock.Release);
                var freeEnding = System.Threading.Tasks.Task.Run(Society.PastimeClock.Release);
                if (server.Server.IsShuttingDown || server.Server.CurrentRunPhase >= EnumServerRunPhase.Shutdown)
                {
                    try { System.Threading.Tasks.Task.WhenAll(ending, wildlifeEnding, enclaveEnding, freeEnding).Wait(5000); }
                    catch (System.AggregateException e) { server.Logger.Error("Closing the villagers' simulation. {0}", e.InnerException?.Message); }
                    Saving();
                }
                else
                {
                    server.Event.SaveGameLoaded -= Opened;
                    server.Event.GameWorldSave -= Saving;
                    server.Event.PlayerNowPlaying -= Explain;
                }
            }
            if (server != null)
            {
                wildlife?.Dispose();
                wildlife = null;
                enclaves?.Dispose();
                enclaves = null;
                Founder.Forget(server.World);
                server.Event.UnregisterGameTickListener(mapTick);
                server.Event.UnregisterGameTickListener(dangerTick);
                server.Event.ChunkDirty -= Changed;
                DirtyChunks.Clear();
            }
            conversation?.Dispose();
            if (window?.IsOpened() == true) window.TryClose();
            window?.Dispose();
            if (board?.IsOpened() == true) board.TryClose();
            board?.Dispose();
            handbook?.Leave();
            base.Dispose();
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            server = api;
            Settings.Load(api);
            SharedChests.Keep(api);
            TradeShelf.Load(api);
            wildlife = WildlifeHost.TryStart(api);
            enclaves = EnclaveHost.Start(api);
            if (api.Server.CurrentRunPhase == EnumServerRunPhase.RunGame) TradeShelf.Learn(api); else api.Event.ServerRunPhase(EnumServerRunPhase.WorldReady, () => TradeShelf.Learn(api));
            Society.Settle(OldId.Folder(api), Mod?.GetType().GetProperty("FolderPath")?.GetValue(Mod) as string ?? Mod?.SourcePath);
            api.Event.SaveGameLoaded += Opened;
            api.Event.GameWorldSave += Saving;
            api.Event.PlayerNowPlaying += Explain;
            api.Event.ChunkDirty += Changed;
            DirtyChunks.Clear();
            FallenLedger.SetRoot(OldId.Folder(api));
            mapTick = api.Event.RegisterGameTickListener(_ => Look(), 1000);
            dangerTick = api.Event.RegisterGameTickListener(_ => LookOut(), 250);
            // A live rebuild starts in a world that is already open.
            if (api.Server.CurrentRunPhase == EnumServerRunPhase.RunGame) Pair(false);
        }

        // #214, #292. The village looks at its buildings when a block changes, and walled-in villagers wake when blocks near them change.
        internal static readonly System.Collections.Concurrent.ConcurrentDictionary<(int X, int Y, int Z), long> DirtyChunks = new();
        long mapTick, dangerTick;
        void Changed(Vec3i chunk, IWorldChunk unused, EnumChunkDirtyReason reason)
        {
            if (reason != EnumChunkDirtyReason.NewlyCreated)
            {
                long now = Environment.TickCount64;
                DirtyChunks[(chunk.X, chunk.Y, chunk.Z)] = now;
                if (DirtyChunks.Count > 512)
                {
                    long stale = now - 60000;
                    foreach (var kv in DirtyChunks)
                        if (kv.Value < stale) DirtyChunks.TryRemove(kv.Key, out long _);
                }
            }
            foreach (var village in villages) village.BlocksChanged(chunk, reason);
        }
        Membership[] villages = Array.Empty<Membership>(); // Blocks also change while a world opens or closes, so this only knows those of one that is open.
        void Look()
        {
            // The game asks again at once after an error, and ends after too many of them.
            try
            {
                if (Villages.Of(server) is not { } all) { villages = Array.Empty<Membership>(); return; }
                all.WatchCamps();
                villages = all.Founded.ToArray();
                // Whoever is still on their way into the world has no more than a name.
                foreach (var player in server.World.AllOnlinePlayers.OfType<IServerPlayer>())
                    if (player.ConnectionState == EnumClientState.Playing && player.Entity is { } entity) { MapChannel.On(entity); all.Meets(player); }
                all.CountDays(server.World.AllOnlinePlayers.OfType<IServerPlayer>().Where(p => p.ConnectionState == EnumClientState.Playing));
            }
            catch (Exception e) { server.Logger.Warning("The villages cannot be looked at: {0}", e.ToString()); }
            // What goes wrong in one of them does not hold up the others.
            foreach (var village in villages)
            {
                try
                {
                    village.LookForLots(); // Before anybody thinks of a place for something.
                    village.LookAtBuildings();
                    village.WatchHomes();
                    village.WatchPaths();
                    village.LookForLost();
                    village.WatchDoors();
                }
                catch (Exception e) { server.Logger.Warning("The village could not look at its buildings: {0}", e.ToString()); }
                try { village.WatchOwn(); village.KeepSafe(); village.GrowLand(); }
                catch (Exception e) { server.Logger.Warning("A camp could not look after itself: {0}", e.ToString()); }
                try { village.WatchArrivals(); }
                catch (Exception e) { server.Logger.Warning("Nobody could come to the village: {0}", e.ToString()); }
                try { village.WatchFamilies(); }
                catch (Exception e) { server.Logger.Warning("Nobody could look after the families: {0}", e.ToString()); }
                try { village.WatchMeals(); }
                catch (Exception e) { server.Logger.Warning("Nobody could eat: {0}", e.ToString()); }
                try { village.Stand(); }
                catch (Exception e) { server.Logger.Warning("Nobody could tell who has done what: {0}", e.ToString()); }
                try { village.WatchFreeTime(); }
                catch (Exception e) { server.Logger.Warning("Nobody could enjoy their free time: {0}", e.ToString()); }
                try { village.WatchDays(); }
                catch (Exception e) { server.Logger.Warning("Nobody new could get their day: {0}", e.ToString()); }
            }
        }

        // A wolf does not wait for a second. Each village knows itself how often it has to look.
        void LookOut()
        {
            foreach (var village in villages)
            {
                try { village.WatchDanger(); }
                catch (Exception e) { server.Logger.Warning("Nobody could look out for danger: {0}", e.ToString()); }
            }
        }

        const string RecordKey = "kinandcraft:simulation";
        const string ContentKey = "kinandcraft:checkpoint";
        void Opened()
        {
            Ponds.Of(server); // Before any land is loaded, so that no fish of the last time stays (#700).
            Pair(true);
        }

        // Before any villager acts, put the simulation back to the moment this world was saved.
        void Pair(bool reopened)
        {
            var save = server.WorldManager.SaveGame;
            if (!Membership.Allowed(save)) return;
            wildlife?.Begin(save.SavegameIdentifier);
            enclaves?.Begin(save.SavegameIdentifier);
            if (reopened) server.Logger.Notification("Village: {0} kinds of creatures hunt villagers here.", Hunt.Begin(server));
            TrySimulation();
            if (Society.ResidentClock.Pair(save.SavegameIdentifier, save.GetData(RecordKey) ?? Society.ResidentClock.Before(save.SavegameIdentifier), save.GetData(ContentKey), reopened).GetAwaiter().GetResult() == null) return;
            server.Logger.Error(Waiting(save));
            if (!reopened) server.BroadcastMessageToAllGroups(Waiting(save), EnumChatType.Notification);
        }

        // It starts beside the game, so that nobody waits for it.
        async void TrySimulation()
        {
            try
            {
                if (await System.Threading.Tasks.Task.Run(Society.Try) is not { } why) return;
                server.Logger.Error("The simulation of the villagers does not run, so they make no decisions. {0}", why);
                server.Event.EnqueueMainThreadTask(() => { foreach (var player in server.World.AllOnlinePlayers.OfType<IServerPlayer>().Where(Founder.Here)) Explain(player); }, "kinandcraft:simulation");
            }
            catch (Exception e) { server.Logger.Error("The simulation of the villagers could not be tried. {0}", e); }
        }

        static string Waiting(ISaveGame save) => Society.ResidentClock.Problem(save.SavegameIdentifier) is { } why
            ? why + " Villagers will wait and make no decisions until it opens. The save keeps its own record." : null;

        void Saving()
        {
            var save = server.WorldManager.SaveGame;
            if (!Membership.Allowed(save)) return;
            try { Society.EnclaveClock.Flush().Wait(2000); }
            catch { }
            Villages.Of(server).KeepLots();
            foreach (var village in Villages.Of(server).Founded)
                try { village.KeepCopies(); village.KeepDoors(); }
                catch (Exception e) { server.Logger.Error("Could not keep copies of the villagers with this save. {0}", e); }
            try
            {
                if (Society.ResidentClock.Mark(save.SavegameIdentifier, out var content) is not { } mark) return;
                if (save.GetData(RecordKey) == null && Society.ResidentClock.Empty(save.SavegameIdentifier, mark)) return; // Nobody lives here.
                // The save may still hold a good one. It stays, and the villagers go back to it.
                if (content.Length == 0 && save.GetData(ContentKey) is { Length: > 0 })
                    throw new System.IO.InvalidDataException("Their current checkpoint is missing or damaged. The save keeps the last good one.");
                save.StoreData(RecordKey, mark);
                save.StoreData(ContentKey, content);
            }
            catch (System.Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException or System.UnauthorizedAccessException)
            {
                server.Logger.Error("Could not record the villagers' state with this save. {0}", e.Message);
            }
        }

        void Explain(IServerPlayer player)
        {
            var save = server.WorldManager.SaveGame;
            if (!Membership.Allowed(save)) return;
            // Without a village this only matters to somebody who could found one.
            string text = Waiting(save) ?? (Society.Trouble != null && (save.GetData(RecordKey) != null || Settings.MayFound(player))
                ? "The simulation of the villagers does not run here, so they make no decisions. The file server-main.log says why." : null);
            if (text != null) server.SendMessage(player, GlobalConstants.GeneralChatGroup, text, EnumChatType.Notification);
        }
    }
}
