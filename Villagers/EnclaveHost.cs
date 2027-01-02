using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace VillageSample
{
    // Zero-DLL host linking sibling Moshine mods' anchored settlements/enclaves and external residents to Society Sim.
    internal sealed class EnclaveHost : IDisposable
    {
        internal const string ContractCacheKey = "enclave.society.contract";
        internal const string SettlementsCacheKey = "enclave.society.settlements";
        internal const string ActorsCacheKey = "enclave.society.actors";
        internal const string DirectivesCacheKey = "enclave.society.directives";
        internal const string StatsCacheKey = "enclave.society.stats";
        internal const string DirectiveEvent = "enclave:society-directive";
        internal const string ModEventName = "enclave:society-event";

        const int TickIntervalMs = 5000;

        static readonly object Sync = new();
        static EnclaveHost activeHost;
        static EnclaveStats lastStats = new(false, 0, 0, 0, 0, 0, 0, 0);
        static Dictionary<string, EnclaveStats> lastStatsByMod = new(StringComparer.OrdinalIgnoreCase);

        readonly ICoreServerAPI api;
        readonly List<EnclaveLoss> pendingLosses = new();
        readonly List<EnclaveMilestone> pendingMilestones = new();
        readonly Dictionary<long, ITreeAttribute> cachedDirectives = new();
        readonly Dictionary<string, (int Decisions, int Declined, int Accepted, int HomeChoices, int Milestones)> modTotals = new(StringComparer.OrdinalIgnoreCase);

        string saveKey;
        long tickListenerId;
        int inFlight;
        int seedCounter;
        long directiveSequence;
        bool capabilityWarned;
        bool disposed;

        int decisionsIssued;
        int awayOffersDeclined;
        int awayOffersAccepted;
        int placeHomeChoices;
        int milestonesRecorded;

        EnclaveHost(ICoreServerAPI api)
        {
            this.api = api;
            var empty = new EnclaveStats(false, 0, 0, 0, 0, 0, 0, 0);
            lock (Sync)
            {
                activeHost = this;
                lastStats = empty;
                lastStatsByMod = new Dictionary<string, EnclaveStats>(StringComparer.OrdinalIgnoreCase);
            }

            if (api.ObjectCache != null)
            {
                api.ObjectCache[ContractCacheKey] = 1;
                PublishDirectivesToCache();
                PublishStatsToCache(empty);
            }

            api.Event.RegisterEventBusListener(OnModEvent, 0.5, ModEventName);
            tickListenerId = api.Event.RegisterGameTickListener(_ => TryTick(), TickIntervalMs);
        }

        internal static EnclaveHost Start(ICoreServerAPI api)
        {
            if (api?.Event == null) return null;
            lock (Sync)
            {
                activeHost?.Dispose();
                return new EnclaveHost(api);
            }
        }

        internal static EnclaveStats CurrentStats()
        {
            lock (Sync) return lastStats;
        }

        internal static string StatusSummaryFor(string modId)
        {
            if (string.IsNullOrWhiteSpace(modId)) return null;
            EnclaveStats s;
            lock (Sync)
            {
                if (!lastStatsByMod.TryGetValue(modId, out s)) return null;
            }
            if (!s.EngineActive) return null;
            string Word(int n, string one, string many) => n == 1 ? $"{n} {one}" : $"{n} {many}";
            return $"Society Sim enclaves active ({Word(s.ActiveEnclaves, "enclave", "enclaves")}, " +
                   $"{Word(s.TrackedResidents, "resident", "residents")}, " +
                   $"{Word(s.DecisionsIssued, "directive", "directives")}, " +
                   $"{Word(s.AwayOffersDeclined, "away departure refused", "away departures refused")})";
        }

        internal void Begin(string saveId)
        {
            if (disposed || string.IsNullOrWhiteSpace(saveId)) return;
            saveKey = saveId;
            api.Logger.Notification("[kinandcraft] Linked Enclave Society Sim host ready (contract v1, homeAttachment enabled).");
        }

        void OnModEvent(string eventName, ref EnumHandling handling, IAttribute data)
        {
            if (disposed || data is not ITreeAttribute tree) return;
            string modId = tree.GetString("modId", "");
            if (!IsEligibleMod(modId)) return;

            string kind = tree.GetString("kind", "");
            if (kind is "death" or "depart")
            {
                long entityId = tree.GetLong("entityId", 0);
                string hostKey = tree.GetString("hostKey", "");
                string enclaveId = tree.GetString("enclaveId", "");
                if (string.IsNullOrWhiteSpace(hostKey)) return;
                bool removedDirective;
                lock (Sync)
                {
                    if (pendingLosses.Count >= 64) pendingLosses.RemoveAt(0);
                    pendingLosses.Add(new EnclaveLoss(entityId, hostKey, modId, enclaveId, kind == "death"));
                    removedDirective = cachedDirectives.Remove(entityId);
                }
                if (removedDirective) PublishDirectivesToCache();
            }
            else if (kind == "milestone")
            {
                string eventId = tree.GetString("eventId", "");
                string enclaveId = tree.GetString("enclaveId", "");
                string hostKey = tree.GetString("hostKey", "");
                string text = tree.GetString("text", "");
                if (string.IsNullOrWhiteSpace(eventId) || string.IsNullOrWhiteSpace(text)) return;
                lock (Sync)
                {
                    if (pendingMilestones.Count >= 32) pendingMilestones.RemoveAt(0);
                    pendingMilestones.Add(new EnclaveMilestone(eventId, modId, enclaveId, hostKey, text));
                }
            }
            else if (kind == "step_now")
            {
                TryTick();
            }
        }

        bool IsEligibleMod(string modId) =>
            !string.IsNullOrWhiteSpace(modId) &&
            LinkedMods.Ours(api, modId) &&
            !LinkedMods.Rests(modId);

        void TryTick()
        {
            if (disposed || saveKey == null || api.ObjectCache == null) return;
            if (Interlocked.CompareExchange(ref inFlight, 1, 0) != 0) return;

            try
            {
                var settlements = ReadSettlements();
                var actors = ReadActors();

                EnclaveLoss[] losses;
                EnclaveMilestone[] milestones;
                lock (Sync)
                {
                    losses = pendingLosses.ToArray();
                    milestones = pendingMilestones.ToArray();
                }

                if (settlements.Length == 0 && actors.Length == 0 && losses.Length == 0 && milestones.Length == 0)
                {
                    EnclaveStats cleared;
                    lock (Sync)
                    {
                        cachedDirectives.Clear();
                        lastStatsByMod = new Dictionary<string, EnclaveStats>(StringComparer.OrdinalIgnoreCase);
                        cleared = lastStats = new EnclaveStats(false, 0, 0, decisionsIssued, awayOffersDeclined, awayOffersAccepted, placeHomeChoices, milestonesRecorded);
                    }
                    PublishDirectivesToCache();
                    PublishStatsToCache(cleared);
                    Interlocked.Exchange(ref inFlight, 0);
                    return;
                }

                double nowHours = api.World.Calendar?.TotalHours ?? 0.0;
                float hourOfDay = api.World.Calendar?.HourOfDay ?? 12f;
                int seed = ++seedCounter;
                string worldId = saveKey;

                Task.Run(async () =>
                {
                    bool handedOff = false;
                    try
                    {
                        var stepResult = await Society.EnclaveClock.Step(
                            worldId,
                            settlements,
                            actors,
                            losses,
                            milestones,
                            nowHours,
                            hourOfDay,
                            seed).ConfigureAwait(false);

                        api.Event.EnqueueMainThreadTask(() =>
                        {
                            try { ApplyStepResult(stepResult, settlements, actors, milestones, losses.Length, nowHours); }
                            finally { Interlocked.Exchange(ref inFlight, 0); }
                        }, "kinandcraft:enclave-apply");
                        handedOff = true;
                    }
                    catch (Exception e)
                    {
                        api.Logger.Warning("[kinandcraft] Linked Enclave Society Sim step paused: {0}", e.Message);
                    }
                    finally
                    {
                        if (!handedOff) Interlocked.Exchange(ref inFlight, 0);
                    }
                });
            }
            catch (Exception e)
            {
                api.Logger.Warning("[kinandcraft] Linked Enclave host tick error: {0}", e.Message);
                Interlocked.Exchange(ref inFlight, 0);
            }
        }

        EnclaveSettlementSnapshot[] ReadSettlements()
        {
            if (api.ObjectCache == null || !api.ObjectCache.TryGetValue(SettlementsCacheKey, out var raw) || raw is not IDictionary<string, ITreeAttribute> dict)
                return Array.Empty<EnclaveSettlementSnapshot>();

            var list = new List<EnclaveSettlementSnapshot>(dict.Count);
            foreach (var kv in dict)
            {
                var t = kv.Value;
                if (t == null) continue;
                string modId = t.GetString("modId", "");
                if (!IsEligibleMod(modId)) continue;
                string enclaveId = t.GetString("enclaveId", kv.Key);
                if (string.IsNullOrWhiteSpace(enclaveId)) continue;

                var sites = new List<EnclaveSiteSnapshot>();
                if (t.GetTreeAttribute("sites") is ITreeAttribute sitesTree)
                {
                    foreach (var skv in sitesTree)
                    {
                        if (skv.Value is not ITreeAttribute st) continue;
                        string siteId = st.GetString("siteId", skv.Key);
                        string kind = st.GetString("kind", siteId);
                        sites.Add(new EnclaveSiteSnapshot(
                            siteId,
                            kind,
                            st.GetDouble("x", t.GetDouble("x", 0)),
                            st.GetDouble("y", t.GetDouble("y", 0)),
                            st.GetDouble("z", t.GetDouble("z", 0)),
                            st.GetInt("ticksFromHome", 1),
                            st.GetInt("scoreHint", 60)));
                    }
                }

                list.Add(new EnclaveSettlementSnapshot(
                    enclaveId,
                    modId,
                    t.GetString("name", enclaveId),
                    t.GetDouble("x", 0),
                    t.GetDouble("y", 0),
                    t.GetDouble("z", 0),
                    t.GetInt("dimension", 0),
                    t.GetInt("radius", 64),
                    t.GetInt("stage", 1),
                    t.GetInt("devTier", 0),
                    sites.ToArray()));
            }
            return list.ToArray();
        }

        EnclaveActorSnapshot[] ReadActors()
        {
            if (api.ObjectCache == null || !api.ObjectCache.TryGetValue(ActorsCacheKey, out var raw) || raw is not IDictionary<long, ITreeAttribute> dict)
                return Array.Empty<EnclaveActorSnapshot>();

            var list = new List<EnclaveActorSnapshot>(dict.Count);
            foreach (var kv in dict)
            {
                var t = kv.Value;
                if (t == null) continue;
                string modId = t.GetString("modId", "");
                if (!IsEligibleMod(modId)) continue;
                string hostKey = t.GetString("hostKey", "");
                string enclaveId = t.GetString("enclaveId", "");
                if (string.IsNullOrWhiteSpace(hostKey) || string.IsNullOrWhiteSpace(enclaveId)) continue;

                list.Add(new EnclaveActorSnapshot(
                    t.GetLong("entityId", kv.Key),
                    hostKey,
                    modId,
                    enclaveId,
                    t.GetString("name", "Resident"),
                    t.GetString("role", "grovekeeper"),
                    t.GetInt("homeAttachmentStrength", 88),
                    t.GetInt("comfortRadius", 2),
                    t.GetInt("awayPenalty", 170),
                    t.GetInt("returnBonus", 110),
                    t.GetInt("offerPenalty", 220),
                    t.GetFloat("satiety", 0.85f),
                    t.GetFloat("energy", 0.85f),
                    t.GetFloat("morale", 0.85f),
                    t.GetDouble("x", 0),
                    t.GetDouble("y", 0),
                    t.GetDouble("z", 0),
                    t.GetInt("dimension", 0),
                    t.GetBool("hasDirective", false),
                    t.GetString("activeDirective", "")));
            }
            return list.ToArray();
        }

        void ApplyStepResult(
            Society.EnclaveStepResult res,
            EnclaveSettlementSnapshot[] settlements,
            EnclaveActorSnapshot[] actors,
            EnclaveMilestone[] milestones,
            int processedLosses,
            double stepHours)
        {
            if (disposed) return;

            if (!res.EngineActive)
            {
                if (!capabilityWarned && !string.IsNullOrEmpty(res.UnavailableReason))
                {
                    capabilityWarned = true;
                    api.Logger.Warning("[kinandcraft] Linked Enclave host inactive: {0}", res.UnavailableReason);
                }
                EnclaveStats inactive;
                lock (Sync)
                {
                    pendingLosses.Clear();
                    pendingMilestones.Clear();
                    cachedDirectives.Clear();
                    lastStatsByMod = new Dictionary<string, EnclaveStats>(StringComparer.OrdinalIgnoreCase);
                    inactive = lastStats = new EnclaveStats(false, 0, 0, decisionsIssued, awayOffersDeclined, awayOffersAccepted, placeHomeChoices, milestonesRecorded);
                }
                PublishDirectivesToCache();
                PublishStatsToCache(inactive);
                return;
            }
            capabilityWarned = false;

            var handledMilestones = res.HandledMilestoneIds is { Length: > 0 }
                ? new HashSet<string>(res.HandledMilestoneIds, StringComparer.Ordinal)
                : null;
            var recordedMilestones = res.RecordedMilestoneIds is { Length: > 0 }
                ? new HashSet<string>(res.RecordedMilestoneIds, StringComparer.Ordinal)
                : null;

            var modMilestonesDelta = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (recordedMilestones != null && milestones != null)
            {
                foreach (var m in milestones)
                {
                    if (!string.IsNullOrWhiteSpace(m.ModId) && recordedMilestones.Contains(m.EventId))
                    {
                        modMilestonesDelta[m.ModId] = modMilestonesDelta.GetValueOrDefault(m.ModId) + 1;
                    }
                }
            }

            double nowHours = Math.Max(stepHours, api.World.Calendar?.TotalHours ?? stepHours);
            var toPush = new List<TreeAttribute>(res.Directives.Length);
            var modIssued = new Dictionary<string, (int Decisions, int Declined, int Accepted, int HomeChoices)>(StringComparer.OrdinalIgnoreCase);

            lock (Sync)
            {
                if (processedLosses > 0)
                {
                    int rm = Math.Min(processedLosses, pendingLosses.Count);
                    if (rm > 0) pendingLosses.RemoveRange(0, rm);
                }
                if (handledMilestones != null)
                {
                    pendingMilestones.RemoveAll(m => handledMilestones.Contains(m.EventId));
                }

                // Prune expired cached directives before recording new ones.
                foreach (var expiredKey in cachedDirectives
                    .Where(kv => kv.Value == null || kv.Value.GetDouble("expiresAtHours", 0.0) <= nowHours)
                    .Select(kv => kv.Key)
                    .ToArray())
                {
                    cachedDirectives.Remove(expiredKey);
                }

                foreach (var d in res.Directives)
                {
                    long seq = ++directiveSequence;
                    double duration = Math.Clamp(d.DurationHours, 0.2, 4.0);
                    double expiresAt = stepHours + duration;
                    var tree = new TreeAttribute();
                    tree.SetLong("sequence", seq);
                    tree.SetLong("entityId", d.EntityId);
                    tree.SetString("enclaveId", d.EnclaveId);
                    tree.SetString("modId", d.ModId);
                    tree.SetString("directive", d.Directive);
                    tree.SetString("siteId", d.SiteId);
                    tree.SetDouble("x", d.X);
                    tree.SetDouble("y", d.Y);
                    tree.SetDouble("z", d.Z);
                    tree.SetDouble("durationHours", duration);
                    tree.SetDouble("issuedAtHours", stepHours);
                    tree.SetDouble("expiresAtHours", expiresAt);
                    tree.SetString("actionId", d.ActionId);
                    tree.SetString("reason", d.Reason);
                    tree.SetBool("awayOfferDeclined", d.AwayOfferDeclined);

                    cachedDirectives[d.EntityId] = tree;
                    toPush.Add(tree);

                    if (!string.IsNullOrWhiteSpace(d.ModId))
                    {
                        modIssued.TryGetValue(d.ModId, out var cur);
                        bool choseOuter = d.Directive == "outer_errand";
                        bool homeChoice = d.AwayOfferDeclined || d.Directive == "return_home";
                        modIssued[d.ModId] = (
                            cur.Decisions + 1,
                            cur.Declined + (d.AwayOfferDeclined ? 1 : 0),
                            cur.Accepted + (choseOuter ? 1 : 0),
                            cur.HomeChoices + (homeChoice ? 1 : 0));
                    }
                }
            }

            PublishDirectivesToCache();
            foreach (var tree in toPush)
            {
                api.Event.PushEvent(DirectiveEvent, tree);
            }

            var enclavesByMod = (settlements ?? Array.Empty<EnclaveSettlementSnapshot>())
                .Where(s => !string.IsNullOrWhiteSpace(s.ModId))
                .GroupBy(s => s.ModId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
            var residentsByMod = (actors ?? Array.Empty<EnclaveActorSnapshot>())
                .Where(a => !string.IsNullOrWhiteSpace(a.ModId))
                .GroupBy(a => a.ModId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

            EnclaveStats snapshot;
            lock (Sync)
            {
                decisionsIssued += toPush.Count;
                awayOffersDeclined += res.AwayOffersDeclinedDelta;
                awayOffersAccepted += res.AwayOffersAcceptedDelta;
                placeHomeChoices += res.PlaceHomeChoicesDelta;
                milestonesRecorded += res.MilestonesRecordedDelta;
                snapshot = lastStats = new EnclaveStats(
                    res.EngineActive,
                    res.ActiveEnclaves,
                    res.TrackedResidents,
                    decisionsIssued,
                    awayOffersDeclined,
                    awayOffersAccepted,
                    placeHomeChoices,
                    milestonesRecorded);

                var allMods = enclavesByMod.Keys
                    .Concat(residentsByMod.Keys)
                    .Concat(modIssued.Keys)
                    .Concat(modMilestonesDelta.Keys)
                    .Concat(modTotals.Keys)
                    .Distinct(StringComparer.OrdinalIgnoreCase);
                var nextByMod = new Dictionary<string, EnclaveStats>(StringComparer.OrdinalIgnoreCase);
                foreach (string mid in allMods)
                {
                    modTotals.TryGetValue(mid, out var prev);
                    modIssued.TryGetValue(mid, out var delta);
                    int mDelta = modMilestonesDelta.GetValueOrDefault(mid);
                    var updated = (
                        Decisions: prev.Decisions + delta.Decisions,
                        Declined: prev.Declined + delta.Declined,
                        Accepted: prev.Accepted + delta.Accepted,
                        HomeChoices: prev.HomeChoices + delta.HomeChoices,
                        Milestones: prev.Milestones + mDelta);
                    modTotals[mid] = updated;
                    int modEnclaves = enclavesByMod.GetValueOrDefault(mid);
                    int modResidents = residentsByMod.GetValueOrDefault(mid);
                    if (modEnclaves > 0 || modResidents > 0 || updated.Decisions > 0 || updated.Milestones > 0)
                    {
                        nextByMod[mid] = new EnclaveStats(
                            true,
                            modEnclaves,
                            modResidents,
                            updated.Decisions,
                            updated.Declined,
                            updated.Accepted,
                            updated.HomeChoices,
                            updated.Milestones);
                    }
                }
                lastStatsByMod = nextByMod;
            }
            PublishStatsToCache(snapshot);
        }

        void PublishDirectivesToCache()
        {
            if (api.ObjectCache == null) return;
            Dictionary<long, ITreeAttribute> copy;
            lock (Sync)
            {
                copy = new Dictionary<long, ITreeAttribute>(cachedDirectives);
            }
            api.ObjectCache[DirectivesCacheKey] = new ReadOnlyDictionary<long, ITreeAttribute>(copy);
        }

        void PublishStatsToCache(EnclaveStats s)
        {
            if (api.ObjectCache == null) return;
            var tree = new TreeAttribute();
            tree.SetBool("engineActive", s.EngineActive);
            tree.SetInt("activeEnclaves", s.ActiveEnclaves);
            tree.SetInt("trackedResidents", s.TrackedResidents);
            tree.SetInt("decisionsIssued", s.DecisionsIssued);
            tree.SetInt("awayOffersDeclined", s.AwayOffersDeclined);
            tree.SetInt("awayOffersAccepted", s.AwayOffersAccepted);
            tree.SetInt("placeHomeChoices", s.PlaceHomeChoices);
            tree.SetInt("milestonesRecorded", s.MilestonesRecorded);
            api.ObjectCache[StatsCacheKey] = tree;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (tickListenerId != 0)
            {
                api.Event?.UnregisterGameTickListener(tickListenerId);
                tickListenerId = 0;
            }
            lock (Sync)
            {
                if (ReferenceEquals(activeHost, this))
                {
                    activeHost = null;
                    lastStats = new EnclaveStats(false, 0, 0, 0, 0, 0, 0, 0);
                    lastStatsByMod = new Dictionary<string, EnclaveStats>(StringComparer.OrdinalIgnoreCase);
                }
            }
            if (api.ObjectCache != null)
            {
                api.ObjectCache.Remove(ContractCacheKey);
                api.ObjectCache.Remove(DirectivesCacheKey);
                api.ObjectCache.Remove(StatsCacheKey);
            }
        }
    }
}
