# Batch 34 — Woodland Timber Crafts & Alpine Waystations (Edge & Sinew / Wild Pulse)

- **Project 66 Draft:** `[MODULES] Batch 34 — Woodland Timber Crafts & Alpine Waystations (Edge & Sinew / Wild Pulse)` (`PVTI_lAHODy9vBc4BvnC4zhVoJiA`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guide:** [woodland-crafts.md](../architecture/woodland-crafts.md)

## Added Modules (`+4`, library total: `817`)

| Module | Category | Storey / Features |
|---|---|---|
| `living/foresters-stead` | `living` | `9×10`, `high 7`, `roof gable north 9`, stone hearth & timber-stacking workshop below + interior stair to bright 3-bed woodland sleeping loft above |
| `workshop/fletchers-lodge` | `workshop` | `7×9`, `roof gable north 7`, Edge & Sinew bowyer & fletcher's studio with bow-staves, bowstring hide, arrow/feather crates, tool racks, fletching bench & display stand |
| `workshop/charcoal-burners-hut` | `workshop` | `7×7`, `roof gable north 7`, `underfoot stone`, woodland charcoal burner's lodge with corner hearth, charcoal piles, firewood logs, tool rack, tally bench & barrels |
| `outpost/mountain-waystation` | `outpost` | `9×9`, `high 5`, `roof hip 9`, `underfoot stone`, `edge stone`, thick-walled alpine pass stone shelter with north hearth, 2 traveler bunks, stew table, provisions & chandelier |

## Added Recipes (`+5`, library total: `625`)

1. **Woodland forester's stead** (`people=3`) — `foresters-stead` (`out a.1`)
2. **Forester's stead with bowyer lodge** (`people=3`) — `foresters-stead` + `fletchers-lodge` (`2 to a.3`, `out a.1 b.1`)
3. **Fletcher and bowyer lodge** — `fletchers-lodge` (`out a.1`)
4. **Charcoal burner's lodge** — `charcoal-burners-hut` (`out a.1`)
5. **Alpine pass stone waystation** (`people=2`) — `mountain-waystation` (`out a.1`)

## Validation Evidence

- `modules.exe --threads 6 --only "Woodland forester's stead|Forester's stead with bowyer lodge|Fletcher and bowyer lodge|Charcoal burner's lodge|Alpine pass stone waystation" --random 0 --do level,looks,around,wrong,bare,builder`: **PASS (43 s)** — `160/160` level-ground buildings across 16 regional styles × 4 rotations, `240/240` looks, `16/16` bare-wall, `176/176` negative + `21/21` broken checks, **`160/160` builder (`5/5` recipes buildable today)**, `4/4` scaffolding checks (`21` max temp blocks).
- Visual inspection of `batch34-woodland-sheet.png` across regional styles.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
