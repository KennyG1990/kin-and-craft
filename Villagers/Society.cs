using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VillageSample
{
    // The game thread captures values only. The simulation owns memory, access, ranking and messages.
    internal sealed record Witness(string Save, string Identity, string Name, string Trade, string Story,
        string Opinion, string Preference, string Activity, string[] Work, Appearance Looks = null, WorkFact[] Facts = null);
    internal sealed record WorkFact(string Duty,string Product,string Site,string Ticket,double Hour);
    internal sealed record Packet(JsonElement Messages, string Method, int Vectors, int Evidence,
        string Status, string Text, int Calls, bool Renewed = false, string Kept = null);

    internal sealed partial class Society : IDisposable
    {
        readonly Process child;
        CancellationToken token;
        int requestId;
        // #255. The simulation comes with the mod, and keeps its files beside those of the game. A trial has both in a folder of its own.
        static string Trial => Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME");
        static string files, engine;
        // The server takes its folders as somebody typed them, and the simulation starts in another one.
        internal static void Settle(string data, string mod) =>
            (files, engine) = (Path.GetFullPath(data), Path.Combine(Path.GetFullPath(mod ?? "."), "native", "engine", "SocietySim.Cli.dll"));
        static string Home => Trial ?? files;
        static string Program => Trial == null ? engine : Path.Combine(Trial, "engine", "SocietySim.Cli.exe");
        internal static bool Installed => Path.IsPathFullyQualified(Home ?? "") && File.Exists(Program);
        // On every system the one that the game itself runs on also runs the simulation. It lies three folders above its libraries.
        static string Runner
        {
            get
            {
                var root = new DirectoryInfo(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory()).Parent?.Parent?.Parent?.FullName ?? "";
                return new[] { "dotnet.exe", "dotnet" }.Select(n => Path.Combine(root, n)).FirstOrDefault(File.Exists) ?? "dotnet";
            }
        }
        static string Alias(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..24];

        Society(string manifest, string slot, bool semantic, CancellationToken cancel)
        {
            token = cancel;
            bool itself = Program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            var start = new ProcessStartInfo(itself ? Program : Runner) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = Path.GetDirectoryName(Program)
            };
            if (!itself) start.ArgumentList.Add(Program);
            start.ArgumentList.Add("connect");
            start.ArgumentList.Add(manifest);
            if (slot != null) start.ArgumentList.Add(slot);
            // Never inherit a provider choice or give the engine another game's key.
            start.Environment.Remove("PLAYER2_API_KEY");
            start.Environment.Remove("OPENROUTER_API_KEY");
            start.Environment["SOCIETYSIM_ALLOW_METERED_PLAYER2"] = semantic ? "1" : "0";
            start.Environment["SOCIETYSIM_PLAYER2_GAME_KEY"] = Player2.GameId;
            child = Process.Start(start) ?? throw new IOException("Society Sim failed to start.");
        }

        // It ends at once, without a word, when it cannot open the file it was given.
        const string Unopened = "Society Sim could not open its file.";
        async Task<JsonElement> Read(string stopped = "Society Sim stopped.")
        {
            return Answer(await child.StandardOutput.ReadLineAsync(token).ConfigureAwait(false), stopped);
        }

        // A simulation that ends while it writes leaves half a line. That is no answer either.
        internal static JsonElement Answer(string line, string stopped)
        {
            if (line == null) throw new InvalidDataException(stopped);
            try
            {
                using var doc = JsonDocument.Parse(line);
                return doc.RootElement.Clone();
            }
            catch (JsonException e) { throw new InvalidDataException(stopped, e); }
        }

        // The simulation answered and said no. A stopped or unreadable simulation is a different failure.
        const string Refused = "Society Sim refused ";
        // These three say who a villager is, what they know and what they did. What was told once cannot change.
        static bool HistoryRefused(Exception e) => e.Message is Refused + "bindActor" or Refused + "learn" or Refused + "observe";

        async Task<JsonElement> Call(string op, object data)
        {
            token.ThrowIfCancellationRequested();
            var line = JsonSerializer.Serialize(new { id = ++requestId, op, data });
            await child.StandardInput.WriteLineAsync(line.AsMemory(), token).ConfigureAwait(false);
            var result = await Read().ConfigureAwait(false);
            if (result.GetProperty("id").GetInt32() != requestId) throw new InvalidDataException("Society Sim answered another request.");
            if (!result.GetProperty("ok").GetBoolean())
                throw new InvalidDataException(Refused + op, result.TryGetProperty("error",out var error) ? new InvalidDataException(error.GetString()) : null);
            return result.GetProperty("result");
        }

        public void Dispose()
        {
            try { child.StandardInput.Close(); } // connect drains on EOF
            finally { child.Dispose(); }
        }

        // An open session can be stuck mid-request. Let it drain, then make sure it is gone. After a
        // failure its work is already void, so do not keep other residents waiting for it.
        async Task Retire(bool failed)
        {
            try
            {
                try { child.StandardInput.Close(); }
                catch (IOException) { } // already stopped
                using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(failed ? .5 : 3));
                try { await child.WaitForExitAsync(grace.Token).ConfigureAwait(false); }
                catch (OperationCanceledException)
                {
                    using var ending = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    try
                    {
                        child.Kill();
                        await child.WaitForExitAsync(ending.Token).ConfigureAwait(false);
                    }
                    // Exited as the wait ended, or Windows refused. Closed input still ends it later.
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception
                        or OperationCanceledException) { }
                }
            }
            finally { child.Dispose(); }
        }

        // #269. Why the simulation does not run on this computer, or null. A server tries it once when a world opens, because a
        // villager who cannot decide anything looks like one who does not want to.
        internal static string Trouble { get; private set; }
        internal static async Task<string> Try()
        {
            Trouble = null;
            if (!Installed) return Trouble = "Its files are missing: " + Program;
            Society host = null;
            try
            {
                Directory.CreateDirectory(Home);
                string manifest = Path.Combine(Home, "try.json");
                File.WriteAllText(manifest, JsonSerializer.Serialize(new { version = 1, world = "try", provides = new[] { "actorIds" }, enable = new[] { "identity" } }));
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                host = new Society(manifest, null, false, timeout.Token);
                var hello = await host.Read().ConfigureAwait(false);
                if (!hello.GetProperty("ready").GetBoolean() || hello.GetProperty("version").GetInt32() != 1) throw new InvalidDataException("It is another version.");
            }
            catch (Exception e) { Trouble = e is OperationCanceledException ? "It did not answer within a minute." : e.GetBaseException().Message; }
            finally { if (host != null) await host.Retire(Trouble != null).ConfigureAwait(false); }
            return Trouble;
        }

        // Between the two tries at a file that did not open. A test can end the pause itself.
        internal static Func<CancellationToken, Task> Moment = stop => Task.Delay(250, stop);

        internal static async Task<Packet> Compile(Witness w, string question, int port, CancellationToken cancel,
            Func<JsonElement, bool, Task<string>> complete)
        {
            if (!Installed || string.IsNullOrWhiteSpace(w.Save) || !Guid.TryParseExact(w.Identity, "N", out _) ||
                w.Work.Any(string.IsNullOrWhiteSpace) || (w.Facts!=null && w.Facts.Length!=w.Work.Length)) throw new InvalidDataException("Incomplete resident history.");
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            deadline.CancelAfter(TimeSpan.FromSeconds(75));
            var world = Alias(w.Save);
            var root = Path.Combine(Home, "worlds", world);
            Directory.CreateDirectory(root);
            var manifest = Path.Combine(root, "manifest.json");
            var slot = Path.Combine(root, "world.sim");
            var settings = JsonSerializer.Serialize(new {
                version = 1, world, provides = new[] { "actorIds", "witnesses" },
                enable = new[] { "identity", "memory", "retrieval" }
            });
            // Every talk tells the simulation a villager's whole history again, so memories can always start over.
            // A file that cannot be used is kept beside the new one.
            string damaged = slot + ".damaged", kept = null;
            async Task SetAside(string name)
            {
                // The simulation holds this lock while it has the file open. That of the last talk may still be closing.
                for (int left = 40; ; left--)
                    try
                    {
                        using (new FileStream(slot + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None)) File.Move(slot, name, true);
                        return;
                    }
                    // While Windows still deletes the file of the last one, it says that access is denied.
                    catch (Exception e) when (left > 0 && e is IOException or UnauthorizedAccessException) { await Task.Delay(50, deadline.Token); }
            }
            if (!File.Exists(manifest) || File.ReadAllText(manifest) != settings)
            {
                if (File.Exists(slot))
                {
                    await SetAside(damaged);
                    kept = damaged;
                }
                File.WriteAllText(manifest, settings);
            }

            // The pinned desktop provider targets port 4315. Never send a batch to a
            // stale default port if Player2 has chosen another one.
            bool semantic = port == 4315 && Environment.GetEnvironmentVariable("VILLAGE_SEMANTIC") == "1";
            async Task<Packet> Talk()
            {
                var host = new Society(manifest, slot, semantic, deadline.Token);
                bool finished = false, refused = false;
                try
                {
                    var hello = await host.Read(Unopened);
                    if (!hello.GetProperty("ready").GetBoolean() || hello.GetProperty("world").GetString() != world ||
                        hello.GetProperty("version").GetInt32() != 1) throw new InvalidDataException("World mismatch.");
                    var reply = await host.Retrieve(w, "npc/" + Alias(world + "/" + w.Identity), question, semantic, complete);
                    finished = true;
                    return reply;
                }
                catch (InvalidDataException e) when (HistoryRefused(e)) { refused = true; throw; }
                finally
                {
                    // The next attempt needs the memory file, so wait until the simulation has let go of it.
                    if (finished) host.Dispose();
                    else await host.Retire(!refused);
                }
            }
            bool unopened = false;
            try { return await Talk() with { Kept = kept }; }
            catch (InvalidDataException e) when (e.Message == Unopened && File.Exists(slot)) { unopened = true; }
            catch (InvalidDataException e) when (HistoryRefused(e) && File.Exists(slot)) { }
            if (unopened)
            {
                // Another program may have been reading the file. Damage is still there a moment later.
                await Moment(deadline.Token);
                try { return await Talk(); }
                catch (InvalidDataException e) when (e.Message == Unopened || HistoryRefused(e)) { unopened = e.Message == Unopened; }
            }
            // The file is damaged or belongs to another world. Or an older save was opened and this villager has
            // done different work since, or an update of the mod changed who they are.
            var earlier = unopened ? damaged : slot + ".earlier";
            await SetAside(earlier);
            try
            {
                var reply = await Talk();
                if (unopened) return reply with { Kept = damaged };
                try { File.Delete(earlier); }
                catch (IOException) { } // The next change replaces it.
                return reply with { Renewed = true };
            }
            catch (InvalidDataException e) when (HistoryRefused(e) || e.Message == Unopened)
            {
                File.Move(earlier, slot, true); // Starting over did not help. Nothing was wrong with the file.
                throw;
            }
        }

        async Task<Packet> Retrieve(Witness w, string actor, string question, bool semantic,
            Func<JsonElement, bool, Task<string>> complete)
        {
            const string listener = "local-player";
            await Call("registerActor", new { actorId = listener });
            await Call("bindActor", new { hostKey = "resident/" + w.Identity, actorId = actor,
                kind = "villager", roles = new[] { w.Trade }, tags = new[] { w.Preference }, capabilities = new[] { "witness" } });
            Task<JsonElement> Learn(string domain, string text, int tick = 0, string basis = "canon", string key = null) =>
                Call("learn", new { recordId = actor + "/" + (key ?? domain), domain, basis, source = actor, tick, text,
                    knownTo = new[] { actor }, discloseTo = new[] { listener } });

            await Learn("persona", $"I am {w.Name}, a {w.Trade}. {w.Story}");
            if (!string.IsNullOrWhiteSpace(w.Opinion)) await Learn("relationship", w.Opinion, basis: "belief");
            var tickets=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < w.Work.Length; i++)
            {
                var fact=w.Facts?[i];
                if (fact!=null && (string.IsNullOrEmpty(fact.Product) || string.IsNullOrEmpty(fact.Site) ||
                    string.IsNullOrWhiteSpace(fact.Duty) || !fact.Site.StartsWith(fact.Duty+"/",StringComparison.Ordinal) ||
                    string.IsNullOrWhiteSpace(fact.Ticket) || !tickets.Add(fact.Ticket) || !double.IsFinite(fact.Hour))) throw new InvalidDataException("Invalid work fact.");
                // A legacy narrative is evidence of its text only. Do not infer a site from today's role.
                await Call("observe", new { eventId=actor+"/work/"+(i+1), tick=i+1,
                    text=w.Work[i], witnesses=new[] { actor }, site=fact?.Site ?? "unknown",
                    kind="work", subject=fact?.Product ?? "unknown" });
            }
            // Commit immutable facts before adding transient state. Do not persist the
            // question, the current animation/activity, or any model-generated claim.
            await Call("save", new { });
            await Learn("world", $"My current activity is {w.Activity}.", w.Work.Length);
            // Snapshot only. A change of clothes must not rewrite a durable persona.
            if (w.Looks is { } look)
            {
                if (!string.IsNullOrEmpty(look.Hair)) await Learn("world", look.Hair, w.Work.Length, key: "hair");
                if (look.Features.Length > 0) await Learn("world", look.Features, w.Work.Length, key: "features");
                if (look.Outfit.Length > 0) await Learn("world", look.Outfit, w.Work.Length, key: "outfit");
                if (look.Preference != null) await Learn("relationship", look.Preference, w.Work.Length, "belief", "taste");
            }
            var query = new { actorId = actor, listenerId = listener, question, asOfTick = w.Work.Length,
                maxBytes = 3072, limit = 5 };
            // The spoken compiler excludes anchors from factual choices. Let the
            // engine rank persona, activity and witnessed work as eligible accounts.
            int vectors = 0;
            JsonElement prompt;
            if (semantic)
            {
                var ticket = (await Call("beginContext", new { query, provider = "player2-desktop", maxDocuments = 8 }))
                    .GetProperty("ticket").GetString();
                while (true)
                {
                    var job = await Call("contextStatus", new { ticket });
                    if (job.GetProperty("ticket").GetString() != ticket) throw new InvalidDataException("Ticket changed.");
                    if (job.GetProperty("state").GetString() == "ready")
                    {
                        vectors = job.GetProperty("packet").GetProperty("withVectors").GetInt32();
                        break;
                    }
                    await Task.Delay(50, token);
                }
                prompt = await Call("prepareReply", new { contextTicket = ticket, presentation = "spoken" });
            }
            else prompt = await Call("prepareReply", new { query, presentation = "spoken" });

            string turn = prompt.GetProperty("turn").GetString();
            var messages = prompt.GetProperty("messages");
            int calls = 0;
            async Task<string> Generate(JsonElement input, bool review)
            {
                token.ThrowIfCancellationRequested();
                calls++;
                return await complete(input, review).WaitAsync(token) ?? throw new IOException("Player2 unavailable.");
            }
            var response = prompt.GetProperty("needsModel").GetBoolean()
                ? await Generate(messages, review: false) : "{\"choice\":0,\"line\":\"I don't know.\"}";
            var result = await Call("resolveReply", new { turn, response });
            if (result.GetProperty("status").GetString() == "needs-review")
            {
                string review = await Generate(result.GetProperty("reviewMessages"), review: true);
                result = await Call("confirmReply", new { turn, response = review });
            }
            string status = result.GetProperty("status").GetString();
            if (result.GetProperty("turn").GetString() != turn || status is not ("account" or "unknown" or "fallback"))
                throw new InvalidDataException("Unverified dialogue.");
            return new Packet(messages, prompt.GetProperty("method").GetString(), vectors,
                prompt.GetProperty("options").GetArrayLength(), status, result.GetProperty("text").GetString(), calls);
        }
    }
}
