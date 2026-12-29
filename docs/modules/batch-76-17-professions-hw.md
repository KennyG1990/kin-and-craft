# Batch 76 — Complete ALL `17/17` Professions `>= 10` (`arborist -> 10`) + Live `Handwork.Can` & `Wish.Pantry` Atomic Rooms (`974` Modules)

- **Project 66 Draft:** `[MODULES] Batch 76 — Complete ALL 17/17 Professions >= 10 (Arborist -> 10) + Live Handwork & Wish.Pantry Atomic Rooms (974 Modules)` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, 100% atomic residential rooms, zero `Material.Spare` traps, zero residential leaks, **Polish-Test-Push-First** standard.

## Milestone Achieved: Universal `>= 10` Workshop Floor Across ALL `17/17` Kin & Craft Professions
Every single Kin & Craft profession now has **`>= 10`** dedicated non-empty medieval workshops (`arborist`, `butcher`, `potter`, `tailor`, `tanner`: `10`; `glass`, `miller`, `woodcutter`: `11`; `guard`, `ropemaker`: `12`; `weaver`: `15`; `baker`, `builder`, `gardener`: `16`; `cook`: `20`; `carpenter`: `23`; `smith`: `25`).

## Added Modules (`+4`, Library Total: `974`, Recipes: `771`)

| Module | Live Pool / Profession Lift | Footprint & Medieval Design |
|---|---|---|
| `workshop/orchard-pruning-shed` | **`arborist 9 -> 10`** (**completes ALL `17/17` professions `>= 10`!**, **buildable today**) | `7×7`, `roof gable east 7`, timber-framed pruning & sapling shed with potted tree starts, seasoned tree stakes, grafting bench, watering barrel, tool crate, wall pruning racks & seed chests |
| `hall/long-croft-passage` | Live `Handwork.Can` + `Architect.cs` hallway (**`HW hallway 4 -> 5`**, **buildable today**) | `9×5`, `all\|any`, `connects hallway`, `roof gable east 5`, pure hand-worked walls & windows, wide 4-way corridor separating hearth rooms from north & south bedroom wings cleanly with zero roof gutters |
| `living/square-hearth-croft` | Live `Handwork.Can` + `Architect.cs` hearth hall (**`HW living 5 -> 6`**, **`Arch living 35 -> 36`**, **buildable today**) | `9×7`, `all\|ground`, `bed: 0`, `roof gable east 7`, pure hand-worked walls & windows around a central open firepit beneath the ridge, ready for dynamic modular wings on all 4 sides |
| `storage/timber-pantry` | Live `Wish.Pantry` household pantry (**`3 -> 4`**, **buildable today**) | `5×7`, `all\|any`, `roof gable north 5`, `trades: []`, oak cask, clay crock, twin provision chests & wall shelves with zero `Material.Spare` |

## Added Recipes (`+2`, `2/2` Buildable Today!)
1. `Orchardist's pruning and grafting shed` (`recipes/workshop-trades.txt`, `for trade=arborist`) — **buildable today**
2. `Broad croft hall and timber pantry homestead` (`recipes/home.txt`: `square-hearth-croft` + `timber-pantry` + `long-croft-passage` + `double-alcove-bedroom` + `single-croft-bedroom`, `for people=3 private=yes`) — **buildable today**

## Polish-Test-First Verification Evidence
- **Polish Fixes Caught & Resolved Before Push:**
  - Converted initial hip-roofed hallway/living prototypes to collinear east-west gables (`hall/long-croft-passage` `9×5` `gable east 5` + `living/square-hearth-croft` `9×7` `gable east 7`) and paired 5-wide perpendicular `double-alcove-bedroom` & `single-croft-bedroom` wings, eliminating every hip-roof gutter and roof-width mismatch across all `36` styles × 4 rotations.
- **Audits (`audit_live_rooms.py` & `deep_polish_audit.py`):** **ALL `17/17` professions `>= 10`**; `HW living: 6`, `HW hallway: 5`, `HW 1/2/3-bed: 4/4/4`, `Arch living: 36`, `Wish.Pantry: 4`, `0` residential leaks across all `974` modules.
- **36-Style Targeted Gate (`modules.exe --only ... --do level,land,looks,around,builder --threads 6`):** **PASS (`45 s`, `0` FAIL)** — `766,794` block codes, `144/144` level, `148` fronts, `216/216` looks, **`144/144` builder (`0` ladder, `0` stuck)**, **`2/2` recipes buildable today**.
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):** **PASS (`41 s`, `0` FAIL)** — `651` level + `120` uneven (`771` recipes), `3,564` bare checks, `480` buildings in `16` villages (`0` twins in `6,960` pairs, `0` cross-village home shape repeats, **live 16-village home diversity jumped `223 -> 227` modules!**), `every module is in a building of the recipes that passes`.
- **Survival `--making` Gate (`modules.exe --making --threads 6`):** **100% PASS across ALL 9 survival styles (`9 × 1,638 = 14,742` cases, `0` FAIL)**.
- **Visual Inspection:** `batch76-17-professions-hw-sheet.png` (`4464×998`) inspected at high resolution across `travertine-orangeclay`, `suevite-grayclay`, and `chalk-oak` — clean multi-gable homestead valleys with zero gutters and full interior doorway separation.
- **Hygiene:** `git diff --check` clean (`0`), `#635` restored (`kits/`, `modules/walls/`), `0` `.cs` diffs.
