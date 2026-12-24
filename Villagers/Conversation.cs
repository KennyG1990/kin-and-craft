using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace VillageSample
{
    internal sealed class Conversation : IDisposable
    {
        readonly ICoreClientAPI api;
        Player2 player;
        Task<bool> check;
        Resident speaker;
        Witness facts;
        Task<Packet> context;
        readonly CancellationTokenSource quit = new();
        string retrieval = "No conversation yet.";
        long listener;
        bool closed;
        VillageChat chat;
        bool privateTurn;
        CancellationTokenSource turnQuit;

        internal Conversation(ICoreClientAPI api)
        {
            this.api = api;
            api.ChatCommands.Create("villageai").WithDescription("Show Player2 status for this world.")
                .HandleWith(_ => TextCommandResult.Success(Status()));
            api.ChatCommands.Create("villagetalk").WithDescription("Send a nearby resident a question via Player2. It may use a cloud model.")
                .WithArgs(api.ChatCommands.Parsers.Word("resident"), api.ChatCommands.Parsers.All("question"))
                .HandleWith(args => Talk((string)args[0], (string)args[1]));
            api.Event.LevelFinalize += Start;
            api.Event.LeaveWorld += Dispose;
        }

        // Only where nobody else plays. There a language model may answer, and it hears what the villagers know.
        internal bool Alone => !closed && api.IsSinglePlayer && !api.OpenedToLan;

        void Start()
        {
            if (chat != null || closed) return;
            listener = api.Event.RegisterGameTickListener(_ => Tick(), 250);
            Tick();
        }

        internal bool Enabled => Alone && player != null;
        internal bool Pending => speaker != null;

        internal void Enable(bool on)
        {
            if (on && Alone && player == null)
            {
                player = new Player2();
                check = player.Heartbeat(Environment.TickCount64);
            }
            else if (!on)
            {
                turnQuit?.Cancel();
                turnQuit?.Dispose();
                turnQuit = null;
                speaker = null;
                facts = null;
                context = null;
                check = null;
                player?.Dispose();
                player = null;
                retrieval = "No conversation yet.";
            }
        }

        string Status()
        {
            if (!Alone) return "Player2 disabled outside private single-player worlds.";
            if (player == null) return "Player2 off. Use .villagechat for options. Enabling may send questions and character context to a cloud model.";
            if (check != null) return "Player2 connecting.";
            return $"Player2 {(player.Ready ? "ready" : "offline")}. Heartbeats {player.Heartbeats}. " +
                (!Society.Installed ? "The simulation of the villagers is missing on this computer." :
                 speaker != null ? "Waiting for a reply." : $"Society Sim. {retrieval} Look at a resident and use .villagetalk @ followed by your question.");
        }

        internal bool Nearby(Resident r)
        {
            var here = api.World.Player?.Entity?.Pos;
            return !closed && here != null && api.World.Player.Entity.Alive && r.Alive && r.Pos.Dimension == here.Dimension &&
                r.Pos.SquareDistanceTo(here) <= 144;
        }

        bool Current()
        {
            if (!ReferenceEquals(api.World.GetEntityById(speaker.EntityId), speaker) || !Nearby(speaker)) return false;
            var now = speaker.Capture();
            return now != null && now.Work.SequenceEqual(facts.Work) && (now with { Work = facts.Work }) == facts;
        }

        internal void Open(Resident person) => VillagerWindow.Show(api, person, chat == null ? null : who => chat.Terms(who), chat == null || !Alone ? null : chat.OwnWords);

        // From the list of the village.
        internal void About(Resident person) => VillagerWindow.Show(api, person, null, null, true);

        internal Resident LookingAt()
        {
            if (api.World.Player.CameraMode != EnumCameraMode.FirstPerson) return null;
            var self = api.World.Player.Entity;
            BlockSelection block = null;
            EntitySelection hit = null;
            api.World.RayTraceForSelection(self.Pos.XYZ.Add(self.LocalEyePos), self.Pos.Pitch,
                self.Pos.Yaw, 12, ref block, ref hit, null, e => e != self);
            return hit?.Entity is Resident r && Nearby(r) ? r : null;
        }

        TextCommandResult Talk(string name, string question)
        {
            if (!Alone || player == null || check != null || !player.Ready || speaker != null || !Society.Installed)
                return TextCommandResult.Error(Status());
            if (string.IsNullOrWhiteSpace(question) || question.Length > 240 || question.Any(char.IsControl))
                return TextCommandResult.Error("Ask one short question of up to 240 characters.");
            Resident target;
            if (name == "@")
            {
                // Chat or a free editor mouse can clear CurrentEntitySelection.
                // Use the game's view ray and let intervening blocks and entities occlude it.
                if (LookingAt() is not Resident resident)
                    return TextCommandResult.Error("Look directly at a resident within twelve blocks.");
                target = resident;
            }
            else
            {
                var people = api.World.LoadedEntities.Values.OfType<Resident>()
                    .Where(r => Nearby(r) && r.GetName().Equals(name, StringComparison.OrdinalIgnoreCase))
                    .Take(2).ToArray();
                if (people.Length != 1)
                    return TextCommandResult.Error("Stand within twelve blocks of exactly one resident with that name. Or look at one and use .villagetalk @");
                target = people[0];
            }
            return Send(target, question, false, name == "@");
        }

        internal TextCommandResult Send(Resident target, string question, bool panel, bool byAim)
        {
            if (!Enabled || check != null || !player.Ready || Pending || !Society.Installed)
                return TextCommandResult.Error(Status());
            if (string.IsNullOrWhiteSpace(question) || question.Length > 240 || question.Any(char.IsControl))
                return TextCommandResult.Error("Ask one short question of up to 240 characters.");
            if (!Nearby(target) || target.Read("identity") == "" || !ReferenceEquals(api.World.GetEntityById(target.EntityId), target))
                return TextCommandResult.Error("This resident is unavailable.");
            facts = target.Capture();
            if (facts == null) return TextCommandResult.Error("Incomplete work history.");
            speaker = target;
            privateTurn = panel;
            chat.Begin(target, question);
            var snapshot = facts;
            int port = player.Port;
            turnQuit = CancellationTokenSource.CreateLinkedTokenSource(quit.Token);
            var token = turnQuit.Token;
            // The worker may request a proposal and a separate support check.
            // Return to the client thread before either call, even on a slow model.
            async Task<string> Generate(JsonElement messages, bool review)
            {
                var permit = new TaskCompletionSource<Task<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
                token.ThrowIfCancellationRequested();
                api.Event.EnqueueMainThreadTask(() =>
                {
                    if (!Enabled || !ReferenceEquals(snapshot, facts) || !Current())
                        permit.TrySetCanceled();
                    else permit.TrySetResult(player.Ask(messages, review));
                }, "village-spoken-reply");
                return await permit.Task.Unwrap().WaitAsync(token);
            }
            context = Task.Run(() => Society.Compile(snapshot, question, port, token, Generate), token);
            string selected = byAim ? $" (resident {speaker.EntityId})" : "";
            return TextCommandResult.Success($"Asking {speaker.GetName()}{selected} via Player2…");
        }

        // Only the client thread reads game objects and presents dialogue. Never
        // feed model output back into TriggerChatMessage or the server command parser.
        void Tick()
        {
            if (!Alone && player != null) Enable(false); // Somebody else can join now.
            if (chat == null)
            {
                Enable(false);
                chat = new VillageChat(api, this);
            }
            chat.Tick();
            if (player == null) return;
            if (check?.IsCompleted == true)
            {
                api.Logger.Notification("Village Player2 heartbeat " + (check.Result ? "ready" : "offline"));
                check = null;
            }
            long now = Environment.TickCount64;
            if (check == null && player.Due(now)) check = player.Heartbeat(now);
            if (context?.IsCompleted != true) return;
            var result = context;
            context = null;
            var resident = speaker;
            var preference = facts.Looks?.Preference;
            bool current = Current();
            speaker = null;
            facts = null;
            if (!current)
                Finish(resident, "The resident moved away or their situation changed. Ask again.", false);
            else if (!result.IsCompletedSuccessfully)
            {
                retrieval = "Conversation unavailable.";
                var problem = result.Exception?.InnerException;
                // Only these messages are written by the mod or the simulation. Others can quote what was said.
                string why = problem is System.IO.InvalidDataException ? $" {problem.Message} {problem.InnerException?.Message}" : "";
                api.Logger.Warning($"Village context failed: {problem?.GetBaseException().GetType().Name}{why}".TrimEnd());
                Finish(resident, "Society Sim or Player2 could not complete this conversation. Check .villageai.", false);
            }
            else
            {
                var packet = result.Result;
                retrieval = $"{(packet.Vectors > 0 ? "Semantic" : "Keyword")} retrieval, {packet.Evidence} records, {packet.Vectors} vectors. " +
                    $"Outcome {packet.Status}. Model calls {packet.Calls}.";
                api.Logger.Notification("Village Society Sim " + retrieval);
                if (packet.Renewed) api.Logger.Notification("Village memories were told again to match this world.");
                if (packet.Kept != null) api.Logger.Warning("The villagers' memory file could not be used. They were told their history again. The old file is kept as " + packet.Kept);
                var line = packet.Status == "fallback" ? null :
                    Player2.DisplayLine(packet.Text, key => Vintagestory.API.Config.Lang.GetIfExists(key));
                // Only this speaker's exact authored first-person taste is already
                // subjective. Keep all other attribution and the original receipt.
                if (packet.Status == "account" && preference != null && line == "My belief: " + preference)
                    line = preference;
                if (line == null)
                    Finish(resident, "Player2 could not provide a verified reply. Check .villageai.", false);
                else Finish(resident, $"{resident.GetName()}: {line}", true);
            }
        }

        void Finish(Resident target, string line, bool ok)
        {
            turnQuit?.Dispose();
            turnQuit = null;
            chat.End(target, line, ok);
            if (!privateTurn) api.ShowChatMessage(line);
        }

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            quit.Cancel();
            turnQuit?.Dispose();
            quit.Dispose();
            if (chat != null || player != null) api.Event.UnregisterGameTickListener(listener);
            chat?.Dispose();
            api.Event.LevelFinalize -= Start;
            api.Event.LeaveWorld -= Dispose;
            player?.Dispose();
            speaker = null;
            context = null;
            facts = null;
        }
    }
}
