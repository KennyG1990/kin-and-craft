# Batch 02 — Live-Builder Residential Living, Bedroom & Empty-Shell Variety

- **Branch / Base:** `gemini/modules` (after Batch 01 `fb5014f`)
- **Project 66 Spec:** [Batch 02 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358489967)
- **Theme:** Expand the small residential pools (`living`, `bedroom`, `empty`) that live NPC builders (`Architect.cs`) directly select and combine when thinking of village houses.
- **Architecture guide:** [izba-and-bay-homes.md](../architecture/izba-and-bay-homes.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `hearth-alcove` | `living` | 9×9×3 (L) | `ground` | `gable north 5` + `gable east 5` | 4 centered doors | L-shaped living room (`firepit: 1`, `chest: 2`, `bed: 0`): reading alcove in north wing, hearth + seating in east wing, bends houses around sheltered dooryards. |
| `stove-hall` | `living` | 7×9×3 | `ground` | `gable north 7` | 4 centered doors | Slavic *izba*-inspired central chimney (`C` at `(3,3)` rising straight through the ridge) + hearth (`F` at `(3,4)`) with full 360° circulation (`bed: 0`, `firepit: 1`, `chest: 2`). |
| `veranda-cottage` | `living` | 7×7×3 | `ground` | `gable north 7` | 4 centered doors | Cozy 2-bed couple's one-room home (`bed: 2` side-by-side, `firepit: 1`, `chest: 2`) with side-wall chimney and sunlit table nook; pairs cleanly with `around veranda`. |
| `corner-bedroom` | `bedroom` | 9×9×3 (L) | `any` | `gable north 5` + `gable east 5` | 4 doors (3 `shut`) | L-shaped couple's bedroom (`bed: 2` double, `chest: 2`) with reading desk in short wing; works ground or upstairs. |
| `bay-bedroom` | `bedroom` | 9×9×3 (bay) | `ground` | `gable north 7` + `gable east 5` | 3 doors (2 `shut`) | 3-bed family bedroom (couple double + single) with a protruding 5-wide cross-gabled bay window housing a desk, chair, and planter. |
| `empty-t` | `empty` | 11×9×3 (T) | `ground` | `gable east 5` + `gable north 5` | 4 centered doors | T-shaped unfurnished shell (`empty: 39`, all 10 trades, Handwork-only blocks) for live-furnished T-shaped homes and workshops. |

## Recipes Added (`recipes/home.txt`, `recipes/empty.txt`)

- `Corner hearth house for four` (`hearth-alcove` + `corner-bedroom` + `twin-bedroom`, `private=yes`)
- `Izba with a sunlit bay` (`stove-hall` + `bay-bedroom` + `pantry`, `private=yes`)
- `Couple's veranda cottage` (`veranda-cottage` + `around veranda a south`)
- `Stove hall with twin wings` (`stove-hall` + `corner-bedroom` + `bay-bedroom`, `private=yes`)
- `Empty T-shape` (`empty-t`)

## Lessons & Reconciled Fixes

- **Bay cell trap:** In `bay-bedroom`, placing a chair at `(6,4)` between tables at `(7,3)` and `(7,5)` stranded a 1-cell gap at `(7,4)`. Moving the table to `(7,4)` with chair at `(7,3)` and planter at `(7,5)` opened every free cell cleanly.
- **Inline 5-wide gable alignment:** Joining `twin-bedroom` to a 5-wide gable end requires its centered port `4` (not off-center port `2`).
- **Parallel 7-wide roofs:** Two `gable north 7` modules (`stove-hall` + `bay-bedroom`) join cleanly end-to-end along their ridges (`a.1` to `b.2`), whereas side-to-side creates a refused gutter.

## Verification & Visual Inspection

- `modules.exe --only "Corner hearth house|Izba with|Couple's veranda|Stove hall|Empty T-shape" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 80/80 buildings (5 recipes × 8 styles × 4 turns), 0 bedroom walk-throughs
  - **PASS** 120/120 procedural `Look` variations
  - **PASS** 129 balconies/verandas across 53 house shapes
  - **PASS** 176 wrong examples + 19 single-block damage checks refused
  - **PASS** 64/64 live builder rehearsals (0 scaffolding left behind, max 21 footholds)
- `modules.exe --random 0 --do rooms`: **PASS** 9 empty rooms fit all 77 named trades (`empty-t` fits all 10).
- `modules.exe --homes 1 --threads 6`: **PASS** all 282 generated houses obey all 7 house rules, 68/68 grow cleanly, 24 villages keep their yards, 0 issues involving Batch 02 modules.
- **Architect cost insight for future residential batches:** `Architect.Estimate(b)` (`rim*3 + ground*1.2`) strongly rewards compact footprints (`5×7`, `7×7`, `7×9`, and compact varied `empty` shells) when villagers choose home rooms live. Include compact-footprint variants in Batch 05+.
- Visually inspected `batch02-residential-sheet.png`: ridge-center chimney on `stove-hall`, protruding cross-gabled bay on `bay-bedroom`, clean U/L/T valleys across all 5 styles.
