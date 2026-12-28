# Batch 74 — Complete `>= 10` Core Profession Floor (`woodcutter`/`butcher -> 10`, `arborist -> 7`) & RopeWerks Arched Timber Bridge

- **Project 66 Draft:** `[MODULES] Batch 74 — Complete >=10 Profession Floor (Woodcutter & Butcher -> 10, Arborist -> 7) + RopeWerks Arched Timber Bridge` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, 4 active mods (Kin & Craft, Atlas Core, RopeWerks, Horizons & Hulls), zero residential leaks, **Polish-Test-Push-First** standard.

## Added Modules (`+4`, Library Total: `966`, Recipes: `765`)

Completes a **universal `>= 10` dedicated-workshop floor across all 16 core Kin & Craft professions** (`butcher`, `potter`, `tailor`, `tanner`, `woodcutter` all at `10`, up to `smith: 25`) while lifting `arborist` (`5 -> 7`), and adds a stepped RopeWerks arched timber stream bridge spanning cleanly over open water:

| Module | Profession / Role | Footprint & Medieval Design |
|---|---|---|
| `workshop/forest-nursery-barn` | **`woodcutter 9 -> 10`**, `arborist 5 -> 6` (**buildable today**) | `9×7`, `sides open`, `roof gable east 7`, open-front medieval sapling nursery & split-cordwood barn with north tool wall, potted saplings, stacked logs, firewood piles, watering barrel & overhead tie-beams |
| `workshop/butchers-salting-house` | **`butcher 9 -> 10`**, `cook 19 -> 20` (**buildable today**) | `7×7`, `underfoot stone`, `edge stone`, `roof hip 7`, hipped stone meat-salting house with corner hearth & masonry chimney, oak brine barrels, chopping block, spice crocks, wall cleaver racks & storage chests |
| `workshop/silviculturists-lodge` | **`arborist 6 -> 7`**, `carpenter 22 -> 23` (**buildable today**) | `9×7`, `roof gable east 7`, east-gabled woodland warden's lodge with hearth & chimney, potted saplings, forestry seed-archive bookcase, seasoned timber rounds, grafting & joinery benches |
| `bridge/timber-arch-bridge` | RopeWerks arched stream carriageway (`land=stream`, `foot=posts`) | `7×13`, `level 1`, `high 6`, stepped masonry-and-timber arch bridge rising 2 blocks over an open unobstructed water span beneath triple king-post timber tie-beam gantries, mid-span resting benches & 4 glowing abutment lanterns |

## Added Recipes (`+4`)
1. `Forester's sapling and cordwood barn` (`for trade=woodcutter`) — **buildable today**
2. `Stone brine and meat-salting house` (`for trade=butcher`) — **buildable today**
3. `Silviculturist's seed and timber lodge` (`for trade=arborist`) — **buildable today**
4. `RopeWerks arched timber stream bridge` (`for land=stream foot=posts`)

## Polish-Test-First Verification Evidence
- **Polish Fixes Caught & Resolved Before Push:**
  - `bridge/timber-arch-bridge`: converted `map2` outer stringers to `I=====I`/`T=====T` (structural timber stringer beams + resolved `git diff --check` 7-equals conflict-marker warning).
  - `workshop/silviculturists-lodge`: shifted potted sapling `(4,1) -> (3,1)` to keep port 2 doorway fully clear.
  - `workshop/butchers-salting-house`: shifted curing bench `(4,4) -> (3,4)` to give clear standing access in front of east wall rack `)@5,4`.
- **Leak Audit (`deep_polish_audit.py`):** `0` residential leaks across all `966` modules.
- **34-Style Targeted Gate (`modules.exe --only ... --do level,land,looks,around,builder,cross --threads 6`):** **PASS (`22 s`, `0` FAIL)** — `726,683` block codes, `202/202` level, `68/68` stream uneven-ground, **`34/34` `cross` bridges walked bank-to-bank over flowing water with 0 falls (`14` steps)**, `303/303` looks, **`202/202` builder (`0` ladder, `0` stuck)**, **`3/3` level workshops buildable today**.
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):** **PASS (`27 s`, `0` FAIL)** — `645` level + `120` uneven (`765` recipes), `3,366` bare checks, `480` buildings in `16` villages (`0` twins in `6,960` pairs, `0` cross-village home shape repeats!), `every module is in a building of the recipes that passes`.
- **Visual Inspection:** `batch74-professions-bridge-sheet.png` (`4368×1752`) inspected at high resolution across `basalt-larch`, `bauxite-acacia`, `bauxite-purpleheart`, and `andesite-larch` (clean curving timber arch clearing the stream channel).
- **Hygiene:** `git diff --check` clean (`0`), `#635` restored (`kits/`, `modules/walls/`), `0` `.cs` diffs.
