# Batch 97 — **ALL `35/35` Dynamic Categories `>= 11` Milestone! (`1,059` Modules, `847` Recipes, `Arch Stairs 19`, `Arch Living 49`)**

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 97 — ALL 35/35 Dynamic Categories >= 11 Milestone! (1,059 Modules, Arch Living 49 & Arch Stairs 19)` (`Surface: Modules`, `Done / Nobody`)
- **Milestone Totals after Batch 97:** **`1,059` modules** across `36` categories (`+4`, `+392` net above RC7 baseline `667` — **EVERY SINGLE ONE of all `35/35` dynamic categories now `>= 11` modules**, with only the fixed 9-entry C# `Passages.Secrets` registry in `secret/` at 9!), **`847` recipes** (`718` level + `129` uneven, `+4`), **`56` regional + `9/9` survival = `65` total house styles**, **`228` fronts**, **`1,188,812` verified Vintage Story block codes**, **`Arch stairs = 19`**, **`Arch living = 49`**!

## Architectural Motivation

1. **Raise the Dynamic Category Floor to `>= 11` Across the Entire Library:** Lifts the final three `10`-module categories (`spiral 10 -> 11`, `balcony 10 -> 11`, `maze 10 -> 11`) in a single cohesive medieval batch.
2. **Advance Live Two-Storey & Ground-Floor Autonomous Home Pools (`Arch stairs 19`, `Arch living 49`):** Adds an east/north-gabled timber spiral turret (`spiral/oak-gable-spiral`) to `Architect.cs`'s stairs pool and an atomic `9×7` half-timbered baking & hearth kitchen (`kitchen/timber-hearth-kitchen`, `Builder.Can` buildable today!) to `Architect.cs`'s living pool.

## Modules Added (`+4` -> `1,059`)

| Module | Category | Footprint / Specs | Role & Live AI Eligibility |
|---|---|---|---|
| `spiral/oak-gable-spiral` | `spiral` | `5×5`, `high 8`, `roof gable north 5`, `underfoot stone`, 6 doors | **`Arch stairs (19)`** — slender two-storey half-timbered turret winding around a solid oak newel post beneath a steep north-south gable roof, zero `Spare` (`spiral 11`). |
| `balcony/timber-cloister-bridge` | `balcony` | `5×7`, `over 3`, `sides open`, `roof gable north 5`, `connects walk` | Lantern-lit open medieval timber sky-walk bridge spanning a village wagon lane between two upper storeys with oak balustrades & wall lanterns (`balcony 11`). |
| `maze/abbey-boxwood-labyrinth` | `maze` | `13×13`, `sides yard`, `high 2`, 2 gravel path gates | Monastic garden contemplation labyrinth of clipped boxwood hedges and dry gravel walks leading to a central flagstone sanctuary framed by four lantern-crowned ashlar piers and two benches (`maze 11`). |
| `kitchen/timber-hearth-kitchen` | `kitchen` | `9×7`, `underfoot stone`, `roof gable east 7`, `all\|ground`, 4 doors | **`Arch living (49)`** — atomic zero-bed half-timbered hearth & baking kitchen with roaring firepit, clay oven, grain quern, central dough table, oak chests & earthenware vessels (`kitchen 12`, **`Builder.Can` buildable today!**). |

## Recipes Added (`+4` -> `847`)

- `Gabled timber turret stair house` (`recipes/spiral.txt`)
- `Two houses with a lantern sky-walk bridge` (`recipes/balcony.txt`)
- `Abbey boxwood contemplation labyrinth` (`recipes/maze.txt`)
- `Timber hearth kitchen cottage for four` (`recipes/home.txt`, **buildable today!**)

## Polish & Verification Evidence

- **Polish Fixes Verified:**
  1. Corrected wall-shelf mounting orientation in `kitchen/timber-hearth-kitchen` (`W@5,1` -> `S@5,1` on the north wall) caught by `around`.
  2. Placed `hip-double-croft` and `hip-stone-pantry` on the east/west gable ends of `timber-hearth-kitchen` with perpendicular `double-alcove-bedroom` on the north eave, eliminating half-hip valleys across all 56 styles.
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks, `0` local drive paths.
- **56-Style Targeted Gates (`level,looks,around,builder`):**
  - `PASS 1,059` modules in `36` categories and `56` styles; `PASS 1,188,812` verified block codes (`228` fronts).
  - `Gabled timber turret stair house`: `PASS 112/112` level, `PASS 168` looks, `110/112` builder (`0` stuck).
  - `Two houses with a lantern sky-walk bridge`: `PASS 112/112` level, `PASS 168` looks, `110/112` builder (`0` stuck).
  - `Abbey boxwood contemplation labyrinth`: `PASS 112/112` level (`0` stuck).
  - `Timber hearth kitchen cottage for four`: `PASS 112/112` level, `PASS 168` looks, **`PASS 112/112` builder (`1/1` buildable today, `0` stuck!)**.
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 718` level, `PASS 129` uneven, `PASS 6,663` bare, `PASS 480` village buildings (`0` twins in `6,960` pairs, `0` cross-village home shape repeats, `245` distinct home modules in `288` live homes), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch97-all-categories-11-sheet.png` across `chert-oak`, `conglomerate-birch`, `granite-copper`, and `chalk-thatch` — crisp gabled stair turret, lantern-lit upper sky-walk spanning the lane, lush boxwood hedge labyrinth with lantern piers, and snow-white chalk/thatch twin-chimney hearth cottage.
