# Batch 10 — Fracture & Foundry: Deep-Craft Assay Office, Clockwork Study & Vaulted Cellars

- **Branch / Base:** `gemini/modules` (after Batch 09 `7e8e23d`)
- **Project 66 Spec:** [Batch 10 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358506167)
- **Theme:** Add two scholarly/metallurgical craft rooms aligned with Vintage Story's temporal/Jonas lore and the planned **Fracture & Foundry** direction plus two subterranean food-and-drink aging cellars, paired with a Milestone 10 full-library `--do used` coverage sweep across all 721 modules.
- **Architecture guide:** [deep-craft-and-cellars.md](../architecture/deep-craft-and-cellars.md)

## Modules Added

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `assay-office` | `workshop` | 7×9×3 | `ground` | `gable north 7` | 4 centered doors | Stone-walled (`edge stone`) mineralogical & crucible assay laboratory (`trades glass`) with charcoal bloomery (`!`, `U@y1`, `C@y2`), test mold (`m`), quench barrel (`B`), archive bookcases (`k`), assay desk (`ta`), ore display benches (`Y`), specimen crate (`K`), and chests. |
| `clockwork-study` | `workshop` | 7×9×4 | `ground` | `gable north 7` | 4 doors | Tall `high 4` tinkering hall (`trades carpenter`) with a closed overhead bevel-gear test rig (`Q -> │ -> ╬ -> ═ -> Φ -> │ -> Q`) centered between bookcases (`k`), mechanism display benches (`Y`), twin drafting desks (`ta`), and chests under tie beams (`T@y3`). |
| `cheese-cave` | `cellar` | 7×7×3 | `under` | — (`room cellar`) | E/W shut doors | Subterranean stone aging cellar (`edge stone`) with wall curing shelves over sealed crocks (`v`) and cheese crates (`K`), butter/cheese churn (`;`), brine barrel (`B`), and central aging table (`t`). |
| `wine-vault` | `cellar` | 7×9×3 | `under` | — (`room cellar`) | 4 centered doors | Vaulted stone wine & cider cellar (`edge stone`) with twin masonry piers (`%`), double-stacked barrel racks (`B` at `y=0,1`), vintage amphorae (`v`), tasting table (`ta`), and wall sconces. |

## Recipes Added (`recipes/workshop-trades.txt`, `recipes/levels.txt`)

- `Assay office` (`assay-office`, `trade=glass`)
- `Clockwork study` (`clockwork-study`, `trade=carpenter`)
- `Assay office and clockwork study` (`assay-office` + `clockwork-study`, `trade=glass`)
- `Farmhouse with cheese cave` (`cellar-way` + `cold-cellar` + `cheese-cave` + `farm-kitchen` + `hearth-room`, `trade=cook`)
- `Vintner's vaulted cellar` (`cellar-steps` + `wine-vault`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Assay office|Clockwork study|Farmhouse with cheese cave|Vintner's vaulted cellar" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 721 modules in 36 categories, 193,879 block codes valid
  - **PASS** 80/80 buildings (5 recipes × 8 styles × 4 turns), **4/5** on gentle slope, steep slope, gully, and cliff
  - **PASS** 120/120 procedural `Look` variants, 154/154 balconies/verandas, 176 wrong examples + 16 broken-building rejections
  - **PASS** Live builder rehearsal: **48/48** buildable today (**3 of 5** recipes buildable today: `Assay office`, `Assay office and clockwork study`, `Clockwork study`; plus **16/16** above-ground on both cellar recipes with `dig`)
- Full-library coverage sweep (`modules.exe --threads 6 --do used`):
  - **720/721** modules verified in passing recipes across **505** recipes (including **45/45** new Batch 01–10 modules and **641/641** uneven-ground buildings from 82 terrain recipes; the sole unused module is pre-existing baseline `charcoal-pit`).
- **V4 10-Close Safeguard Sweep:** Verified zero edits outside `gemini/modules`, zero diffs on `kits/` & `modules/walls/` (`#635`), 159/159 Project 66 `Surface` assignments preserved (149 original + 10 `Modules` drafts), zero unauthorized pushes or builds.
- Visually inspected `batch10-deep-craft-sheet.png`.
