# Batch 21 — Agricultural Kilns, Creamery & Smokehouse Compounds

- **Branch / Base:** `gemini/modules` (after Batch 20 `4221ff0`)
- **Project 66 Spec:** [Batch 21 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358916587)
- **Theme:** Add four specialized harvest and livestock processing structures — a two-storey hop/grain oast kiln, a spring-cooled butter creamery, a curing smokehouse with fenced brining yard, and a heavy timber root-and-hay barn — using 100% vanilla Vintage Story block roles (`shared.json`).
- **Architecture guide:** [agricultural-processing.md](../architecture/agricultural-processing.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `oast-kiln` | `farm` | 9×9×7 | `ground` | `hip 9` | S, E, W doors | Two-storey stone malt/hop drying kiln (`underfoot stone`, `edge stone`) with north drying hearth (`CF`), wall-hugged stair climbing to a fenced upper drying loft (`map4`) loaded with bales and grain crates; **buildable today**. |
| `creamery-dairy` | `farm` | 9×9×4 | `ground` | `gable north 9` | N, S, E, W doors | Cool stone butterhouse (`underfoot stone`, `edge stone`) built around a recessed spring-water cooling trough (`floor w@3-5,2`), twin butter churns (`;`), north cheese shelves (`S`), barrels, and a central salting table under a chandelier (`@`). |
| `root-barn` | `farm` | 9×11×7 | `ground` | `gable north 9` | S wide cart bay; N, W, E doors | Tall timber harvest barn (`underfoot stone`) with wide south cart doors, cool root crates and crocks below, hay bales, and an indoor wall-hugged stair rising to a railed hayloft (`map4`); **buildable today**. |
| `smokehouse-yard` | `barn` | 9×11×6 | `ground` | `cap gable east` (`sides yard`, `covered`) | `1=path south` | Enclosed stone curing chamber with corner hearth + full-height chimney (`CF`), overhead curing rafters (`T`), and a fenced front brining yard with salting table, salt barrels, and south fence gate (`Γ`). |

## Recipes Added (`recipes/farm.txt`, `recipes/barn.txt`)

- `Hop and grain oast house` (`oast-kiln`)
- `Stone creamery and butterhouse` (`creamery-dairy`)
- `Timber hay and root barn` (`root-barn`)
- `Curing smokehouse and brining yard` (`smokehouse-yard`)
- `Village harvest and dairy farmstead` (`root-barn` + `hall/entry-hall` + `oast-kiln` + `creamery-dairy`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Hop and grain oast house|Stone creamery and butterhouse|Timber hay and root barn|Village harvest and dairy farmstead|Curing smokehouse and brining yard" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 765 modules in 36 categories, 193,879 block codes valid
  - **PASS** 80/80 level buildings across 8 styles × 4 directions, 120/120 look variations, 0 bare walls, 176 wrong examples rejected
  - **PASS** Live builder rehearsal: **32/32** buildable today (`Hop and grain oast house`, `Timber hay and root barn`), 0 ladders needed
- Visually inspected `batch21-agriculture-sheet.png` across `dressed-stone`, `timber-stone`, `log-shingle`, `thatch-cobble`, and `brick-tile`.

## After-Action Note

- **Routine:** Two same-height `high 7` farm buildings (`root-barn` + `oast-kiln`) joined directly side-by-side form a roof gutter; bridging them via a 5-wide `hall/entry-hall` creates a crisp courtyard farmstead with zero roof valley across all 8 styles.
