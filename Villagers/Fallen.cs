using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace VillageSample
{
    // #271. Tombstones for dead villagers, persisted at once so a crash before the next world save or a spell with the
    // mod switched off never brings somebody back who died.
    internal sealed record FallenEntry(long EntityId, long RecordedAtUnixMs);

    internal static class FallenLedger
    {
        static string root;
        static readonly object gate = new();
        static readonly Dictionary<string, Dictionary<string, FallenEntry>> cache = new(StringComparer.Ordinal);

        internal static void SetRoot(string modDataRoot)
        {
            lock (gate)
            {
                root = string.IsNullOrWhiteSpace(modDataRoot) ? null : Path.Combine(modDataRoot, "fallen");
                cache.Clear();
            }
        }

        internal static void ClearCache()
        {
            lock (gate) cache.Clear();
        }

        static string SafeName(string saveId)
        {
            if (string.IsNullOrWhiteSpace(saveId)) return "world";
            var sb = new StringBuilder(saveId.Length);
            foreach (char ch in saveId)
                sb.Append(ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '_' or '-' ? ch : '_');
            string cleaned = sb.ToString().Trim('_');
            return cleaned.Length == 0 ? "world" : cleaned;
        }

        static string FilePath(string saveId) => root == null ? null : Path.Combine(root, SafeName(saveId) + ".json");

        static Dictionary<string, FallenEntry> LoadLocked(string saveId, Action<string> warn)
        {
            if (cache.TryGetValue(saveId, out var existing)) return existing;
            Dictionary<string, FallenEntry> map = null;
            if (FilePath(saveId) is { } path && File.Exists(path))
            {
                try
                {
                    map = JsonSerializer.Deserialize<Dictionary<string, FallenEntry>>(File.ReadAllBytes(path));
                }
                catch (Exception e)
                {
                    // #866. The next death writes a new one, and then nobody could look into this one any more.
                    string kept = $"{path}.{DateTime.UtcNow:yyyyMMddHHmmss}.damaged";
                    try { File.Copy(path, kept, overwrite: true); }
                    catch (Exception) { kept = "nowhere"; }
                    warn?.Invoke($"Village: could not read fallen ledger at {path}: {e.Message}. A copy of it is kept at {kept}.");
                }
            }
            var normalized = map == null
                ? new Dictionary<string, FallenEntry>(StringComparer.Ordinal)
                : new Dictionary<string, FallenEntry>(map, StringComparer.Ordinal);
            cache[saveId] = normalized;
            return normalized;
        }

        static void SaveLocked(string saveId, Dictionary<string, FallenEntry> map, Action<string> warn)
        {
            if (FilePath(saveId) is not { } path) return;
            try
            {
                Directory.CreateDirectory(root);
                string tmp = path + ".tmp";
                File.WriteAllBytes(tmp, JsonSerializer.SerializeToUtf8Bytes(map));
                File.Move(tmp, path, overwrite: true);
            }
            catch (Exception e)
            {
                warn?.Invoke($"Village: could not save fallen ledger at {path}: {e.Message}");
            }
        }

        internal static void Record(string saveId, string identity, long entityId, Action<string> warn = null)
        {
            if (string.IsNullOrWhiteSpace(saveId) || string.IsNullOrWhiteSpace(identity)) return;
            lock (gate)
            {
                var map = LoadLocked(saveId, warn);
                map[identity] = new FallenEntry(entityId, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                SaveLocked(saveId, map, warn);
            }
        }

        internal static bool IsFallen(string saveId, string identity, Action<string> warn = null)
        {
            if (string.IsNullOrWhiteSpace(saveId) || string.IsNullOrWhiteSpace(identity)) return false;
            lock (gate) return LoadLocked(saveId, warn).ContainsKey(identity);
        }

        // Only when the world itself opens with a living entity of that identity (for instance an older world backup).
        internal static bool ClearIfRevived(string saveId, string identity, Action<string> warn = null)
        {
            if (string.IsNullOrWhiteSpace(saveId) || string.IsNullOrWhiteSpace(identity)) return false;
            lock (gate)
            {
                var map = LoadLocked(saveId, warn);
                if (!map.Remove(identity)) return false;
                SaveLocked(saveId, map, warn);
                return true;
            }
        }
    }
}
