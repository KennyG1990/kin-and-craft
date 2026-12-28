# Batch 85 — Live `Handwork` Living/Hall (`7/6`), `Wish.Pantry 5` & Medieval Wool Barn (`1,010` Modules, `800+` Recipes!)

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 85 — Live Handwork Living/Hall (7/6), Wish.Pantry 5 & Medieval Wool Barn (1,010 Modules, 800+ Recipes!)` (`Surface: Modules`, `Review / Ken`)
- **Totals after Batch 85:** **`1,010` modules** across 36 categories (`+4`), **`802` recipes** (`+3`, **breaking `800+` recipes!**), **`42` regional + `9/9` survival = `51` total house styles**, **`172` fronts**, **`897,235` verified VS block codes**.

## Architectural Motivation

1. **Expand Live `Handwork.Can` Survival Cores (`7` living, `6` hallways) & `Arch living = 41`:** Adds a broad `9×7` hipped pure-handwork hearth hall (`living/wide-hearth-croft`) and a roomy `7×7` north-gable gallery hallway (`hall/square-croft-hall`) so autonomous survival villages assemble sprawling cross-wing & linear longhouses without gutters across all `9/9` survival styles (`--making` 100% PASS).
2. **5th Dedicated `Wish.Pantry` Larder & Hip-Roofed Medieval Wool Barn:** Adds a wide `7×5` stone east-gable buttery (`storage/cellar-buttery`) for growing village homes plus a hip-roofed medieval shearing & fleece-bale barn (`barn/medieval-wool-barn`) to diversify rural farmsteads beyond gabled barns.

## Modules Added (`+4` -> `1,010`)

| Module | Category | Footprint / Roof | Role & Live AI Eligibility |
|---|---|---|---|
| `living/wide-hearth-croft` | `living` | `9×7`, `roof hip 7`, 4 doors | **Live `HW living (7)` & `Arch living (41)`**, pure `Handwork.Can`, `bed: 0`, central open firepit, zero `Spare`. |
| `hall/square-croft-hall` | `hall` | `7×7`, `connects hallway`, `roof gable north 7`, `all\|any` | **Live `HW hallway (6)`**, pure `Handwork.Can`, 4 doors, zero `Spare`. |
| `storage/cellar-buttery` | `storage` | `7×5`, `underfoot stone`, `edge stone`, `roof gable east 5`, `all\|any` | **Live `Wish.Pantry (5)`**, crock + barrel + 2 chests + 2 wall shelves, 4 doors, zero `Spare`. |
| `barn/medieval-wool-barn` | `barn` | `11×9`, `sides yard`, `covered`, `cap hip` | Hip-roofed medieval wool-shearing & fleece barn with stone-flagged central nave, stacked fleece bales, cloth bolts, washing barrels, grading bench & tie-beams. |

## Recipes Added (`+3` -> `802` — `800+` Recipes Milestone!)

- `Broad hipped croft with stone buttery` (`recipes/home.txt`)
- `Hipped croft hall with twin wings` (`recipes/home.txt`, **buildable today!**)
- `Medieval wool-shearing and fleece barn` (`recipes/barn.txt`)

## Polish & Verification Evidence

- **First-Try Zero-Error Pass:** Every module & recipe passed all checks cleanly on the first run (`0` edits required).
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks.
- **42-Style Targeted Gate (`level,land,looks,around,builder`):** `PASS 1,010` modules, `PASS 252` level, `PASS 378` looks, `166/168` builder finished (`0` stuck / `0 another order of work`), `Hipped croft hall with twin wings` buildable today.
- **`--making` (All 9/9 Survival Styles):** `14,742` cases (`1,638` × 9 styles) 100% PASS (`89–124 / 1000` balanced selection).
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 677` level, `PASS 125` uneven, `PASS 4,493` bare, `PASS 480` village buildings (`0` twins in `6,960` pairs, `1.9` max main room, `0` cross-village home shape repeats), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch85-800-recipes-hw-barn-sheet.png` across `mossy-ashlar-slate`, `lichen-shingle`, and `claystone-brownclay` — clean gutter-free hip/gable longhouse wings and hip-roofed stone-and-chestnut wool barn cutaway.
