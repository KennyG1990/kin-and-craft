# Batch 44 — Under-Served Kin & Craft Professions I (Arborist, Master Builder & Town Watch)

- **Project 66 Draft:** `[MODULES] Batch 44 — Under-Served Kin & Craft Professions I (Arborist, Builder & Town Watch)` (`PVTI_lAHODy9vBc4BvnC4zhVsYRU`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md)

## Added Modules (`+4`, library total: `857`)

| Module | Category | Kin & Craft Profession & Medieval Features |
|---|---|---|
| `workshop/arborists-nursery` | `workshop` | **`trades arborist`** (FIRST dedicated arborist module in the library): `9×9`, timber-framed sapling & grafting lodge with potted planters, seed vessels, seasoned staves, watering barrels & tool racks |
| `workshop/woodmans-sawpit` | `workshop` | **`trades arborist woodcutter`**: `9×8`, `sides open`, medieval timber-framing sawpit shed with back tool wall, stacked logs, plank piles, sawing trestles, axe racks & overhead tie-beams |
| `workshop/stonecarvers-yard` | `workshop` | **`trades builder`**: `9×8`, `sides open`, `edge stone`, medieval master-mason's stone-carving lodge with ashlar blocks on the floor, lime-slaking barrel, tracing desk, plan shelf & lifting beam |
| `workshop/town-watchhouse` | `workshop` | **`trades guard`**: `9×9`, `edge stone`, `high 4`, `roof hip 9`, stout stone bailiff's watchhouse with roaring hearth, armor stands, weapon racks, watch-ledger table & armory chests |

## Added Recipes (`+6`, library total: `679`)

1. **Medieval arborist's nursery** (`trade=arborist`) — `arborists-nursery` (`out a.1`)
2. **Woodman's covered sawpit** (`trade=arborist`) — `woodmans-sawpit`
3. **Forester's nursery and sawpit** (`trade=arborist`) — `arborists-nursery` + `woodmans-sawpit` (`out a.2`)
4. **Master stone-carver's yard** (`trade=builder`) — `stonecarvers-yard`
5. **Medieval town watchhouse** (`trade=guard`) — `town-watchhouse` (`out a.1`)
6. **Bailiff's watchhouse and quarters** (`people=2 trade=guard`) — `town-watchhouse` + `hearth-room` + `couple-bedroom` (`out a.1 h.4`)

## Validation Evidence

- `.\tests\modules\bin\Release\net10.0\modules.exe --threads 6 --only "Medieval arborist's nursery|Woodman's covered sawpit|Forester's nursery and sawpit|Master stone-carver's yard|Medieval town watchhouse|Bailiff's watchhouse and quarters" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** `857` modules in `36` categories and `16` regional styles (`351,323` verified block codes).
  - **PASS** `186/186` level-ground builds (`6` recipes × `16` styles × `4` directions, `0` bedroom pass-throughs).
  - **PASS** `176/176` wrong-example rejections, `14/14` broken-building rejections, `279/279` procedural-look builds (`--do looks`).
  - **PASS** `186/186` live builder checks (**`6/6` recipes buildable today**, `0` ladders, `0` unlearned parts!).
- Visual inspection of `batch44-medieval-professions1-sheet.png` verified authentic medieval silhouettes, open timber sawpit & stone-carver gable yards, forester nursery lodge, and stone hip-roofed watchhouse.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
