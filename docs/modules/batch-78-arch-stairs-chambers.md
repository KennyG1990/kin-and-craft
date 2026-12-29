# Batch 78 — Live `Architect.cs` Two-Storey Stairs (`12 -> 14`) & Regional Upper/Any 1/2-Bed Chambers (`6/6/5` Balance, `982` Modules)

- **Project 66 Draft:** `[MODULES] Batch 78 — Live Architect Two-Storey Stairs (12 -> 14) & Regional Upper/Any 1/2-Bed Chambers (6/6/5 Balance, 982 Modules)` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, 100% atomic residential rooms, zero `Material.Spare` traps, zero residential leaks, **Polish-Test-Push-First** standard.

## Added Modules (`+4`, Library Total: `982`, Recipes: `777`)

Deepens live `Architect.cs` two-storey regional home variety across 20 villages of 70 NPCs by expanding ground stair halls (`12 -> 14`) and regional upper/any 1-bed & 2-bed zero-`Spare` chambers (`5 -> 6` each, achieving `6/6/5` balance across 1/2/3-bed chambers):

| Module | Live `Architect.cs` Pool | Footprint & Medieval Design |
|---|---|---|
| `stairs/stone-gable-stair` | Live `Architect.cs` ground stairs (**`12 -> 13`**, **buildable today in 7-module two-storey manor!**) | `7×7`, `all\|ground`, `connects stairs`, `underfoot stone`, `edge stone`, `roof gable north 7`, stone-walled stair hall with storage crock, clothes chest, bookcase, writing desk, oil lamp & 6 ports |
| `stairs/corner-timber-stair` | Live `Architect.cs` ground stairs (**`13 -> 14`**) | `7×7`, `all\|ground`, `connects stairs`, `roof gable east 7`, timber-framed east-gable stair hall with potted herb, clothes chest, writing desk, bookcase, oil lamp & 6 ports |
| `bedroom/corner-single-chamber` | Live regional `Architect.cs` 1-bed (**`5 -> 6`**) | `7×7`, `all\|any`, `roof gable east 7`, corner timber bed, bookcase, writing desk, chair, potted herb, clothes chest & 4 doors (zero `Material.Spare`) |
| `bedroom/alcove-double-chamber` | Live regional `Architect.cs` 2-bed (**`5 -> 6`**) | `7×7`, `all\|any`, `roof gable north 7`, two separated timber beds, bookcase, writing desk, chair, clothes chest & 4 doors (zero `Material.Spare`) |

## Added Recipes (`+2`)
1. `Two-storey stone-stair scholar manor` (`stone-gable-stair` + `stone-hearth-hall` + `gable-study-landing` + `2× alcove-double-chamber` + `2× corner-single-chamber`, `for people=6 private=yes`) — **buildable today!**
2. `Two-storey timber-stair double manor` (`corner-timber-stair` + `stone-hearth-hall` + `timber-pantry` + `east-solar-landing` + `2× alcove-double-chamber` + `2× corner-single-chamber`, `for people=6 private=yes`)

## Polish-Test-First Verification Evidence
- **Audits (`audit_live_rooms.py` & `deep_polish_audit.py`):** `Arch stairs: 14`, `Arch upper landing: 6`, `Arch living: 36`, `0` residential leaks across all `982` modules, `0` `Material.Spare` traps.
- **38-Style Targeted Gate (`modules.exe --only ... --do level,land,looks,around,builder --threads 6`):** **PASS (`72 s`, `0` FAIL)** — `815,275` block codes, `152/152` level (`0` walk-through bedrooms), `156` fronts, `228/228` looks, `141/152` builder (`0` stuck / `0` another order of work), **`1/2` two-storey 7-room manor buildable today (`Two-storey stone-stair scholar manor`)**.
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):** **100% PASS (`0` FAIL)** across all `38` regional styles and `777` recipes.
- **Visual Inspection:** `batch78-arch-stairs-chambers-sheet.png` (`4752×1041`) inspected at high resolution across `rammed-bamboo` and `brick-creamclay` — clean multi-gable two-storey intersections, crisp internal stairs & guardrails, zero gutters.
- **Hygiene:** `git diff --check` clean (`0`), `#635` restored (`kits/`, `modules/walls/`), `0` `.cs` diffs.
