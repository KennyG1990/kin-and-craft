using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VillageSample
{
    internal enum StationState { Empty, Ready, Hot, Foreign }

    internal sealed record OwnedWork(string SiteKey, string Kind, bool LongBurn);

    internal sealed record PendingClear(string Duty, string Kind, Site At, int RecipeId, int ClayCount, string Vessel = null, long[] DropIds = null);

    // #157. Pure ownership, defer/wait, and conservation helpers for station cleanup after an aborted order.
    internal static class StationClear
    {
        internal static OwnedWork Owned(OrderNote note)
        {
            if (note == null || note.Aside || note.House != null) return null;
            return (note.Duty, note.Stage) switch
            {
                ("smith", "smelt") when note.Count("part") > 0 => new("fire", "firepit", false),
                ("smith", "cast") when note.Count("part") > 0 => new("mold", "mold", false),
                ("smith", "heat") when note.Count("part") > 0 => new("forge", "forge", false),
                ("smith", "shape") when note.Count("part") > 0 => new("anvil", "anvil", false),
                ("cook", "cook") => new("firepit", "firepit", false),
                ("baker", "wait_heat" or "load_dough" or "bake") => new("oven", "oven", false),
                ("potter", "form") => new("bench", "clayform", false),
                ("potter", "fire" or "retrieve") => new("pit", "pitkiln", true),
                ("glass", "fire" or "break_bloomery") => new("bloomery", "bloomery", true),
                ("glass", "collect") when note.Drops is { Length: > 0 } => new("bloomery", "drops", false),
                ("arborist", "fell" or "collect") when note.Drops is { Length: > 0 } => new(note.Places.ContainsKey("next") ? "next" : "tree", "drops", false),
                _ => null
            };
        }

        internal static long[] TrackedDrops(OrderNote note) =>
            note?.Drops?.Select(d => d.Id).Where(id => id != 0).Distinct().ToArray() ?? Array.Empty<long>();

        internal static bool Deferred(OwnedWork work, bool agreementEnded) =>
            work != null && (work.LongBurn || agreementEnded || work.Kind == "drops");

        internal static int ClayRefund(int originalClay, int clayInPack) =>
            Math.Max(0, originalClay - Math.Max(0, clayInPack));

        internal static string Save(IEnumerable<PendingClear> list)
        {
            var items = list?.ToArray() ?? Array.Empty<PendingClear>();
            return items.Length == 0 ? null : JsonSerializer.Serialize(items);
        }

        internal static PendingClear[] Load(string json)
        {
            if (string.IsNullOrEmpty(json)) return Array.Empty<PendingClear>();
            try
            {
                return JsonSerializer.Deserialize<PendingClear[]>(json)
                    ?.Where(p => p is { Duty: not null, Kind: not null, At: not null })
                    .ToArray() ?? Array.Empty<PendingClear>();
            }
            catch (JsonException)
            {
                return Array.Empty<PendingClear>();
            }
        }
    }
}
