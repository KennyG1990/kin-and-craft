# Batch 66 — Live Survival East-Gable Empty Shell & Wide 2-Bed Croft, Horizons Harbor Beacon Pier, RopeWerks Timber Crane Yard

- **Project 66 Draft:** `[MODULES] Batch 66 — Live Survival East-Gable Empty Shell & Wide 2-Bed Croft, Horizons Harbor Beacon Pier, RopeWerks Timber Crane Yard` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, active 4-mod scope (Kin & Craft + Horizons & Hulls + RopeWerks + Atlas Core), **100% atomic combinable rooms**, zero residential leaks, **Polish-Test-Push-First** standard.

## Added Modules (`+4`, Library Total: `934`, Recipes: `738`)

| Module | Live Pool / Companion Mod | Footprint & Medieval Design |
|---|---|---|
| `empty/empty-east-room` | Live `Handwork.Can` east-gable empty shell (`all\|any`) | `7×5`, `roof gable east 5`, `empty 15`, 4 doors, 8 bright windows, all standard empty trades — breaks north-south empty box monotony on both storeys |
| `bedroom/wide-double-croft` | Live `Handwork.Can` 2-bed croft (`3 -> 4`, `all\|any`) | `7×7`, `roof gable north 7`, 2 separated beds, 4 doors, 8 windows, pure hand-worked materials for Survival & regional home growth |
| `gully/harbor-beacon-pier` | Horizons & Hulls (`land=bay`, `trades guard carpenter`) | `9×11`, `high 4`, `roof gable north 9`, hearth-warmed stone shore guardhouse with twin weapon racks opening onto a pillared timber beacon wharf with tall seaward stone lantern plinth & hanging harbor beacon |
| `workshop/timber-crane-yard` | RopeWerks + Atlas Core (`trades builder carpenter`, **buildable today**) | `9×7`, `sides open`, `high 4`, `roof gable east 7`, open-front stone-backed hoisting yard with heavy overhead timber gantry beams over cut ashlar blocks, stacked logs, rigging crates & north tracing desk |

## Added Recipes (`+4`)
1. `Empty east-gable room` (`recipes/empty.txt`) — **buildable today**
2. `Square double survival croft for four` (`recipes/home.txt`, `people=4 private=yes`) — **buildable today**
3. `Horizons harbor beacon pier` (`recipes/gully.txt`, `trade=guard land=bay foot=posts`)
4. `RopeWerks timber crane yard` (`recipes/workshop-trades.txt`, `trade=builder`) — **buildable today**

## Polish-Test-First Verification Evidence
- **Live Pool & Leak Audits (`audit_live_rooms.py` & `deep_polish_audit.py`):** `0` residential leaks; `HW 2-bed bedroom` lifted `3 -> 4`; both `empty-east-room` and `wide-double-croft` confirmed `LIVE_HW`.
- **30-Style Targeted Gate (`modules.exe --only "Empty east-gable room|Square double survival croft for four|Horizons harbor beacon pier|RopeWerks timber crane yard" --do level,land,looks,around,builder,cross --threads 6`):** **PASS (`32 s`, `0` FAIL)** — `934` modules / `30` regional styles (`640,466` block codes); `180/180` level; `60/60` bay uneven; `270/270` looks; **`200/200` builder (`0` ladder, `0` stuck)**; `3/4` buildable today.
- **Survival `--making` Gate (`modules.exe --making --threads 6`):** **100% PASS across all 9 survival styles (`9 × 1,344 = 12,096` cases, `0` FAIL)** — every survival style selected (`cob-sod 103`, `cob-thatch 124`, `cob-wood 120`, `laid-logs-thatch 114`, `laid-logs-wood 104`, `laid-logs 106`, `log-sod 121`, `log-thatch 119`, `log-wood 89`).
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):** **PASS (`37 s`, `0` FAIL)** — `620` level + `118` uneven (`738` recipes), `480` buildings in `16` villages (`0` twins; **`0` cross-village home shape repeats & `0` cross-village home room-set repeats** across `288` autonomous homes using `213` modules!), `every module is in a building of the recipes that passes`.
- **Visual Inspection:** `batch66-survival-harbor-crane-sheet.png` (`4752×2312`) inspected at high resolution — crisp east-gable shell, gutter-free survival L-croft roof join, warm stone watchhouse & seaward lantern beacon pier over bay pilings, and clean open-front timber hoisting gantry yard.
- **Hygiene:** `git diff --check` clean (`0`), `#635` restored (`kits/`, `modules/walls/`), `0` `.cs` diffs.
