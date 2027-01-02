using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    internal sealed record CreatureSpecies(
        string Code,
        bool IsAir,
        bool IsJuvenile,
        bool IsMountainCoiler,
        string Circadian,
        float MinTemp,
        float MaxTemp,
        float MinRain,
        float MaxRain,
        int MaxQuantity,
        bool IsApex);

    internal sealed record CreatureSnapshot(
        long EntityId,
        string Species,
        bool IsAir,
        bool IsJuvenile,
        bool IsMountainCoiler,
        bool IsBonded,
        float Trust,
        float Satiety,
        float Energy,
        float Scale,
        bool HasActiveDirective,
        double X,
        double Y,
        double Z,
        int Dimension,
        double? NearestVillageX,
        double? NearestVillageY,
        double? NearestVillageZ,
        double NearestVillageDist,
        double PeakX,
        double PeakY,
        double PeakZ,
        string Circadian = "diurnal",
        long Order = 0, // #891. The number of the last order that it took up, and how that went. 0 and nothing when it did not say.
        string OrderState = "");

    internal enum OrderEnd { Open, Kept, Failed }

    internal sealed record CreatureOffer(
        string ActionId,
        string ResourceId,
        string Directive,
        int Cost,
        double TargetX,
        double TargetY,
        double TargetZ,
        double DurationHours);

    internal sealed record CreatureDirective(
        long EntityId,
        string Species,
        string Directive,
        double X,
        double Y,
        double Z,
        double DurationHours,
        string Reason,
        long Order);

    internal sealed record CreatureLoss(
        long EntityId,
        string Species,
        int ZoneX,
        int ZoneZ,
        bool Died);

    internal sealed record HabitatZoneState(
        int ZoneX,
        int ZoneZ,
        double AnchorX,
        double AnchorY,
        double AnchorZ,
        int Dimension,
        float Temp,
        float Rain,
        IReadOnlyDictionary<string, int> SpeciesCounts,
        int TotalWild,
        IReadOnlyList<(string Species, double LostHour)> RecentLosses);

    internal sealed record RespawnPlan(
        string SpeciesCode,
        int ZoneX,
        int ZoneZ,
        double AnchorX,
        double AnchorY,
        double AnchorZ,
        int Dimension,
        bool IsAir,
        bool IsMountainCoiler,
        string Reason)
    {
        // #867. In the next square it would not count for this one, and another one would come every few seconds.
        internal bool Holds(double x, double z) => WildlifeModel.ZoneOf(x, z) == (ZoneX, ZoneZ);
    }

    internal sealed record WildlifeStats(
        bool EngineActive,
        int TrackedLiving,
        int DecisionsIssued,
        int RespawnsCompleted,
        int DeathsRecorded,
        int SightingsRecorded,
        long SimBirths,
        long SimArrivals,
        long SimDeaths,
        long SimClosing);

    // Pure Society Sim ecological decision & respawn planner for Aetherkin creatures (tested offline without Vintage Story).
    internal static class WildlifeModel
    {
        internal const int ZoneSize = 128;

        static readonly string[] TemperateGeneralists =
        {
            "glimmerkit",
            "chronofox",
            "galewingmanta",
            "driftray",
            "pebbleshell",
            "mossback"
        };

        internal static (int X, int Z) ZoneOf(double x, double z) =>
            ((int)Math.Floor(x / ZoneSize), (int)Math.Floor(z / ZoneSize));

        internal static string[] TagsFor(CreatureSnapshot c)
        {
            var tags = new List<string>
            {
                c.Species,
                c.IsAir ? "air" : "land",
                c.IsJuvenile ? "juvenile" : "adult"
            };
            if (c.IsMountainCoiler || (c.IsAir && c.Scale >= 2.2f)) tags.Add("coiler");
            if (c.IsAir) tags.Add("flyer");
            if (c.IsAir && !c.IsBonded) tags.Add("wild_flyer");
            if (!c.IsAir && (c.IsBonded || c.Trust >= 20f)) tags.Add("friendly");
            return tags.Distinct(StringComparer.Ordinal).ToArray();
        }

        internal static bool IsRestWindow(string circadian, float hourOfDay) => circadian switch
        {
            "diurnal" => hourOfDay < 5.5f || hourOfDay > 21.0f,
            "nocturnal" => hourOfDay > 7.5f && hourOfDay < 18.0f,
            "crepuscular" => hourOfDay > 10.5f && hourOfDay < 15.5f,
            _ => false
        };

        // #891. Numbers are never used twice, not after a restart of the server either. A creature remembers the last one that it heard.
        static long orders = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
        internal static long NextOrder() => System.Threading.Interlocked.Increment(ref orders);

        // #891. How an order went, by what the creature says itself. Its time ends a moment later than here, and its word takes a few
        // seconds, so it has one more round to say it. Without a word the clock decides.
        internal static OrderEnd Settle(CreatureSnapshot c, long order, bool timeUp, ref bool waited)
        {
            if (order == 0 || c.Order != order || string.IsNullOrEmpty(c.OrderState))
                return c.HasActiveDirective && !timeUp ? OrderEnd.Open : OrderEnd.Kept;
            switch (c.OrderState)
            {
                case "done": return OrderEnd.Kept;
                case "broken": return OrderEnd.Failed;
                case "refused": return timeUp ? OrderEnd.Failed : OrderEnd.Open; // Its owner has it. Nobody asks again before the time is over.
            }
            if (!timeUp) return OrderEnd.Open;
            if (!waited) { waited = true; return OrderEnd.Open; }
            return c.OrderState == "there" ? OrderEnd.Kept : OrderEnd.Failed;
        }

        // #891. Whether it still carries out an order. What it has taken up by itself is none. Speaks: creatures here say how their orders went.
        internal static bool Busy(CreatureSnapshot c, bool speaks) =>
            c.HasActiveDirective && (c.Order != 0 ? c.OrderState is "going" or "there" : !speaks);

        const float Fed = 0.9f; // Above this nobody is sent to eat.

        internal static CreatureOffer[] BuildOffers(CreatureSnapshot c, float hourOfDay, int seed)
        {
            var offers = new List<CreatureOffer>();
            double angle = ((Math.Abs(c.EntityId * 37 + seed) % 360) * Math.PI) / 180.0;
            bool nearVillage = c.NearestVillageX.HasValue && c.NearestVillageDist < 56.0;

            // 1. Forage: outer glade away from settlement stores
            double fx, fy, fz;
            if (nearVillage)
            {
                double dx = c.X - c.NearestVillageX.Value;
                double dz = c.Z - c.NearestVillageZ.Value;
                double len = Math.Sqrt(dx * dx + dz * dz);
                if (len < 0.5)
                {
                    dx = Math.Cos(angle);
                    dz = Math.Sin(angle);
                    len = 1.0;
                }
                fx = c.NearestVillageX.Value + (dx / len) * 32.0;
                fy = c.NearestVillageY ?? c.Y;
                fz = c.NearestVillageZ.Value + (dz / len) * 32.0;
            }
            else
            {
                fx = c.X + Math.Cos(angle) * 24.0;
                fy = c.Y;
                fz = c.Z + Math.Sin(angle) * 24.0;
            }
            int forageCost = c.Satiety < 0.45f ? 1 : 14;
            if (c.Satiety <= Fed) offers.Add(new("forage", "glade", "forage", forageCost, fx, fy, fz, 1.2));

            // 2. Roost / rest during circadian rest or fatigue
            bool resting = IsRestWindow(c.Circadian, hourOfDay);
            int roostCost = (c.Energy < 0.45f || resting) ? 1 : 18;
            offers.Add(new("roost", "shelter", "roost", roostCost, c.X, c.Y, c.Z, 1.25));

            // 3. Colossal dragons coil high mountain peaks outside villages
            if (c.IsMountainCoiler || (c.IsAir && c.Scale >= 2.2f))
            {
                double peakDist = nearVillage
                    ? Math.Sqrt(Math.Pow(c.PeakX - c.NearestVillageX.Value, 2) + Math.Pow(c.PeakZ - c.NearestVillageZ.Value, 2))
                    : 64.0;
                int coilCost = peakDist >= 26.0 ? 1 : 24;
                offers.Add(new("coil_peak", "summit", "coil_peak", coilCost, c.PeakX, c.PeakY, c.PeakZ, 2.0));
            }

            // 4. Flyers keep settlements clear and patrol high ridges
            if (c.IsAir)
            {
                if (!c.IsBonded && nearVillage && c.NearestVillageDist < 24.0)
                {
                    offers.Add(new("avoid_village", "clear_sky", "avoid_village", 0,
                        c.NearestVillageX.Value, c.NearestVillageY ?? c.Y, c.NearestVillageZ.Value, 0.8));
                }

                double px = nearVillage ? c.NearestVillageX.Value : c.X;
                double py = (nearVillage ? (c.NearestVillageY ?? c.Y) : c.Y) + 14.0;
                double pz = nearVillage ? c.NearestVillageZ.Value : c.Z;
                offers.Add(new("patrol_perimeter", "ridge", "patrol_perimeter", 5, px, py, pz, 1.5));
            }

            // 5. Friendly / bonded land companions visit village hearths around dusk or dawn
            if (!c.IsAir && (c.IsBonded || c.Trust >= 20f) && nearVillage && (hourOfDay >= 17.0f || hourOfDay <= 7.5f))
            {
                offers.Add(new("visit_village_hearth", "hearth", "visit_village_hearth", 1,
                    c.NearestVillageX.Value, c.NearestVillageY ?? c.Y, c.NearestVillageZ.Value, 1.5));
            }

            // 6. Always-available territory roam fallback
            double rx = c.X + Math.Cos(angle + 1.1) * 28.0;
            double ry = c.IsAir ? c.Y + 8.0 : c.Y;
            double rz = c.Z + Math.Sin(angle + 1.1) * 28.0;
            offers.Add(new("roam", "wilds", c.IsAir ? "patrol_perimeter" : "roam", 10, rx, ry, rz, 1.0));

            return offers.ToArray();
        }

        internal static RespawnPlan[] PlanRespawns(
            IReadOnlyList<HabitatZoneState> zones,
            IReadOnlyList<CreatureSpecies> catalog,
            IReadOnlyDictionary<string, int> loadedSpeciesTotals,
            int totalLoadedWild,
            double nowHours,
            double respawnCooldownHours,
            int zoneTargetWild,
            int globalWildCap,
            int maxPerStep,
            int seed)
        {
            if (zones == null || catalog == null || zones.Count == 0 || catalog.Count == 0 || maxPerStep <= 0)
                return Array.Empty<RespawnPlan>();
            if (totalLoadedWild >= globalWildCap)
                return Array.Empty<RespawnPlan>();

            var byCode = catalog.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
            var plannedCounts = new Dictionary<string, int>(loadedSpeciesTotals, StringComparer.OrdinalIgnoreCase);
            var plans = new List<RespawnPlan>();
            int runningTotal = totalLoadedWild;

            bool UnderCap(CreatureSpecies sp) =>
                plannedCounts.GetValueOrDefault(sp.Code) < Math.Max(1, sp.MaxQuantity);

            foreach (var zone in zones.OrderBy(z => z.TotalWild).ThenBy(z => z.ZoneX).ThenBy(z => z.ZoneZ))
            {
                if (plans.Count >= maxPerStep || runningTotal >= globalWildCap) break;
                if (zone.TotalWild >= zoneTargetWild) continue;

                // Climate-matched species for this zone; fall back to temperate generalists only if zero species match this climate (superflat/extreme test terrain).
                var climateMatched = catalog
                    .Where(sp => zone.Temp >= sp.MinTemp && zone.Temp <= sp.MaxTemp &&
                                 zone.Rain >= sp.MinRain && zone.Rain <= sp.MaxRain)
                    .ToList();
                var pool = climateMatched.Count > 0
                    ? climateMatched
                    : catalog.Where(sp => TemperateGeneralists.Contains(sp.Code, StringComparer.OrdinalIgnoreCase)).ToList();
                if (pool.Count == 0) pool = catalog.ToList();

                var eligible = pool.Where(UnderCap).ToList();
                if (eligible.Count == 0) continue;

                CreatureSpecies chosen = null;
                string reason = "habitat";

                // Priority 1: Ecological replacement of a recently lost creature in this zone once cooldown elapses.
                if (zone.RecentLosses != null)
                {
                    foreach (var loss in zone.RecentLosses)
                    {
                        if (nowHours - loss.LostHour < respawnCooldownHours) continue;
                        if (byCode.TryGetValue(loss.Species, out var match) &&
                            eligible.Any(e => e.Code.Equals(match.Code, StringComparison.OrdinalIgnoreCase)))
                        {
                            chosen = match;
                            reason = "replacement:" + loss.Species;
                            break;
                        }
                    }
                }

                // Priority 2: Rebalance climate-matched habitat toward underrepresented non-apex fauna.
                if (chosen == null)
                {
                    var ordered = eligible
                        .OrderBy(sp => zone.SpeciesCounts.GetValueOrDefault(sp.Code))
                        .ThenBy(sp => sp.IsApex ? 1 : 0)
                        .ThenBy(sp => sp.Code, StringComparer.Ordinal)
                        .ToList();
                    int bestBucketCount = Math.Min(ordered.Count, 4);
                    int pick = Math.Abs(seed + zone.ZoneX * 17 + zone.ZoneZ * 31) % bestBucketCount;
                    chosen = ordered[pick];
                    reason = "ecology";
                }

                plans.Add(new RespawnPlan(
                    chosen.Code,
                    zone.ZoneX,
                    zone.ZoneZ,
                    zone.AnchorX,
                    zone.AnchorY,
                    zone.AnchorZ,
                    zone.Dimension,
                    chosen.IsAir,
                    chosen.IsMountainCoiler,
                    reason));
                plannedCounts[chosen.Code] = plannedCounts.GetValueOrDefault(chosen.Code) + 1;
                runningTotal++;
            }

            return plans.ToArray();
        }
    }
}
