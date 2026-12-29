# Batch 23 — RopeWerks & Iron-and-Axle Mechanical Mills

- **Branch / Base:** `gemini/modules` (after Batch 22 `0ad46e2`)
- **Project 66 Spec:** [Batch 23 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358916747)
- **Theme:** Add four specialized mechanical-power, cargo hoist, masonry kiln, and **RopeWerks** capstan workshops using 100% vanilla Vintage Story block roles (`shared.json`), validated across all 10 regional styles.
- **Architecture guide:** [ropewerks-and-mills.md](../architecture/ropewerks-and-mills.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `fulling-mill` | `workshop` | 9×10×5 | `ground` | `gable north 9` | N, S, E, W doors | Stone cloth-finishing mill (`trades weaver`, `underfoot stone`, `edge stone`) pairing recessed soaking water vats (`floor w@2-3,2-3`) on the west with a closed mechanical twin-stamper shaft (`Q -> │ -> ╬ -> ═ -> Φ -> │ -> Q`) down the east nave under tie beams (`T@y4`). |
| `hoist-warehouse` | `workshop` | 9×11×7 | `ground` | `gable north 9` | S wide wagon door; N, W, E doors | Two-storey Hanseatic cargo warehouse (`trades carpenter`, `underfoot stone`) with ground tally desk, wall-hugged stair (`^`), railed upper cargo loft (`map4`), and twin-tier south gable loading hatches (`o@3-5,10`); **buildable today**. |
| `lime-kiln-works` | `workshop` | 9×11×5 | `ground` | `gable north 9` | S wide door; N, W, E doors | Fireproof stone brick-and-lime kiln hall (`underfoot stone`, `edge stone`) anchored by twin north hearths and chimneys (`C@2,0`, `C@6,0`), clay crocks, ash barrels, curing tables, and twin chandeliers; **buildable today**. |
| `winch-house` | `workshop` | 7×9×5 | `ground` | `gable north 7` | `1=arch north`; `2=wide south`; W, E doors | Stone **RopeWerks** cable winch and capstan headhouse (`trades ropemaker`, `underfoot stone`, `edge stone`) whose north arch snaps flush onto `workshop/rope-gallery`, housing a geared twin-drum capstan (`Q -> │ -> ╬ -> ═ -> Φ -> │ -> Q`), tar barrels, and coiled cordage; **buildable today**. |

## Recipes Added (`recipes/workshop-trades.txt`)

- `Water-vat fulling mill` (`fulling-mill`, `trade=weaver`)
- `Gabled hoist warehouse` (`hoist-warehouse`, `trade=carpenter`)
- `Stone brick and lime kiln` (`lime-kiln-works`)
- `Cable winch and capstan house` (`winch-house`, `trade=ropemaker`)
- `Ropewalk and winch headhouse` (`hemp-loft` + `rope-gallery` + `winch-house`, `trade=ropemaker`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Water-vat fulling mill|Gabled hoist warehouse|Stone brick and lime kiln|Cable winch and capstan house|Ropewalk and winch headhouse" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 773 modules in 36 categories and 10 styles, 233,686 block codes valid
  - **PASS** 100/100 level buildings (5 recipes × 10 styles × 4 turns), 150/150 look variations, 0 bare walls
  - **PASS** Live builder rehearsal: **66/80** buildable without ladders (**3 of 5 recipes buildable today**: `Cable winch and capstan house`, `Gabled hoist warehouse`, `Stone brick and lime kiln`, plus **10/10** above-ground on `Water-vat fulling mill`)
- Visually inspected `batch23-mills-sheet.png` across `copper-ashlar`, `plaster-terracotta`, `brick-tile`, `dressed-stone`, and `timber-stone`.

## After-Action Note

- **Routine:** Reconciling `recipes/workshop-trades.txt` before implementation caught existing `hemp-loft` + `rope-gallery`; pivoting the fourth module to `workshop/winch-house` with a matching `1=arch north` produced a 27-block stepped three-module RopeWerks industrial spine (`hemp-loft` -> `rope-gallery` -> `winch-house`) with zero duplication.
