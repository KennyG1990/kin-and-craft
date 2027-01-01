using System;
using System.Collections.Generic;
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

        readonly ICoreServerAPI api;
        readonly List<EnclaveLoss> pendingLosses = new();
        readonly List<EnclaveMilestone> pendingMilestones = new();
        readonly Dictionary<long, ITreeAttribute> cachedDirectives = new();

        string saveKey;
        long tickListenerId;
        int inFlight;
        int seedCounter;
        bool disposed;

        int decisionsIssued;
        int awayOffersDeclined;
        int awayOffersAccepted;
        int placeHomeChoices;
        int milestonesRecorded;

        EnclaveHost(ICoreServerAPI api)
        {
            this.api = api;
            api.ObjectCache[ContractCacheKey] = 1;
            api.ObjectCache[DirectivesCacheKey] = cachedDirectives;
            PublishStatsToCache(lastStats);

            api.Event.RegisterEventBusListener(OnModEvent, 0.5, ModEventName);
            tickListenerId = api.Event.RegisterGameTickListener(_ => TryTick(), TickIntervalMs);

            lock (Sync)
            {
                activeHost = this;
                lastStats = new EnclaveStats(false, 0, 0, 0, 0, 0, 0, 0);
            }
        }

        internal static EnclaveHost Start(ICoreServerAPI api)
        {
            if (api == null) return null;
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
            var s = CurrentStats();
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
                lock (Sync)
                {
                    pendingLosses.Add(new EnclaveLoss(entityId, hostKey, modId, enclaveId, kind == "death"));
                    cachedDirectives.Remove(entityId);
                }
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
                            try { ApplyStepResult(stepResult, losses.Length, milestones.Length); }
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
            if (!api.ObjectCache.TryGetValue(SettlementsCacheKey, out var raw) || raw is not IDictionary<string, ITreeAttribute> dict)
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
            if (!api.ObjectCache.TryGetValue(ActorsCacheKey, out var raw) || raw is not IDictionary<long, ITreeAttribute> dict)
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

        void ApplyStepResult(Society.EnclaveStepResult res, int processedLosses, int processedMilestones)
        {
            if (disposed) return;

            lock (Sync)
            {
                if (processedLosses > 0)
                {
                    int rm = Math.Min(processedLosses, pendingLosses.Count);
                    if (rm > 0) pendingLosses.RemoveRange(0, rm);
                }
                if (processedMilestones > 0)
                {
                    int rm = Math.Min(processedMilestones, pendingMilestones.Count);
                    if (rm > 0) pendingMilestones.RemoveRange(0, rm);
                }
            }

            int issuedNow = 0;
            foreach (var d in res.Directives)
            {
                var tree = new TreeAttribute();
                tree.SetLong("entityId", d.EntityId);
                tree.SetString("enclaveId", d.EnclaveId);
                tree.SetString("modId", d.ModId);
                tree.SetString("directive", d.Directive);
                tree.SetString("siteId", d.SiteId);
                tree.SetDouble("x", d.X);
                tree.SetDouble("y", d.Y);
                tree.SetDouble("z", d.Z);
                tree.SetDouble("durationHours", d.DurationHours);
                tree.SetString("actionId", d.ActionId);
                tree.SetString("reason", d.Reason);
                tree.SetBool("awayOfferDeclined", d.AwayOfferDeclined);

                cachedDirectives[d.EntityId] = tree;
                api.Event.PushEvent(DirectiveEvent, tree);
                issuedNow++;
            }

            EnclaveStats snapshot;
            lock (Sync)
            {
                decisionsIssued += issuedNow;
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
            }
            PublishStatsToCache(snapshot);
        }

        void PublishStatsToCache(EnclaveStats s)
        {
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
                api.Event.UnregisterGameTickListener(tickListenerId);
                tickListenerId = 0;
            }
            lock (Sync)
            {
                if (ReferenceEquals(activeHost, this)) activeHost = null;
            }
        }
    }
}
