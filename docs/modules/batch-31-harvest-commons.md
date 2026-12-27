# Batch 31 — Seasonal Harvest Commons & Rural Barns

- **Project 66 Draft:** `[MODULES] Batch 31 — Seasonal Harvest Commons & Rural Barns` (`PVTI_lAHODy9vBc4BvnC4zhVlfuQ`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guide:** [harvest-commons.md](../architecture/harvest-commons.md)

## Added Modules (`+4`, library total: `805`)

| Module | Category | Storey / Features |
|---|---|---|
| `outdoors/maypole-green` | `outdoors` | `11×11`, `sides yard`, `high 7`, 7-block cross-armed lantern maypole on stone plinth, flower beds, benches, corner feast tables, cider barrels, 4 cardinal paths |
| `barn/dutch-hay-barn` | `barn` | `11×10`, `sides yard`, `covered`, `high 10`, `cap gable north 0-10,0-8 4 #`, stone-paved central drive-through wagon alley flanked by twin 2-tier stacked hay mows on natural earth |
| `farm/cider-mill` | `farm` | `9×9`, `high 7`, `roof gable north 9`, stone press room with twin fruit presses, casks & bottling table below + interior stair to timber apple-curing loft above; **buildable today** |
| `community/harvest-hall` | `community` | `11×11`, `high 5`, `roof gable north 11`, timber feast hall with north stone hearth, twin long banquet tables, cider barrels, grain sheaves & twin chandeliers |

## Added Recipes (`+5`, library total: `609`)

1. **Maypole festival green** — `maypole-green`
2. **Dutch hay and wagon barn** — `dutch-hay-barn`
3. **Two-storey cider mill** — `cider-mill` (`out a.1`, **buildable today**)
4. **Village harvest hall** — `harvest-hall` (`out a.1`)
5. **Harvest festival hall and cider mill** — `harvest-hall` + `entry-hall` + `cider-mill` (`out a.1 b.1`)

## Validation Evidence

- `modules.exe --threads 6 --only "Maypole festival green|Dutch hay and wagon barn|Two-storey cider mill|Village harvest hall|Harvest festival hall and cider mill" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** `805 modules in 36 categories and 14 styles`, `307,103` block codes valid, `60` fronts
  - **PASS** `140/140` level buildings (5 recipes × 14 styles × 4 directions), `210/210` look variations, `176/176` wrong examples rejected, `28/28` buildable today (*Two-storey cider mill*), `42/56` above-ground
- Visual inspection of `batch31-harvest-sheet.png` across `chalk-slate`, `timber-redwood`, `plaster-terracotta`, `basalt-larch`, and `thatch-cobble`.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
