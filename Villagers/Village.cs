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
        public override void Start(ICoreAPI api)
        {
            CampBeds.Keep(api);
            api.RegisterEntity("villagersample.Resident", typeof(Resident));
            api.RegisterEntity("villagersample.Child", typeof(Child));
            api.RegisterEntityBehaviorClass("villagersample.wolf", typeof(EntityBehaviorVillageWolf));
            Vintagestory.GameContent.AiTaskRegistry.Register<AiTaskVillageHunt>("villagersample.hunt");
            Vintagestory.GameContent.AiTaskRegistry.Register<AiTaskVillageBite>("villagersample.bite");
            api.RegisterBlockClass("villagersample.HiringBoard", typeof(BlockHiringBoard));
            api.Event.OnTestBlockAccess += (IPlayer who, BlockSelection at, EnumBlockAccessFlags what, ref string claimant, EnumWorldAccessResponse said) => BlockHiringBoard.Reads(api, at, what, said);
        }

        // Read when an arrival is created. Reopening a world must not replace earned energy.
        internal static int ArrivalEnergy(ICoreAPI api, string person)
        {
            var asset = api.Assets.TryGet(new AssetLocation("villagersample:config/arrivals.json"));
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

        static TextCommandResult Preview(ICoreAPI api) => TextCommandResult.Success(
            $"New arrivals ({api.Side}) Nell {ArrivalEnergy(api, "nell")}, Orin {ArrivalEnergy(api, "orin")}.");

        Conversation conversation;
        internal VillageWindow window;
        Handbook handbook;
        ICoreServerAPI server;
        bool ended;
        internal void Open(Resident person) => conversation?.Open(person);
        internal BoardWindow board;
        internal void Read(Site at) => board?.Open(at);
        public override void StartClientSide(ICoreClientAPI api)
        {
            api.ChatCommands.Create("villageenergy").WithDescription("Show client energy settings for new residents.")
                .HandleWith(_ => Preview(api));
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
                Villages.Retire(server);
                // On quit the game disposes mods before its final save. Let work in flight finish, record
                // it now, and stay subscribed so that save has it whichever comes first.
                var ending = System.Threading.Tasks.Task.Run(Society.ResidentClock.Release);
                if (server.Server.IsShuttingDown || server.Server.CurrentRunPhase >= EnumServerRunPhase.Shutdown)
                {
                    try { ending.Wait(5000); }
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
                Founder.Forget(server.World);
                server.Event.UnregisterGameTickListener(mapTick);
                server.Event.UnregisterGameTickListener(dangerTick);
                server.Event.ChunkDirty -= Changed;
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
            Society.Settle(api.GetOrCreateDataPath("ModData/villagersample"), Mod?.GetType().GetProperty("FolderPath")?.GetValue(Mod) as string ?? Mod?.SourcePath);
            api.Event.SaveGameLoaded += Opened;
            api.Event.GameWorldSave += Saving;
            api.Event.PlayerNowPlaying += Explain;
            api.Event.ChunkDirty += Changed;
            mapTick = api.Event.RegisterGameTickListener(_ => Look(), 1000);
            dangerTick = api.Event.RegisterGameTickListener(_ => LookOut(), 250);
            // A live rebuild starts in a world that is already open.
            if (api.Server.CurrentRunPhase == EnumServerRunPhase.RunGame) Pair(false);
            api.ChatCommands.Create("villageenergy").RequiresPrivilege(Privilege.chat)
                .WithDescription("Show server energy settings for new residents.").HandleWith(_ => Preview(api));
            var command = api.ChatCommands.Create("village").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)
                .WithDescription("Manage a nearby sample mill shift.");
            foreach (var action in new[] { "assign", "send", "pause", "resume", "load", "stock" })
                command.BeginSubCommand(action).WithDescription("Mill shift / " + action)
                    .WithArgs(api.ChatCommands.Parsers.OptionalLong("resident ID"))
                    .HandleWith(args => Shift(api, args.Caller.Player, action,
                        args.Parsers[0].IsMissing ? null : (long)args[0])).EndSubCommand();
        }

        // #214. The village looks at its buildings when a block changes.
        long mapTick, dangerTick;
        void Changed(Vec3i chunk, IWorldChunk _, EnumChunkDirtyReason reason) { foreach (var village in villages) village.BlocksChanged(chunk, reason); }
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
                    if (player.ConnectionState == EnumClientState.Playing && player.Entity is { } entity) MapChannel.On(entity);
            }
            catch (Exception e) { server.Logger.Warning("The villages cannot be looked at: {0}", e.ToString()); }
            // What goes wrong in one of them does not hold up the others.
            foreach (var village in villages)
            {
                try
                {
                    village.LookAtBuildings();
                    village.WatchHomes();
                    village.WatchPaths();
                    village.LookForLost();
                    village.WatchDoors();
                }
                catch (Exception e) { server.Logger.Warning("The village could not look at its buildings: {0}", e.ToString()); }
                try { village.WatchOwn(); village.KeepSafe(); }
                catch (Exception e) { server.Logger.Warning("A camp could not look after itself: {0}", e.ToString()); }
                try { village.WatchArrivals(); }
                catch (Exception e) { server.Logger.Warning("Nobody could come to the village: {0}", e.ToString()); }
                try { village.WatchFamilies(); }
                catch (Exception e) { server.Logger.Warning("Nobody could look after the families: {0}", e.ToString()); }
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

        const string RecordKey = "villagersample:simulation";
        const string ContentKey = "villagersample:checkpoint";
        void Opened() => Pair(true);

        // Before any villager acts, put the simulation back to the moment this world was saved.
        void Pair(bool reopened)
        {
            var save = server.WorldManager.SaveGame;
            if (!Membership.Allowed(save)) return;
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
                server.Event.EnqueueMainThreadTask(() => { foreach (var player in server.World.AllOnlinePlayers.OfType<IServerPlayer>().Where(Founder.Here)) Explain(player); }, "villagersample:simulation");
            }
            catch (Exception e) { server.Logger.Error("The simulation of the villagers could not be tried. {0}", e); }
        }

        static string Waiting(ISaveGame save) => Society.ResidentClock.Problem(save.SavegameIdentifier) is { } why
            ? why + " Villagers will wait and make no decisions until it opens. The save keeps its own record." : null;

        void Saving()
        {
            var save = server.WorldManager.SaveGame;
            if (!Membership.Allowed(save)) return;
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

        static TextCommandResult Shift(ICoreServerAPI api, IPlayer player, string action, long? id)
        {
            var world = api.World;
            var here = player.Entity.Pos;
            var nearby = world.LoadedEntities.Values.OfType<Resident>()
                .Where(r => r.Alive && r.Pos.Dimension == here.Dimension && r.Pos.SquareDistanceTo(here) <= 144).ToList();
            var workers = nearby.Where(r => id.HasValue ? r.EntityId == id : r.Read("choice") == "mill").ToList();
            if (workers.Count != 1) return TextCommandResult.Error(id.HasValue
                ? $"No resident with ID {id} within twelve blocks."
                : "Stand within twelve blocks of exactly one willing miller or add the resident ID from the Outliner.");
            var worker = workers.Single();
            var authority = worker.OurVillage;
            string duty = action == "send" && player.CurrentBlockSelection?.Position is BlockPos site &&
                Resident.Basket(world,site,player)!=null ? "workshop" :
                action is "assign" or "send" ? "mill" : worker.Read("assignedDuty");
            var permit = authority?.Permit(worker,player.PlayerUID,duty);
            if (permit == null || (action is not ("send" or "assign") && !worker.HasPermit(permit)))
                return TextCommandResult.Error("No current village agreement for this work.");
            if (worker.HasDelivery && action is "send" or "load" or "assign")
                return TextCommandResult.Error("Finish the current delivery first.");
            if ((action == "send" || action == "assign") && !worker.Assigned && worker.Settling)
                return TextCommandResult.Error("Wait for the previous action receipt.");
            bool Reserved(BlockPos pos) => world.LoadedEntities.Values.OfType<Resident>()
                .Any(r => r.Alive && (r.Assigned || r.HasDelivery || r.OpenOrder!=null) && r.Station.Equals(pos));
            if (action == "send")
            {
                if (worker.Assigned) return TextCommandResult.Error("Already assigned.");
                var target = player.CurrentBlockSelection?.Position;
                if (target != null && worker.InVillageWorld() && target.dimension == here.Dimension &&
                    here.SquareDistanceTo(target.X + .5, target.Y, target.Z + .5) <= 25 &&
                    Resident.Basket(world, target, player) != null)
                {
                    if (Reserved(target)) return TextCommandResult.Error("Workshop already reserved.");
                    return worker.StartWorkshop(target, player);
                }
                if (target == null || target.dimension != here.Dimension ||
                    here.SquareDistanceTo(target.X + .5, target.Y, target.Z + .5) > 25 ||
                    Resident.Quern(world, target, player) == null)
                    return TextCommandResult.Error("Look at an available quern within five blocks.");
                if (Reserved(target)) return TextCommandResult.Error("Another miller has this quern.");
                worker.Assign(target, player);
                return TextCommandResult.Success($"Sent {worker.GetName()} to the quern.");
            }
            if (action == "assign")
            {
                if (worker.Assigned) return TextCommandResult.Error("Already assigned.");
                var options = BlockFacing.HORIZONTALS.Select(face => worker.Pos.AsBlockPos.AddCopy(face))
                    .Where(pos => Resident.Quern(world, pos, player) != null).ToList();
                if (options.Count != 1) return TextCommandResult.Error("Need one available quern beside the miller.");
                if (Reserved(options.Single())) return TextCommandResult.Error("Another miller has this quern.");
                worker.Assign(options.Single(), player);
                return TextCommandResult.Success($"Assigned {worker.GetName()} to the quern.");
            }
            if (worker.Read("job") == "") return TextCommandResult.Error("Assign a quern first.");
            if (action == "pause" || action == "resume")
            {
                if (!worker.Assigned && worker.OpenOrder==null) return TextCommandResult.Error("No active order.");
                worker.Pause(action == "pause");
                return TextCommandResult.Success(action == "pause" ? "Shift paused." : "Shift resumed.");
            }
            var station = worker.Station;
            var slots = here.Dimension == station.dimension && here.SquareDistanceTo(station.X + .5, station.Y, station.Z + .5) <= 25
                ? Resident.Quern(world, station, player) : null;
            if (slots == null) return TextCommandResult.Error("Station unavailable.");
            if (action == "load")
            {
                if (!worker.Assigned || !slots[0].Empty || !slots[1].Empty)
                    return TextCommandResult.Error("Need an active order and an empty quern.");
                var source = player.InventoryManager.GetHotbarInventory().FirstOrDefault(s =>
                    s.Itemstack?.Collectible.Code.Domain == "game" && s.Itemstack.Collectible.Code.FirstCodePart() == "grain"
                    && s.Itemstack.Collectible.GetGrindingProperties(world, s.Itemstack)?.GroundStack?.ResolvedItemstack != null);
                if (source == null || source.TryPutInto(world, slots[0], 1) != 1)
                    return TextCommandResult.Error("Put one millable grain on your hotbar.");
                world.BlockAccessor.GetBlockEntity(station).MarkDirty(true);
            }
            string Describe(ItemSlot s) => s.Empty ? "empty" : $"{s.Itemstack.StackSize} {s.Itemstack.Collectible.Code}";
            string detail = action == "stock" && worker.InVillageWorld()
                ? " " + Workplace.Survey(world.BlockAccessor, station) : "";
            return TextCommandResult.Success($"Quern input {Describe(slots[0])}, output {Describe(slots[1])}." + detail);
        }
    }
}
