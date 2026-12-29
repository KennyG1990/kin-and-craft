# Batch 06 — Watershed & Wild Pulse: Watermills, Wharf Stores, Coaching Inns & Hunter Lodges

- **Branch / Base:** `gemini/modules` (after Batch 05 `b6fd3a2`)
- **Project 66 Spec:** [Batch 06 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358491279)
- **Theme:** Expand waterside industry (**Watershed**), roadside hospitality, and frontier hunting/curing (**Wild Pulse**) with 5 vanilla-block modules and 6 recipes, including full `gully` / `gully-back` brook-and-shoreline validation.
- **Architecture guide:** [watershed-and-frontier.md](../architecture/watershed-and-frontier.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `watermill-house` | `gully` | 7×13×5 | `ground` | `gable north 7` | N/S doors (`land=gully foot=posts`) | Stone-walled brook-straddling mill (`trades miller`) with twin querns (`Q`) driven by vertical spindles (`│`) linked by an overhead bevel-gear (`╬` / `gear north`) and axle (`═`) train under log tie beams (`T@y4`). |
| `wharf-store` | `gully` | 9×7×3 | `ground` | `gable east 7` | wide N cart door (`land=bay foot=posts`) | Harbor wharf warehouse on pilings: dry timber store and wide north cart entrance sit on the flat bank (`bbb`) while a covered timber unloading deck (`z=5..6`, `inner walls`) extends over deep bay water (`www`). |
| `coaching-inn` | `community` | 9×11×7 | `ground` | `gable north 9` | 4 doors | Self-contained 2-storey traveler's inn: ground taproom with open-ended bar, barrels, dining tables, and hearth (`CF`), plus internal stairs to a railed upper landing serving **2 private 2-bed guest rooms** (4 beds, 0 walk-throughs). |
| `hunters-lodge` | `living` | 7×9×3 | `ground` | `gable north 7` | 4 centered doors | Wild Pulse frontier hunter's cabin for 2: beds, hearth rug, stone hearth (`CF`), skinning/dining bench, cured hides (`▧`), salted-meat barrels, wall tool racks (`(`/`)`), and shelves over chests. |
| `game-larder` | `storage` | 5×7×3 | `any` | `gable north 5` | N/S/W doors | Compact stone-walled cool store for venison barrels, sealed crocks, cured hides (`▧`), hanging racks, and wall shelves; joins `hunters-lodge`, `butchers-shop`, or kitchens. |

## Recipes Added (`recipes/gully.txt`, `recipes/community.txt`, `recipes/home.txt`)

- `Watermill over the brook` (`watermill-house`, `trade=miller land=gully foot=posts`)
- `Riverside wharf store` (`wharf-store`, `land=bay foot=posts`)
- `Coaching inn` (`coaching-inn`, `people=4 trade=cook`)
- `Coaching inn with baking scullery` (`coaching-inn` + `hearth-scullery`, `people=4 trade=cook`)
- `Hunter's lodge` (`hunters-lodge`, `people=2`)
- `Hunter's lodge with game larder` (`hunters-lodge` + `game-larder`, `people=2`)

## Lessons & Reconciled Fixes

- **Mechanical power-chain rule (`Mills.cs`):** Every `Turns` block (`sail`, `axle`, `spindle`, `gear`) must connect at every open end (`Ends(p)`) to a matching mate, or `Check.cs` rejects it as `turns nothing`. Pairing twin millstones (`Q` + `│`) via overhead `gear south` (`╬`) + `axle south` (`═`) + `gear north` (`sign Φ gear north`) creates a valid closed mechanical transmission inside a watermill without needing windmill sails.
- **Sconce wall-mounting direction:** `↑` (`sconce north`) mounts against the south wall behind it (`z+1`), whereas `↓` (`sconce south`) mounts against the north wall (`z-1`).
- **Shoreline orientation (`Waters.cs` / `Land.cs`):** Both `bay` and `lake` test fixtures place dry bank (`b`) to the north (`z < 0`) and open water (`w`) to the south (`z >= 0`), and `bay` drops away immediately for waterfront buildings. Orienting `wharf-store` with `bbb` north and `www` south on `land=bay foot=posts` eliminated hillside burial and raised `Builder` completion on `wharf-store` from 0/8 to 8/8.

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Watermill over the brook|Riverside wharf store|Coaching inn|Hunter's lodge" --random 0 --do level,land,looks,around,wrong,bare,builder`:
  - **PASS** 703 modules in 36 categories, 193,879 block codes valid
  - **PASS** 64/64 level buildings (4 recipes × 8 styles × 4 turns), **0 of 2** bedroom walk-throughs, **4/4** on gentle slope, steep slope, gully, and cliff
  - **PASS** 32/32 uneven-ground brook & bayshore buildings (`Watermill over the brook` on `gully`, `Riverside wharf store` on `bay`)
  - **PASS** 96/96 procedural `Look` variants, 143/143 balconies/verandas, 176 wrong examples + 15 broken-building rejections
  - **PASS** Live builder rehearsal: **4 of 6** buildable today (`Coaching inn`, `Hunter's lodge`, `Hunter's lodge with game larder`, `Watermill over the brook`), plus **8/8** above-ground completion on `Riverside wharf store` with `dig` (0 order-of-work stalls)
- Visually inspected `batch06-watershed-frontier-sheet.png`.
