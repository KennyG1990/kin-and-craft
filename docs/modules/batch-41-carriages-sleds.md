# Batch 41 — Horizons Draft-Elk Harness Barns, Coach-Houses & Winter Wolf-Sled Kennels

- **Project 66 Draft:** `[MODULES] Batch 41 — Horizons Draft-Elk Harness Barns, Coach-Houses & Winter Wolf-Sled Kennels` (`PVTI_lAHODy9vBc4BvnC4zhVsBF4`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guide:** [carriages-and-sleds.md](../architecture/carriages-and-sleds.md)

## Added Modules (`+4`, library total: `841`)

| Module | Category | Land / Features |
|---|---|---|
| `barn/coach-house` | `barn` | `11×10`, `sides yard`, `covered`, `high 9`, `cap gable north 0-10,0-8 4 #`, 5-wide stone-paved central drive-through carriage bay flanked by wheel/spring repair stalls & hay |
| `barn/sled-kennel` | `barn` | `11×11`, `sides yard`, `covered`, `high 7`, `cap gable east 0-10,0-4 3 #`, hearth-warmed winter sled-runner & gangline workshop opening onto a fenced snow-hook wolf-team yard |
| `workshop/harness-maker` | `workshop` | `7×7`, `roof gable north 7`, `trades tanner`, compact buildable-today saddlery & draft-elk harness shop with oiled hides, barrels, stitching bench & trace cordage |
| `way/wagon-ramp` | `way` | `7×10`, `sides yard`, `high 4`, `land=low-bank`, 5-wide stone-curbed half-slab carriage ramp with corner approach lanterns |

## Added Recipes (`+5`, library total: `657`)

1. **Drive-through carriage coach-house** — `coach-house`
2. **Winter wolf-sled and runner barn** — `sled-kennel`
3. **Draft-elk harness and tack shop** (`trade=tanner`) — `harness-maker` (`out a.1`)
4. **Harness and cordage saddlery** (`trade=tanner`) — `harness-maker` + `cordage-shed` (`out a.1 b.1`)
5. **Broad carriage ramp up a bank** (`land=low-bank`) — `wagon-ramp` (`out a.1 a.2`)

## Validation Evidence

- `modules.exe --threads 6 --only "Drive-through carriage coach-house|Winter wolf-sled and runner barn|Draft-elk harness and tack shop|Harness and cordage saddlery|Broad carriage ramp up a bank" --random 0 --do level,land,looks,around,wrong,bare,builder`: **PASS (18 s)** — `841` modules, `351,323` verified block codes, **`128/128` level** (4 recipes × 16 styles × 4 directions), **`32/32` uneven `low-bank`** (*Broad carriage ramp up a bank* across 16 styles), **`192/192` looks**, `176/176` negative checks, **`64/64` builder (`2/5` buildable today: *Draft-elk harness and tack shop*, *Harness and cordage saddlery*)**, `48/48` above-ground, `0` ladders needed.
- Visual inspection of `batch41-carriages-sleds-sheet.png` across regional styles.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
