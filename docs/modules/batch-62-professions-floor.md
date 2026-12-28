# Batch 62 — Thin Professions Final Floor Lift (Every Kin & Craft Profession >= 8 Workshops)

- **Project 66 Draft:** `[MODULES] Batch 62 — Thin Professions Final Floor Lift (Every Profession >= 8 Workshops)` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, zero residential leaks (`trades` on all 4 workshops), **Polish-Test-Push-First** standard.

## Added Medieval Workshops (`+4`, Library Total: `918`, Recipes: `723`)

Lifts the last remaining thin Kin & Craft professions so **every single one of all 17 Kin & Craft professions** has `>= 8` distinct, zero-leak medieval workshops:

| Module | Trades | Live Profession Boost | Footprint & Medieval Design |
|---|---|---|---|
| `workshop/hatters-millinery-shop` | `tailor` | `tailor 6 -> 7` | `7×7`, `roof gable east 7`, felt bolts, twin garment stands (`†`), stitching benches, dye barrel, wall shelves & chests — **100% buildable today** |
| `workshop/linen-seamstress-cottage` | `tailor weaver` | `tailor 7 -> 8`, `weaver 26 -> 27` | `9×5`, `roof gable east 5`, sunlit ribbon-window seamstress workroom with folded linen bolts, display case, garment stand, twin needlework benches & chests — **100% buildable today** |
| `workshop/shingle-splitters-shed` | `woodcutter carpenter` | `woodcutter 7 -> 8`, `carpenter 30 -> 31` | `9×7`, `underfoot stone`, `roof gable east 7`, seasoned `TTT` logs (`logs: 3`), stacked split shingle boards (`'''`), riving benches, axe racks & tool chests — **100% buildable today** |
| `workshop/foresters-lumber-barn` | `woodcutter butcher` | `woodcutter 8 -> 9`, `butcher 8 -> 9` | `9×7`, `high 4`, `underfoot stone`, `edge stone`, `roof gable east 7`, stone hearth (`CF`), stacked hardwood `TTT` logs, dressing benches, salting barrels, axe racks, overhead beams & chandelier — **100% buildable today** |

## Added Recipes (`+5`, `recipes/workshop-trades.txt`)
1. `Hatter and milliner's guild shop` (`trade=tailor`)
2. `Sunlit linen seamstress cottage` (`trade=tailor`)
3. `Tailor and milliner's guild street` (`linen-seamstress-cottage` + `hatters-millinery-shop`, `trade=tailor`)
4. `Shingle splitter and riving shed` (`trade=woodcutter`)
5. `Forester's timber and venison hall` (`trade=woodcutter`)

## Polish-Test-First Verification Evidence
- **17-Profession Floor & Leak Audit:** Confirmed **every single one of all 17 Kin & Craft professions now has `>= 8` dedicated medieval workshops** (`tailor: 8`, `guard/butcher/tanner/woodcutter: 9` each, `ropemaker: 10`, `gardener: 14`, `arborist: 17`, `potter: 20`, `glass: 21`, `miller: 23`, `builder: 25`, `baker: 26`, `weaver: 27`, `cook/carpenter: 31` each, `smith: 35`); `0` residential leaks.
- **Targeted Gate (`modules.exe --only "..." --do level,looks,around,builder --threads 6`):**
  - `PASS 918 modules in 36 categories and 26 styles can be read` (`557,998` block codes, `108` fronts verified)
  - `PASS 258/258 buildings` from 5 recipes across all 26 styles & 4 directions (`PASS 387 looks`)
  - **`PASS the builder of today can finish 258 of 258 buildings that need only parts it knows. 0 are too high without a ladder, and 0 that chance made need another order of work`**
  - **`NOTE 5 of 5 recipes can be built today:`** all 5 new recipes are **100% buildable today**.
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):**
  - `PASS 608 level + 115 uneven + 2,470 bare + 480 variety (0 twins, cross-village shape repeats down to 17!) + every module used`.
- **Visual Inspection:** Rendered and inspected high-resolution exteriors & cutaways across `granite-maple`, `chert-acacia`, `andesite-larch`, and `slate-redwood` (`batch62-professions-floor-sheet.png`) — zero defects.
