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
        internal sealed record EnclaveStepResult(
            bool EngineActive,
            EnclaveDirective[] Directives,
            int ActiveEnclaves,
            int TrackedResidents,
            int AwayOffersDeclinedDelta,
            int AwayOffersAcceptedDelta,
            int PlaceHomeChoicesDelta,
            int MilestonesRecordedDelta,
            string[] HandledMilestoneIds = null,
            string[] RecordedMilestoneIds = null,
            string UnavailableReason = null);

        // Persistent, isolated Society Sim session driving sibling Moshine mods' anchored enclaves and external residents
        // using Society Sim's domain-agnostic HomeAttachment personality (homeAttachment capability v1).
        internal sealed partial class EnclaveClock
        {
            const int MaxDecisionsPerTick = 12;

            sealed class EnclaveMap
            {
                public string World { get; set; }
                public bool Initialized { get; set; }
                public long Tick { get; set; }
                public int MapRevision { get; set; }
                public int Cycles { get; set; }
                public HashSet<string> EnclaveSites { get; set; } = new(StringComparer.Ordinal);
                public Dictionary<string, CitizenRecord> CitizensByKey { get; set; } = new(StringComparer.Ordinal);
                public HashSet<string> RecordedMilestones { get; set; } = new(StringComparer.Ordinal);
                public int TotalAwayDeclined { get; set; }
                public int TotalAwayAccepted { get; set; }
                public int TotalPlaceHomeChoices { get; set; }
            }

            sealed class CitizenRecord
            {
                public string ActorId { get; set; }
                public string HostKey { get; set; }
                public string ModId { get; set; }
                public string EnclaveId { get; set; }
                public string HomeSiteId { get; set; }
                public string Role { get; set; }
                public int BoundRevision { get; set; } = 1;
                public int CharacterRevision { get; set; } = 1;
                public int HomeRevision { get; set; } = 1;
                public int AttachmentStrength { get; set; }
                public int ComfortRadius { get; set; }
                public int AwayPenalty { get; set; }
                public int ReturnBonus { get; set; }
                public int OfferPenalty { get; set; }
                public double DirectiveUntilHour { get; set; }
                public bool LifecycleTracked { get; set; }
                public bool Active { get; set; } = true;
            }

            static readonly SemaphoreSlim Gate = new(1, 1);
            static Society engine;
            static string openSave;
            static string openRoot;
            static EnclaveMap openMap;
            static string checkedProgram;
            static DateTime checkedProgramStamp;
            static bool? checkedHomeAttachment;

            static async Task<(bool Supported, string Reason)> ProbeHomeAttachment(CancellationToken cancel)
            {
                string program = Program;
                if (string.IsNullOrWhiteSpace(program) || !File.Exists(program))
                    return (false, "Society Sim executable is not installed.");

                DateTime stamp;
                try { stamp = File.GetLastWriteTimeUtc(program); }
                catch { stamp = DateTime.MinValue; }

                if (checkedHomeAttachment.HasValue && checkedProgram == program && checkedProgramStamp == stamp)
                    return checkedHomeAttachment.Value
                        ? (true, null)
                        : (false, "Bundled Society Sim does not advertise capability homeAttachment >= 1.");

                System.Diagnostics.Process proc = null;
                try
                {
                    bool itself = program.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                    var psi = new System.Diagnostics.ProcessStartInfo(itself ? program : Runner)
                    {
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        StandardOutputEncoding = System.Text.Encoding.UTF8,
                        StandardErrorEncoding = System.Text.Encoding.UTF8,
                        WorkingDirectory = Path.GetDirectoryName(program)
                    };
                    if (!itself) psi.ArgumentList.Add(program);
                    psi.ArgumentList.Add("modules");

                    proc = System.Diagnostics.Process.Start(psi);
                    if (proc == null) return (false, "Society Sim modules probe failed to start.");

                    var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancel);
                    var stderrTask = proc.StandardError.ReadToEndAsync(cancel);
                    await Task.WhenAll(stdoutTask, stderrTask, proc.WaitForExitAsync(cancel)).ConfigureAwait(false);
                    string output = stdoutTask.Result;

                    if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(output))
                    {
                        string err = stderrTask.Result?.Trim();
                        return (false, string.IsNullOrEmpty(err)
                            ? $"Society Sim modules probe exited with code {proc.ExitCode}."
                            : $"Society Sim modules probe failed (exit {proc.ExitCode}): {err}");
                    }

                    bool supported = false;
                    using (var doc = JsonDocument.Parse(output))
                    {
                        var root = doc.RootElement;
                        if (root.TryGetProperty("capabilities", out var caps) &&
                            caps.ValueKind == JsonValueKind.Object &&
                            caps.TryGetProperty("homeAttachment", out var ha) &&
                            ha.ValueKind == JsonValueKind.Object &&
                            ha.TryGetProperty("version", out var ver) &&
                            ver.TryGetInt32(out int v) && v >= 1)
                        {
                            supported = true;
                        }
                        else if (root.TryGetProperty("modules", out var mods) && mods.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var m in mods.EnumerateArray())
                            {
                                if (m.TryGetProperty("id", out var idEl) && idEl.GetString() == "behavior" &&
                                    m.TryGetProperty("homeAttachmentVersion", out var hv) && hv.TryGetInt32(out int v2) && v2 >= 1)
                                {
                                    supported = true;
                                    break;
                                }
                            }
                        }
                    }

                    // Only cache after clean exit + valid JSON catalog parse so transient launch/lock failures retry cleanly.
                    checkedProgram = program;
                    checkedProgramStamp = stamp;
                    checkedHomeAttachment = supported;
                    return supported
                        ? (true, null)
                        : (false, "Bundled Society Sim does not advertise capability homeAttachment >= 1.");
                }
                catch (Exception e)
                {
                    if (proc != null)
                    {
                        try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); }
                        catch { }
                    }
                    return (false, $"Society Sim capability probe failed: {e.Message}");
                }
                finally
                {
                    proc?.Dispose();
                }
            }

            internal static async Task Release()
            {
                await Gate.WaitAsync().ConfigureAwait(false);
                try { await CloseCurrent(saveFirst: true).ConfigureAwait(false); }
                finally { Gate.Release(); }
            }

            internal static async Task Flush()
            {
                await Gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    if (engine != null && !engine.child.HasExited && openMap != null && openRoot != null)
                    {
                        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                        engine.token = timeout.Token;
                        await SaveState(engine, openRoot, openMap).ConfigureAwait(false);
                        engine.token = CancellationToken.None;
                    }
                }
                catch { }
                finally { Gate.Release(); }
            }

            static async Task SaveState(Society host, string root, EnclaveMap map)
            {
                await host.Call("save", new { }).ConfigureAwait(false);
                string statePath = Path.Combine(root, "state.json");
                string tmpPath = statePath + ".new";
                File.WriteAllText(tmpPath, JsonSerializer.Serialize(map));
                File.Move(tmpPath, statePath, true);
            }

            static async Task CloseCurrent(bool saveFirst = false)
            {
                if (engine != null)
                {
                    if (saveFirst && !engine.child.HasExited && openMap != null && openRoot != null)
                    {
                        try
                        {
                            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                            engine.token = timeout.Token;
                            await SaveState(engine, openRoot, openMap).ConfigureAwait(false);
                        }
                        catch { }
                    }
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
                string world = Alias(save + "/enclaves");
                string root = Path.Combine(Home, "enclaves", Alias(save));
                Directory.CreateDirectory(root);

                if (engine != null && openSave == save && openRoot == root && !engine.child.HasExited && openMap != null)
                {
                    engine.token = cancel;
                    return;
                }

                await CloseCurrent(saveFirst: false).ConfigureAwait(false);

                string manifest = Path.Combine(root, "host.json");
                string slot = Path.Combine(root, "world.sim");
                string statePath = Path.Combine(root, "state.json");
                string settings = JsonSerializer.Serialize(new
                {
                    version = 1,
                    world,
                    provides = new[] { "actorIds", "opportunities", "actionOutcomes", "witnesses" },
                    enable = new[] { "identity", "behavior", "social", "memory" },
                    requiresCapabilities = new Dictionary<string, int> { ["homeAttachment"] = 1 },
                    checkpointEncoding = "br2",
                    compaction = new
                    {
                        retainObservations = 128,
                        retainTransfers = 64,
                        retainUses = 64,
                        retainHabitatChanges = 64,
                        retainSettledOrders = 64
                    }
                });

                for (int attempt = 0; attempt < 2; attempt++)
                {
                    EnclaveMap map = null;
                    Society host = null;
                    try
                    {
                        bool resume = File.Exists(slot) && File.Exists(statePath) && File.Exists(manifest) &&
                            File.ReadAllText(manifest) == settings;
                        if (!resume)
                        {
                            if (File.Exists(slot) || File.Exists(statePath)) ArchiveDamaged(root);
                            File.WriteAllText(manifest, settings);
                            map = new EnclaveMap { World = world };
                        }
                        else
                        {
                            map = JsonSerializer.Deserialize<EnclaveMap>(File.ReadAllText(statePath)) ?? new EnclaveMap { World = world };
                            if (map.World != world) throw new InvalidDataException("Enclave world mismatch.");
                        }

                        host = new Society(manifest, slot, false, cancel);
                        var hello = await host.Read().ConfigureAwait(false);
                        if (!hello.GetProperty("ready").GetBoolean() ||
                            hello.GetProperty("version").GetInt32() != 1 ||
                            hello.GetProperty("world").GetString() != world)
                            throw new InvalidDataException("Enclave engine mismatch.");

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

            static async Task EnsureSchema(Society host, EnclaveMap map)
            {
                if (map.Initialized) return;

                await host.Call("defineNeed", new { needId = "rest", capacity = 100, weight = 3, decay = 1 }).ConfigureAwait(false);
                await host.Call("defineNeed", new { needId = "craft", capacity = 100, weight = 2, decay = 1 }).ConfigureAwait(false);
                await host.Call("defineNeed", new { needId = "vigil", capacity = 100, weight = 2, decay = 1 }).ConfigureAwait(false);

                await host.Call("defineResource", new { resourceId = "sanctuary_hearth", capacity = 64 }).ConfigureAwait(false);
                await host.Call("defineAction", new
                {
                    actionId = "sanctuary_upkeep",
                    version = 1,
                    resourceId = "sanctuary_hearth",
                    units = 1,
                    duration = 2,
                    cost = 0,
                    effects = new[]
                    {
                        new { needId = "rest", delta = 25 },
                        new { needId = "craft", delta = 20 },
                        new { needId = "vigil", delta = 20 }
                    }
                }).ConfigureAwait(false);
                await host.Call("supplyTarget", new { targetId = "world_hearth", resourceId = "sanctuary_hearth", revision = 1, units = 64 }).ConfigureAwait(false);

                await host.Call("setupAutonomy", new
                {
                    execution = "sim",
                    retention = 500,
                    sites = new[]
                    {
                        new
                        {
                            siteId = "enclave_root",
                            neighbors = Array.Empty<string>(),
                            targets = new[] { "world_hearth" }
                        }
                    }
                }).ConfigureAwait(false);

                await host.Call("defineRubric", new
                {
                    rubricId = "enclave_duty",
                    version = 1,
                    weights = new[] { new { attribute = "suitability", points = 10 } }
                }).ConfigureAwait(false);

                map.EnclaveSites.Add("enclave_root");
                map.Initialized = true;
            }

            static string HomeSiteFor(string enclaveId) => "enclave/" + Alias(enclaveId) + "/heart";

            static async Task EnsureEnclaveSite(Society host, EnclaveMap map, string enclaveId)
            {
                string homeSite = HomeSiteFor(enclaveId);
                if (map.EnclaveSites.Contains(homeSite)) return;

                await host.Call("reviseHabitat", new
                {
                    revision = ++map.MapRevision,
                    kind = "add",
                    siteId = homeSite
                }).ConfigureAwait(false);

                await host.Call("reviseHabitat", new
                {
                    revision = ++map.MapRevision,
                    kind = "connect",
                    siteId = "enclave_root",
                    other = homeSite,
                    cost = 10
                }).ConfigureAwait(false);

                map.EnclaveSites.Add(homeSite);
            }

            internal static async Task<EnclaveStepResult> Step(
                string save,
                EnclaveSettlementSnapshot[] settlements,
                EnclaveActorSnapshot[] actors,
                EnclaveLoss[] losses,
                EnclaveMilestone[] milestones,
                double nowHours,
                float hourOfDay,
                int seed)
            {
                if (!Installed || string.IsNullOrWhiteSpace(save))
                    return new EnclaveStepResult(false, Array.Empty<EnclaveDirective>(), 0, 0, 0, 0, 0, 0,
                        Array.Empty<string>(), Array.Empty<string>(), "Society Sim is not installed.");

                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await Gate.WaitAsync(timeout.Token).ConfigureAwait(false);
                try
                {
                    var probe = await ProbeHomeAttachment(timeout.Token).ConfigureAwait(false);
                    if (!probe.Supported)
                        return new EnclaveStepResult(false, Array.Empty<EnclaveDirective>(), 0, 0, 0, 0, 0, 0,
                            Array.Empty<string>(), Array.Empty<string>(), probe.Reason);

                    await EnsureSession(save, timeout.Token).ConfigureAwait(false);
                    var host = engine;
                    var map = openMap;
                    if (host == null || map == null)
                        return new EnclaveStepResult(false, Array.Empty<EnclaveDirective>(), 0, 0, 0, 0, 0, 0,
                            Array.Empty<string>(), Array.Empty<string>(), "Enclave Society Sim session failed to initialize.");

                    bool dirty = !map.Initialized;
                    await EnsureSchema(host, map).ConfigureAwait(false);

                    // 1. Register any newly discovered anchored settlements as real Society Sim sites.
                    var settlementsById = new Dictionary<string, EnclaveSettlementSnapshot>(StringComparer.Ordinal);
                    if (settlements != null)
                    {
                        foreach (var s in settlements)
                        {
                            if (string.IsNullOrWhiteSpace(s.EnclaveId)) continue;
                            settlementsById[s.EnclaveId] = s;
                            if (!map.EnclaveSites.Contains(HomeSiteFor(s.EnclaveId)))
                            {
                                await EnsureEnclaveSite(host, map, s.EnclaveId).ConfigureAwait(false);
                                dirty = true;
                            }
                        }
                    }

                    // Query live Society Sim behavior clock so reportHome/recordLifecycle ticks never drift.
                    var clockStatus = await host.Call("autonomyStatus", new { }).ConfigureAwait(false);
                    long liveTick = clockStatus.GetProperty("tick").GetInt64();
                    map.Tick = liveTick;

                    // 2. Record terminal lifecycle losses for residents that died or departed.
                    if (losses != null)
                    {
                        foreach (var loss in losses)
                        {
                            if (string.IsNullOrWhiteSpace(loss.HostKey) ||
                                !map.CitizensByKey.TryGetValue(loss.HostKey, out var rec) || !rec.Active)
                                continue;
                            string shortId = Alias(rec.ActorId);
                            if (!rec.LifecycleTracked)
                            {
                                var status = await host.Call("lifecycleStatus", new { actorId = rec.ActorId }).ConfigureAwait(false);
                                string existingState = null;
                                if (status.TryGetProperty("actors", out var actorsEl) && actorsEl.ValueKind == JsonValueKind.Array)
                                {
                                    foreach (var a in actorsEl.EnumerateArray())
                                    {
                                        if (a.TryGetProperty("actorId", out var idEl) && idEl.GetString() == rec.ActorId)
                                        {
                                            existingState = a.TryGetProperty("status", out var stEl) ? stEl.GetString() : "active";
                                            break;
                                        }
                                    }
                                }

                                if (existingState == null)
                                {
                                    await host.Call("recordLifecycle", new
                                    {
                                        eventId = $"enclave-join/{shortId}",
                                        tick = liveTick,
                                        actorId = rec.ActorId,
                                        kind = "arrive",
                                        stage = "adult",
                                        homeSite = rec.HomeSiteId,
                                        needsCare = false,
                                        canWork = true
                                    }).ConfigureAwait(false);
                                }
                                rec.LifecycleTracked = true;
                                if (existingState != null && existingState != "active")
                                {
                                    rec.Active = false;
                                    dirty = true;
                                    continue;
                                }
                            }
                            await host.Call("recordLifecycle", new
                            {
                                eventId = $"enclave-loss/{shortId}/{liveTick}",
                                tick = liveTick,
                                actorId = rec.ActorId,
                                kind = loss.Died ? "death" : "migrate",
                                reason = loss.Died ? "died" : "departed"
                            }).ConfigureAwait(false);
                            rec.Active = false;
                            dirty = true;
                        }
                    }

                    // 3. Bind newly seen residents and keep their HomeAttachment profile synced with live config.
                    if (actors != null)
                    {
                        foreach (var snap in actors)
                        {
                            if (string.IsNullOrWhiteSpace(snap.HostKey) || string.IsNullOrWhiteSpace(snap.EnclaveId))
                                continue;
                            if (!map.EnclaveSites.Contains(HomeSiteFor(snap.EnclaveId)))
                            {
                                await EnsureEnclaveSite(host, map, snap.EnclaveId).ConfigureAwait(false);
                                dirty = true;
                            }
                            string homeSite = HomeSiteFor(snap.EnclaveId);
                            int strength = Math.Clamp(snap.AttachmentStrength, 0, 100);
                            int comfort = Math.Clamp(snap.ComfortRadius, 0, 20);
                            int awayPen = Math.Clamp(snap.AwayPenalty, 0, 10000);
                            int retBonus = Math.Clamp(snap.ReturnBonus, 0, 10000);
                            int offerPen = Math.Clamp(snap.OfferPenalty, 0, 10000);

                            if (!map.CitizensByKey.TryGetValue(snap.HostKey, out var rec))
                            {
                                string actorId = "enclave/" + Alias(map.World + "/" + snap.HostKey);
                                await host.Call("bindActor", new
                                {
                                    actorId,
                                    hostKey = snap.HostKey,
                                    kind = "enclave_resident",
                                    displayName = string.IsNullOrWhiteSpace(snap.Name) ? snap.Role : snap.Name,
                                    roles = new[] { snap.Role },
                                    affiliations = new[] { snap.EnclaveId },
                                    tags = new[] { snap.Role, snap.ModId },
                                    capabilities = new[] { "witness" },
                                    expectedRevision = 0
                                }).ConfigureAwait(false);

                                await host.Call("registerActor", new { actorId }).ConfigureAwait(false);

                                int restLevel = Math.Clamp((int)Math.Round(snap.Energy * 100f), 10, 95);
                                await host.Call("addNeed", new { actorId, needId = "rest", level = restLevel }).ConfigureAwait(false);
                                await host.Call("addNeed", new { actorId, needId = "craft", level = 65 }).ConfigureAwait(false);
                                await host.Call("addNeed", new { actorId, needId = "vigil", level = 70 }).ConfigureAwait(false);

                                await host.Call("enrollActor", new { actorId, home = homeSite }).ConfigureAwait(false);

                                await host.Call("setCharacter", new
                                {
                                    actorId,
                                    revision = 1,
                                    leanings = new Dictionary<string, int> { [snap.Role] = 60 },
                                    attachment = new
                                    {
                                        strength,
                                        comfortRadius = comfort,
                                        awayPenalty = awayPen,
                                        returnBonus = retBonus,
                                        offerPenalty = offerPen
                                    }
                                }).ConfigureAwait(false);

                                await host.Call("reportHome", new
                                {
                                    actorId,
                                    revision = 1,
                                    tick = liveTick,
                                    siteId = homeSite,
                                    kinds = new[] { "sanctuary", snap.ModId }
                                }).ConfigureAwait(false);

                                await host.Call("recordLifecycle", new
                                {
                                    eventId = "enclave-join/" + Alias(actorId),
                                    tick = liveTick,
                                    actorId,
                                    kind = "arrive",
                                    stage = "adult",
                                    homeSite,
                                    needsCare = false,
                                    canWork = true
                                }).ConfigureAwait(false);

                                map.CitizensByKey[snap.HostKey] = new CitizenRecord
                                {
                                    ActorId = actorId,
                                    HostKey = snap.HostKey,
                                    ModId = snap.ModId,
                                    EnclaveId = snap.EnclaveId,
                                    HomeSiteId = homeSite,
                                    Role = snap.Role,
                                    BoundRevision = 1,
                                    CharacterRevision = 1,
                                    HomeRevision = 1,
                                    AttachmentStrength = strength,
                                    ComfortRadius = comfort,
                                    AwayPenalty = awayPen,
                                    ReturnBonus = retBonus,
                                    OfferPenalty = offerPen,
                                    LifecycleTracked = true,
                                    Active = true
                                };
                                dirty = true;
                            }
                            else if (rec.Active)
                            {
                                bool attChanged = rec.AttachmentStrength != strength ||
                                                  rec.ComfortRadius != comfort ||
                                                  rec.AwayPenalty != awayPen ||
                                                  rec.ReturnBonus != retBonus ||
                                                  rec.OfferPenalty != offerPen;
                                if (attChanged)
                                {
                                    int nextRev = rec.CharacterRevision + 1;
                                    await host.Call("setCharacter", new
                                    {
                                        actorId = rec.ActorId,
                                        revision = nextRev,
                                        leanings = new Dictionary<string, int> { [rec.Role] = 60 },
                                        attachment = new
                                        {
                                            strength,
                                            comfortRadius = comfort,
                                            awayPenalty = awayPen,
                                            returnBonus = retBonus,
                                            offerPenalty = offerPen
                                        }
                                    }).ConfigureAwait(false);
                                    rec.CharacterRevision = nextRev;
                                    rec.AttachmentStrength = strength;
                                    rec.ComfortRadius = comfort;
                                    rec.AwayPenalty = awayPen;
                                    rec.ReturnBonus = retBonus;
                                    rec.OfferPenalty = offerPen;
                                    dirty = true;
                                }
                            }
                        }
                    }

                    // 4. Advance Society Sim autonomy clock cleanly by 1 tick and catch up.
                    if (map.CitizensByKey.Values.Any(c => c.Active))
                    {
                        int nextBatch = clockStatus.GetProperty("batch").GetInt32();
                        long nextTick = liveTick + 1;
                        for (int p = 0; p < 8; p++)
                        {
                            var page = await host.Call("advanceAutonomy", new { batch = ++nextBatch, until = nextTick, budget = 128 }).ConfigureAwait(false);
                            if (page.GetProperty("caughtUp").GetBoolean()) break;
                        }
                        var postClock = await host.Call("autonomyStatus", new { }).ConfigureAwait(false);
                        liveTick = postClock.GetProperty("tick").GetInt64();
                        map.Tick = liveTick;
                        dirty = true;
                    }

                    // 5. Record witnessed enclave milestones in Society Sim personal memory.
                    int milestonesDelta = 0;
                    var handledMilestones = new List<string>();
                    var recordedMilestones = new List<string>();
                    if (milestones != null)
                    {
                        foreach (var m in milestones)
                        {
                            if (string.IsNullOrWhiteSpace(m.EventId)) continue;
                            if (map.RecordedMilestones.Contains(m.EventId))
                            {
                                handledMilestones.Add(m.EventId);
                                continue;
                            }
                            var witnesses = map.CitizensByKey.Values
                                .Where(c => c.Active && c.EnclaveId == m.EnclaveId)
                                .Select(c => c.ActorId)
                                .Take(12)
                                .ToArray();
                            if (witnesses.Length == 0) continue;
                            await host.Call("observe", new
                            {
                                eventId = m.EventId,
                                tick = liveTick,
                                text = m.Text,
                                witnesses
                            }).ConfigureAwait(false);
                            map.RecordedMilestones.Add(m.EventId);
                            handledMilestones.Add(m.EventId);
                            recordedMilestones.Add(m.EventId);
                            milestonesDelta++;
                            dirty = true;
                        }
                    }

                    // 6. Run real Society Sim HomeAttachment choosePlace evaluation for residents ready for their next shift.
                    var directives = new List<EnclaveDirective>();
                    int awayDeclinedDelta = 0;
                    int awayAcceptedDelta = 0;
                    int homeChoicesDelta = 0;

                    if (actors != null)
                    {
                        int chosenCount = 0;
                        foreach (var snap in actors)
                        {
                            if (chosenCount >= MaxDecisionsPerTick) break;
                            if (!map.CitizensByKey.TryGetValue(snap.HostKey, out var rec) || !rec.Active) continue;
                            if (snap.HasActiveDirective && nowHours < rec.DirectiveUntilHour) continue;
                            if (!settlementsById.TryGetValue(snap.EnclaveId, out var settlement)) continue;

                            double distFromTree = EnclaveModel.HorizontalDistance(snap.X, snap.Z, settlement.X, settlement.Z);
                            double tetherRadius = Math.Max(20.0, settlement.Radius);

                            // If displaced beyond their enclave tether, Society Sim HomeAttachment pulls them straight home!
                            if (distFromTree > tetherRadius * 1.15 && rec.AttachmentStrength >= 50)
                            {
                                rec.DirectiveUntilHour = nowHours + 0.6;
                                directives.Add(new EnclaveDirective(
                                    snap.EntityId,
                                    snap.EnclaveId,
                                    snap.ModId,
                                    "return_home",
                                    "heart",
                                    settlement.X,
                                    settlement.Y,
                                    settlement.Z,
                                    0.6,
                                    "return_home",
                                    "homeAnchor:return",
                                    AwayOfferDeclined: false));
                                homeChoicesDelta++;
                                map.TotalPlaceHomeChoices++;
                                chosenCount++;
                                dirty = true;
                                continue;
                            }

                            var siteList = settlement.Sites is { Length: > 0 }
                                ? settlement.Sites
                                : new[] { new EnclaveSiteSnapshot("heart", "heart", settlement.X, settlement.Y, settlement.Z, 0, 75) };

                            var options = new List<object>(siteList.Length + 1);
                            var byOptionId = new Dictionary<string, EnclaveSiteSnapshot>(StringComparer.Ordinal);
                            int bestLocalSuitability = 0;

                            foreach (var site in siteList)
                            {
                                int ticks = Math.Clamp(site.TicksFromHome, 0, 20);
                                string optId = ticks == 0 ? rec.HomeSiteId : site.SiteId;
                                if (string.IsNullOrWhiteSpace(optId) || byOptionId.ContainsKey(optId)) continue;
                                byOptionId[optId] = site;
                                int suit = EnclaveModel.SuitabilityFor(snap, site, hourOfDay, seed);
                                if (suit > bestLocalSuitability) bestLocalSuitability = suit;

                                if (ticks == 0)
                                {
                                    options.Add(new
                                    {
                                        optionId = optId,
                                        attributes = new Dictionary<string, int> { ["suitability"] = suit },
                                        ticks = 0
                                    });
                                }
                                else
                                {
                                    options.Add(new
                                    {
                                        optionId = optId,
                                        attributes = new Dictionary<string, int> { ["suitability"] = suit },
                                        ways = new[] { new { other = rec.HomeSiteId, ticks } },
                                        ticks
                                    });
                                }
                            }

                            // Include a tempting distant outer-wilds errand with strictly higher raw suitability than local work.
                            // Strongly home-attached citizens reject it inside Society Sim via HomeAttachment ("homeAnchor" reason)!
                            int outerSuitability = Math.Min(250, bestLocalSuitability + 35);
                            const string outerOptId = "outer_wilds_errand";
                            options.Add(new
                            {
                                optionId = outerOptId,
                                attributes = new Dictionary<string, int> { ["suitability"] = outerSuitability },
                                ways = new[] { new { other = rec.HomeSiteId, ticks = 6 } },
                                ticks = 6
                            });

                            var choiceRes = await host.Call("choosePlace", new
                            {
                                actorId = rec.ActorId,
                                rubricId = "enclave_duty",
                                options,
                                explain = true
                            }).ConfigureAwait(false);

                            string chosenId = choiceRes.TryGetProperty("choice", out var chEl) && chEl.ValueKind == JsonValueKind.String
                                ? chEl.GetString()
                                : null;

                            bool hasHomeAnchorReason = false;
                            if (choiceRes.TryGetProperty("reasons", out var reasonsEl) && reasonsEl.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var r in reasonsEl.EnumerateArray())
                                {
                                    if (r.TryGetProperty("kind", out var kEl) && kEl.GetString() == "homeAnchor")
                                    {
                                        hasHomeAnchorReason = true;
                                        break;
                                    }
                                }
                            }

                            bool choseOuter = chosenId == outerOptId;
                            bool awayDeclined = !choseOuter && hasHomeAnchorReason;
                            if (awayDeclined)
                            {
                                awayDeclinedDelta++;
                                map.TotalAwayDeclined++;
                                homeChoicesDelta++;
                                map.TotalPlaceHomeChoices++;
                            }
                            else if (choseOuter)
                            {
                                awayAcceptedDelta++;
                                map.TotalAwayAccepted++;
                            }

                            EnclaveSiteSnapshot pickedSite = chosenId != null && byOptionId.TryGetValue(chosenId, out var matched)
                                ? matched
                                : siteList[0];

                            string directive;
                            double targetX = pickedSite.X, targetY = pickedSite.Y, targetZ = pickedSite.Z;
                            double duration = 0.8;

                            if (choseOuter)
                            {
                                directive = "outer_errand";
                                double angle = (Math.Abs(HashCode.Combine(snap.EntityId, seed)) % 360) * Math.PI / 180.0;
                                double farR = tetherRadius * 0.9;
                                targetX = settlement.X + Math.Cos(angle) * farR;
                                targetY = settlement.Y;
                                targetZ = settlement.Z + Math.Sin(angle) * farR;
                                duration = 1.0;
                            }
                            else if (snap.Energy < 0.30f)
                            {
                                directive = "rest_sanctuary";
                                duration = 0.9;
                            }
                            else
                            {
                                directive = pickedSite.Kind.ToLowerInvariant() switch
                                {
                                    "canopy_hall" or "heart" when snap.Role.Equals("shaper", StringComparison.OrdinalIgnoreCase) => "develop_tree",
                                    "grove" when snap.Role.Equals("grovekeeper", StringComparison.OrdinalIgnoreCase) => "tend_grove",
                                    "workshop" when snap.Role.Equals("artisan", StringComparison.OrdinalIgnoreCase) => "craft_goods",
                                    "gate" or "canopy_hall" when snap.Role.Equals("sentinel", StringComparison.OrdinalIgnoreCase) => "patrol_canopy",
                                    "stables" when snap.Role.Equals("beastkeeper", StringComparison.OrdinalIgnoreCase) => "tend_beasts",
                                    "moonwell" when snap.Role.Equals("lorekeeper", StringComparison.OrdinalIgnoreCase) => "keep_lore",
                                    _ => EnclaveModel.PrimaryDirective(snap.Role)
                                };
                            }

                            string reason = awayDeclined
                                ? "homeAnchor:stayed-near-home"
                                : choseOuter
                                    ? "suitability:outer-errand"
                                    : "suitability:enclave-duty";

                            rec.DirectiveUntilHour = nowHours + duration;
                            directives.Add(new EnclaveDirective(
                                snap.EntityId,
                                snap.EnclaveId,
                                snap.ModId,
                                directive,
                                pickedSite.SiteId,
                                targetX,
                                targetY,
                                targetZ,
                                duration,
                                EnclaveModel.ActionForDirective(directive),
                                reason,
                                AwayOfferDeclined: awayDeclined));

                            chosenCount++;
                            dirty = true;
                        }
                    }

                    map.Cycles++;
                    if (dirty || map.Cycles % 3 == 0)
                        await SaveState(host, openRoot, map).ConfigureAwait(false);

                    int activeCount = map.CitizensByKey.Values.Count(c => c.Active);
                    return new EnclaveStepResult(
                        true,
                        directives.ToArray(),
                        settlementsById.Count,
                        activeCount,
                        awayDeclinedDelta,
                        awayAcceptedDelta,
                        homeChoicesDelta,
                        milestonesDelta,
                        handledMilestones.ToArray(),
                        recordedMilestones.ToArray());
                }
                catch
                {
                    await CloseCurrent(saveFirst: false).ConfigureAwait(false);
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
