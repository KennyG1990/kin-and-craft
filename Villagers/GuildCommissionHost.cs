using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace VillageSample
{
    // Server event-bus listener bridging Aetherkin sightings and Fang & Forge guild commissions (#815).
    internal sealed class GuildCommissionHost : IDisposable
    {
        static readonly object Sync = new();
        static GuildCommissionHost activeHost;

        readonly ICoreServerAPI api;
        bool disposed; readonly long ticker;

        internal GuildCommissionHost(ICoreServerAPI api)
        {
            this.api = api;
            lock (Sync)
            {
                activeHost?.Dispose();
                activeHost = this;
            }
            api.Event.RegisterEventBusListener(OnSighting, 0.5, GuildCommissions.SightingEvent);
            api.Event.SaveGameLoaded += OnSaveLoaded;
            RefreshCache(api);
            // A commission ends by itself, and other mods only read the list (#815).
            ticker = api.Event.RegisterGameTickListener(_ => RefreshCache(api), 60000);
        }

        void OnSaveLoaded() => RefreshCache(api);

        // Leave handling untouched so WildlifeHost.OnSighting also receives the sighting event.
        void OnSighting(string eventName, ref EnumHandling handling, IAttribute data)
        {
            if (disposed || data is not ITreeAttribute tree || LinkedMods.Rests("aetherkin")) return;
            string species = tree.GetString("species", "")?.Trim();
            if (string.IsNullOrEmpty(species)) return;

            var sighting = new CreatureSighting(
                species,
                tree.GetString("entityCode", "") ?? "",
                tree.GetBool("juvenile", false),
                tree.GetFloat("scale", 1f),
                tree.GetString("sizeTier", "") ?? "",
                tree.GetString("diet", "") ?? "",
                tree.GetString("activity", "") ?? "",
                tree.GetDouble("distance", 0),
                tree.GetDouble("x", 0),
                tree.GetDouble("y", 0),
                tree.GetDouble("z", 0),
                tree.GetInt("dimension", 0),
                tree.GetString("witnessName", "") ?? "",
                tree.GetDouble("hour", 0));

            var villages = Villages.Of(api);
            if (villages == null) return;

            Resident witness = null;
            Membership target = null;

            if (!string.IsNullOrWhiteSpace(sighting.WitnessName))
            {
                witness = api.World.LoadedEntities.Values.OfType<Resident>()
                    .Where(r => r.Alive && r.Pos.Dimension == sighting.Dimension &&
                                string.Equals(r.GetName(), sighting.WitnessName.Trim(), StringComparison.OrdinalIgnoreCase) &&
                                Math.Max(Math.Abs(r.Pos.X - sighting.X), Math.Abs(r.Pos.Z - sighting.Z)) <= 128.0)
                    .OrderBy(r => Math.Max(Math.Abs(r.Pos.X - sighting.X), Math.Abs(r.Pos.Z - sighting.Z)))
                    .FirstOrDefault();
                if (witness != null)
                {
                    var owned = villages.Of(witness);
                    if (owned?.Centre != null) target = owned;
                }
            }

            target ??= villages.Founded
                .Where(v => v.Centre.Dimension == sighting.Dimension &&
                            Math.Max(Math.Abs(v.Centre.X + 0.5 - sighting.X), Math.Abs(v.Centre.Z + 0.5 - sighting.Z)) <= 160.0)
                .OrderBy(v => Math.Max(Math.Abs(v.Centre.X + 0.5 - sighting.X), Math.Abs(v.Centre.Z + 0.5 - sighting.Z)))
                .FirstOrDefault();

            if (target == null) return;
            target.ObserveSighting(sighting, witness);
            RefreshCache(api);
        }

        internal static void RefreshCache(ICoreServerAPI api)
        {
            if (api?.ObjectCache == null) return;
            if (LinkedMods.Rests("fangforge"))
            {
                api.ObjectCache[GuildCommissions.CommissionsCacheKey] = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                return;
            }
            var villages = Villages.Of(api);
            if (villages == null)
            {
                api.ObjectCache[GuildCommissions.CommissionsCacheKey] = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                return;
            }
            double now = api.World.Calendar?.TotalHours ?? 0.0;
            var allActive = new List<GuildCommission>();
            foreach (var v in villages.Founded)
                allActive.AddRange(v.ActiveGuildCommissions(now));
            api.ObjectCache[GuildCommissions.CommissionsCacheKey] = GuildCommissions.AggregateBoosts(allActive);
        }

        internal static string StatusSummary(ICoreServerAPI api)
        {
            var villages = Villages.Of(api);
            if (villages == null) return null;
            double now = api.World.Calendar?.TotalHours ?? 0.0;
            int activeCommissions = 0;
            int recentSightings = 0;
            foreach (var v in villages.Founded)
            {
                activeCommissions += v.ActiveGuildCommissions(now).Length;
                recentSightings += v.RecentSightingCount(now);
            }
            return GuildCommissions.StatusSummary(activeCommissions, recentSightings);
        }

        public void Dispose()
        {
            disposed = true;
            api.Event.SaveGameLoaded -= OnSaveLoaded;
            api.Event.UnregisterGameTickListener(ticker);
            lock (Sync)
            {
                if (ReferenceEquals(activeHost, this)) activeHost = null;
            }
        }
    }

    internal sealed partial class Membership
    {
        string GuildLedgerKey(Register v) => Kept("guild-chronicle-" + v.Id);

        internal VillageLedgerEntry[] GuildLedger(Register v)
        {
            if (v == null) return Array.Empty<VillageLedgerEntry>();
            bool bad = false;
            return Receipt<VillageLedgerEntry[]>(GuildLedgerKey(v), ref bad) ?? Array.Empty<VillageLedgerEntry>();
        }

        internal GuildCommission[] ActiveGuildCommissions(double now) =>
            Read() is { } v ? GuildCommissions.ActiveCommissions(GuildLedger(v), now) : Array.Empty<GuildCommission>();

        internal int RecentSightingCount(double now) =>
            Read() is { } v
                ? GuildLedger(v).Count(e =>
                    e != null &&
                    string.Equals(e.Kind, GuildCommissions.SightingKind, StringComparison.Ordinal) &&
                    e.Hour <= now &&
                    now - e.Hour <= GuildCommissions.CommissionExpiryHours)
                : 0;

        internal bool ObserveSighting(CreatureSighting raw, Resident witness = null)
        {
            var v = Read();
            if (v == null || raw == null || string.IsNullOrWhiteSpace(raw.Species)) return false;
            double now = Hour;
            double when = raw.Hour > 0 && double.IsFinite(raw.Hour) ? Math.Min(raw.Hour, now) : now;
            var sighting = raw with { Hour = when };
            string witnessId = witness?.Read("identity") ?? "";
            string witnessName = Label(!string.IsNullOrWhiteSpace(sighting.WitnessName) ? sighting.WitnessName : witness?.GetName());
            string speciesKey = sighting.Species.Trim().ToLowerInvariant();
            bool apex = GuildCommissions.IsApex(sighting);

            var current = GuildLedger(v);
            string stamp = when.ToString("0.###", CultureInfo.InvariantCulture);
            var sightingEntry = new VillageLedgerEntry(
                $"sight-{speciesKey}-{stamp}",
                when,
                GuildCommissions.SightingKind,
                GuildCommissions.FormatSightingDetail(sighting),
                witnessId,
                witnessName,
                sighting.Species.Trim(),
                apex,
                when + GuildCommissions.CommissionExpiryHours);

            var (updated, added) = GuildCommissions.AppendEntry(current, sightingEntry);
            if (!added) return false;

            bool postedCommission = false;
            if (apex && !LinkedMods.Rests("fangforge"))
            {
                var commissionEntry = new VillageLedgerEntry(
                    $"comm-{speciesKey}-{stamp}",
                    when,
                    GuildCommissions.CommissionKind,
                    GuildCommissions.FormatCommissionDetail(sighting),
                    "",
                    "",
                    sighting.Species.Trim(),
                    true,
                    when + GuildCommissions.CommissionExpiryHours,
                    GuildCommissions.CommissionGearBoosts(sighting));
                (updated, postedCommission) = GuildCommissions.AppendEntry(updated, commissionEntry);
            }

            save.StoreData(GuildLedgerKey(v), JsonSerializer.SerializeToUtf8Bytes(updated));
            if (api.World.PlayerByUid(v.Owner) is { } owner)
                Say(owner, GuildCommissions.FormatWitnessReaction(v.Name, sighting, postedCommission));
            return true;
        }

        internal int TargetKeep(Register v, string code, int baseKeep)
        {
            bool aetherActive = !LinkedMods.Rests("aetherkin");
            bool fangActive = !LinkedMods.Rests("fangforge");

            IReadOnlyDictionary<string, int> aetherDemand = null;
            if (aetherActive && api.ObjectCache != null && api.ObjectCache.TryGetValue(GuildCommissions.DemandCacheKey, out var rawDemand))
            {
                if (rawDemand is IReadOnlyDictionary<string, int> ro) aetherDemand = ro;
                else if (rawDemand is IDictionary<string, int> dict) aetherDemand = new Dictionary<string, int>(dict, StringComparer.OrdinalIgnoreCase);
            }

            IReadOnlyDictionary<string, int> commissionBoosts = fangActive
                ? GuildCommissions.AggregateBoosts(GuildCommissions.ActiveCommissions(GuildLedger(v), Hour))
                : null;

            return GuildCommissions.EffectiveKeep(code, baseKeep, aetherDemand, commissionBoosts, aetherActive, fangActive);
        }
    }
}
