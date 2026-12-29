# Batch 16 — Multi-Storey Townhouses, Shop-Houses & Urban Row Homes

- **Branch / Base:** `gemini/modules` (after Batch 15 `80fe1dc`)
- **Project 66 Spec:** [Batch 16 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358533475)
- **Theme:** Expand dense market-town streetscapes with two-storey glazed live-above shop-houses, hip-roofed corner townhouses, and three-storey Hanseatic guild rowhouses using 100% vanilla Vintage Story block roles (`shared.json`).
- **Architecture guide:** [urban-townhouses.md](../architecture/urban-townhouses.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `merchant-shophouse` | `loft` | 7×11×7 | `ground` | `gable north 7` | N, S, W, E doors | Glazed two-storey street shop-house (`g@1-2,10 g@4-5,10` on `y1–y2`) with front display stands (`Y`), wooden shop counter (`tt`), chair (`a`), back hearth (`CF`), and east-wall stairs (`^`) climbing to a 2-bed family loft; buildable today. |
| `baker-shophouse` | `loft` | 7×11×7 | `ground` | `gable north 7` | N, S, W, E doors | Live-above village bakery (`trades baker`) with glazed bread-front window, clay oven (`$`) vented by west chimney (`C@0,3`), flour barrel (`B`), crocks (`v`), bread counter, and baker's 2-bed family loft above; buildable today. |
| `corner-townhouse` | `loft` | 9×9×7 | `ground` | `hip 9` | N, S, W, E doors | Hip-roofed dual-frontage corner burgher house (`inner walls`) with ground parlour, hearth (`CF`), and south-wall stairs (`>`) rising to a landing opening onto two separate private twin bedrooms (`4` beds, 0 walk-throughs); buildable today. |
| `stepped-rowhouse` | `loft` | 7×9×11 | `ground` | `gable north 7` | N, S, W, E doors | Tall three-storey Hanseatic narrow townhouse (`underfoot stone`) with ground store, middle hearth dining hall over a stone fireproof pad (`O` on `map3`), and sunlit 3-bed top garret (`map8`), with banded windows on all 3 storeys passing `Bare.Check`. |

## Recipes Added (`recipes/home.txt`)

- `Merchant shop-house` (`merchant-shophouse`, `people=2`)
- `Baker's shop-house` (`baker-shophouse`, `people=2 trade=baker`)
- `Corner townhouse with bakery wing` (`corner-townhouse` + `baker-shophouse`, `people=6 trade=baker`)
- `Corner burgher townhouse` (`corner-townhouse`, `people=4 private=yes`)
- `Three-storey guild rowhouse` (`stepped-rowhouse`, `people=3`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Merchant shop-house|Baker's shop-house|Corner townhouse with bakery wing|Corner burgher townhouse|Three-storey guild rowhouse" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 745 modules in 36 categories, 193,879 block codes valid
  - **PASS** 80/80 level buildings (5 recipes × 8 styles × 4 turns), 5/5 on gentle slope, steep slope, gully, and cliff
  - **NOTE** 0/1 bedroom walk-throughs (`Corner burgher townhouse` clean)
  - **PASS** 120/120 procedural `Look` variants, 170/170 balconies/verandas, 176 wrong + 22 broken-building rejections
  - **PASS** Live builder rehearsal: **3 of 5 recipes buildable today** (`Baker's shop-house`, `Corner burgher townhouse`, `Merchant shop-house`; 64/80 today + 16 ladder-assisted)
- Visually inspected `batch16-townhouses-sheet.png` across `timber-stone`, `brick-tile`, and `dressed-stone` (crisp glazed shopfronts, seamless hip-to-gable corner-bakery roofline, dramatic 3-storey cutaway).

## After-Action Note

- **Routine:** Parallel same-ridge gabled shop-houses (`gable north 7`) cannot join side-by-side without forming a valley gutter; pairing gabled `baker-shophouse` cleanly onto hip-roofed `corner-townhouse` (`Corner townhouse with bakery wing`) creates a gutter-free high-street corner complex.
