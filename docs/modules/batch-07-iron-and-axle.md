# Batch 07 — Iron & Axle Industrial Halls: Sawmill, Stamp Mill, Millwright Hall & Freight Depot

- **Branch / Base:** `gemini/modules` (after Batch 06 `fd57cd0`)
- **Project 66 Spec:** [Batch 07 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358505990)
- **Theme:** Add four mechanized timber, ore-processing, millwrighting, and freight-logistics buildings aligned with the planned **Iron & Axle** direction using 100% vanilla Vintage Story block roles (`shared.json`).
- **Architecture guide:** [iron-and-axle-works.md](../architecture/iron-and-axle-works.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `sawmill-shed` | `workshop` | 9×9×4 | `ground` | `gable north 9` | `1=door north shut` | Open-sided (`sides open`) timber-framed sawmill shed with raw log stacks (`T`), long central saw-carriage bench (`ttt`), sawn plank stacks (`'`), chests, and tool racks (`(`/`)`) over stacks. |
| `stamp-mill` | `workshop` | 7×11×5 | `ground` | `gable north 7` | N/E/W doors, wide S cart door | Stone-walled (`edge stone`) ore-crushing and smithing hall: charcoal forge (`FG`, `▪`), anvil (`A`), and mold (`m`) at the north end; twin crushing stones (`Q`) linked by vertical spindles (`│`) and an overhead bevel-gear/axle shaft (`╬ ═ Φ`) under log tie beams (`T@y4`). |
| `millwright-hall` | `workshop` | 9×11×5 | `ground` | `gable north 9` | wide N & S cart doors, E/W doors | High clerestory carriage and gear-making workshop (`trades carpenter`) with three window tiers, twin overhead chandeliers (`@@y3`), overhead tie beams (`T@y4`), dual assembly benches, logs, boards, and display bench (`Y`). |
| `freight-depot` | `storage` | 9×11×4 | `ground` | `gable north 9` | wide N & S gates, E/W doors | Stone-walled drive-through wagon depot (`edge stone`) with opposite wide gates, separated crate/barrel/vessel/chest bays, clerestory windows, and weigh-in clerk's counter. |

## Recipes Added (`recipes/workshop-trades.txt`, `recipes/storage.txt`)

- `Sawmill shed` (`sawmill-shed`, `trade=carpenter`)
- `Stamp mill and foundry` (`stamp-mill`, `trade=smith`)
- `Millwright's hall` (`millwright-hall`, `trade=carpenter`)
- `Iron and axle works` (`millwright-hall` + `stamp-mill` + `freight-depot`, `trade=carpenter`)
- `Freight depot` (`freight-depot`)
- `Freight depot with sawmill` (`freight-depot` + `sawmill-shed`)

## Lessons & Reconciled Fixes

- **Corner pinch prevention:** Avoid placing L-shaped `KK` or `BB` double-blocks directly inside a 90° corner (`(1,1)` flanked by `(2,1)` and `(1,2)`), and keep at least one cardinal face of a corner firepit (`F@(1,1)` next to `G@(2,1)`) completely open so villagers can reach every station.
- **Port type symmetry:** Match `door` to `door` and `wide` to `wide` across connected bays (joining `sawmill-shed` north `door` into `freight-depot` west `door` port `3`).

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Sawmill shed|Stamp mill and foundry|Millwright's hall|Iron and axle works|Freight depot" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 707 modules in 36 categories, 193,879 block codes valid
  - **PASS** 92/92 buildings (6 recipes × 8 styles × 4 turns), **6/6** on gentle slope, gully, and cliff (**5/6** on steep slope)
  - **PASS** 138/138 procedural `Look` variants, 147/147 balconies/verandas, 176 wrong examples + 14 broken-building rejections
  - **PASS** Live builder rehearsal: **77/92** buildable without ladders (**5 of 6** recipes buildable today: `Freight depot`, `Freight depot with sawmill`, `Millwright's hall`, `Sawmill shed`, `Stamp mill and foundry`; `Iron and axle works` needs only `ladder`)
- Visually inspected `batch07-industrial-sheet.png`.
