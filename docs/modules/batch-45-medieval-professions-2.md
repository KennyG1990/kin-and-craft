# Batch 45 — Under-Served Kin & Craft Professions II (Tailor, Tanner, Butcher & Cook) + Milestone 45 Sweep

- **Project 66 Draft:** `[MODULES] Batch 45 — Under-Served Kin & Craft Professions II (Tailor, Tanner, Butcher & Cook) + Milestone 45 Sweep` (`PVTI_lAHODy9vBc4BvnC4zhVsYVg`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md)

## Added Modules (`+4`, library total: `861`)

| Module | Category | Kin & Craft Profession & Medieval Features |
|---|---|---|
| `workshop/drapers-tailor-hall` | `workshop` | **`trades tailor`**: `9×9`, `high 4`, sunlit half-timbered draper & master-tailor guild shop with twin mannequins, stacked wool bolts, twin cutting benches, dye barrel & central chandelier |
| `gully/brookside-tannery` | `gully` | **`trades tanner`**: `9×11`, `land=bay`, `foot=posts`, medieval streamside bark-tannery on pilings with shore scraping shed opening onto an airy soaking-barrel & hide-drying deck |
| `community/butchers-shambles` | `community` | **`trades butcher`**: `9×9`, `edge stone`, `high 4`, medieval stone covered shambles hall with wide end portals, back smoking hearth, twin chopping blocks, meat display stalls, brine barrels & hook racks |
| `workshop/abbey-kitchen` | `workshop` | **`trades cook`**: `11×9`, `edge stone`, `high 5`, `roof hip 9`, grand medieval abbey cauldron kitchen with twin north cooking hearths, long prep tables, spice crocks, ale barrels & twin chandeliers |

## Added Recipes (`+5`, library total: `684`)

1. **Draper and master tailor's hall** (`trade=tailor`) — `drapers-tailor-hall` (`out a.1`)
2. **Tailor's hall and cottage** (`people=2 trade=tailor`) — `drapers-tailor-hall` + `hearth-room` + `couple-bedroom` (`out a.1 h.4`)
3. **Brookside medieval bark tannery** (`trade=tanner land=bay foot=posts`) — `brookside-tannery` (`out a.1`)
4. **Covered medieval butcher's shambles** (`trade=butcher`) — `butchers-shambles` (`out a.1`)
5. **Abbey refectory cauldron kitchen** (`trade=cook`) — `abbey-kitchen` (`out a.1`)

## Validation Evidence & Milestone 45 Sweep

- Batch 45 targeted check (`--threads 6 --do level,land,looks,around,wrong,bare,builder`):
  - **PASS** `861` modules in `36` categories and `16` regional styles (`351,323` verified block codes).
  - **PASS** `128/128` level builds (`4` level recipes × `16` styles × `4` directions, `0` bedroom pass-throughs).
  - **PASS** `32/32` uneven `land=bay` builds (`brookside-tannery`).
  - **PASS** `192/192` procedural-look builds (`--do looks`), `217` balconies/verandas, `176/176` wrong-example rejections, `14/14` broken-building rejections.
  - **PASS** `133/133` live builder checks (**`4/5` recipes buildable today**: *Abbey refectory cauldron kitchen*, *Covered medieval butcher's shambles*, *Draper and master tailor's hall*, *Tailor's hall and cottage*; `0` ladders).
- **Milestone 45 Full-Library Sweep:**
  - `--one --threads 6 --do level,land,used`: **PASS** `569/569` level + `115/115` uneven (`684` total recipes), **`861/861` modules covered (`0` unused modules)**.
  - `--threads 6 --do rooms`: **PASS** `13` empty rooms × `117` trades.
  - `--threads 6 --shelters`: **PASS** across all 9 `"land": true` survival styles (`36×6` camp shelters + `180` pens + `1,152` gardens).
- Visual inspection of `batch45-medieval-professions2-sheet.png` verified twin-chimney stone abbey kitchen, streamside timber-piling tannery, basalt butcher's shambles, and half-timbered draper & tailor guild shop.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
