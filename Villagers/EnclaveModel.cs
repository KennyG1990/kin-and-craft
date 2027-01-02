using System;
using System.Collections.Generic;

namespace VillageSample
{
    internal sealed record EnclaveSiteSnapshot(
        string SiteId,
        string Kind,
        double X,
        double Y,
        double Z,
        int TicksFromHome,
        int ScoreHint);

    internal sealed record EnclaveSettlementSnapshot(
        string EnclaveId,
        string ModId,
        string Name,
        double X,
        double Y,
        double Z,
        int Dimension,
        int Radius,
        int Stage,
        int DevTier,
        EnclaveSiteSnapshot[] Sites);

    internal sealed record EnclaveActorSnapshot(
        long EntityId,
        string HostKey,
        string ModId,
        string EnclaveId,
        string Name,
        string Role,
        int AttachmentStrength,
        int ComfortRadius,
        int AwayPenalty,
        int ReturnBonus,
        int OfferPenalty,
        float Satiety,
        float Energy,
        float Morale,
        double X,
        double Y,
        double Z,
        int Dimension,
        bool HasActiveDirective,
        string ActiveDirective);

    internal sealed record EnclaveLoss(
        long EntityId,
        string HostKey,
        string ModId,
        string EnclaveId,
        bool Died);

    internal sealed record EnclaveMilestone(
        string EventId,
        string ModId,
        string EnclaveId,
        string HostKey,
        string Text);

    internal sealed record EnclaveDirective(
        long EntityId,
        string EnclaveId,
        string ModId,
        string Directive,
        string SiteId,
        double X,
        double Y,
        double Z,
        double DurationHours,
        string ActionId,
        string Reason,
        bool AwayOfferDeclined);

    internal sealed record EnclaveStats(
        bool EngineActive,
        int ActiveEnclaves,
        int TrackedResidents,
        int DecisionsIssued,
        int AwayOffersDeclined,
        int AwayOffersAccepted,
        int PlaceHomeChoices,
        int MilestonesRecorded);

    // Pure role/work planner mapping generic linked-enclave roles to Society Sim rubrics and directives.
    internal static class EnclaveModel
    {
        internal static string PreferredSiteKind(string role) => (role ?? "").ToLowerInvariant() switch
        {
            "shaper" or "architect" or "builder" => "canopy_hall",
            "grovekeeper" or "tender" or "gardener" => "grove",
            "artisan" or "starweaver" or "bowyer" => "workshop",
            "sentinel" or "warden" or "guard" => "gate",
            "beastkeeper" or "outrider" or "herder" => "stables",
            "lorekeeper" or "cantor" or "scholar" => "moonwell",
            _ => "heart"
        };

        internal static string PrimaryDirective(string role) => (role ?? "").ToLowerInvariant() switch
        {
            "shaper" or "architect" or "builder" => "develop_tree",
            "grovekeeper" or "tender" or "gardener" => "tend_grove",
            "artisan" or "starweaver" or "bowyer" => "craft_goods",
            "sentinel" or "warden" or "guard" => "patrol_canopy",
            "beastkeeper" or "outrider" or "herder" => "tend_beasts",
            "lorekeeper" or "cantor" or "scholar" => "keep_lore",
            _ => "tend_grove"
        };

        internal static string ActionForDirective(string directive) => directive switch
        {
            "develop_tree" => "shape_home",
            "tend_grove" => "tend_grove",
            "craft_goods" => "craft_goods",
            "patrol_canopy" => "guard_home",
            "tend_beasts" => "tend_beasts",
            "keep_lore" => "keep_lore",
            "return_home" => "return_home",
            "rest_sanctuary" => "rest_sanctuary",
            "outer_errand" => "outer_errand",
            _ => "tend_grove"
        };

        internal static int SuitabilityFor(EnclaveActorSnapshot actor, EnclaveSiteSnapshot site, float hourOfDay, int seed)
        {
            bool night = hourOfDay >= 20f || hourOfDay < 5.5f;
            string preferred = PreferredSiteKind(actor.Role);
            int score = Math.Clamp(site.ScoreHint, 10, 120);

            if (site.Kind.Equals(preferred, StringComparison.OrdinalIgnoreCase))
                score += 32;
            else if (site.Kind.Equals("heart", StringComparison.OrdinalIgnoreCase))
                score += 18;
            else if (site.Kind.Equals("moonwell", StringComparison.OrdinalIgnoreCase) && night)
                score += 22;

            // Tired citizens lean strongly toward home sanctuary heart / canopy hall.
            if (actor.Energy < 0.35f && (site.Kind.Equals("heart", StringComparison.OrdinalIgnoreCase) || site.Kind.Equals("canopy_hall", StringComparison.OrdinalIgnoreCase)))
                score += 36;

            // Sentinels favor gate & canopy overlooks especially during night vigils.
            if (actor.Role.Equals("sentinel", StringComparison.OrdinalIgnoreCase) && night &&
                (site.Kind.Equals("gate", StringComparison.OrdinalIgnoreCase) || site.Kind.Equals("canopy_hall", StringComparison.OrdinalIgnoreCase)))
                score += 26;

            // Deterministic slight variety so enclave residents circulate smoothly across tree tiers & grove stations.
            int jitter = Math.Abs(HashCode.Combine(actor.EntityId, site.SiteId, seed / 2)) % 11;
            return Math.Clamp(score + jitter, 5, 160);
        }

        internal static double HorizontalDistance(double ax, double az, double bx, double bz)
        {
            double dx = ax - bx;
            double dz = az - bz;
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
