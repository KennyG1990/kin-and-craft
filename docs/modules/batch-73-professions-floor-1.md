# Batch 73 — Medieval Professions Floor Lift I (`arborist 3 -> 5`, `tanner/tailor/potter -> 10`)

- **Project 66 Draft:** `[MODULES] Batch 73 — Medieval Professions Floor Lift: Arborist Grafting House & Bark-Tannin Mill, Tailor Booth & Glazed Earthenware Shop` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, zero residential leaks, **Polish-Test-Push-First** standard.

## Added Modules (`+4`, Library Total: `962`, Recipes: `761`)

Lifts the thinnest Kin & Craft professions toward a universal `>= 10` dedicated-workshop floor (`arborist: 3 -> 5`, `tanner: 9 -> 10`, `tailor: 9 -> 10`, `potter: 9 -> 10`), with all four standalone workshops 100% buildable today (`0` ladder, `0` dig, `0` stuck):

| Module | Profession Lift | Footprint & Medieval Design |
|---|---|---|
| `workshop/orchard-grafting-house` | `arborist 3 -> 4`, `gardener 14 -> 15` (**buildable today**) | `7×7`, `roof hip 7`, timber-framed sapling-grafting lodge with potted saplings, scion vessels, seasoned tree stakes, grafting bench, watering barrel & pruning racks |
| `workshop/bark-and-tannin-mill` | `arborist 4 -> 5`, **`tanner 9 -> 10`** (**buildable today**) | `9×7`, `underfoot stone`, `roof gable north 9`, oak-bark stripping & tannin-crushing house with stone quern, oak logs, bark pile, 3 soaking barrels, fleshing benches & leather chests |
| `workshop/drapers-tailory-shop` | **`tailor 9 -> 10`**, `weaver 14 -> 15` (**buildable today**) | `7×7`, `roof hip 7`, hipped medieval clothier & cloakmaker's shop with stacked wool bolts, display case, twin garment stands, cutting/stitching benches & dye barrel |
| `workshop/glazed-earthenware-shop` | **`potter 9 -> 10`** (**buildable today**) | `7×7`, `underfoot stone`, `edge stone`, `roof gable north 7`, stone crockery showroom & throwing booth with glazed vessels, display case, slip barrel & clay crate (pairs cleanly with `kiln-porch`) |

## Added Recipes (`+5`)
1. `Orchardist's grafting and sapling house` (`for trade=arborist`) — **buildable today**
2. `Oak-bark and tannin crushing mill` (`for trade=tanner`) — **buildable today**
3. `Medieval draper's tailory booth` (`for trade=tailor`) — **buildable today**
4. `Glazed earthenware crockery shop` (standalone showroom) — **buildable today**
5. `Earthenware shop with backyard kiln` (`glazed-earthenware-shop` + `kiln-porch 1 to a.4`, `for trade=potter`)

## Polish-Test-First Verification Evidence
- **Leak Audit (`deep_polish_audit.py`):** `0` residential leaks across all `962` modules.
- **Profession Counts:** `potter: 10`, `tailor: 10`, `tanner: 10`, `arborist: 5` (only `butcher: 9`, `woodcutter: 9`, and `arborist: 5` remain below `10`).
- **34-Style Targeted Gate (`modules.exe --only ... --do level,land,looks,around,builder --threads 6`):** **PASS (`29 s`, `0` FAIL)** — `726,683` block codes, `338/338` level, `507/507` looks, **`270/270` builder (`0` ladder, `0` stuck; `34/34` above ground with `0` ladder / `0` another order of work)**, **`4/5` buildable today** (5th needs only `dig` for kiln pit).
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):** **PASS (`34 s`, `0` FAIL)** — `642` level + `119` uneven (`761` recipes), `3,366` bare checks, `480` buildings in `16` villages (`0` twins & `0` near-twins in `6,960` pairs, `0` cross-village home shape repeats!), `every module is in a building of the recipes that passes`.
- **Visual Inspection:** `batch73-professions-floor-sheet.png` (`3888×1429`) inspected at high resolution across `andesite-larch`, `basalt-larch`, `bauxite-acacia`, `bauxite-purpleheart`, and `brick-blackclay` (showing clean T-junction roof join with `kiln-porch`).
- **Hygiene:** `git diff --check` clean (`0`), `#635` restored (`kits/`, `modules/walls/`), `0` `.cs` diffs.
