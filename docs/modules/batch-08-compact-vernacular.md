# Batch 08 — Compact Live-Builder Vernacular Homes & Empty Shells

- **Branch / Base:** `gemini/modules` (after Batch 07 `30a0e40`)
- **Project 66 Spec:** [Batch 08 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358506049)
- **Theme:** Maximize live-village residential silhouette variety by targeting compact footprints (`5×7`, `5×9`, `7×7`, `7×9`, and nimble L/bay empty shells) optimized for `Architect.Estimate` (`rim * 3 + ground * 1.2`), drawn from Nordic, East Asian, and Low Countries vernaculars.
- **Architecture guide:** [compact-vernacular-homes.md](../architecture/compact-vernacular-homes.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `empty-corner` | `empty` | 9×9×3 | `ground` | `gable north 5; gable east 5` | 4 doors | Compact L-shaped starter shell (`empty 33`, **45% smaller** than `empty-l`'s 60) supporting all 10 trades (`builder`, `arborist`, `weaver`, `carpenter`, `miller`, `cook`, `baker`, `smith`, `glass`, `potter`). |
| `empty-bay` | `empty` | 9×9×3 | `ground` | `gable north 7; gable east 5` | 3 centered doors (N/S/W) | Sunlit eastern cross-gable bay shell (`empty 41`) supporting all 10 trades for bright workshops and bay-fronted homes. |
| `stave-cottage` | `living` | 7×7×4 | `ground` | `gable north 7` | 4 centered doors | Compact Nordic timber-post cottage with full-height corner posts (`I`), steep `high 4` eaves, overhead tie beams (`T@y3`), central chimney & firepit (`C@3,2`, `F@3,3`), 2 beds, table, and chests. |
| `engawa-house` | `living` | 7×9×3 | `ground` | `gable north 7` | N/E/W doors + open S veranda | East Asian veranda-fronted home (`sides open`, `inner walls`): enclosed 2-bed hearth room opening south onto a deep sheltered plank `engawa` porch (`floor =@0-6,6-8`) with bench, plant, and porch lantern. |
| `narrow-townhouse` | `living` | 5×9×4 | `ground` | `gable north 5` | 4 centered doors | Narrow Low Countries burgher cottage (`45 sq blocks`, `high 4`) with tall 2-block twin gable windows (`y=1..2`), overhead beams, hearth, 2 beds, bookshelf, and desk. |
| `alcove-bedroom` | `bedroom` | 5×7×3 | `any` | `gable north 5` | 4 centered doors | Ultra-compact `35 sq block` 2-bed private sleeping wing (`storey: any`) with desk, chair, bookshelf, rug, and chest with upper wall shelf; joins `narrow-townhouse` end-to-end. |

## Recipes Added (`recipes/empty.txt`, `recipes/home.txt`)

- `Empty compact corner` (`empty-corner`)
- `Empty bay room` (`empty-bay`)
- `Nordic stave cottage` (`stave-cottage`, `people=2`)
- `Engawa veranda house` (`engawa-house`, `people=2`)
- `Narrow burgher townhouse` (`narrow-townhouse`, `people=2`)
- `Burgher townhouse with alcove wing` (`narrow-townhouse` + `alcove-bedroom`, `people=4 private=yes`)

## Lessons & Reconciled Fixes

- **Avoid recessed `floor O` on starter homes:** Dropping `floor O@2-4,2-4` from `stave-cottage` removed the `dig` requirement in `Builder`, making **5 of 6** Batch 08 recipes (`Burgher townhouse with alcove wing`, `Empty bay room`, `Empty compact corner`, `Narrow burgher townhouse`, `Nordic stave cottage`) buildable today without digging (`Engawa veranda house` needs only `dig` for its recessed porch planks `floor =@0-6,6-8`).
- **Interior circulation past double beds:** In a 5-wide interior (`x=1..5`) with beds flanking both walls (`x=1` and `x=5`), keep `x=2` completely open through `z=3` (`3..ta.2`) so villagers walk freely between the front veranda door and both north sleeping berths.

## Verification & Visual Inspection

- `modules.exe --threads 6 --do rooms`:
  - **PASS** 11 empty rooms are big enough for all **97 trades** they name (`empty-corner` + `empty-bay` verified across all 10 trades each)
- `modules.exe --threads 6 --only "Empty compact corner|Empty bay room|Nordic stave cottage|Engawa veranda house|Narrow burgher townhouse|Burgher townhouse with alcove" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 713 modules in 36 categories, 193,879 block codes valid
  - **PASS** 96/96 buildings (6 recipes × 8 styles × 4 turns), **0 of 1** bedroom walk-throughs, **6/6** on gentle slope, steep slope, gully, and cliff
  - **PASS** 144/144 procedural `Look` variants, 152/152 balconies/verandas, 176 wrong examples + 19 broken-building rejections
  - **PASS** Live builder rehearsal: **80/80** buildable today (**5 of 6** recipes buildable today + **8/8** above-ground on `Engawa veranda house` once `dig` is known)
- Visually inspected `batch08-vernacular-sheet.png`.
