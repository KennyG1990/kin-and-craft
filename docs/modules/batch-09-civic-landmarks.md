# Batch 09 — Civic Landmarks: Guildhall, Market Arcade, Alms Hall & Bell Tower

- **Branch / Base:** `gemini/modules` (after Batch 08 `936f9ba`)
- **Project 66 Spec:** [Batch 09 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358506105)
- **Theme:** Add four village-center civic and commercial focal structures — a craft guildhall, a covered market arcade, a charitable alms hostel, and a 20-block civic belfry — passing the 715+ module / 500-recipe milestone.
- **Architecture guide:** [civic-landmarks.md](../architecture/civic-landmarks.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `guildhall` | `community` | 9×13×5 | `ground` | `gable north 9` | wide S doors, N/E/W doors | High clerestory council and craft-guild chamber (`underfoot stone`) with ceremonial double doors, north master's head table & archive shelves, craft display benches (`Y`), west hearth (`CF`), twin overhead chandeliers (`@@y3`), and log tie beams (`T@y4`). |
| `market-arcade` | `community` | 7×11×4 | `ground` | `gable north 7` | open N & S ends (`sides open`) | Timber-pillared pedestrian market colonnade on stone floor lined with display benches (`Y`), counters (`t`), cloth bolts (`u`), barrels (`B`), crates (`K`), crocks (`v`), and chests under hanging chandeliers (`@@y2`). |
| `alms-hall` | `community` | 7×11×3 | `ground` | `gable north 7` | 4 centered doors | Warm village charity & traveler hostel with 4 tidy north beds, central aisle, south hearth (`CF`), communal soup table (`ta`), flowers (`j`), books (`k`), and upper wall shelves over chests. |
| `bell-tower` | `tower` | 9×9×20 | `ground` | `cap hip 1-7,1-7 15` | `1=path south path` | Civic belfry whose banded masonry shaft (`=` floor courses at `y=4, 8` and four-sided windows satisfying `Bare.Check` `#590`) winds around a stone core to a pillared open belfry (`y=12–13`) and hanging bell chandelier (`@@y14`) suspended from an oak bell beam (`T@y15`). |

## Recipes Added (`recipes/community.txt`, `recipes/tower.txt`)

- `Craft guildhall` (`guildhall`)
- `Guildhall with apothecary wing` (`guildhall` + `apothecary`)
- `Covered market arcade` (`market-arcade`)
- `Village alms hall` (`alms-hall`, `people=4`)
- `Village bell tower` (`bell-tower`)

## Lessons & Reconciled Fixes

- **Stair headroom at corner turns into upper galleries:** When a stair turns 90° from a `y=8` corner landing (`(6,8,6)`) onto a `y=9` step (`<@(5,9,6)`), leave `(6,11,6)` open (`.` in `map11`) so the climber has 3 full blocks of headroom (`y=9, 10, 11`) on the turn, and fence the north side of the extended cutout at `z=5` (`f.fffff.`).
- **Port clearance behind council chairs:** Offsetting `guildhall` north port `2` to `(2,0)` (`##2######`) keeps the master's centered chair `(4,1)` and head table completely clear of the doorway.

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Craft guildhall|Guildhall with apothecary|Covered market arcade|Village alms hall|Village bell tower" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 717 modules in 36 categories, 193,879 block codes valid
  - **PASS** 80/80 buildings (5 recipes × 8 styles × 4 turns), **5/5** on gentle slope, gully, and cliff (**4/5** on steep slope)
  - **PASS** 8/8 `Bare.Check` (`bell-tower` has no bare upper exterior wall patch > 4×3)
  - **PASS** 120/120 procedural `Look` variants, 151/151 balconies/verandas, 176 wrong examples + 10 broken-building rejections
  - **PASS** Live builder rehearsal: **62/64** buildable without ladders (**3 of 5** recipes buildable today: `Covered market arcade`, `Craft guildhall`, `Village alms hall`; plus **8/8** above-ground on `Village bell tower` with `path`/`dig`)
- Visually inspected `batch09-civic-sheet.png`.
