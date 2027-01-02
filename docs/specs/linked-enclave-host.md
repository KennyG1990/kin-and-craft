# Spec: Linked Enclave & External-Resident Host (`EnclaveHost` / `EnclaveClock`)

- **Branch**: `feat/linked-enclave-host`
- **Pattern**: Zero-DLL `ObjectCache` + `EventBus` bridge (mirrors `WildlifeHost` / `WildlifeClock`)

## 1. Purpose

Allow sibling `Moshine` mods that maintain their own settlements/enclaves and custom NPC residents (such as `aethelbough` World Tree enclaves) to run their residents' decisions, job shifts, home-anchor attachment, and chronicles on Kin & Craft's bundled **`SocietySim.Cli`** engine without any compile-time DLL reference between mods.

## 2. Zero-DLL Bridge Contract (v1)

### Ownership & Switch Guard
- Only sibling mods authored by `"Moshine"` (`LinkedMods.Ours`) and not switched off (`!LinkedMods.Rests(modId)`) are hosted.
- `EnclaveHost` advertises `api.ObjectCache["enclave.society.contract"] = 1` on `StartServerSide` (guarded when `ObjectCache` is absent).
- `ModInteractions.Known["aethelbough"]` and `LinkedMods.All(...)` report per-mod live enclave counts, active residents, issued decisions, and declined away departures on the K-menu Mods page.

### Mod-to-Host State Publication (`api.ObjectCache`)
1. **`ObjectCache["enclave.society.settlements"]`** (`IDictionary<string, ITreeAttribute>`, keyed by `enclaveId`):
   - `enclaveId` (string), `modId` (string), `name` (string)
   - `x`, `y`, `z` (double), `dimension` (int), `radius` (int), `stage` (int), `devTier` (int)
   - `sites` (`ITreeAttribute` subtree of named sub-sites: each entry has `siteId`, `kind`, `x`, `y`, `z`, `ticksFromHome`, `scoreHint`)
2. **`ObjectCache["enclave.society.actors"]`** (`IDictionary<long, ITreeAttribute>`, keyed by `entityId`):
   - `entityId` (long), `hostKey` (string), `modId` (string), `enclaveId` (string), `name` (string)
   - `role` (string, e.g. `shaper`, `grovekeeper`, `artisan`, `sentinel`, `beastkeeper`, `lorekeeper`)
   - `homeAttachmentStrength` (int `0..100`), `comfortRadius` (int `0..20`), `awayPenalty` (int), `returnBonus` (int), `offerPenalty` (int)
   - `satiety`, `energy`, `morale` (float `0..1`)
   - `x`, `y`, `z` (double), `dimension` (int), `hasDirective` (bool), `activeDirective` (string)

### Host-to-Mod Directive Dispatch
- **`api.Event.PushEvent("enclave:society-directive", TreeAttribute)`** AND published as an immutable snapshot (`ReadOnlyDictionary<long, ITreeAttribute>`) in **`ObjectCache["enclave.society.directives"]`**:
  - `sequence` (long, strictly monotonic per issued directive)
  - `entityId` (long), `enclaveId` (string), `modId` (string)
  - `directive` (string: `develop_tree`, `tend_grove`, `craft_goods`, `patrol_canopy`, `tend_beasts`, `keep_lore`, `return_home`, `rest_sanctuary`, `outer_errand`)
  - `siteId` (string), `x`, `y`, `z` (double), `durationHours` (double), `issuedAtHours` (double), `expiresAtHours` (double)
  - `actionId` (string), `reason` (string), `awayOfferDeclined` (bool)
- Expired directives (`expiresAtHours <= nowHours`) are pruned on each step; cached directives and stats are cleared when no enclaves/actors are published or when the engine is inactive.

### Host Stats Publication (`ObjectCache["enclave.society.stats"]`)
- `engineActive` (bool), `activeEnclaves` (int), `trackedResidents` (int), `decisionsIssued` (int), `awayOffersDeclined` (int), `awayOffersAccepted` (int), `placeHomeChoices` (int), `milestonesRecorded` (int).

### Mod-to-Host Event Channel
- **`enclave:society-event`**: reports resident loss (`kind="death"` or `"depart"`), completed build milestones (`kind="milestone"`, deferred until active enclave witnesses bind), or immediate step requests (`kind="step_now"`).

## 3. Society Sim Engine Session (`EnclaveClock`)

- Probes `SocietySim.Cli modules` once per binary (`Program` + timestamp) for capability `homeAttachment >= 1` (draining stdout/stderr concurrently and killing hung probes on cancellation; caching only after clean exit + valid JSON parse). Engines lacking `homeAttachment` deactivate cleanly with 0 `.damaged-*` files.
- Dedicated persistent slot under `Home/enclaves/<saveHash>/` (`world.sim`, `host.json`, `state.json`).
- Manifest enables `["identity", "behavior", "social", "memory"]` with `requiresCapabilities: { "homeAttachment": 1 }`.
- Topology, Lifecycle & Character setup:
  - Registers `enclave_root` in `setupAutonomy` and connects each enclave's anchor site (`enclave/<hash>/heart`) via `reviseHabitat`.
  - Binds each resident via `bindActor` (persistent `hostKey`, `roles: [role]`, `tags: [role, modId]`, `affiliations: [enclaveId]`), calls `registerActor`, defines `Need` levels (`rest`, `craft`, `vigil`), calls `enrollActor(..., home: "enclave/<hash>/heart")`, calls `setCharacter` with `HomeAttachment(strength, comfortRadius, awayPenalty, returnBonus, offerPenalty)`, calls `reportHome`, and emits `recordLifecycle(kind: "arrive")` (with automatic legacy backfill before terminal `death`/`migrate` losses).
- Decision cycle:
  - Evaluates each resident's enclave sub-sites (passed with `ways` & `ticks` relative to `homeSite`) alongside a tempting distant `outer_wilds_errand` (`ticks = 6`) via `choosePlace(..., explain: true)` using rubric `enclave_duty`.
  - Strongly home-attached residents decline `outer_wilds_errand` inside `SocietySim.Cli` via `"homeAnchor"` reasoning (`awayOfferDeclined = true`), while unattached residents (`strength = 0`) accept `outer_errand`.
  - Residents displaced beyond `1.15 * radius` with `attachmentStrength >= 50` receive `return_home`.
  - Records witnessed enclave milestones in `memory` (`observe`), returning both `HandledMilestoneIds` (for queue cleanup) and `RecordedMilestoneIds` (for per-mod counts).
  - Flushes `save` + atomic `state.json` on dirty cycles and on `Village.Saving` / shutdown.

## 4. Packaging & Verification
- Built and bundled via `scripts/package.py` using clean Release `SocietySim.Cli.dll` + `SocietySim.dll` built from `society-sim` (`feat/home-anchor-personality`).
- Verified offline via `tests/Transport.csproj` (`enclaves` and `mods` against both `v6.1.0-rc.2` fallback and `homeAttachment v1`) and live on Vintage Story 1.22.8 co-enabled with `aethelbough` (including shutdown and save-reopen reload across `.vcdbs` and `world.sim`).
