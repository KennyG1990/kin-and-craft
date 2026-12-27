# Batch 27 — High-Altitude Mountain & Hillside Architecture

- **Project 66 Draft:** `[MODULES] Batch 27 — High-Altitude Mountain & Hillside Architecture` (`PVTI_lAHODy9vBc4BvnC4zhVlOTE`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guide:** [mountain-and-hillside.md](../architecture/mountain-and-hillside.md)

## Added Modules (`+4`, library total: `789`)

| Module | Category | Land / Storey | Footprint & Features |
|---|---|---|---|
| `mountain/cliff-monastery` | `mountain` | `rock` (`land=cliff`) | `10×10`, `high 4`, four living-rock piers, twin altars, 2-tier library shelves, four reading bays, 8 wall sconces |
| `mountain/ore-gallery` | `mountain` | `rock` (`land=cliff`) | `10×10`, `high 4`, timber-shored mine gallery with overhead crossbeams (`y3`), vented bloomery (`!` + `U` flue + `C` chimney), coal heaps, ore crates, molds, assay table |
| `hillside/vineyard-press` | `hillside` | `ground` (`land=steep-slope`) | `9×9`, `high 7`, `roof gable north 9`, lower stone cask cellar (`1` south) + interior stair to sunlit twin-press upper loft (`2` north) |
| `hillside/stepped-granary` | `hillside` | `ground` (`land=steep-slope`) | `7×9`, `high 7`, `roof gable north 7`, lower stone root cellar (`1` south) + interior stair to dry upper grain & hay loft (`2` north) |

## Added Recipes (`+5`, library total: `589`)

1. **Cliff monastery** (`people=2`, `land=cliff`) — `mountain-gate` + `cliff-monastery` + `rock-archive` + `rock-chamber`
2. **Mountain mining gallery** (`people=2`, `trade=smith`, `land=cliff`) — `mountain-gate` + `ore-gallery` + `rock-smithy` + `crossing-with-a-light-shaft` + `rock-larder` + `rock-chamber`
3. **Grand mountain cloister** (`land=cliff`) — `mountain-gate` + `cliff-monastery` + `crossing-with-a-light-shaft` + `rock-larder` + `rock-passage` + `ore-gallery`
4. **Hillside vineyard press** (`land=steep-slope`) — `vineyard-press` (`out a.1 a.2`)
5. **Stepped hillside granary** (`land=steep-slope`) — `stepped-granary` (`out a.1 a.2`)

## Validation Evidence

- `modules.exe --threads 6 --only "Cliff monastery|Mountain mining gallery|Grand mountain cloister|Hillside vineyard press|Stepped hillside granary" --random 0 --do level,land,looks,around,wrong,bare,builder`
  - **PASS** `789 modules in 36 categories and 12 styles can be read`
  - **PASS** `269838 block codes` verified across all 12 regional styles
  - **PASS** `120 buildings from 5 recipes for uneven ground find a place there` (0 errors across all 12 styles and orientations)
  - **PASS** `176 wrong examples`, `52 fronts`, `184 balconies/verandas`
- Visual inspection of `batch27-mountain-sheet.png` (exteriors + cutaways across `dressed-stone`, `copper-ashlar`, `timber-redwood`, `plaster-terracotta`, `sandstone-cream`).
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
