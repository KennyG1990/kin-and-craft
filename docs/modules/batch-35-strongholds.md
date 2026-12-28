# Batch 35 — Subterranean Strongholds & Fracture-and-Foundry Caverns

- **Project 66 Draft:** `[MODULES] Batch 35 — Subterranean Strongholds & Fracture-and-Foundry Caverns + Milestone 35 Sweep` (`PVTI_lAHODy9vBc4BvnC4zhVoJmQ`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guide:** [subterranean-strongholds.md](../architecture/subterranean-strongholds.md)

## Added Modules (`+4`, library total: `849`)

| Module | Category | Storey / Features |
|---|---|---|
| `mountain/rock-tavern` | `mountain` | `10×10`, `all\|rock`, `edge rock`, `high 4`, north hearth & chimney, 4 living-rock piers, central chandelier, twin drinking tables, barrels & chests |
| `mountain/rock-foundry` | `mountain` | `10×10`, `all\|rock`, `trades smith`, `edge rock`, `high 4`, vented bloomery (`!` + `U` flue + `C`), forge, anvil, mold, firepit, 3 chests, timber shoring posts & `y3` crossbeams |
| `tunnel/mine-gallery` | `tunnel` | `9×9`, `all\|under`, `connects hallway`, `edge stone`, `underfoot stone`, `high 3`, 4 timber shoring posts carrying `y2` crossbeams, ore crates, coal heaps & sconces |
| `cellar/alchemists-vault` | `cellar` | `9×9`, `all\|under`, `room cellar`, `edge stone`, `underfoot stone`, `high 3`, 4 inner stone piers, double-tier bookcases, reagent shelves over herb vessels, compounding table & locked chests |

## Added Recipes (`+5`, library total: `668`)

1. **Mountain rock tavern hall** (`people=2 land=cliff`) — `mountain-gate` + `rock-tavern` + `crossing-with-a-light-shaft` + `rock-larder` + `rock-chamber` + `rock-larder`
2. **Fracture-and-Foundry cavern works** (`people=2 trade=smith land=cliff`) — `mountain-gate` + `rock-foundry` + `crossing-with-a-light-shaft` + `rock-larder` + `rock-chamber` + `rock-archive`
3. **Subterranean stronghold complex** (`people=6 trade=smith land=cliff`) — `mountain-gate` + `rock-tavern` + `crossing-with-a-light-shaft` + `rock-foundry` + `rock-niches` + `rock-chamber` + `rock-larder`
4. **Timber-shored mine haulage gallery** (`out a.3`) — `cellar-way` + `cold-cellar` + `mine-gallery` + `alchemists-vault` + `barrel-cellar`
5. **Subterranean alchemist sanctuary** (`out a.3`) — `cellar-way` + `cold-cellar` + `vaulted-tunnel` + `mine-gallery` + `alchemists-vault` + `cheese-cave`

## Validation Evidence

- `.\tests\modules\bin\Release\net10.0\modules.exe --threads 6 --only "Mountain rock tavern hall|Fracture-and-Foundry cavern works|Subterranean stronghold complex|Timber-shored mine haulage gallery|Subterranean alchemist sanctuary" --random 0 --do level,land,looks,around,wrong,bare,builder`:
  - **PASS** `849` modules in `36` categories and `16` regional styles (`351,323` verified block codes).
  - **PASS** `64/64` level-ground tunnel/vault builds (`2` recipes × `16` styles × `4` directions, `0` bedroom pass-throughs).
  - **PASS** `96/96` cliff-face uneven-ground stronghold builds (`3` `land=cliff` recipes × `16` styles × `2` slopes).
  - **PASS** `32/32` bare-wall upper-storey checks, `176/176` wrong-example rejections, `6/6` broken-building rejections.
  - **PASS** `96/96` procedural-look builds (`--do looks`).
- Full library coverage check (`--one --threads 6 --do used`): **PASS** `849/849` modules covered across `668` passing recipes (`0` unused modules).
- Visual inspection of `batch35-strongholds-sheet.png` verified cliff-top chimneys & light shafts, zero subterranean collisions, timber shoring frames, and sealed cellar vaults.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
