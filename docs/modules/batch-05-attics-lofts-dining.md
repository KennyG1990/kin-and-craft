# Batch 05 — Attic, Loft, Dining & Kitchen Variety for Multi-Storey Homes

- **Branch / Base:** `gemini/modules` (after Batch 04 `cf9e159`)
- **Project 66 Spec:** [Batch 05 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358490960)
- **Theme:** Expand upper-storey, chalet-loft, dining, and baking-kitchen variety so live multi-storey village homes break away from repetitive single-ridge rectangles and offer household baking/milling kitchens alongside warm hearth dining rooms and bay breakfast nooks.
- **Architecture guide:** [attics-lofts-and-hearths.md](../architecture/attics-lofts-and-hearths.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `dormer-bedroom` | `attic` | 7×7×1 | `upper` | `gable east 7` | `1=door east`, `2=stairs down south must` | Cross-gable 2-bed attic mounted directly over `stair-hall`, rotating the ridge 90° and opening an east door to connect sideways across the upper floor. |
| `gable-study` | `attic` | 7×7×1 | `upper` | `gable north 7` | `1=door north`, `2=door south` | Stair-free under-rafter study and single guest bedroom with 3 bookshelves, desk, chair, chest, potted plant, and rugs; chains cleanly off `landing` or `attic-bedroom`. |
| `hearth-dining` | `dining` | 7×7×3 | `ground` | `gable north 7` | 4 centered doors | Compact square hearthside dining room with open firepit + chimney (`CF`), central 4-seat square table, chests, bookshelf, and upper shelves over furniture. |
| `bay-dining` | `dining` | 9×9×3 | `ground` | `gable north 7; gable east 5` | 3 centered doors (N/S/W) | Sunlit cross-gabled bay-window dining room with a main 3-seat table and a 2-seat breakfast table tucked inside the protruding eastern window bay. |
| `chalet-loft` | `loft` | 9×7×5 | `ground` | `gable east 7` | 3 doors (S/E/W) | Broad-fronted Alpine/timber chalet whose straight north-wall stairs climb to an eastern 2-bed sleeping gallery (`y=4`) overlooking the double-height hearth nave below. |
| `hearth-scullery` | `kitchen` | 7×7×3 | `ground` | `gable north 7` | 4 centered doors | Stone-floored household kitchen combining a firepit (`CF`), clay baking oven (`$` + dedicated chimney `C`), grain quern (`Q`), central prep table, grain vessels, barrel, and shelves. |

## Recipes Added (`recipes/home.txt`, `recipes/levels.txt`)

- `Wide chalet cottage` (`chalet-loft`)
- `Chalet with baking scullery` (`chalet-loft` + `hearth-scullery`)
- `Hearth dining cottage` (`hearth-dining` + `hearth-scullery` + `couple-bedroom`)
- `Bay dining house` (`bay-dining` + `hearth-scullery` + `master-bedroom`)
- `House with cross-gable attic` (`stair-hall` + `hearth-scullery` + `dormer-bedroom` + `hearth-dining`)
- `House with attic study` (`stair-hall` + `farm-kitchen` + `hearth-dining` + `landing` + 2× `gable-study`)

## Lessons & Reconciled Fixes

- **Clay ovens (`$`) require their own chimney (`C`):** `Check.cs` vents every firepit and clay oven separately; placing `C` directly behind `$` on the north exterior wall cleared all oven-smoke failures.
- **Exterior chimney placement on multi-port lofts:** Moving `chalet-loft`'s hearth chimney from the west door wall (`x=0`) to the south wall (`(1,6)`) guarantees any side-attached kitchen or wing never collides with the flue.
- **Zero bedroom walk-throughs & attic clearance:** Branching `gable-study` wings off `landing` keeps bedroom walk-throughs at `0 of 5`; keeping `(3,1)` open beside the stairwell rail in `dormer-bedroom` gives unobstructed circulation to both beds, chest, and desk.

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Wide chalet|Chalet with baking|Hearth dining|Bay dining|cross-gable attic|attic study" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 698 modules in 36 categories, 193,879 block codes valid
  - **PASS** 88/88 buildings (6 recipes × 8 styles × 4 turns), **0 of 5** bedroom walk-throughs, **6/6** on gentle slope, steep slope, gully, and cliff
  - **PASS** 132/132 procedural `Look` variants, 176 wrong examples + broken-building rejections, balconies/verandas
  - **PASS** Live builder rehearsal: 70/88 buildable without ladders (4/6 recipes buildable today: `Bay dining house`, `Chalet with baking scullery`, `Hearth dining cottage`, `Wide chalet cottage`; remaining 2 upper-attic recipes need only `ladder`)
- Visually inspected `batch05-residential-sheet.png`.
