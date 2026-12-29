# Batch 71 — Live Survival Camp Shelters III (ALL 6 Core Stations at `144`, `252` Pens & `1,728` Gardens)

- **Project 66 Draft:** `[MODULES] Batch 71 — Live Shelters III (Kiln & Charcoal 108 -> 144 Completing 144 Across ALL 6 Core Stations + 7th Garden & 7th Pen)` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, live `Shelters.cs` Survival camp diversity (`<= 60` logs across all 9 survival styles), zero residential leaks, **Polish-Test-Push-First** standard.

## Added Live `Shelters.cs` Modules (`+4`, Library Total: `954`, Recipes: `753`)

Completes **4× baseline variety (`144` camp variations at `5,184` places each!) across ALL SIX core `Shelters.cs` Survival camp stations** (`store`, `smithy`, `bakehouse`, `glassworks`, `kiln`, `charcoal`) while lifting camp pens (`216 -> 252`) and camp gardens/fields (`1,584 -> 1,728`):

| Module | Live `Shelters.cs` Pool & Multiplier | Footprint & Medieval Design |
|---|---|---|
| `workshop/gable-kiln-shelter` | Camp kilns (`108 -> 144` at `5,184` places) | `5×6`, `high 4`, `roof gable north 5`, `I###I` 4-corner-post timber pavilion with north wind wall & south tie beam (`ITTTI`), twin clay chests & ground-sunk firing pit (`floor X@2,3`, `<= 60` logs across all 9 survival styles) |
| `workshop/palisade-charcoal-pit` | Camp charcoal pits (`108 -> 144` at `5,184` places) | `11×9`, `sides yard`, tall 2-high western timber log palisade windbreak (`P@0,0-8`), rough-hewn fence, corner marker posts, east gate & full `>= 3`-block turf firebreak around the central 2×2 pit (`XX`/`XX`) |
| `field/orchard-herb-garden` | Camp gardens (`6 -> 7`, **`1,584 -> 1,728`** at `15,552` places, **buildable today**) | `9×7`, `sides yard`, 11 tilled vegetable beds (`tilth`) in three sunlit east-west strips separated by twin grass walks behind a village fence & east gate |
| `pen/gabled-sheepfold-pen` | Camp pens (`6 -> 7`, **`216 -> 252`** at `9,072` places, **buildable today**) | `11×9`, `sides yard`, `keeps sheep goat deer`, fenced sheepfold sheltering a central east-west gabled timber hay-byre (`cap gable east 2-5,2-6 3`) over the manger behind an east gate & feed chest |

## Added Recipes (`+3`)
1. `Palisade windbreak charcoal pit` (`recipes/field.txt`)
2. `Three-strip cottage vegetable garden` (`recipes/field.txt`) — **buildable today**
3. `Gabled medieval sheepfold pen` (`recipes/pen.txt`) — **buildable today**
*(Plus `workshop/gable-kiln-shelter` automatically exercised across all 9 survival styles by `--shelters` and `--making`.)*

## Polish-Test-First Verification Evidence
- **Leak Audit (`deep_polish_audit.py`):** `0` residential leaks across all `954` modules.
- **Survival `--shelters` Gate (`modules.exe --shelters --threads 6`):** **100% PASS (`0` FAIL)** — **`144` kilns (`5,184`), `144` bakehouses (`5,184`), `144` smithies (`5,184`), `144` glassworks (`5,184`), `144` charcoal pits (`5,184`), `144` stores (`5,184`), `252` pens (`9,072`), `1,728` gardens/fields (`15,552`)**!
- **34-Style Targeted Gate (`modules.exe --only "Palisade windbreak charcoal pit|Three-strip cottage vegetable garden|Gabled medieval sheepfold pen" --do level,land,looks,around,builder,fields,herds --threads 6`):** **PASS (`23 s`, `0` FAIL)** — `204/204` level, `18/18` herds (`43` ground blocks, `deer/goat/sheep`), `18/18` fields, `306/306` looks, **`136/136` builder (`0` ladder, `0` stuck)**, `2/3` buildable today.
- **Survival `--making` Gate (`modules.exe --making --threads 6`):** **100% PASS across all 9 survival styles (`9 × 1,638 = 14,742` cases, `0` FAIL)** — `<= 60` logs verified across all 9 styles.
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):** **PASS (`38 s`, `0` FAIL)** — `635` level + `118` uneven (`753` recipes), `3,332` new-module bare checks, `480` buildings in `16` villages (`0` twins & `0` near-twins in `6,960` pairs!), `every module is in a building of the recipes that passes`.
- **Visual Inspection:** `batch71-shelters-complete-sheet.png` (`2736×1328`) inspected at high resolution — crisp north-gabled kiln pavilion (`log-thatch`), distinctive palisade windbreak charcoal yard (`granite-sod`), 3-strip fenced cottage garden (`chalk-oak`), and weathered silvered-gable sheepfold hay-byre (`slate-aged`).
- **Hygiene:** `git diff --check` clean (`0`), `#635` restored (`kits/`, `modules/walls/`), `0` `.cs` diffs.
