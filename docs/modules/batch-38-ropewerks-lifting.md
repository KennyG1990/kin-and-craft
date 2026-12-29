# Batch 38 — RopeWerks Chain Forge, Compact Cordage Shed, Cliff Hoist & Mine Headframe

- **Project 66 Draft:** `[MODULES] Batch 38 — RopeWerks Chain Forge, Compact Cordage Shed, Cliff Hoist & Mine Headframe` (`PVTI_lAHODy9vBc4BvnC4zhVroBU`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guides:** [ropewerks-lifting.md](../architecture/ropewerks-lifting.md), [companion-mod-gaps.md](../architecture/companion-mod-gaps.md)

## Added Modules (`+4`, library total: `829`)

| Module | Category | Land / Features |
|---|---|---|
| `workshop/chain-smithy` | `workshop` | `9×9`, `high 5`, `roof gable north 9`, `trades smith`, `edge stone`, `underfoot stone`, RopeWerks chain/hinge/winch forge with twin anvils, hearth chimney, molds, quenching barrel & overhead hoist test beam |
| `workshop/cordage-shed` | `workshop` | `7×7`, `roof gable north 7`, `trades ropemaker`, compact buildable-today early-village coil & rope-ladder workshop with flax/cloth stacks, splicing bench, tar barrels & 2 chests |
| `workshop/mine-headframe` | `workshop` | `9×9`, `high 6`, `roof gable north 9`, `underfoot stone`, timber-and-stone mine shaft winch house with sunken stone-collared shaft pit (`w@4,4`), 4 gallows posts & triple overhead pulley beams |
| `mountain/cliff-hoist` | `mountain` | `9×6`, `high 5`, `edge rock`, `sides open`, `land=cliff`, rock-cut cliff-edge sling & basket hoisting gallery with stone parapet piers & spanning overhead timber gantry beam |

## Added Recipes (`+5`, library total: `641`)

1. **Heavy chain and hinge forge** (`trade=smith`) — `chain-smithy` (`out a.1`)
2. **Rope-coil and ladder shed** (`trade=ropemaker`) — `cordage-shed` (`out a.1`)
3. **Chain forge and cordage shed** (`trade=smith`) — `chain-smithy` + `cordage-shed` (`out a.1 b.1`)
4. **Mine shaft winch headframe** — `mine-headframe` (`out a.1`)
5. **Mountain cliff hoist station** (`land=cliff`) — `mountain-gate` + `fire-hall` + `rock-steps` + `crossing-with-a-light-shaft` + `cliff-hoist`

## Validation Evidence

- `modules.exe --threads 6 --only "Heavy chain and hinge forge|Rope-coil and ladder shed|Chain forge and cordage shed|Mine shaft winch headframe|Mountain cliff hoist station" --random 0 --do level,land,looks,around,wrong,bare,builder`: **PASS (28 s)** — `829` modules, `351,082` verified block codes, **`128/128` level** (4 recipes × 16 styles × 4 directions), **`32/32` uneven cliff** (*Mountain cliff hoist station* across 16 styles), **`192/192` looks**, `176/176` negative + `13/13` broken checks, **`96/96` builder (`3/5` recipes buildable today: *Heavy chain and hinge forge*, *Rope-coil and ladder shed*, *Chain forge and cordage shed*)**.
- Visual inspection of `batch38-ropewerks-sheet.png` across regional styles.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
