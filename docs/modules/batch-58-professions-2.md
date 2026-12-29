# Batch 58 — Under-Served Kin & Craft Professions II & RopeWerks (900+ Modules Milestone)

- **Project 66 Draft:** `[MODULES] Batch 58 — Under-Served Kin & Craft Professions II & RopeWerks (Sausage Kitchen, Currier, Armoury & Twine Walk)` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, active 4-mod scope (Kin & Craft + RopeWerks), zero residential leaks (`trades` on all 4 workshops), **Polish-Test-Push-First** standard.

## Added Medieval Workshops (`+4`, Library Total: `902`, Recipes: `708`)

| Module | Trades | Live Profession Boost | Footprint & Medieval Design |
|---|---|---|---|
| `workshop/pork-sausage-kitchen` | `butcher cook` | `butcher 7 -> 8` | `7×7`, `underfoot stone`, `edge stone`, `roof gable north 7`, fireproof stone sausage & salting hearth kitchen with crock pot, brine barrels, chopping benches, wall knife racks & chests |
| `workshop/bark-curriers-house` | `tanner` | `tanner 7 -> 8` | `9×7`, `underfoot stone`, `roof gable east 7`, timber-framed currier's house with stone oak-bark quern (`Q`), four soaking barrels (`B`), fleshing benches, crate, knife racks & chests |
| `workshop/armoury-guard-post` | `guard` | `guard 7 -> 8` | `7×7`, `underfoot stone`, `edge stone`, `roof gable north 7`, stout stone watch-post armoury with corner hearth, mounted armour stand (`†`), three wall weapon racks (`(`, `)`), watch-table & chests |
| `workshop/hemp-twine-walk` | `ropemaker` | `ropemaker 8 -> 9` | `11×5`, `roof gable east 5`, RopeWerks medieval twine-spinning & tarring walk with stacked hemp bales (`y`), twin twisting posts (`f`), pitch barrel, hanking bench & dry chests |

## Added Recipes (`+5`, `recipes/workshop-trades.txt`)
1. `Medieval sausage and salting kitchen` (`trade=butcher`)
2. `Bark-grinder and currier's house` (`trade=tanner`)
3. `Stone armoury and guard post` (`trade=guard`)
4. `RopeWerks hemp twine-spinning walk` (`trade=ropemaker`)
5. `RopeWerks twine walk and rigging store` (`trade=ropemaker`)

## Polish-Test-First Verification Evidence
- **Residential Leak Audit (`deep_polish_audit.py`):** `0` leaks across all `902` modules; all 4 new workshops carry valid Kin & Craft `trades`.
- **Targeted Gate (`modules.exe --only "..." --do level,looks,around,builder --threads 6`):**
  - `PASS 902 modules in 36 categories and 22 styles can be read` (`475,649` block codes verified)
  - `PASS 220 buildings from 5 recipes, in 22 styles and four directions, pass the check` (`PASS 330 looks`)
  - **`PASS the builder of today can finish 220 of 220 buildings that need only parts it knows. 0 are too high without a ladder, and 0 that chance made need another order of work`**
  - **`NOTE 5 of 5 recipes can be built today:`** `Bark-grinder and currier's house`, `Medieval sausage and salting kitchen`, `RopeWerks hemp twine-spinning walk`, `RopeWerks twine walk and rigging store`, and `Stone armoury and guard post`.
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):**
  - `PASS 593 buildings from 593 recipes` + `PASS 115 buildings from 115 recipes for uneven ground` + `PASS bare` (`2,046` buildings) + `PASS variety` (`480` buildings in `16` villages, `0` twins) + `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Rendered and inspected high-resolution exteriors & cutaways across `conglomerate-baldcypress`, `claystone-ebony`, `limestone-walnut`, and `peridotite-birch` (`batch58-professions-2-sheet.png`) — zero roof, chimney, lighting, or pathing defects.
