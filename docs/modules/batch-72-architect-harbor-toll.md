# Batch 72 — Live `Architect.cs` Upper Landing (`5 -> 6`) & North-Gable 3-Bed Chamber, Horizons Shipwright Launching Ways & Atlas Toll Barrier

- **Project 66 Draft:** `[MODULES] Batch 72 — Live Architect Upper Landing (5 -> 6) & North-Gable 3-Bed Chamber, Horizons Shipwright Launching Ways & Atlas Toll Barrier` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, 4 active mods (Kin & Craft, Atlas Core, RopeWerks, Horizons & Hulls), 100% atomic residential rooms, zero `Material.Spare` traps, zero residential leaks, **Polish-Test-Push-First** standard.

## Added Modules (`+4`, Library Total: `958`, Recipes: `756`)

Balances the live `Architect.cs` two-storey upper-landing pool (`2` north-gable / `2` east-gable / `2` hipped = **`6` zero-rug upper landings**) and the regional upper/any bedroom pool (`5 / 5 / 5` across 1/2/3-bed chambers), while adding a Horizons & Hulls keel-launching slipway and a live buildable-today Atlas Core stone highway toll barrier:

| Module | Live Pool / Role | Footprint & Medieval Design |
|---|---|---|
| `stairs/gable-study-landing` | Live `Architect.cs` upper landing (**`5 -> 6`**) | `7×7`, `all\|upper`, `connects landing`, `roof gable north 7`, solid timber stairwell guardrail, clothes chest, bookcase, writing desk, potted herb & 5 doors (zero `Material.Spare`) |
| `bedroom/north-triple-chamber` | Live regional `Architect.cs` 3-bed (**`4 -> 5`**, balancing `5/5/5` 1/2/3-bed) | `7×7`, `all\|any`, `roof gable north 7`, side-by-side double bed + single bed, clothes chest, bookcase, desk, chair & 4 doors (zero `Material.Spare`) |
| `gully/shipwright-launching-ways` | Horizons & Hulls + RopeWerks coastal shipyard (`trades carpenter ropemaker`) | `9×11`, `land=bay`, `foot=posts`, `high 4`, `roof gable north 9`, shore joinery loft opening onto twin boarded launch piers flanking an open bay slipway with keel timbers, oakum casks & triple overhead hoist beams |
| `outpost/atlas-toll-barrier` | Atlas Core + RopeWerks highway tollhouse (`trades guard builder`, **buildable today**) | `9×7`, `underfoot stone`, `edge stone`, `roof hip 7`, drive-through stone toll barrier with twin wide north/south cart portals, corner hearth, charter display case, bookcase, 3 weapon racks & treasury chests |

## Added Recipes (`+3`)
1. `Two-storey north-gable triple manor` (`recipes/home.txt` — `oak-stair-hall` + `farm-kitchen` + `family-bunk-chamber` + `gable-study-landing` + `north-triple-chamber` + `family-bunk-chamber`, `for people=9 private=yes trade=cook`)
2. `Horizons shipwright launching ways` (`recipes/gully.txt` — `for trade=carpenter land=bay foot=posts`)
3. `Atlas Core highway toll barrier` (`recipes/outpost.txt` — `for trade=guard`, **buildable today**)

## Polish-Test-First Verification Evidence
- **Audits (`audit_live_rooms.py` & `deep_polish_audit.py`):** `Arch upper landing: 6`, `0` residential leaks across all `958` modules, `0` `Material.Spare` traps in new residential/landing modules.
- **34-Style Targeted Gate (`modules.exe --only "Two-storey north-gable triple manor|Horizons shipwright launching ways|Atlas Core highway toll barrier" --do level,land,looks,around,builder,cross --threads 6`):** **PASS (`58 s`, `0` FAIL)** — `726,683` block codes, `136/136` level, `68/68` bay uneven-ground, `204/204` looks, `146/147` builder (`0` stuck, `34/34` above ground with `0` ladder / `0` another order of work), `1/3` buildable today (`Atlas Core highway toll barrier`).
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):** **PASS (`35 s`, `0` FAIL)** — `637` level + `119` uneven (`756` recipes), `3,366` new-module bare checks, `480` buildings in `16` villages (`0` twins & `0` near-twins in `6,960` pairs, `0` cross-village home shape repeats!), `every module is in a building of the recipes that passes`.
- **Visual Inspection:** `batch72-architect-harbor-toll-sheet.png` (`4752×2248`) inspected at high resolution — crisp stone-and-larch two-storey north-gable manor (`andesite-larch`) with clean stair-to-landing rail and 3-bed suite, authentic bay-spanning keel-launching ways with triple overhead hoist beams (`basalt-larch`), and warm hipped stone drive-through highway tollhouse (`bauxite-acacia`).
- **Hygiene:** `git diff --check` clean (`0`), `#635` restored (`kits/`, `modules/walls/`), `0` `.cs` diffs.
