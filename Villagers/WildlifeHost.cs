using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    // Connects Aetherkin's creatures to Society Sim for natural creature life directives and ecological respawning.
    internal sealed class WildlifeHost : IDisposable
    {
        internal const string SightingEvent = "aetherkin:village-sighting";
        internal const string DirectiveEvent = "aetherkin:society-directive";
        internal const string ActorsCacheKey = "aetherkin.society.actors";
        internal const string ContractCacheKey = "aetherkin.society.contract"; // #891. Which version of this exchange is spoken here.
        internal const int Contract = 1;

        const int TickIntervalMs = 8000;
        const int ZoneTargetWild = 4;
        const int GlobalWildCap = 16;
        const double RespawnCooldownHours = 0.5;

        static readonly object Sync = new();
        static WildlifeHost activeHost;
        static WildlifeStats lastStats = new(false, 0, 0, 0, 0, 0, 0, 0, 0, 0);

        readonly ICoreServerAPI api;
        readonly List<CreatureLoss> pendingLosses = new();
        readonly Dictionary<(int X, int Z), List<(string Species, double LostHour)>> zoneLosses = new();
        readonly HashSet<long> simBornEntityIds = new();
        CreatureSpecies[] catalog = Array.Empty<CreatureSpecies>();

        string saveKey;
        long tickListenerId;
        int inFlight;
        int seedCounter;
        bool forceNextRespawn;
        bool disposed;

        int decisionsIssued;
        int respawnsCompleted;
        int deathsRecorded;
        int sightingsRecorded;

        WildlifeHost(ICoreServerAPI api)
        {
            this.api = api;
            api.Event.OnEntityDeath += OnEntityDeath;
            api.Event.OnEntityDespawn += OnEntityDespawn;
            api.Event.RegisterEventBusListener(OnSighting, 0.5, SightingEvent);
            tickListenerId = api.Event.RegisterGameTickListener(_ => TryTick(forceCooldownZero: false), TickIntervalMs);
            lock (Sync)
            {
                activeHost = this;
                lastStats = new WildlifeStats(false, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            }
        }

        internal static WildlifeHost TryStart(ICoreServerAPI api)
        {
            if (api == null || !api.ModLoader.IsModEnabled("aetherkin") || LinkedMods.Rests("aetherkin"))
            {
                lock (Sync)
                {
                    activeHost?.Dispose();
                    activeHost = null;
                    lastStats = new WildlifeStats(false, 0, 0, 0, 0, 0, 0, 0, 0, 0);
                }
                return null;
            }
            lock (Sync)
            {
                activeHost?.Dispose();
                return new WildlifeHost(api);
            }
        }

        internal static WildlifeStats CurrentStats()
        {
            lock (Sync) return lastStats;
        }

        internal static string StatusSummary()
        {
            var s = CurrentStats();
            if (!s.EngineActive) return null;
            string Word(int n, string one, string many) => n == 1 ? $"{n} {one}" : $"{n} {many}";
            return $"Society Sim ecology active ({Word(s.TrackedLiving, "tracked creature", "tracked creatures")}, " +
                   $"{Word(s.DecisionsIssued, "directive", "directives")}, " +
                   $"{Word(s.RespawnsCompleted, "ecological respawn", "ecological respawns")})";
        }

        internal static bool RequestStepNow()
        {
            WildlifeHost host;
            lock (Sync) host = activeHost;
            if (host == null || host.disposed || host.saveKey == null) return false;
            host.forceNextRespawn = true;
            host.TryTick(forceCooldownZero: true);
            return true;
        }

        internal void Begin(string saveId)
        {
            if (disposed || string.IsNullOrWhiteSpace(saveId)) return;
            saveKey = saveId;
            catalog = DiscoverSpecies();
            api.Logger.Notification("[kinandcraft] Aetherkin Society Sim wildlife ecology active ({0} species discovered).", catalog.Length);
        }

        CreatureSpecies[] DiscoverSpecies()
        {
            var list = new List<CreatureSpecies>();
            if (api.World?.EntityTypes == null) return Array.Empty<CreatureSpecies>();
            foreach (var et in api.World.EntityTypes)
            {
                if (et?.Code == null || !et.Code.Domain.Equals("aetherkin", StringComparison.OrdinalIgnoreCase)) continue;
                var sc = et.Server?.SpawnConditions;
                var cl = sc?.Climate;
                var rt = sc?.Runtime;
                var wg = sc?.Worldgen;
                float minTemp = cl?.MinTemp ?? rt?.MinTemp ?? wg?.MinTemp ?? -25f;
                float maxTemp = cl?.MaxTemp ?? rt?.MaxTemp ?? wg?.MaxTemp ?? 36f;
                float minRain = cl?.MinRain ?? rt?.MinRain ?? wg?.MinRain ?? 0f;
                float maxRain = cl?.MaxRain ?? rt?.MaxRain ?? wg?.MaxRain ?? 1f;
                int maxQty = Math.Max(1, rt?.MaxQuantity ?? 4);

                bool isJuv = false;
                bool isCoiler = false;
                string circadian = "diurnal";
                if (et.Server?.BehaviorsAsJsonObj != null)
                {
                    foreach (var b in et.Server.BehaviorsAsJsonObj)
                    {
                        if (b?["code"]?.AsString() != "aetherecology") continue;
                        isJuv = b["isJuvenile"].AsBool(false);
                        isCoiler = b["mountainCoiler"].AsBool(false);
                        circadian = b["circadian"].AsString("diurnal");
                        break;
                    }
                }

                string sp = et.Code.Path;
                bool isApex = sp is "sovereignwyrm" or "aurelung" or "prismwyvern";
                list.Add(new CreatureSpecies(
                    sp,
                    et.Habitat == EnumHabitat.Air,
                    isJuv,
                    isCoiler,
                    circadian,
                    minTemp,
                    maxTemp,
                    minRain,
                    maxRain,
                    maxQty,
                    isApex));
            }
            return list.ToArray();
        }

        void OnSighting(string eventName, ref EnumHandling handling, IAttribute data)
        {
            if (disposed || saveKey == null) return;
            lock (Sync) sightingsRecorded++;
        }

        void OnEntityDeath(Entity entity, DamageSource damageSource) => RecordLoss(entity, died: true);

        void OnEntityDespawn(Entity entity, EntityDespawnData despawn)
        {
            if (despawn == null || despawn.Reason is EnumDespawnReason.Death or EnumDespawnReason.Unload) return;
            RecordLoss(entity, died: false);
        }

        void RecordLoss(Entity entity, bool died)
        {
            if (disposed || saveKey == null || entity?.Code == null || !entity.Code.Domain.Equals("aetherkin", StringComparison.OrdinalIgnoreCase))
                return;
            var (zx, zz) = WildlifeModel.ZoneOf(entity.Pos.X, entity.Pos.Z);
            double nowHours = api.World.Calendar?.TotalHours ?? 0.0;
            lock (Sync)
            {
                simBornEntityIds.Remove(entity.EntityId);
                pendingLosses.Add(new CreatureLoss(entity.EntityId, entity.Code.Path, zx, zz, died));
                if (died)
                {
                    deathsRecorded++;
                    if (!zoneLosses.TryGetValue((zx, zz), out var list))
                        zoneLosses[(zx, zz)] = list = new();
                    list.Add((entity.Code.Path, nowHours));
                    if (list.Count > 16) list.RemoveAt(0);
                }
            }
        }

        void TryTick(bool forceCooldownZero)
        {
            if (disposed || saveKey == null || api.World?.LoadedEntities == null) return;
            if (Interlocked.CompareExchange(ref inFlight, 1, 0) != 0) return;

            try
            {
                if (catalog.Length == 0) catalog = DiscoverSpecies();

                var cachedActors = api.ObjectCache != null && api.ObjectCache.TryGetValue(ActorsCacheKey, out var rawActors)
                    ? rawActors as Dictionary<long, ITreeAttribute>
                    : null;

                var villages = Villages.Of(api)?.Founded.Where(v => v.Centre != null).Select(v => v.Centre).ToArray() ?? Array.Empty<Site>();
                var players = api.World.AllOnlinePlayers.OfType<IServerPlayer>()
                    .Where(p => p.ConnectionState == EnumClientState.Playing && p.Entity != null)
                    .ToArray();

                if (players.Length == 0 && villages.Length == 0)
                {
                    Interlocked.Exchange(ref inFlight, 0);
                    return;
                }

                var byCode = catalog.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
                var loadedAetherkin = api.World.LoadedEntities.Values
                    .Where(e => e != null && e.Alive && e.Code != null && e.Code.Domain.Equals("aetherkin", StringComparison.OrdinalIgnoreCase))
                    .ToArray();

                var snapshots = new List<CreatureSnapshot>(loadedAetherkin.Length);
                var zoneSpeciesCounts = new Dictionary<(int X, int Z), Dictionary<string, int>>();
                var zoneWildTotals = new Dictionary<(int X, int Z), int>();
                var loadedSpeciesTotals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                int totalWild = 0;

                foreach (var ent in loadedAetherkin)
                {
                    string sp = ent.Code.Path;
                    byCode.TryGetValue(sp, out var spec);
                    ITreeAttribute busRec = null;
                    cachedActors?.TryGetValue(ent.EntityId, out busRec);

                    bool bonded = busRec != null
                        ? busRec.GetBool("bonded", false)
                        : !string.IsNullOrEmpty(ent.WatchedAttributes.GetString("aetherOwnerUid", ""));
                    float trust = busRec?.GetFloat("trust", ent.WatchedAttributes.GetFloat("aetherTrust", 0f))
                        ?? ent.WatchedAttributes.GetFloat("aetherTrust", 0f);
                    float satiety = busRec?.GetFloat("satiety", ent.WatchedAttributes.GetFloat("aetherSatiety", 0.72f))
                        ?? ent.WatchedAttributes.GetFloat("aetherSatiety", 0.72f);
                    float energy = busRec?.GetFloat("energy", ent.WatchedAttributes.GetFloat("aetherEnergy", 0.85f))
                        ?? ent.WatchedAttributes.GetFloat("aetherEnergy", 0.85f);
                    float scale = busRec?.GetFloat("scale", ent.WatchedAttributes.GetFloat("aetherScale", 1.0f))
                        ?? ent.WatchedAttributes.GetFloat("aetherScale", 1.0f);
                    bool isAir = spec?.IsAir ?? ent.Properties?.Habitat == EnumHabitat.Air;
                    bool isJuv = busRec?.GetBool("juvenile", spec?.IsJuvenile ?? false) ?? (spec?.IsJuvenile ?? false);
                    bool isCoiler = spec?.IsMountainCoiler ?? false;
                    string circadian = spec?.Circadian ?? "diurnal";

                    string activeDir = ent.WatchedAttributes.GetString("aetherDirective", "");
                    double activeUntil = ent.WatchedAttributes.GetDouble("aetherDirectiveUntil", 0.0);
                    double nowHrs = api.World.Calendar?.TotalHours ?? 0.0;
                    bool hasDir = !string.IsNullOrEmpty(activeDir) && nowHrs <= activeUntil;

                    loadedSpeciesTotals[sp] = loadedSpeciesTotals.GetValueOrDefault(sp) + 1;
                    if (!bonded)
                    {
                        totalWild++;
                        var zkey = WildlifeModel.ZoneOf(ent.Pos.X, ent.Pos.Z);
                        zoneWildTotals[zkey] = zoneWildTotals.GetValueOrDefault(zkey) + 1;
                        if (!zoneSpeciesCounts.TryGetValue(zkey, out var map))
                            zoneSpeciesCounts[zkey] = map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        map[sp] = map.GetValueOrDefault(sp) + 1;
                    }

                    Site nearest = null;
                    double bestDist = double.MaxValue;
                    foreach (var vc in villages)
                    {
                        if (vc.Dimension != ent.Pos.Dimension) continue;
                        double d = Math.Sqrt(Math.Pow(ent.Pos.X - vc.X, 2) + Math.Pow(ent.Pos.Z - vc.Z, 2));
                        if (d < bestDist) { bestDist = d; nearest = vc; }
                    }

                    var peak = SamplePeak(ent.Pos.X, ent.Pos.Y, ent.Pos.Z, ent.Pos.Dimension);
                    snapshots.Add(new CreatureSnapshot(
                        ent.EntityId,
                        sp,
                        isAir,
                        isJuv,
                        isCoiler,
                        bonded,
                        trust,
                        satiety,
                        energy,
                        scale,
                        hasDir,
                        ent.Pos.X,
                        ent.Pos.Y,
                        ent.Pos.Z,
                        ent.Pos.Dimension,
                        nearest?.X,
                        nearest?.Y,
                        nearest?.Z,
                        bestDist,
                        peak.X,
                        peak.Y,
                        peak.Z,
                        circadian,
                        busRec?.GetLong("order", 0) ?? 0,
                        busRec?.GetString("orderState", "") ?? ""));
                }

                // Build active habitat zones centered on villages & loaded online players.
                var anchorCandidates = new List<(double X, double Y, double Z, int Dim)>();
                foreach (var vc in villages) anchorCandidates.Add((vc.X + 0.5, vc.Y, vc.Z + 0.5, vc.Dimension));
                foreach (var p in players) anchorCandidates.Add((p.Entity.Pos.X, p.Entity.Pos.Y, p.Entity.Pos.Z, p.Entity.Pos.Dimension));

                var zones = new List<HabitatZoneState>();
                var seenZones = new HashSet<(int X, int Z, int Dim)>();
                foreach (var anc in anchorCandidates)
                {
                    var zk = WildlifeModel.ZoneOf(anc.X, anc.Z);
                    if (!seenZones.Add((zk.X, zk.Z, anc.Dim))) continue;
                    var clim = api.World.BlockAccessor.GetClimateAt(
                        new BlockPos((int)anc.X, (int)anc.Y, (int)anc.Z, anc.Dim),
                        EnumGetClimateMode.WorldGenValues);
                    float temp = clim?.Temperature ?? 15f;
                    float rain = clim?.Rainfall ?? 0.5f;

                    IReadOnlyList<(string Species, double LostHour)> recent;
                    lock (Sync)
                    {
                        recent = zoneLosses.TryGetValue(zk, out var list)
                            ? list.ToArray()
                            : Array.Empty<(string Species, double LostHour)>();
                    }
                    zones.Add(new HabitatZoneState(
                        zk.X,
                        zk.Z,
                        anc.X,
                        anc.Y,
                        anc.Z,
                        anc.Dim,
                        temp,
                        rain,
                        zoneSpeciesCounts.GetValueOrDefault(zk) ?? new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
                        zoneWildTotals.GetValueOrDefault(zk),
                        recent));
                }

                double nowHours = api.World.Calendar?.TotalHours ?? 0.0;
                float hourOfDay = api.World.Calendar?.HourOfDay ?? 12f;
                int seed = ++seedCounter;
                double cooldown = (forceCooldownZero || forceNextRespawn) ? 0.0 : RespawnCooldownHours;
                forceNextRespawn = false;

                var respawns = WildlifeModel.PlanRespawns(
                    zones,
                    catalog,
                    loadedSpeciesTotals,
                    totalWild,
                    nowHours,
                    cooldown,
                    ZoneTargetWild,
                    GlobalWildCap,
                    maxPerStep: 1,
                    seed);

                CreatureLoss[] losses;
                HashSet<long> bornCopy;
                lock (Sync)
                {
                    losses = pendingLosses.ToArray();
                    bornCopy = new HashSet<long>(simBornEntityIds);
                }

                string worldId = saveKey;
                Task.Run(async () =>
                {
                    bool handedOff = false;
                    try
                    {
                        var stepResult = await Society.WildlifeClock.Step(
                            worldId,
                            snapshots.ToArray(),
                            losses,
                            bornCopy,
                            nowHours,
                            hourOfDay,
                            seed).ConfigureAwait(false);

                        api.Event.EnqueueMainThreadTask(() =>
                        {
                            try { ApplyStepResult(stepResult, respawns, loadedAetherkin.Length, losses.Length); }
                            finally { Interlocked.Exchange(ref inFlight, 0); }
                        }, "kinandcraft:wildlife-apply");
                        handedOff = true;
                    }
                    catch (Exception e)
                    {
                        api.Logger.Warning("[kinandcraft] Aetherkin Society Sim wildlife step paused: {0}", e.Message);
                    }
                    finally
                    {
                        if (!handedOff) Interlocked.Exchange(ref inFlight, 0);
                    }
                });
            }
            catch (Exception e)
            {
                api.Logger.Warning("[kinandcraft] Aetherkin wildlife tick error: {0}", e.Message);
                Interlocked.Exchange(ref inFlight, 0);
            }
        }

        (double X, double Y, double Z) SamplePeak(double cx, double cy, double cz, int dim)
        {
            var ba = api.World.BlockAccessor;
            int bx = (int)Math.Floor(cx), bz = (int)Math.Floor(cz);
            int bestX = bx, bestZ = bz;
            int bestY = ba.GetTerrainMapheightAt(new BlockPos(bx, 0, bz, dim));
            for (int dx = -48; dx <= 48; dx += 16)
            {
                for (int dz = -48; dz <= 48; dz += 16)
                {
                    int h = ba.GetTerrainMapheightAt(new BlockPos(bx + dx, 0, bz + dz, dim));
                    if (h > bestY) { bestY = h; bestX = bx + dx; bestZ = bz + dz; }
                }
            }
            return (bestX + 0.5, Math.Max(bestY + 1.0, cy), bestZ + 0.5);
        }

        void ApplyStepResult(Society.WildlifeStepResult stepResult, RespawnPlan[] respawns, int observedLiving, int processedLosses)
        {
            if (disposed) return;

            if (processedLosses > 0)
            {
                lock (Sync)
                {
                    int removeCount = Math.Min(processedLosses, pendingLosses.Count);
                    if (removeCount > 0) pendingLosses.RemoveRange(0, removeCount);
                }
            }

            int issuedNow = 0;
            foreach (var d in stepResult.Directives)
            {
                PushDirective(d.EntityId, d.Directive, d.X, d.Y, d.Z, d.DurationHours, d.Order);
                issuedNow++;
            }

            int spawnedNow = 0;
            int openingDirectives = 0;
            if (stepResult.EngineActive)
            {
                foreach (var plan in respawns)
                {
                    if (TrySpawnCreature(plan, out var spawned))
                    {
                        spawnedNow++;
                        lock (Sync)
                        {
                            simBornEntityIds.Add(spawned.EntityId);
                            if (zoneLosses.TryGetValue((plan.ZoneX, plan.ZoneZ), out var lossesList))
                            {
                                int idx = lossesList.FindIndex(l => l.Species.Equals(plan.SpeciesCode, StringComparison.OrdinalIgnoreCase));
                                if (idx >= 0) lossesList.RemoveAt(idx);
                            }
                        }

                        string openDirective = plan.IsMountainCoiler ? "coil_peak" : plan.IsAir ? "patrol_perimeter" : "forage";
                        PushDirective(spawned.EntityId, openDirective, spawned.Pos.X, spawned.Pos.Y, spawned.Pos.Z, 1.5, WildlifeModel.NextOrder());
                        openingDirectives++;
                    }
                }
            }

            lock (Sync)
            {
                decisionsIssued += issuedNow + openingDirectives;
                respawnsCompleted += spawnedNow;
                lastStats = new WildlifeStats(
                    stepResult.EngineActive,
                    Math.Max(observedLiving + spawnedNow, (int)stepResult.SimClosing),
                    decisionsIssued,
                    respawnsCompleted,
                    deathsRecorded,
                    sightingsRecorded,
                    stepResult.SimBirths,
                    stepResult.SimArrivals,
                    stepResult.SimDeaths,
                    stepResult.SimClosing);
            }
        }

        void PushDirective(long entityId, string directive, double x, double y, double z, double durationHours, long order)
        {
            var tree = new TreeAttribute();
            tree.SetLong("entityId", entityId);
            tree.SetString("directive", directive);
            tree.SetDouble("x", x);
            tree.SetDouble("y", y);
            tree.SetDouble("z", z);
            tree.SetDouble("durationHours", durationHours);
            tree.SetLong("order", order);
            api.Event.PushEvent(DirectiveEvent, tree);
        }

        bool TrySpawnCreature(RespawnPlan plan, out Entity spawned)
        {
            spawned = null;
            var type = api.World.GetEntityType(new AssetLocation("aetherkin", plan.SpeciesCode));
            if (type == null) return false;
            var pos = FindSafeSpawnPos(plan);
            if (pos == null) return false;

            var ent = api.World.ClassRegistry.CreateEntity(type);
            if (ent == null) return false;
            ent.Pos.SetPos(pos.X, pos.Y, pos.Z);
            ent.Pos.Dimension = plan.Dimension;
            ent.ServerPos.SetPos(ent.Pos);
            ent.ServerPos.Dimension = plan.Dimension;
            api.World.SpawnEntity(ent);
            spawned = ent;
            api.Logger.Notification("[kinandcraft] Society Sim ecological respawn: {0} ({1}) at {2:0},{3:0},{4:0}.",
                plan.SpeciesCode, plan.Reason, pos.X, pos.Y, pos.Z);
            return true;
        }

        Vec3d FindSafeSpawnPos(RespawnPlan plan)
        {
            var ba = api.World.BlockAccessor;
            var villageCentres = Villages.Of(api)?.Founded.Where(v => v.Centre != null && v.Centre.Dimension == plan.Dimension).Select(v => v.Centre).ToArray() ?? Array.Empty<Site>();
            Vec3d bestPeak = null;
            double bestPeakY = double.MinValue;

            for (int attempt = 0; attempt < 16; attempt++)
            {
                double angle = (seedCounter * 0.73 + attempt * 0.3927) % (2.0 * Math.PI);
                double radius = 30.0 + ((attempt * 7 + seedCounter * 5) % 24);
                int x = (int)Math.Round(plan.AnchorX + Math.Cos(angle) * radius);
                int z = (int)Math.Round(plan.AnchorZ + Math.Sin(angle) * radius);

                if (!plan.Holds(x + 0.5, z + 0.5)) continue;
                if (villageCentres.Any(vc => Math.Pow(x - vc.X, 2) + Math.Pow(z - vc.Z, 2) < 26.0 * 26.0))
                    continue;

                int groundY = ba.GetTerrainMapheightAt(new BlockPos(x, 0, z, plan.Dimension));
                if (groundY < 1) continue;

                var ground = ba.GetBlock(new BlockPos(x, groundY, z, plan.Dimension));
                if (ground == null || ground.Id == 0 || ground.IsLiquid()) continue;

                double sy = plan.IsAir ? groundY + 14.0 : groundY + 1.0;
                int checkY = (int)Math.Floor(sy);
                var b0 = ba.GetBlock(new BlockPos(x, checkY, z, plan.Dimension));
                var b1 = ba.GetBlock(new BlockPos(x, checkY + 1, z, plan.Dimension));
                if (b0 == null || b1 == null || b0.IsLiquid() || b1.IsLiquid()) continue;
                if (b0.SideSolid[BlockFacing.UP.Index] || b1.SideSolid[BlockFacing.UP.Index]) continue;

                var candidate = new Vec3d(x + 0.5, sy, z + 0.5);
                if (!plan.IsMountainCoiler) return candidate;
                if (sy > bestPeakY) { bestPeakY = sy; bestPeak = candidate; }
            }
            return bestPeak;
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
            api.Event.OnEntityDeath -= OnEntityDeath;
            api.Event.OnEntityDespawn -= OnEntityDespawn;
            lock (Sync)
            {
                if (ReferenceEquals(activeHost, this)) activeHost = null;
            }
        }
    }
}
