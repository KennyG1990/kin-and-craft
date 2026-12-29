# Batch 61 — Regional `Architect.cs` Upper/Any 2-Bed & 3-Bed Atomic Chambers

- **Project 66 Draft:** `[MODULES] Batch 61 — Regional Architect.cs Upper/Any 2-Bed & 3-Bed Atomic Chambers` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, **100% atomic combinable chambers** (zero pre-baked whole houses), zero `Material.Spare` traps, **Polish-Test-Push-First** standard.

## Added Atomic Regional Chambers (`+4`, Library Total: `914`, Recipes: `717`)

Directly targets the thinnest two-storey regional residential pools discovered in the 906-module `Architect.cs` audit (`chest >= 1`, zero `Material.Spare`, `storey in (upper, any)`):

| Module | Live Pool Boost | Footprint & Atomic Design |
|---|---|---|
| `bedroom/solar-double-chamber` | Regional upper/ground 2-bed `3 -> 4` | `7×5`, `all\|any`, `roof gable east 5`, side-by-side beds, clothes chest, bookcase & writing desk, 3 doorway ports |
| `bedroom/gable-couple-chamber` | Regional upper/ground 2-bed `4 -> 5` | `5×7`, `all\|any`, `roof gable north 5`, two separate beds, clothes chest, bedside table, potted herb & 4 doorway ports |
| `bedroom/east-triple-chamber` | Regional upper/ground 3-bed `2 -> 3` | `9×5`, `all\|any`, `roof gable east 5`, three beds, clothes chest, bookcase, table & 4 doorway ports |
| `bedroom/family-bunk-chamber` | Regional upper/ground 3-bed `3 -> 4` | `7×7`, `all\|any`, `roof gable east 7`, three separated beds, clothes chest, bookcase, chair & 4 doorway ports |

## Added Recipes (`+3`, `recipes/home.txt`)
1. `Two-storey solar manor with bunk chamber` (`oak-stair-hall` + `farm-kitchen` + `gallery-landing` + `family-bunk-chamber` + twin `solar-double-chamber`, `people=7 private=yes trade=cook`)
2. `Two-storey grand triple-wing manor` (`hearth-stair-hall` + `farm-kitchen` + `gallery-landing` + `family-bunk-chamber` + twin `east-triple-chamber`, `people=9 private=yes trade=cook`)
3. `Two-storey gabled twin-wing house` (`oak-stair-hall` + `stone-hearth-hall` + `gallery-landing` + twin `gable-couple-chamber`, `people=4 private=yes`)

## Polish-Test-First Verification Evidence
- **Live Regional Bedroom Audit:** Confirmed `Architect.cs` upper/any regional bedrooms (`chest >= 1`, zero `Material.Spare`): 3-bed DOUBLED **`2 -> 4`**, 2-bed **`3 -> 5`** (ground 3-bed `3 -> 5`, 2-bed `4 -> 6`); `0` residential leaks.
- **Targeted Gate (`modules.exe --only "..." --do level,looks,around,builder --threads 6`):**
  - `PASS 914 modules in 36 categories and 26 styles can be read` (`557,998` block codes, `108` fronts verified)
  - `PASS 156/156 buildings` from 3 two-storey recipes across all 26 styles & 4 directions (`0` walking through bedrooms, `PASS 234 looks`)
  - **`PASS 150/156 today's builder (0 another order of work; only 6 tall 2-storey ridges need ladder)`**.
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):**
  - `PASS 603 level + 115 uneven + 2,470 bare + 480 variety (0 twins, main room freq 1.9) + every module used`.
  - **Measurable live-village diversity lift:** autonomous 16-village homes immediately adopted **`213` distinct modules** (up from `204` -> `+9`!), dropping cross-village shape repeats `22 -> 19` and room-set repeats `45 -> 39`!
- **Visual Inspection:** Rendered and inspected high-resolution two-storey exteriors & ground/upper cutaways across `slate-redwood`, `andesite-larch`, `granite-maple`, and `chert-acacia` (`batch61-regional-upper-chambers-sheet.png`) — crisp cross-gable rooflines, zero gutters, clean interiors.
