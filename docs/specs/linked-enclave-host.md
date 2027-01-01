# Spec: Linked Enclave & External-Resident Host (`EnclaveHost` / `EnclaveClock`)

- **Branch**: `feat/linked-enclave-host`
- **Pattern**: Zero-DLL `ObjectCache` + `EventBus` bridge (mirrors `WildlifeHost` / `WildlifeClock`)

## 1. Purpose

Allow sibling `Moshine` mods that maintain their own settlements/enclaves and custom NPC residents (such as `aethelbough` World Tree enclaves) to run their residents' decisions, job shifts, home-anchor attachment, and chronicles on Kin & Craft's bundled **`SocietySim.Cli`** engine without any compile-time DLL reference between mods.

## 2. Zero-DLL Bridge Contract (v1)

### Ownership & Switch Guard
- Only sibling mods authored by `"Moshine"` (`LinkedMods.Ours`) and not switched off (`!LinkedMods.Rests(modId)`) are hosted.
- `EnclaveHost` advertises `api.ObjectCache["enclave.society.contract"] = 1` on `StartServerSide`.
- `ModInteractions.Known["aethelbough"]` and `LinkedMods.All(...)` report live enclave counts, active citizens, issued decisions, and declined distant offers on the K-menu Mods page.

### Mod-to-Host State Publication (`api.ObjectCache`)
1. **`ObjectCache["enclave.society.settlements"]`** (`Dictionary<string, ITreeAttribute>`, keyed by `enclaveId`):
   - `enclaveId` (string), `modId` (string), `name` (string)
   - `x`, `y`, `z` (double), `dimension` (int), `radius` (int), `stage` (int), `devTier` (int)
   - `sites` (`ITreeAttribute` subtree of named sub-sites: each entry has `siteId`, `kind`, `x`, `y`, `z`, `ticksFromHome`, `scoreHint`)
2. **`ObjectCache["enclave.society.actors"]`** (`Dictionary<long, ITreeAttribute>`, keyed by `entityId`):
   - `entityId` (long), `hostKey` (string), `modId` (string), `enclaveId` (string), `name` (string)
   - `role` (string, e.g. `shaper`, `grovekeeper`, `artisan`, `sentinel`, `beastkeeper`, `lorekeeper`)
   - `homeAttachmentStrength` (int `0..100`), `comfortRadius` (int `0..10`), `awayPenalty` (int), `returnBonus` (int), `offerPenalty` (int)
   - `satiety`, `energy`, `morale` (float `0..1`)
   - `x`, `y`, `z` (double), `dimension` (int), `hasDirective` (bool), `activeDirective` (string)

### Host-to-Mod Directive Dispatch
- **`api.Event.PushEvent("enclave:society-directive", TreeAttribute)`** AND cached in **`ObjectCache["enclave.society.directives"]`** (`Dictionary<long, ITreeAttribute>`):
  - `entityId` (long), `enclaveId` (string), `modId` (string)
  - `directive` (string: `develop_tree`, `tend_grove`, `craft_goods`, `patrol_canopy`, `tend_beasts`, `keep_lore`, `return_home`, `rest_sanctuary`)
  - `siteId` (string), `x`, `y`, `z` (double), `durationHours` (double)
  - `actionId` (string), `reason` (string), `awayOfferDeclined` (bool)

### Mod-to-Host Event Channel
- **`enclave:society-event`**: reports resident loss (`kind="death"` or `"depart"`), completed build milestones, or away-errand requests for `SocietySim` offer evaluation.

## 3. Society Sim Engine Session (`EnclaveClock`)

- Dedicated persistent slot under `Home/enclaves/<saveHash>/` (`world.sim`, `host.json`, `state.json`).
- Manifest enables `["identity", "behavior", "social", "memory"]` with `requiresCapabilities: { "homeAttachment": 1 }`.
- Topology & Character setup per enclave:
  - Registers enclave sub-sites in `setupAutonomy` / `reviseHabitat` with realistic tick distances (`heart` = 0, `canopy_hall` = 1, `workshop` = 1, `moonwell` = 1, `grove` = 2, `stables` = 2, `gate` = 2, `outer_wilds` = 6).
  - Binds each citizen via `bindActor` (persistent `hostKey`, `roles: [role]`, `tags: [role, modId]`, `affiliations: [enclaveId]`), sets `Need` levels (`rest`, `craft`, `vigil`, `communion`), calls `enrollActor(..., home: "<enclaveId>/heart")`, calls `reportHome`, and calls `setCharacter` with `HomeAttachment(Strength, ComfortRadius, AwayPenalty, ReturnBonus, OfferPenalty)`.
- Decision cycle:
  - Uses `choosePlace` (verifying `"homeAnchor"` reasoning!) and `chooseAction` / `proposeOffer` + `considerOffer` against an outer-wilds errand so strongly homebound citizens genuinely refuse leaving their home enclave inside `SocietySim.Cli`, then dispatches concrete work/build/patrol/rest directives back to the mod.
  - Records completed milestones and declined outer-wilds errands in `memory` (`observe`).
  - Flushes `save` + atomic `state.json` on dirty cycles and on `Village.Saving` / shutdown.

## 4. Packaging & Verification
- Built and bundled via `scripts/package.py` using clean Release `SocietySim.Cli.dll` + `SocietySim.dll` built from `society-sim` (`feat/home-anchor-personality`).
- Verified live on Vintage Story 1.22.8 headless server co-enabled with `aethelbough` (and co-enabled with `aetherkin`) including full shutdown and save-reopen reload across both `.vcdbs` and `world.sim`.
