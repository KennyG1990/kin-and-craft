# Batch 57 — Under-Served Kin & Craft Professions I (Tailor, Woodcutter, Butcher & Tanner)

- **Project 66 Draft:** `[MODULES] Batch 57 — Under-Served Kin & Craft Professions I (Dyehouse, Furrier, Feller's Lodge & Smokery)` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, zero residential leaks (`trades` on all 4 workshops), **Polish-Test-Push-First** standard.

## Added Medieval Workshops (`+4`, Library Total: `898`, Recipes: `703`)

| Module | Trades | Live Profession Boost | Footprint & Medieval Design |
|---|---|---|---|
| `workshop/weavers-dyehouse` | `tailor weaver` | `tailor 3 -> 5` | `9×7`, `high 4`, `underfoot stone`, `edge stone`, `roof gable east 7`, steaming cauldron hearth (`CF`), dye barrels, cloth bolts, twin shearing benches, garment stand (`†`), chandelier & tie beam |
| `workshop/furriers-garment-shop` | `tailor tanner` | `tailor 3 -> 5`, `tanner 6 -> 7` | `7×7`, `roof gable north 7`, compact timber cutting shop with wool cloth bolts, cloak mannequin, twin stitching benches, wall shelves & chests — **100% buildable today** |
| `workshop/timber-fellers-lodge` | `woodcutter` | `woodcutter 5 -> 7` | `9×7`, `underfoot stone`, `roof gable east 7`, woodcutter's hearth lodge with stacked cut firewood billets, hewing benches, wall axe racks, barrels & chests — **100% buildable today** |
| `workshop/cured-meat-smokery` | `butcher woodcutter` | `butcher 6 -> 7`, `woodcutter 5 -> 7` | `7×9`, `high 4`, `underfoot stone`, `edge stone`, `roof gable north 7`, stone meat-smoking hearth (`CF`), stacked alder firewood, brine barrels, butcher chopping block, overhead curing rafters & chandelier |

## Added Recipes (`+5`, `recipes/workshop-trades.txt`)
1. `Master weaver's dyehouse` (`trade=tailor`)
2. `Furrier and cloakmaker's shop` (`trade=tailor`)
3. `Tailor's dyehouse and garment shop` (`trade=tailor`)
4. `Woodcutter's timber felling lodge` (`trade=woodcutter`)
5. `Stone meat smokery and curing house` (`trade=butcher`)

## Polish-Test-First Verification Evidence
- **Residential Leak Audit (`deep_polish_audit.py`):** `0` leaks across all `898` modules; all 4 new workshops carry valid Kin & Craft `trades`.
- **New Recipes + Visual + Builder Gate (`modules.exe --only "..." --do level,looks,around,builder --threads 6`):**
  - `PASS 898 modules in 36 categories and 22 styles can be read` (`475,649` block codes verified)
  - `PASS 220 buildings from 5 recipes, in 22 styles and four directions, pass the check` (`PASS 330 buildings ... looks`)
  - **`PASS the builder of today can finish 220 of 220 buildings that need only parts it knows. 0 are too high without a ladder, and 0 that chance made need another order of work`**
  - **`NOTE 5 of 5 recipes can be built today:`** all 5 new recipes (including `Master weaver's dyehouse`, `Furrier and cloakmaker's shop`, `Tailor's dyehouse and garment shop`, `Woodcutter's timber felling lodge`, and `Stone meat smokery and curing house`) are **100% buildable today**.
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):**
  - `PASS 588 buildings from 588 recipes` + `PASS 115 buildings from 115 recipes for uneven ground` + `PASS bare` (`2,046` buildings) + `PASS variety` (`480` buildings in `16` villages, `0` twins, `0` 9/10 alike) + `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Rendered and inspected high-resolution exteriors & cutaways across `limestone-walnut`, `peridotite-birch`, `phyllite-pine`, and `shale-oak` (`batch57-professions-1-sheet.png`) — zero visual, roof, chimney, or pathing defects.
