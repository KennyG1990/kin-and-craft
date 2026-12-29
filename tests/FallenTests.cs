using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VillageSample;

internal static class FallenTests
{
    internal static void Run(Action<bool, string> check)
    {
        string temp = Path.Combine(Path.GetTempPath(), "fallen_tests_" + Guid.NewGuid().ToString("N"));
        try
        {
            FallenLedger.SetRoot(temp);
            const string saveId = "save/with:bad*chars?";
            const string idA = "dead-after-crash";
            const string idB = "dead-while-disabled";
            const string idC = "lost-while-alive";

            check(!FallenLedger.IsFallen(saveId, idA), "unknown villager is not recorded fallen");

            var warnings = new List<string>();
            FallenLedger.Record(saveId, idA, 101L, warnings.Add);
            FallenLedger.Record(saveId, idB, 102L, warnings.Add);
            check(warnings.Count == 0, "recording fallen writes cleanly without warnings");
            check(FallenLedger.IsFallen(saveId, idA) && FallenLedger.IsFallen(saveId, idB) && !FallenLedger.IsFallen(saveId, idC),
                "in-memory ledger distinguishes dead villagers from lost living villager");

            string[] files = Directory.GetFiles(Path.Combine(temp, "fallen"), "*.json");
            string fileName = files.Length == 1 ? Path.GetFileName(files[0]) : "";
            check(files.Length == 1 && !fileName.Contains(':') && !fileName.Contains('*') && !fileName.Contains('?'),
                "save identifier is sanitized into a single valid json filename");

            FallenLedger.ClearCache();
            check(FallenLedger.IsFallen(saveId, idA) && FallenLedger.IsFallen(saveId, idB) && !FallenLedger.IsFallen(saveId, idC),
                "fallen tombstones persist across cache clear / crash restart");

            FallenLedger.Record(saveId, idA, 999L, warnings.Add);
            check(FallenLedger.IsFallen(saveId, idA) && warnings.Count == 0, "re-recording is idempotent");

            check(!FallenLedger.ClearIfRevived(saveId, idC), "clearing non-fallen id returns false");
            check(FallenLedger.ClearIfRevived(saveId, idA), "clearing revived id returns true");
            FallenLedger.ClearCache();
            check(!FallenLedger.IsFallen(saveId, idA) && FallenLedger.IsFallen(saveId, idB),
                "revived clear persists on disk without removing other tombstones");

            File.WriteAllText(files[0], "{corrupt-json");
            FallenLedger.ClearCache();
            var corruptWarnings = new List<string>();
            check(!FallenLedger.IsFallen(saveId, idB, corruptWarnings.Add) && corruptWarnings.Count == 1,
                "corrupt fallen ledger warns safely without throwing");
            // #866. Whoever dies next writes a new list. The old one can still be looked into.
            FallenLedger.Record(saveId, idC, 3);
            FallenLedger.ClearCache();
            var kept = Directory.GetFiles(temp, "*.damaged", SearchOption.AllDirectories);
            check(FallenLedger.IsFallen(saveId, idC) && kept.Length == 1 && File.ReadAllText(kept[0]) == "{corrupt-json" && corruptWarnings[0].Contains(kept[0]),
                "an unreadable list of the dead is kept before the next death writes a new one");
        }
        finally
        {
            FallenLedger.SetRoot(null);
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }
    }
}
