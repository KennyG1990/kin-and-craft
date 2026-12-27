# Batch 20 — Grand Civic Institutions, Bathhouse, Amphitheatre & Observatory

- **Branch / Base:** `gemini/modules` (after Batch 19 `7b691eb`)
- **Project 66 Spec:** [Batch 20 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358894349)
- **Theme:** Add monumental, reusable village landmarks — a colonnaded Roman-style steaming bath hall, an open stone village amphitheatre, a 15-block astronomical observatory tower, and a lofty collegiate scriptorium hall — using 100% vanilla Vintage Story block roles (`shared.json`).
- **Architecture guide:** [grand-civic-institutions.md](../architecture/grand-civic-institutions.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `thermal-bathhouse` | `community` | 11×11×5 | `ground` | `hip 11` | N, S, E, W doors | Vaulted hip-roofed stone bath hall (`underfoot stone`, `edge stone`) around a 5×5 recessed steaming pool (`w@3-7,3-7`) with four tall stone columns rising from the pool corners (`%@3,3`, `%@7,3`, `%@3,7`, `%@7,7`) to carry tie beams and a central chandelier, leaving a wide 2-block ambulatory all around. |
| `village-amphitheatre` | `outdoors` | 11×11×4 | `ground` | open (`sides yard`) | `1=path south path` | Semi-circular stepped stone civic performance and assembly bowl with three raised stone seating tiers around a paved stage floor, speaker's hearth brazier (`F`), corner lanterns, and open sky sightlines. |
| `observatory-tower` | `tower` | 9×9×15 | `ground` | open sky deck (`sides yard`) | `1=path south path` | Tall banded stone-and-glass astronomical tower with an entry archive chest (`c`), core-wrapped ascending stair framed by tall glass shafts (`g`), and an open stone-parapeted sky-watching deck (`map12`) with central sighting pier, desk (`at`), star-chart bookshelf (`k`), and corner lanterns (`,`). |
| `scriptorium-hall` | `community` | 11×13×5 | `ground` | `gable north 11` | N (`shut`), S, E, W doors | Lofty stone-walled collegiate hall (`underfoot stone`, `edge stone`) with two-tier perimeter bookshelves (`k`), six copying desks (`at`/`ta`) along a clerestory nave, north master's lectern (`a` + `ttt`), hearth (`CF`), twin chandeliers (`@`), and buildable-today live builder support. |

## Recipes Added (`recipes/community.txt`, `recipes/outdoors.txt`, `recipes/tower.txt`)

- `Grand thermal bathhouse` (`thermal-bathhouse`)
- `Village stone amphitheatre` (`village-amphitheatre`)
- `Scholar's observatory tower` (`observatory-tower`)
- `College scriptorium hall` (`scriptorium-hall`)
- `Collegiate cloister and scriptorium` (`scriptorium-hall` + `hall/colonnade-gallery` + `outdoors/pergola-court` + `community/village-archive`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Grand thermal bathhouse|Village stone amphitheatre|Scholar's observatory tower|College scriptorium hall|Collegiate cloister and scriptorium" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 761 modules in 36 categories, 193,879 block codes valid
  - **PASS** 80/80 level buildings across 8 styles × 4 directions, 120/120 look variations, 0 bare walls, 176 wrong examples rejected
  - **PASS** Live builder rehearsal: **16/16** buildable today (`College scriptorium hall`), plus **32/32** above-ground completion (0 ladders needed)
- Visually inspected `batch20-civic-sheet.png` across `dressed-stone`, `timber-stone`, and `brick-tile`.

## After-Action Note

- **Routine:** Placing the four structural columns at the recessed corners of the `thermal-bathhouse` pool (`(3,3)`, `(7,3)`, `(3,7)`, `(7,7)` anchored on stone beneath `w`) both creates an authentic Roman impluvium look and opens an unobstructed 2-block ambulatory around the entire hall.
