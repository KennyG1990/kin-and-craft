# Batch 28 — Bridges, Boathouse Slipway & Guild Clock Belfry

- **Project 66 Draft:** `[MODULES] Batch 28 — Bridges, Boathouse Slipway & Guild Clock Belfry` (`PVTI_lAHODy9vBc4BvnC4zhVlOX8`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guide:** [bridges-and-belfries.md](../architecture/bridges-and-belfries.md)

## Added Modules (`+4`, library total: `793`)

| Module | Category | Land / Storey | Footprint & Features |
|---|---|---|---|
| `bridge/covered-footbridge` | `bridge` | `ground` (`land=stream`) | `7×11`, `high 6`, `roof gable north 7`, stone pier bents, timber truss posts, half-boarded central gallery, twin benches, hanging chandeliers |
| `bridge/mill-bridge` | `bridge` | `ground` (`land=stream`, `trades miller`) | `9×11`, `high 7`, `roof gable north 9`, west pedestrian walk + east stone-backed mill with twin millstones (`Q`), vertical spindles (`│`), overhead bevel-gear train (`╬`/`═`/`Φ`), twin chests, barrels & miller desk |
| `gully/boathouse-slip` | `gully` | `ground` (`land=bay`) | `9×11`, `high 4`, `roof gable north 9`, enclosed north shore tackle house + twin piers flanking an open `3×5` central bay-water boat slip beneath overhead hoist beams |
| `tower/clock-belfry` | `tower` | `ground` (`sides yard`) | `9×9`, `high 19`, `cap hip 1-7,1-7 15`, banded stone/timber shaft with four-sided glazed clock-face bays, winding stair, open corner-lantern belfry, hanging bell chandelier |

## Added Recipes (`+5`, library total: `594`)

1. **Covered lattice footbridge** (`land=stream foot=posts`) — `covered-footbridge`
2. **Bridge watermill** (`trade=miller`, `land=stream foot=posts`) — `mill-bridge`
3. **Covered boathouse slipway** (`land=bay foot=posts`) — `boathouse-slip`
4. **Harbor boathouse and net loft** (`land=bay foot=posts`) — `boathouse-slip` + `net-loft`
5. **Guild clock belfry** (level ground) — `clock-belfry`

## Validation Evidence

- `modules.exe --threads 6 --only "Covered lattice footbridge|Bridge watermill|Covered boathouse slipway|Harbor boathouse and net loft|Guild clock belfry" --random 0 --do level,land,looks,around,wrong,bare,builder`
  - **PASS** `793 modules in 36 categories and 12 styles can be read`
  - **PASS** `269838 block codes` verified across all 12 regional styles
  - **PASS** `24/24` level buildings (`clock-belfry`), `36/36` looks, `96/96` uneven-ground buildings (all 4 terrain recipes × 12 styles)
  - **PASS** `176 wrong examples`, `52 fronts`, `184 balconies/verandas`, `bare` wall check
- Visual inspection of `batch28-bridges-belfry-sheet.png` (exteriors + cutaways across `timber-redwood`, `copper-ashlar`, `timber-stone`, `plaster-terracotta`, `sandstone-cream`).
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
