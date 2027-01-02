using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using VillageSample;

static class EnclaveTests
{
    internal static async Task Run(Action<bool, string> check)
    {
        // 1. Pure EnclaveModel role -> preferred site, directive, action, and suitability checks across all 6 castes.
        var expectedCastes = new (string Role, string Site, string Directive, string Action)[]
        {
            ("shaper", "canopy_hall", "develop_tree", "shape_home"),
            ("grovekeeper", "grove", "tend_grove", "tend_grove"),
            ("artisan", "workshop", "craft_goods", "craft_goods"),
            ("sentinel", "gate", "patrol_canopy", "guard_home"),
            ("beastkeeper", "stables", "tend_beasts", "tend_beasts"),
            ("lorekeeper", "moonwell", "keep_lore", "keep_lore")
        };

        foreach (var (role, site, directive, action) in expectedCastes)
        {
            check(EnclaveModel.PreferredSiteKind(role) == site, $"preferred site for {role} is {site}");
            check(EnclaveModel.PrimaryDirective(role) == directive, $"primary directive for {role} is {directive}");
            check(EnclaveModel.ActionForDirective(directive) == action, $"action mapping for {directive} is {action}");
        }

        var sites = new EnclaveSiteSnapshot[]
        {
            new("heart", "heart", 1000.5, 112.0, 1000.5, 0, 78),
            new("canopy_hall", "canopy_hall", 1015.5, 132.0, 1000.5, 1, 74),
            new("workshop", "workshop", 980.5, 111.5, 1005.5, 1, 72),
            new("moonwell", "moonwell", 1000.5, 111.5, 1020.5, 1, 74),
            new("grove", "grove", 1020.5, 111.5, 994.0, 2, 68),
            new("stables", "stables", 980.5, 111.5, 991.0, 2, 66),
            new("gate", "gate", 1000.5, 111.5, 978.5, 2, 68)
        };

        var sentinel = new EnclaveActorSnapshot(
            201, "aethelbough/sentinel/key-1", "aethelbough", "aethelbough:tree-t01",
            "Haldir", "sentinel", 82, 3, 130, 100, 190,
            0.9f, 0.9f, 0.9f, 1002.0, 112.0, 1002.0, 0, false, "");
        int dayGate = EnclaveModel.SuitabilityFor(sentinel, sites[6], 12f, 1);
        int nightGate = EnclaveModel.SuitabilityFor(sentinel, sites[6], 22f, 1);
        check(nightGate > dayGate, $"sentinel gate suitability rises at night ({dayGate} -> {nightGate})");

        var tiredShaper = new EnclaveActorSnapshot(
            202, "aethelbough/shaper/key-2", "aethelbough", "aethelbough:tree-t01",
            "Aelindra", "shaper", 92, 2, 180, 120, 250,
            0.8f, 0.25f, 0.8f, 1005.0, 112.0, 1001.0, 0, false, "");
        int restedHeart = EnclaveModel.SuitabilityFor(tiredShaper with { Energy = 0.90f }, sites[0], 12f, 1);
        int tiredHeart = EnclaveModel.SuitabilityFor(tiredShaper, sites[0], 12f, 1);
        check(tiredHeart > restedHeart, $"tired resident prefers sanctuary heart ({restedHeart} -> {tiredHeart})");
        check(Math.Abs(EnclaveModel.HorizontalDistance(0, 0, 3, 4) - 5.0) < 0.001, "horizontal distance computes Euclidean XZ");

        // 2. SocietySim.Cli integration check (both capability-absent graceful fallback AND full homeAttachment v1 session).
        string savedHome = Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME");
        if (string.IsNullOrWhiteSpace(savedHome) || !File.Exists(Path.Combine(savedHome, "engine", "SocietySim.Cli.exe")))
        {
            Console.WriteLine("SKIP live EnclaveClock test: VILLAGE_SOCIETY_HOME not set to an engine folder.");
            return;
        }

        string tempHome = Path.Combine(Path.GetTempPath(), "villagers-enclave-test-" + Guid.NewGuid().ToString("N")[..8]);
        string engineSrcDir = Path.Combine(savedHome, "engine");
        try
        {
            Directory.CreateDirectory(Path.Combine(tempHome, "engine"));
            foreach (var f in Directory.GetFiles(engineSrcDir))
                File.Copy(f, Path.Combine(tempHome, "engine", Path.GetFileName(f)), true);

            Environment.SetEnvironmentVariable("VILLAGE_SOCIETY_HOME", tempHome);
            string saveId = "test-enclave-world";
            var settlement = new EnclaveSettlementSnapshot(
                "aethelbough:tree-t01", "aethelbough", "Tel'aethel",
                1000.5, 112.0, 1000.5, 0, 64, 3, 2, sites);

            var earlyMilestone = new EnclaveMilestone("ab-dev-t01-t1", "aethelbough", settlement.EnclaveId, "", "Tier 1 Root Sanctuary built.");

            // Cycle 0: Milestone arrives BEFORE any citizens bind -> must be deferred (not consumed/dropped).
            var r0 = await Society.EnclaveClock.Step(
                saveId,
                new[] { settlement },
                Array.Empty<EnclaveActorSnapshot>(),
                Array.Empty<EnclaveLoss>(),
                new[] { earlyMilestone },
                11.5,
                11.5f,
                0);

            string enclaveDir = Path.Combine(tempHome, "enclaves");
            int damagedCount = Directory.Exists(enclaveDir)
                ? Directory.GetFiles(enclaveDir, "*.damaged*", SearchOption.AllDirectories).Length
                : 0;

            if (!r0.EngineActive)
            {
                // Graceful fallback on engines lacking homeAttachment v1 (e.g., v6.1.0-rc.2).
                check(!string.IsNullOrEmpty(r0.UnavailableReason) && damagedCount == 0,
                    $"gracefully deactivates without damaging files when engine lacks homeAttachment ({r0.UnavailableReason})");
                return;
            }

            check(r0.MilestonesRecordedDelta == 0 &&
                  (r0.HandledMilestoneIds == null || !r0.HandledMilestoneIds.Contains(earlyMilestone.EventId)),
                "defers enclave milestone until active enclave witnesses bind");

            var lorekeeper = new EnclaveActorSnapshot(
                203, "aethelbough/lorekeeper/key-3", "aethelbough", "aethelbough:tree-t01",
                "Miriel", "lorekeeper", 94, 2, 190, 130, 260,
                0.9f, 0.9f, 0.9f, 1001.0, 112.0, 1005.0, 0, false, "");

            var displacedArtisan = new EnclaveActorSnapshot(
                204, "aethelbough/artisan/key-4", "aethelbough", "aethelbough:tree-t01",
                "Sylvara", "artisan", 88, 2, 170, 115, 240,
                0.85f, 0.85f, 0.9f, 1150.0, 112.0, 1000.0, 0, false, "");

            // Unattached wanderer (HomeAttachmentStrength = 0) should accept the higher-suitability outer_wilds_errand!
            var unattachedScout = new EnclaveActorSnapshot(
                205, "aethelbough/sentinel/key-5", "aethelbough", "aethelbough:tree-t01",
                "Faelar", "sentinel", 0, 2, 130, 100, 190,
                0.9f, 0.9f, 0.9f, 1003.0, 112.0, 1003.0, 0, false, "");

            // Cycle 1: Bind 5 citizens (3 homebound local, 1 displaced, 1 unattached strength=0) + retry deferred milestone.
            var r1 = await Society.EnclaveClock.Step(
                saveId,
                new[] { settlement },
                new[] { sentinel, tiredShaper with { Energy = 0.88f }, lorekeeper, displacedArtisan, unattachedScout },
                Array.Empty<EnclaveLoss>(),
                new[] { earlyMilestone },
                12.0,
                12f,
                1);

            damagedCount = Directory.GetFiles(enclaveDir, "*.damaged*", SearchOption.AllDirectories).Length;
            check(r1.ActiveEnclaves == 1 && r1.TrackedResidents == 5 && r1.Directives.Length == 5,
                $"homeAttachment engine binds enclave + 5 citizens and dispatches directives (directives={r1.Directives.Length})");
            check(r1.AwayOffersDeclinedDelta >= 3,
                $"home-attached citizens decline tempting outer-wilds errand via HomeAttachment (declined={r1.AwayOffersDeclinedDelta})");
            check(r1.AwayOffersAcceptedDelta >= 1 &&
                  r1.Directives.Any(d => d.EntityId == unattachedScout.EntityId && d.Directive == "outer_errand" && !d.AwayOfferDeclined),
                $"unattached resident (strength=0) accepts tempting outer_errand (accepted={r1.AwayOffersAcceptedDelta})");
            check(r1.Directives.Any(d => d.EntityId == displacedArtisan.EntityId && d.Directive == "return_home"),
                "displaced resident beyond tether radius receives return_home directive");
            check(r1.MilestonesRecordedDelta == 1 &&
                  r1.HandledMilestoneIds?.Contains(earlyMilestone.EventId) == true &&
                  r1.RecordedMilestoneIds?.Contains(earlyMilestone.EventId) == true,
                "deferred enclave milestone is recorded once witnesses bind and reported in RecordedMilestoneIds");
            check(damagedCount == 0, "zero damaged checkpoint files created");

            // Cycle 2: Flush, close, reopen from disk, record terminal death + duplicate milestone dedup.
            await Society.EnclaveClock.Flush();
            await Society.EnclaveClock.Release();

            var r2 = await Society.EnclaveClock.Step(
                saveId,
                new[] { settlement },
                new[] { sentinel with { HasActiveDirective = true }, lorekeeper with { HasActiveDirective = true } },
                new[] { new EnclaveLoss(displacedArtisan.EntityId, displacedArtisan.HostKey, "aethelbough", settlement.EnclaveId, Died: true) },
                new[] { new EnclaveMilestone(earlyMilestone.EventId, "aethelbough", settlement.EnclaveId, "", "Duplicate milestone") },
                13.5,
                21.5f,
                2);

            damagedCount = Directory.GetFiles(enclaveDir, "*.damaged*", SearchOption.AllDirectories).Length;
            check(r2.EngineActive && r2.TrackedResidents == 4 && r2.MilestonesRecordedDelta == 0 &&
                  r2.HandledMilestoneIds?.Contains(earlyMilestone.EventId) == true &&
                  (r2.RecordedMilestoneIds == null || r2.RecordedMilestoneIds.Length == 0) &&
                  damagedCount == 0,
                $"reopened enclave session preserves state, records terminal loss, deduplicates milestone, 0 damaged files (tracked={r2.TrackedResidents})");

            // Cycle 3a: Desynced state.json (LifecycleTracked=false while world.sim already has arrive) -> loss succeeds via lifecycleStatus check.
            await Society.EnclaveClock.Flush();
            await Society.EnclaveClock.Release();

            string stateFile = Directory.GetFiles(enclaveDir, "state.json", SearchOption.AllDirectories).Single();
            var stateJson = JsonNode.Parse(File.ReadAllText(stateFile))!.AsObject();
            stateJson["CitizensByKey"]![unattachedScout.HostKey]!["LifecycleTracked"] = false;
            File.WriteAllText(stateFile, stateJson.ToJsonString());

            var rDesync = await Society.EnclaveClock.Step(
                saveId,
                new[] { settlement },
                Array.Empty<EnclaveActorSnapshot>(),
                new[] { new EnclaveLoss(unattachedScout.EntityId, unattachedScout.HostKey, "aethelbough", settlement.EnclaveId, Died: true) },
                Array.Empty<EnclaveMilestone>(),
                14.5,
                22.0f,
                3);
            damagedCount = Directory.GetFiles(enclaveDir, "*.damaged*", SearchOption.AllDirectories).Length;
            check(rDesync.EngineActive && rDesync.TrackedResidents == 3 && damagedCount == 0,
                $"desynced !LifecycleTracked citizen loss succeeds cleanly without duplicate arrive error (tracked={rDesync.TrackedResidents})");

            // Cycle 3b: True legacy world.sim where actor was bound WITHOUT recordLifecycle(arrive) -> backfill emits arrive before death!
            await Society.EnclaveClock.Flush();
            await Society.EnclaveClock.Release();

            string legacySaveId = "test-enclave-true-legacy";
            var initLegacy = await Society.EnclaveClock.Step(
                legacySaveId,
                new[] { settlement },
                Array.Empty<EnclaveActorSnapshot>(),
                Array.Empty<EnclaveLoss>(),
                Array.Empty<EnclaveMilestone>(),
                14.0,
                14f,
                4);
            check(initLegacy.EngineActive, "true legacy fixture session created");
            await Society.EnclaveClock.Flush();
            await Society.EnclaveClock.Release();

            string legacyStateFile = Directory.GetFiles(enclaveDir, "state.json", SearchOption.AllDirectories).First(p => p != stateFile);
            string legacyRoot = Path.GetDirectoryName(legacyStateFile)!;
            string legacyHostJson = Path.Combine(legacyRoot, "host.json");
            string legacySlot = Path.Combine(legacyRoot, "world.sim");
            var legacyState = JsonNode.Parse(File.ReadAllText(legacyStateFile))!.AsObject();
            string legacyWorld = legacyState["World"]!.GetValue<string>();
            string legacyHomeSite = legacyState["EnclaveSites"]!.AsArray().Select(n => n!.GetValue<string>()).First(s => s.EndsWith("/heart"));
            string legacyHostKey = "aethelbough/artisan/legacy-actor";
            string legacyActorId = "enclave/legacy001";

            // Bind legacyActorId directly into world.sim WITHOUT calling recordLifecycle(arrive), then save.
            var psi = new System.Diagnostics.ProcessStartInfo(Path.Combine(tempHome, "engine", "SocietySim.Cli.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                WorkingDirectory = Path.Combine(tempHome, "engine")
            };
            psi.ArgumentList.Add("connect");
            psi.ArgumentList.Add(legacyHostJson);
            psi.ArgumentList.Add(legacySlot);
            using (var proc = System.Diagnostics.Process.Start(psi)!)
            {
                _ = await proc.StandardOutput.ReadLineAsync(); // hello
                async Task RawCall(int id, string op, object data)
                {
                    await proc.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { id, op, data }));
                    string resp = await proc.StandardOutput.ReadLineAsync() ?? "";
                    using var doc = JsonDocument.Parse(resp);
                    if (!doc.RootElement.GetProperty("ok").GetBoolean())
                        throw new Exception($"Legacy fixture {op} failed: {resp}");
                }
                await RawCall(1, "bindActor", new { actorId = legacyActorId, hostKey = legacyHostKey, kind = "enclave_resident", expectedRevision = 0 });
                await RawCall(2, "registerActor", new { actorId = legacyActorId });
                await RawCall(3, "addNeed", new { actorId = legacyActorId, needId = "rest", level = 80 });
                await RawCall(4, "enrollActor", new { actorId = legacyActorId, home = legacyHomeSite });
                await RawCall(5, "save", new { });
                proc.StandardInput.Close();
                await proc.WaitForExitAsync();
            }

            // Record citizen in state.json with LifecycleTracked=false (exact pre-fix legacy save shape).
            legacyState["CitizensByKey"]!.AsObject()[legacyHostKey] = JsonNode.Parse(JsonSerializer.Serialize(new
            {
                ActorId = legacyActorId,
                HostKey = legacyHostKey,
                ModId = "aethelbough",
                EnclaveId = settlement.EnclaveId,
                HomeSiteId = legacyHomeSite,
                Role = "artisan",
                BoundRevision = 1,
                CharacterRevision = 1,
                HomeRevision = 1,
                AttachmentStrength = 88,
                ComfortRadius = 2,
                AwayPenalty = 170,
                ReturnBonus = 115,
                OfferPenalty = 240,
                DirectiveUntilHour = 0.0,
                LifecycleTracked = false,
                Active = true
            }));
            File.WriteAllText(legacyStateFile, legacyState.ToJsonString());

            var rLegacy = await Society.EnclaveClock.Step(
                legacySaveId,
                new[] { settlement },
                Array.Empty<EnclaveActorSnapshot>(),
                new[] { new EnclaveLoss(999, legacyHostKey, "aethelbough", settlement.EnclaveId, Died: true) },
                Array.Empty<EnclaveMilestone>(),
                15.0,
                15f,
                5);
            damagedCount = Directory.GetFiles(enclaveDir, "*.damaged*", SearchOption.AllDirectories).Length;
            check(rLegacy.EngineActive && rLegacy.TrackedResidents == 0 && damagedCount == 0,
                $"true legacy !LifecycleTracked save backfills arrive before death with 0 damaged files (tracked={rLegacy.TrackedResidents})");
        }
        finally
        {
            await Society.EnclaveClock.Release();
            Environment.SetEnvironmentVariable("VILLAGE_SOCIETY_HOME", savedHome);
            try { if (Directory.Exists(tempHome)) Directory.Delete(tempHome, true); }
            catch { }
        }
    }
}
