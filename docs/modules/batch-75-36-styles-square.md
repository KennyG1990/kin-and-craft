# Batch 75 — `36` Regional Medieval Styles (`travertine-orangeclay` & `suevite-grayclay`), Live Hearth Hall, Guild Bell Square & Arborist Floor Lift (`970` Modules)

- **Project 66 Draft:** `[MODULES] Batch 75 — 36 Regional Styles (Travertine-Orangeclay & Suevite-Grayclay) + Live Hearth Hall, Guild Bell Square & Arborist Floor Lift (970 Modules)` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, 100% atomic residential rooms, zero `Material.Spare` traps, zero residential leaks, **Polish-Test-Push-First** standard.

## Added Regional Medieval House Styles (`+2`, Total: `36` Regional + `9/9` Survival = `45` Styles, `148` Fronts)

Introduces two untapped Vintage Story primary stone & clay-tile palettes, expanding verified style block coverage to **`766,794` game block codes** and jumping live 16-village home diversity from `216 -> 223` modules:

| Style | Palette & Medieval Inspiration | Fronts (`4` each) |
|---|---|---|
| `styles/travertine-orangeclay.json` | **Sunlit travertine and terracotta tile** — first primary `travertine` ashlar/aged-ashlar stone & first primary `orangeclay` Mediterranean roof tiles (`acacia`/`walnut`/`oak`/`baldcypress`, explicit `limestone` cobble/parapet/sand/gravel & `stonebrickstairs` overrides) | `golden travertine`, `aged travertine base`, `tuscan ochre daub`, `cloister timber frame` |
| `styles/suevite-grayclay.json` | **Volcanic suevite and ash-grey tile** — first primary greenish-grey volcanic `suevite` fieldstone/drystone & first primary `grayclay` roof tiles (`aged`/`pine`/`larch`/`birch`, explicit `granite` sand/gravel & `aged` grate overrides) | `suevite ashlar`, `crater drystone`, `silvered half-timber`, `upland plank gable` |

## Added Modules (`+4`, Library Total: `970`, Recipes: `769`)

| Module | Live Pool / Profession Lift | Footprint & Medieval Design |
|---|---|---|
| `living/hearth-gable-hall` | Live `Architect.cs` regional living hall (**`34 -> 35`**, **buildable today**) | `9×7`, `bed: 0`, `roof gable north 9`, corner masonry chimney & hearth, communal oak dining table, reading nook, bookcase, potted herbs, barrel & 4 doorways (zero `Material.Spare`) |
| `outdoors/guild-bell-square` | Medieval town civic square | `11×11`, `sides yard`, `covered`, `high 6`, cobbled civic plaza centered on a hip-roofed timber bell-cote canopy (`cap hip 4-6,4-6 4`) over a stone plinth & lantern, ringed by 4 tall corner stone lamp-pillars, resting benches, barrels, market tables & sunlit grass flower corners |
| `workshop/arborists-seed-barn` | **`arborist 7 -> 8`**, `gardener 15 -> 16` (**buildable today**) | `9×7`, `roof hip 7`, hipped seed-drying & sapling barn with potted tree starts, clay seed crocks, forestry bookcase, sorting/potting benches, watering barrels & wall pruning racks |
| `workshop/woodland-felling-camp` | **`arborist 8 -> 9`**, `woodcutter 10 -> 11` (**buildable today**) | `9×7`, `sides open`, `roof gable north 9`, open-front timberman's felling yard with north tool wall, felled trunks, split cordwood piles, replanting saplings, axe racks & exposed gable tie-beams |

## Added Recipes (`+4`)
1. `North-gable hearth hall homestead` (`hearth-gable-hall` + `nook-single-chamber` + `solar-double-chamber`, `for people=3 private=yes`) — **buildable today**
2. `Medieval guild bell-cote square` (`outdoors/guild-bell-square`)
3. `Arborist's hipped seed and sapling barn` (`for trade=arborist`) — **buildable today**
4. `North-gabled woodland felling camp` (`for trade=arborist`) — **buildable today**

## Polish-Test-First Verification Evidence
- **Polish Fixes Caught & Resolved Before Push:**
  - `travertine-orangeclay.json`: added explicit `stonesteps`, `corbel`, `halfstone`, `cobble`, `parapet`, `sand`, `gravel` overrides (`travertine` lacks cobblestone/drystone/sand/gravel variants in VS).
  - `suevite-grayclay.json`: added explicit `sand-granite` & `gravel-granite` overrides (`suevite` lacks sand/gravel in VS).
  - `workshop/arborists-seed-barn`: shifted second seed vessel from `(6,1)` to `(4,4)` so `(4,1)/(5,1)` never trap behind shut port 2.
- **Audits (`audit_live_rooms.py` & `deep_polish_audit.py`):** `Arch living: 35`, `0` residential leaks across all `970` modules.
- **36-Style Targeted Gate (`modules.exe --only ... --do level,land,looks,around,builder,fields --threads 6`):** **PASS (`36 s`, `0` FAIL)** — **`766,794` block codes**, `148` fronts, `429/429` looks, **`214/214` builder (`0` ladder, `0` stuck; `36/36` above ground with `0` ladder / `0` another order of work)**, **`3/4` buildable today**, `fields` 100% PASS.
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):** **PASS (`42 s`, `0` FAIL)** — `649` level + `120` uneven (`769` recipes), `480` buildings in `16` villages (`0` twins in `6,960` pairs, `0` cross-village home shape repeats, live 16-village home diversity jumped `216 -> 223` modules!), `every module is in a building of the recipes that passes`.
- **Survival `--making` Gate (`modules.exe --making --threads 6`):** **100% PASS across all 9 survival styles (`0` FAIL)**.
- **Visual Inspection:** `batch75-36-styles-square-sheet.png` (`3984×1152`) inspected at high resolution showcasing both new styles (`travertine-orangeclay` warm travertine ashlar & orangeclay tiles; `suevite-grayclay` volcanic suevite stone & cool grayclay tiles).
- **Hygiene:** `git diff --check` clean (`0`), `#635` restored (`kits/`, `modules/walls/`), `0` `.cs` diffs.
