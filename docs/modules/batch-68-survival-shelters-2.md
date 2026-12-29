# Batch 68 — Live Survival Camp Shelters II (`Shelters.cs` Store, Smithy, Bakehouse & Glassworks `3 -> 4`)

- **Project 66 Draft:** `[MODULES] Batch 68 — Live Survival Camp Shelters II (Store, Smithy, Bakehouse & Glassworks 3 -> 4)` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, live `Shelters.cs` Survival camp diversity (`<= 60` logs across all 9 survival styles), zero residential leaks, **Polish-Test-Push-First** standard.

## Added Live Survival Shelters (`+4`, Library Total: `942`, Recipes: `743`)

Completes **all four distinct medieval open-shelter silhouettes** (`east gable`, `north gable`, `hip`, `lean-to`) for every single one of the four core Survival camp facilities (`36 -> 144` camp variations each across all 9 `"land": true` survival styles!):

| Module | Live `Shelters.cs` Pool & Multiplier | Footprint & Medieval Design |
|---|---|---|
| `storage/lean-to-camp-store` | Camp stores (`3 -> 4`, **`108 -> 144`** at `5,184` places) | `5×5`, `high 4`, `roof lean-to north 5`, `ports 1=path south`, rustic sloped lean-to storehouse open on three sides behind a north wind wall sheltering 4 chests facing a clear south entry aisle (`<= 60` logs) |
| `workshop/gable-smithy-shelter` | Camp smithies (`3 -> 4`, **`108 -> 144`** at `5,184` places) | `5×6`, `high 4`, `roof gable north 5`, `I###I` 4-corner-post timber pavilion with north wind wall & south tie beam (`ITTTI`), sheltering 3 supply chests, forge, anvil, copper mold & firepit (`<= 60` logs) |
| `workshop/gable-bakehouse-shelter` | Camp bakehouses (`3 -> 4`, **`108 -> 144`** at `5,184` places) | `5×5`, `high 4`, `roof gable north 5`, `I###I` 4-corner-post timber bread-oven pavilion with north wind wall & south tie beam (`ITTTI`), sheltering 2 flour chests, clay oven & stone quern (`<= 60` logs) |
| `workshop/gable-glassworks-shelter` | Camp glassworks (`3 -> 4`, **`108 -> 144`** at `5,184` places) | `5×6`, `high 4`, `roof gable north 5`, `I###I` 4-corner-post timber glassworks pavilion (`holds.flue: 1`) with north wind wall & south tie beam (`ITTTI`), sheltering 2 quartz/glass chests & freestanding bloomery + flue (`<= 60` logs) |

*(All 4 `"land": true` survival camp shelters are exercised directly by `Shelters.cs` (`--shelters`) and `Making.cs` (`--making`) across all 9 survival styles without needing regional recipes.)*

## Polish-Test-First Verification Evidence
- **Live Pool & Leak Audits (`audit_live_rooms.py` & `deep_polish_audit.py`):** `0` residential leaks; `store (4)`, `smithy (4)`, `bakehouse (4)`, `glassworks (4)` (`kiln (5)`, `charcoal (3)`, `field (5)`, `garden (6)`, `pen (6)`).
- **Survival `--shelters` Gate (`modules.exe --shelters --threads 6`):** **PASS (`0` FAIL)** — `942` modules (`640,466` block codes); **`144` bakehouses (`5,184` places)**, **`144` smithies (`5,184` places)**, **`144` glassworks (`5,184` places)**, **`144` stores (`5,184` places)**, `108` kilns (`3,888`), `108` charcoal pits (`3,888`), `216` pens (`7,776`), `1,584` gardens/fields (`14,256`).
- **Survival `--making` Gate (`modules.exe --making --threads 6`):** **100% PASS across all 9 survival styles (`9 × 1,470 = 13,230` cases, `0` FAIL)** — `<= 60` logs verified including flush-eave `log-wood`, zero `wall.corner` partial-build collisions.
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):** **PASS (`69 s`, `0` FAIL)** — `625` level + `118` uneven (`743` recipes), `2,940` new-module bare checks, `480` buildings across `16` villages (`0` twins, `0` cross-village home repeats), `every module is in a building of the recipes that passes`.
- **Visual Inspection:** `batch68-survival-shelters-2-sheet.png` rendered in authentic `log-thatch` & `cob-wood` survival styles and inspected at high resolution — crisp north-gabled & lean-to open-sided timber pavilions with clean south tie beams (`ITTTI`) and sheltered workstations.
- **Hygiene:** `git diff --check` clean (`0`), `#635` restored (`kits/`, `modules/walls/`), `0` `.cs` diffs.
