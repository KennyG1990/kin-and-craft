using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed record Need(string Id, int Level, int Weight = 1);
    internal sealed record Effect(string NeedId, int Delta);
    internal sealed record Offer(string Verb, string Site, int Duration, int Cost, params Effect[] Effects);
    internal sealed record Step(string Actor, string Context, long Turn, string Token, string Target,
        Offer Offer, long Due, long Score);

    internal sealed partial class Society
    {
        // An execution window is scoped to one physical order. No second copy of game inventory.
        // Only the worker touches the CLI. All arguments are values captured by the game server.
        internal sealed partial class Actions : IDisposable
        {
            readonly CancellationTokenSource cancel = new();
            readonly string world, actor, context, identity, saveKey;
            readonly Need[] needs;
            Society engine;
            long turn, tick;
            Step pending;
            bool failed;

            internal Actions(string save, string identity, string order, params Need[] needs)
            {
                if (!Installed || !Guid.TryParseExact(identity, "N", out _) ||
                    string.IsNullOrWhiteSpace(save) || string.IsNullOrWhiteSpace(order))
                    throw new InvalidDataException("Missing engine, world, actor or order.");
                saveKey=save;
                world = Alias(save);
                this.identity = identity;
                actor = "npc/" + Alias(world + "/" + identity);
                context = Alias(order + "/" + Guid.NewGuid().ToString("N"));
                this.needs = needs.ToArray();
            }

            async Task Start()
            {
                var root = Path.Combine(Home, "actions", world);
                Directory.CreateDirectory(root);
                string manifest = Path.Combine(root, "behavior-v1.json");
                string settings = JsonSerializer.Serialize(new {
                    version = 1, world, provides = new[] { "actorIds", "opportunities", "actionOutcomes", "witnesses" },
                    enable = new[] { "identity", "behavior", "memory" }
                });
                if (!File.Exists(manifest))
                {
                    try
                    {
                        using var f = new FileStream(manifest, FileMode.CreateNew, FileAccess.Write);
                        f.Write(System.Text.Encoding.UTF8.GetBytes(settings));
                    }
                    catch (IOException) when (File.Exists(manifest)) { }
                }
                if (File.ReadAllText(manifest) != settings) throw new InvalidDataException("Wrong action manifest.");
                engine = new Society(manifest, Path.Combine(root, context + ".sim"), false, cancel.Token);
                var hello = await engine.Read();
                if (!hello.GetProperty("ready").GetBoolean() || hello.GetProperty("version").GetInt32() != 1 ||
                    hello.GetProperty("world").GetString() != world) throw new InvalidDataException("Wrong action world.");
                await engine.Call("bindActor", new { actorId = actor, hostKey = "resident/" + identity,
                    kind = "villager", capabilities = new[] { "witness" } });
                foreach (var need in needs)
                {
                    await engine.Call("defineNeed", new { needId = need.Id, capacity = 100, decay = 0, weight = need.Weight });
                    await engine.Call("addNeed", new { actorId = actor, needId = need.Id, level = need.Level });
                }
            }

            internal async Task<Step> Choose(params Offer[] options)
            {
                if (failed || pending != null || options.Select(o => o.Verb).Distinct().Count() != options.Length)
                    throw new InvalidOperationException("Unsettled or ambiguous decision.");
                cancel.CancelAfter(TimeSpan.FromSeconds(12));
                try
                {
                    if (engine == null) await Start();
                    turn++;
                    string Target(Offer o) => Alias(context + "/" + turn + "/" + o.Verb + "/" + o.Site);
                    foreach (var o in options)
                    {
                        // A unit means permission to attempt this specific offer, never a physical item.
                        var permit = "permit/" + o.Verb;
                        await engine.Call("defineResource", new { resourceId = permit, capacity = 1 });
                        await engine.Call("defineAction", new { actionId = o.Verb, version = 1, resourceId = permit,
                            units = 1, duration = o.Duration, effects = o.Effects.Select(e => new { needId = e.NeedId, delta = e.Delta }) });
                        await engine.Call("supplyTarget", new { targetId = Target(o), resourceId = permit, revision = 1, units = 1 });
                    }
                    var result = await engine.Call("chooseAction", new { actorId = actor, turn, tick, contextId = context,
                        opportunities = options.Select(o => new { targetId = Target(o), cost = o.Cost }) });
                    if (result.GetProperty("actorId").GetString() != actor || result.GetProperty("turn").GetInt64() != turn)
                        throw new InvalidDataException("Wrong actor or turn.");
                    var state = result.GetProperty("state").GetString();
                    if (state == "idle") return null;
                    var intent = result.GetProperty("intent");
                    var target = intent.GetProperty("targetId").GetString();
                    var match = options.Single(o => Target(o) == target && intent.GetProperty("actionId").GetString() == o.Verb);
                    var token = intent.GetProperty("intentId").GetString();
                    if (state != "pending" || intent.GetProperty("version").GetInt32() != 1 ||
                        intent.GetProperty("units").GetInt32() != 1 || string.IsNullOrWhiteSpace(token) ||
                        intent.GetProperty("dueTick").GetInt64() != tick + match.Duration)
                        throw new InvalidDataException("Invalid action intent.");
                    return pending = new Step(actor, context, turn, token, target, match, tick + match.Duration,
                        intent.GetProperty("score").GetInt64());
                }
                catch { failed = true; throw; }
                finally { cancel.CancelAfter(Timeout.Infinite); }
            }

            internal async Task<string> Settle(Step step, bool success, long elapsed)
            {
                if (failed || step == null || !ReferenceEquals(pending, step) || elapsed < 0 ||
                    (success && tick + elapsed < step.Due)) throw new InvalidOperationException("Invalid action receipt.");
                cancel.CancelAfter(TimeSpan.FromSeconds(12));
                try
                {
                    if (specialist!=null) return await ConfirmSpecialist(step,success,elapsed);
                    if (millOrder != null) return await ConfirmMillStep(step, success, elapsed);
                    tick += elapsed;
                    var result = await engine.Call("resolveAction", new { actorId = actor, intentId = step.Token, tick, success });
                    var outcome = result.GetProperty("outcome");
                    var state = result.GetProperty("state").GetString();
                    if (result.GetProperty("actorId").GetString() != actor || result.GetProperty("turn").GetInt64() != turn ||
                        outcome.GetProperty("intentId").GetString() != step.Token || outcome.GetProperty("success").GetBoolean() != success ||
                        state != (success ? "completed" : "declined")) throw new InvalidDataException("Conflicting receipt.");
                    // Keep the engine's own outcome for reconciliation. Never overwrite a dialogue slot.
                    await engine.Call("save", new { });
                    pending = null;
                    return state;
                }
                catch { failed = true; throw; }
                finally { cancel.CancelAfter(Timeout.Infinite); }
            }

            public void Dispose()
            {
                cancel.Cancel();
                engine?.Dispose();
                cancel.Dispose();
            }
        }
    }
}
