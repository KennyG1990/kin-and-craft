# Batch 13 — Courtyards, Cloisters & Multi-Wing Town Squares

- **Branch / Base:** `gemini/modules` (after Batch 12 `dd895c2`)
- **Project 66 Spec:** [Batch 13 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358522451)
- **Theme:** Expand courtyard-centered multi-wing estates, open civic colonnade galleries, U-shaped courtyard villas, and high-raftered banquet halls using 100% vanilla Vintage Story block roles (`shared.json`).
- **Architecture guide:** [courtyards-and-cloisters.md](../architecture/courtyards-and-cloisters.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `pergola-court` | `outdoors` | 9×9×4 | `ground` | `sides yard` (timber pergola beams `T@y3`) | N, S, W, E doors | Paved stone garden court larger than 7×7 `outdoors/court`, with 4 corner pergola posts (`I`), overhead tie beams (`T@y3`), 4 soil herb/flower beds (`s` + `h`/`l`), benches (`a`), and a central 3×3 stone fountain basin (`w`) lit by 4 corner lanterns (`,`). |
| `colonnade-gallery` | `hall` | 5×11×4 | `ground` | `gable north 5` | N & S must doors, W door | High stone-floored civic gallery (`connects hallway`, `sides open`) with windowed solid west wall and open pillared east arcade (`I` + `f`), planters (`j`), benches (`a`), overhead tie beams (`T@y3`), and twin hanging chandeliers (`@@2,3 @@2,7`). |
| `courtyard-villa` | `living` | 13×11×3 | `ground` | 3-wing U-shaped gable (`0,0..12,4`, `0,4..4,10`, `8,4..12,10`) | N, W, E doors + open S court | Self-contained three-wing family villa (`sides open`, `inner walls`): sunlit hearth parlour across the north wing and two independent 2-bed private bedroom wings left and right opening onto the central U-court (0 bedroom walk-throughs, buildable today). |
| `banquet-hall` | `community` | 11×15×5 | `ground` | `gable north 11` | wide S doors, shut N kitchen door, W & E doors | Grand stone-floored festival nave (`high 5`) with north dais & hearth (`CF`), twin parallel long banquet tables seating 10 across a central cross-aisle, tall 3-storey clerestory windows, triple overhead beams (`T@y4`), and triple hanging chandeliers (`@`). |

## Recipes Added (`recipes/{outdoors,hall,home,community}.txt`)

- `Estate around a pergola court` (`pergola-court` + `hearth-alcove` + `hearth-scullery` + `corner-bedroom` + `small-store`)
- `Civic colonnade square` (`colonnade-gallery` + `guildhall` + `apothecary` + `pergola-court`)
- `Courtyard family villa` (`courtyard-villa`, `people=4 private=yes`)
- `Village banquet hall` (`banquet-hall`)
- `Banquet hall with colonnade` (`banquet-hall` + `colonnade-gallery` + `farm-kitchen`, `trade=cook`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Estate around a pergola court|Civic colonnade square|Courtyard family villa|Village banquet hall|Banquet hall with colonnade" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 733 modules in 36 categories, 193,879 block codes valid
  - **PASS** 80/80 level buildings (5 recipes × 8 styles × 4 turns)
  - **NOTE** 0 of 1 buildings with beds have bedroom walk-throughs (`Courtyard family villa` clean)
  - **PASS** 120/120 procedural `Look` variants, 158/158 balconies/verandas, 176 wrong + 11 broken-building rejections
  - **PASS** Live builder rehearsal: **48/48** buildable today (`Banquet hall with colonnade`, `Courtyard family villa`, `Village banquet hall`), plus **16/16** above-ground completion for the two `pergola-court` compounds
- Visually inspected `batch13-courtyards-sheet.png` across `brick-tile`, `mudbrick-flat`, `dressed-stone`, and `timber-stone` (crisp U-courtyard silhouette in both pitched and flat-roof styles, open pergola fountain courtyard, clean triple chandeliers hung directly beneath beams).

## After-Action Note

- **Routine / Lesson:** Every hanging chandelier (`@`) must sit directly under a solid overhead beam (`T`) or ceiling block at `y+1`. For `sides open` U-shaped multi-wing modules (`courtyard-villa`), leaving the open central yard as space (` `) in `map` cleanly excludes it from roof coverage across all 8 styles (including `mudbrick-flat` and `dressed-stone`) while keeping the villa 100% buildable today.
