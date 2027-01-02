using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed partial class Society
    {
        internal sealed record WildlifeStepResult(
            bool EngineActive,
            CreatureDirective[] Directives,
            long SimBirths,
            long SimArrivals,
            long SimDeaths,
            long SimClosing);

        // Persistent, isolated Society Sim session dedicated to Aetherkin creature lifecycle and need-driven autonomous behavior.
        internal sealed partial class WildlifeClock
        {
            const int MaxDecisionsPerTick = 8;

            sealed class WildlifeMap
            {
                public string World { get; set; }
                public bool Initialized { get; set; }
                public long Tick { get; set; }
                public long Clock { get; set; } // #891. Where the simulation of what they do stands. It only moves when somebody chooses or finishes something.
                public int Cycles { get; set; }
                public Dictionary<long, CreatureRecord> Actors { get; set; } = new();
                public Dictionary<string, TargetSupply> Targets { get; set; } = new();
                public long SimBirths { get; set; }
                public long SimArrivals { get; set; }
                public long SimDeaths { get; set; }
                public long SimClosing { get; set; }
            }

            sealed class CreatureRecord
            {
                public string ActorId { get; set; }
                public string Species { get; set; }
                public long BoundRevision { get; set; } = 1;
                public long Turn { get; set; }
                public string[] LastTags { get; set; } = Array.Empty<string>();
                public string PendingIntentId { get; set; }
                public string PendingTargetId { get; set; }
                public string PendingActionId { get; set; }
                public long PendingDueTick { get; set; }
                public double DirectiveUntilHour { get; set; }
                public long PendingOrder { get; set; }
                public bool Waited { get; set; }
                public long Reports { get; set; } // So often their hunger and rest were taken from what they say.
                public bool Active { get; set; } = true;
            }

            sealed class TargetSupply
            {
                public string ResourceId { get; set; }
                public long Revision { get; set; }
                public int Units { get; set; }
            }

            static readonly SemaphoreSlim Gate = new(1, 1);
            static Society engine;
            static string openSave;
            static string openRoot;
            static WildlifeMap openMap;

            internal static async Task Release()
            {
                await Gate.WaitAsync().ConfigureAwait(false);
                try { await CloseCurrent().ConfigureAwait(false); }
                finally { Gate.Release(); }
            }

            static async Task CloseCurrent()
            {
                if (engine != null)
                {
                    engine.token = CancellationToken.None;
                    try { await engine.Retire(false).ConfigureAwait(false); }
                    catch { }
                    engine = null;
                }
                openSave = null;
                openRoot = null;
                openMap = null;
            }

            static void ArchiveDamaged(string root)
            {
                string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
                foreach (string name in new[] { "world.sim", "state.json", "host.json" })
                {
                    string path = Path.Combine(root, name);
                    if (!File.Exists(path)) continue;
                    try { File.Move(path, path + ".damaged-" + stamp, true); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }

            static async Task EnsureSession(string save, CancellationToken cancel)
            {
                string world = Alias(save + "/wildlife");
                string root = Path.Combine(Home, "wildlife", Alias(save));
                Directory.CreateDirectory(root);

                if (engine != null && openSave == save && openRoot == root && !engine.child.HasExited && openMap != null)
                {
                    engine.token = cancel;
                    return;
                }

                await CloseCurrent().ConfigureAwait(false);

                string manifest = Path.Combine(root, "host.json");
                string slot = Path.Combine(root, "world.sim");
                string statePath = Path.Combine(root, "state.json");
                string settings = JsonSerializer.Serialize(new
                {
                    version = 1,
                    world,
                    provides = new[] { "actorIds", "opportunities", "actionOutcomes" },
                    enable = new[] { "identity", "behavior" },
                    checkpointEncoding = "br2",
                    compaction = new
                    {
                        retainObservations = 64,
                        retainTransfers = 64,
                        retainUses = 64,
                        retainHabitatChanges = 64,
                        retainSettledOrders = 64
                    }
                });

                for (int attempt = 0; attempt < 2; attempt++)
                {
                    WildlifeMap map = null;
                    Society host = null;
                    try
                    {
                        bool resume = File.Exists(slot) && File.Exists(statePath) && File.Exists(manifest) &&
                            File.ReadAllText(manifest) == settings;
                        if (!resume)
                        {
                            if (File.Exists(slot) || File.Exists(statePath)) ArchiveDamaged(root);
                            File.WriteAllText(manifest, settings);
                            map = new WildlifeMap { World = world };
                        }
                        else
                        {
                            map = JsonSerializer.Deserialize<WildlifeMap>(File.ReadAllText(statePath)) ?? new WildlifeMap { World = world };
                            if (map.World != world) throw new InvalidDataException("Wildlife world mismatch.");
                        }

                        host = new Society(manifest, slot, false, cancel);
                        var hello = await host.Read().ConfigureAwait(false);
                        if (!hello.GetProperty("ready").GetBoolean() ||
                            hello.GetProperty("version").GetInt32() != 1 ||
                            hello.GetProperty("world").GetString() != world)
                            throw new InvalidDataException("Wildlife engine mismatch.");

                        engine = host;
                        openSave = save;
                        openRoot = root;
                        openMap = map;
                        return;
                    }
                    catch when (attempt == 0)
                    {
                        if (host != null)
                        {
                            try { await host.Retire(true).ConfigureAwait(false); }
                            catch { }
                        }
                        ArchiveDamaged(root);
                    }
                }
            }

            static async Task EnsureSchema(Society host, WildlifeMap map)
            {
                if (map.Initialized) return;
                await host.Call("defineNeed", new { needId = "satiety", capacity = 100, weight = 3, decay = 2 }).ConfigureAwait(false);
                await host.Call("defineNeed", new { needId = "rest", capacity = 100, weight = 2, decay = 1 }).ConfigureAwait(false);
                await host.Call("defineNeed", new { needId = "territory", capacity = 100, weight = 1, decay = 2 }).ConfigureAwait(false);

                foreach (string res in new[] { "glade", "shelter", "summit", "ridge", "hearth", "clear_sky", "wilds" })
                    await host.Call("defineResource", new { resourceId = res, capacity = 1 }).ConfigureAwait(false);

                Task Define(string actionId, string resourceId, string requiredTag, params (string NeedId, int Delta)[] effects) =>
                    host.Call("defineAction", new
                    {
                        actionId,
                        version = 1,
                        resourceId,
                        requiredTag,
                        units = 1,
                        duration = 2,
                        effects = effects.Select(e => new { needId = e.NeedId, delta = e.Delta }).ToArray()
                    });

                await Define("forage", "glade", null, ("satiety", 45)).ConfigureAwait(false);
                await Define("roost", "shelter", null, ("rest", 50)).ConfigureAwait(false);
                await Define("coil_peak", "summit", "coiler", ("territory", 45)).ConfigureAwait(false);
                await Define("patrol_perimeter", "ridge", "flyer", ("territory", 40)).ConfigureAwait(false);
                await Define("avoid_village", "clear_sky", "wild_flyer", ("territory", 55)).ConfigureAwait(false);
                await Define("visit_village_hearth", "hearth", "friendly", ("territory", 35), ("rest", 15)).ConfigureAwait(false);
                await Define("roam", "wilds", null, ("territory", 30)).ConfigureAwait(false);

                map.Initialized = true;
            }

            static string RequiredTagForAction(string actionId) => actionId switch
            {
                "coil_peak" => "coiler",
                "patrol_perimeter" => "flyer",
                "avoid_village" => "wild_flyer",
                "visit_village_hearth" => "friendly",
                _ => null
            };
            static string SafeHomeSite(double x, double z)
            {
                var (zx, zz) = WildlifeModel.ZoneOf(x, z);
                return $"zone_{(zx >= 0 ? $"p{zx}" : $"m{-zx}")}_{(zz >= 0 ? $"p{zz}" : $"m{-zz}")}";
            }

            // #891. How hungry and how tired it is, it knows best. A need can only be set at the moment where the simulation stands, and
            // would go on from there, so a turn without any choice brings it to now first.
            static async Task TakeReport(Society host, WildlifeMap map, CreatureRecord rec, CreatureSnapshot snap)
            {
                if (map.Clock != map.Tick)
                {
                    await host.Call("chooseAction", new { actorId = rec.ActorId, turn = ++rec.Turn, tick = map.Tick, contextId = "wildlife", opportunities = Array.Empty<object>() }).ConfigureAwait(false);
                    map.Clock = map.Tick;
                }
                rec.Reports++;
                foreach (var (needId, share) in new[] { ("satiety", snap.Satiety), ("rest", snap.Energy) })
                    await host.Call("reconcileNeedLevel", new
                    {
                        world = map.World,
                        actorId = rec.ActorId,
                        needId,
                        level = Math.Clamp((int)Math.Round(share * 100f), 0, 100),
                        revision = rec.Reports,
                        tick = map.Tick,
                        source = "aetherkin",
                        reason = "What the creature says itself.",
                        wake = false
                    }).ConfigureAwait(false);
            }

            internal static async Task<WildlifeStepResult> Step(
                string save,
                CreatureSnapshot[] snapshots,
                CreatureLoss[] losses,
                ISet<long> simBornIds,
                double nowHours,
                float hourOfDay,
                int seed)
            {
                if (!Installed || string.IsNullOrWhiteSpace(save))
                    return new WildlifeStepResult(false, Array.Empty<CreatureDirective>(), 0, 0, 0, 0);

                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await Gate.WaitAsync(timeout.Token).ConfigureAwait(false);
                try
                {
                    await EnsureSession(save, timeout.Token).ConfigureAwait(false);
                    var host = engine;
                    var map = openMap;
                    if (host == null || map == null)
                        return new WildlifeStepResult(false, Array.Empty<CreatureDirective>(), 0, 0, 0, 0);

                    bool dirty = !map.Initialized;
                    await EnsureSchema(host, map).ConfigureAwait(false);

                    // Advance shared wildlife tick strictly monotonically.
                    long minDue = map.Actors.Values
                        .Where(a => a.PendingIntentId != null)
                        .Select(a => a.PendingDueTick)
                        .DefaultIfEmpty(0)
                        .Max();
                    map.Tick = Math.Max(map.Tick + 4, minDue);

                    // 1. Settle any pending intent BEFORE recording terminal lifecycle death/departure (Lifecycle.cs invariant).
                    if (losses != null)
                    {
                        foreach (var loss in losses)
                        {
                            if (!map.Actors.TryGetValue(loss.EntityId, out var rec) || !rec.Active) continue;
                            if (rec.PendingIntentId != null)
                            {
                                await host.Call("resolveAction", new
                                {
                                    actorId = rec.ActorId,
                                    intentId = rec.PendingIntentId,
                                    tick = map.Tick,
                                    success = false
                                }).ConfigureAwait(false);
                                map.Clock = map.Tick;
                                rec.PendingIntentId = null;
                                rec.PendingTargetId = null;
                                rec.PendingActionId = null;
                            }
                            string shortId = Alias(rec.ActorId);
                            await host.Call("recordLifecycle", new
                            {
                                eventId = $"loss/{shortId}/{map.Tick}/{rec.Turn}",
                                tick = map.Tick,
                                actorId = rec.ActorId,
                                kind = loss.Died ? "death" : "migrate",
                                reason = loss.Died ? "died" : "departed"
                            }).ConfigureAwait(false);
                            rec.Active = false;
                            dirty = true;
                        }
                    }

                    var byEntity = new Dictionary<long, CreatureSnapshot>();
                    if (snapshots != null)
                        foreach (var snap in snapshots)
                            byEntity[snap.EntityId] = snap;

                    // 2. Settle completed creature directives BEFORE bindActor tag updates so losing a tag (e.g., bonding a wild flyer mid-avoid_village) never makes resolveAction fail!
                    var invalidated = new HashSet<long>();
                    foreach (var kv in map.Actors)
                    {
                        var rec = kv.Value;
                        if (!rec.Active || rec.PendingIntentId == null) continue;
                        if (!byEntity.TryGetValue(kv.Key, out var snap)) continue;
                        string reqTag = RequiredTagForAction(rec.PendingActionId);
                        bool tagLost = reqTag != null && !WildlifeModel.TagsFor(snap).Contains(reqTag, StringComparer.Ordinal);
                        bool waited = rec.Waited;
                        var end = WildlifeModel.Settle(snap, rec.PendingOrder, nowHours >= rec.DirectiveUntilHour, ref waited);
                        if (!tagLost && end == OrderEnd.Open) { rec.Waited = waited; continue; }

                        long settleTick = Math.Max(map.Tick, rec.PendingDueTick);
                        map.Tick = settleTick;
                        bool completed = !tagLost && end == OrderEnd.Kept;
                        if (tagLost) invalidated.Add(kv.Key);
                        await host.Call("resolveAction", new
                        {
                            actorId = rec.ActorId,
                            intentId = rec.PendingIntentId,
                            tick = settleTick,
                            success = completed
                        }).ConfigureAwait(false);
                        map.Clock = settleTick;

                        if (completed && rec.PendingTargetId != null && map.Targets.TryGetValue(rec.PendingTargetId, out var ts))
                            ts.Units = Math.Max(0, ts.Units - 1);

                        rec.PendingIntentId = null;
                        rec.PendingTargetId = null;
                        rec.PendingActionId = null;
                        dirty = true;
                    }

                    // 3. Bind new living creatures and update tags if growth/bonding changed.
                    if (snapshots != null)
                    {
                        foreach (var snap in snapshots)
                        {
                            string[] tags = WildlifeModel.TagsFor(snap);
                            if (!map.Actors.TryGetValue(snap.EntityId, out var rec))
                            {
                                string actorId = "creature/" + Alias(map.World + "/" + snap.EntityId);
                                await host.Call("bindActor", new
                                {
                                    actorId,
                                    hostKey = $"aetherkin/{snap.Species}/{snap.EntityId}",
                                    kind = "creature",
                                    tags,
                                    capabilities = Array.Empty<string>(),
                                    expectedRevision = 0
                                }).ConfigureAwait(false);

                                int sat = Math.Clamp((int)Math.Round(snap.Satiety * 100f), 5, 85);
                                int eng = Math.Clamp((int)Math.Round(snap.Energy * 100f), 5, 85);
                                await host.Call("addNeed", new { actorId, needId = "satiety", level = sat }).ConfigureAwait(false);
                                await host.Call("addNeed", new { actorId, needId = "rest", level = eng }).ConfigureAwait(false);
                                await host.Call("addNeed", new { actorId, needId = "territory", level = 40 }).ConfigureAwait(false);

                                bool bornBySim = simBornIds != null && simBornIds.Contains(snap.EntityId);
                                await host.Call("recordLifecycle", new
                                {
                                    eventId = "join/" + Alias(actorId),
                                    tick = map.Tick,
                                    actorId,
                                    kind = bornBySim ? "birth" : "arrive",
                                    stage = snap.IsJuvenile ? "juvenile" : "adult",
                                    homeSite = SafeHomeSite(snap.X, snap.Z),
                                    needsCare = false,
                                    canWork = false
                                }).ConfigureAwait(false);

                                map.Actors[snap.EntityId] = new CreatureRecord
                                {
                                    ActorId = actorId,
                                    Species = snap.Species,
                                    BoundRevision = 1,
                                    LastTags = tags,
                                    Active = true
                                };
                                dirty = true;
                            }
                            else if (rec.Active && !rec.LastTags.SequenceEqual(tags, StringComparer.Ordinal))
                            {
                                await host.Call("bindActor", new
                                {
                                    actorId = rec.ActorId,
                                    hostKey = $"aetherkin/{snap.Species}/{snap.EntityId}",
                                    kind = "creature",
                                    tags,
                                    capabilities = Array.Empty<string>(),
                                    expectedRevision = rec.BoundRevision
                                }).ConfigureAwait(false);
                                rec.BoundRevision++;
                                rec.LastTags = tags;
                                dirty = true;
                            }
                        }
                    }

                    // 4. Choose next Society Sim life directive for creatures currently idle / without active directive.
                    var directives = new List<CreatureDirective>();
                    if (snapshots != null)
                    {
                        int chosenCount = 0;
                        bool speaks = snapshots.Any(s => s.Order != 0);
                        foreach (var snap in snapshots)
                        {
                            if (chosenCount >= MaxDecisionsPerTick) break;
                            if (!map.Actors.TryGetValue(snap.EntityId, out var rec) || !rec.Active) continue;
                            if (rec.PendingIntentId != null || (WildlifeModel.Busy(snap, speaks) && !invalidated.Contains(snap.EntityId))) continue;

                            var offers = WildlifeModel.BuildOffers(snap, hourOfDay, seed);
                            if (offers.Length == 0) continue;

                            string shortActor = Alias(rec.ActorId);
                            var targetToOffer = new Dictionary<string, CreatureOffer>(offers.Length, StringComparer.Ordinal);
                            var opportunities = new List<object>(offers.Length);
                            foreach (var offer in offers)
                            {
                                string targetId = shortActor + "/" + offer.ResourceId;
                                targetToOffer[targetId] = offer;
                                if (!map.Targets.TryGetValue(targetId, out var ts))
                                {
                                    ts = new TargetSupply { ResourceId = offer.ResourceId, Revision = 0, Units = 0 };
                                    map.Targets[targetId] = ts;
                                }
                                if (ts.Units == 0)
                                {
                                    await host.Call("supplyTarget", new
                                    {
                                        targetId,
                                        resourceId = offer.ResourceId,
                                        revision = ++ts.Revision,
                                        units = 1
                                    }).ConfigureAwait(false);
                                    ts.Units = 1;
                                }
                                opportunities.Add(new { targetId, cost = offer.Cost });
                            }

                            await TakeReport(host, map, rec, snap).ConfigureAwait(false);
                            var result = await host.Call("chooseAction", new
                            {
                                actorId = rec.ActorId,
                                turn = ++rec.Turn,
                                tick = map.Tick,
                                contextId = "wildlife",
                                opportunities
                            }).ConfigureAwait(false);
                            map.Clock = map.Tick;

                            if (result.GetProperty("state").GetString() == "pending")
                            {
                                var intent = result.GetProperty("intent");
                                string intentId = intent.GetProperty("intentId").GetString();
                                string chosenTarget = intent.GetProperty("targetId").GetString();
                                string chosenAction = intent.GetProperty("actionId").GetString();
                                long dueTick = intent.GetProperty("dueTick").GetInt64();
                                var matched = targetToOffer[chosenTarget];

                                rec.PendingIntentId = intentId;
                                rec.PendingTargetId = chosenTarget;
                                rec.PendingActionId = chosenAction;
                                rec.PendingDueTick = dueTick;
                                rec.DirectiveUntilHour = nowHours + matched.DurationHours;
                                rec.PendingOrder = WildlifeModel.NextOrder();
                                rec.Waited = false;

                                directives.Add(new CreatureDirective(
                                    snap.EntityId,
                                    snap.Species,
                                    matched.Directive,
                                    matched.TargetX,
                                    matched.TargetY,
                                    matched.TargetZ,
                                    matched.DurationHours,
                                    chosenAction,
                                    rec.PendingOrder));
                                chosenCount++;
                                dirty = true;
                            }
                        }
                    }

                    // 5. Read live demographic ledger from Society Sim.
                    var life = await host.Call("lifecycleStatus", new
                    {
                        periodStart = 0L,
                        periodEnd = map.Tick
                    }).ConfigureAwait(false);
                    var demo = life.GetProperty("demographics");
                    map.SimBirths = demo.GetProperty("births").GetInt64();
                    map.SimArrivals = demo.GetProperty("arrivals").GetInt64();
                    map.SimDeaths = demo.GetProperty("deaths").GetInt64();
                    map.SimClosing = demo.GetProperty("closing").GetInt64();

                    map.Cycles++;
                    if (dirty || map.Cycles % 4 == 0)
                    {
                        await host.Call("save", new { }).ConfigureAwait(false);
                        string statePath = Path.Combine(openRoot, "state.json");
                        string tmpPath = statePath + ".new";
                        File.WriteAllText(tmpPath, JsonSerializer.Serialize(map));
                        File.Move(tmpPath, statePath, true);
                    }

                    return new WildlifeStepResult(true, directives.ToArray(), map.SimBirths, map.SimArrivals, map.SimDeaths, map.SimClosing);
                }
                catch
                {
                    await CloseCurrent().ConfigureAwait(false);
                    throw;
                }
                finally
                {
                    if (engine != null) engine.token = CancellationToken.None;
                    Gate.Release();
                }
            }
        }
    }
}
