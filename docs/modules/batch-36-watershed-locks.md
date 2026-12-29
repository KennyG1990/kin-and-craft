# Batch 36 — Watershed Aqueducts, RopeWerks Drawbridges, Canal Locks & Atlas Ferry Landings

- **Project 66 Draft:** `[MODULES] Batch 36 — Watershed Aqueducts, Canal Locks & Ferry Landings` (`PVTI_lAHODy9vBc4BvnC4zhVoJqc`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guides:** [watershed-locks.md](../architecture/watershed-locks.md), [companion-mod-gaps.md](../architecture/companion-mod-gaps.md)

## Added Modules (`+4`, library total: `821`)

| Module | Category | Land / Features |
|---|---|---|
| `bridge/aqueduct-arch` | `bridge` | `9×11`, `spans`, `level 1`, `high 8`, `land=stream`, two-tier masonry viaduct carrying a 3-wide stone water channel (`y6`) with halfstone coping above a cobbled parapet footway |
| `bridge/drawbridge-gate` | `bridge` | `9×13`, `spans`, `level 1`, `high 6`, `roof gable north 9`, `land=stream`, RopeWerks fortified drawbridge gatehouse with stone approach abutments, guard/rope alcoves & triple overhead hoist beams |
| `gully/lock-keepers-house` | `gully` | `9×13`, `high 5`, `roof gable north 9`, `land=gully`, stone canal lock-keeper's bridge house & cottage paired with a west open-railed sluice-inspection catwalk |
| `gully/ferry-landing` | `gully` | `9×11`, `high 4`, `roof gable north 9`, `land=bay`, Atlas Core floating-ferry slipway with enclosed waiting/ticket shelter opening onto an open 7-wide waterfront deck & twin stone bollards |

## Added Recipes (`+5`, library total: `630`)

1. **Stone aqueduct arch** (`land=stream foot=posts`) — `aqueduct-arch` (`out a.1 a.2`)
2. **Hinged drawbridge gatehouse** (`land=stream foot=posts`) — `drawbridge-gate` (`out a.1 a.2`)
3. **Canal lock-keeper's house** (`people=1 land=gully foot=posts`) — `lock-keepers-house` (`out a.1 a.2`)
4. **Rope-ferry landing** (`land=bay foot=posts`) — `ferry-landing` (`out a.1`)
5. **Ferry landing and rigging store** (`trade=ropemaker land=bay foot=posts`) — `ferry-landing` + `rigging-store` (`out a.1`)

## Validation Evidence

- `modules.exe --threads 6 --only "Stone aqueduct arch|Hinged drawbridge gatehouse|Canal lock-keeper's house|Rope-ferry landing|Ferry landing and rigging store" --random 0 --do land,looks,around,wrong,bare,builder`: **PASS (18 s)** — `821` modules, `351,082` verified block codes, **`160/160` uneven-ground buildings** across all 16 regional styles × 5 terrain recipes (`stream`, `gully`, `bay`), `176/176` negative checks, `15/15` builder + `48/48` above-ground.
- Visual inspection of `batch36-watershed-sheet.png` across regional styles.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
