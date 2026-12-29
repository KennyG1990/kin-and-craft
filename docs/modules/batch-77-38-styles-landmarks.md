# Batch 77 — `38` Regional Medieval Styles (`rammed-bamboo` & `brick-creamclay`) + Horizons Tidal Mill Wharf, Atlas Semaphore Belfry, Oxen Wain Barn & Abbey Rose Labyrinth (`978` Modules)

- **Project 66 Draft:** `[MODULES] Batch 77 — 38 Regional Styles (Rammed-Bamboo & Brick-Creamclay) + Horizons Tidal Mill Wharf, Atlas Semaphore Belfry, Oxen Wain Barn & Abbey Rose Labyrinth (978 Modules)` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, 4 active mods (Kin & Craft, Atlas Core, RopeWerks, Horizons & Hulls), zero residential leaks, **Polish-Test-Push-First** standard.

## Added Regional Medieval House Styles (`+2`, Total: `38` Regional + `9/9` Survival = `47` Styles, `156` Fronts)

Expands verified style block coverage past **`815,275` Vintage Story block codes** with two luminous, sharply contrasting medieval vernaculars:

| Style | Palette & Medieval Inspiration | Fronts (`4` each) |
|---|---|---|
| `styles/rammed-bamboo.json` | **Rammed earth and split bamboo** — pitched layered `rammed-light-plain`/`thickheavy`/`thinheavy` & `mudbrick` walls (`packeddirt` builder fallback) beneath golden pitched `bamboo` / `agedthatch` roofs (distinct from flat `mudbrick-flat`) | `layered rammed earth`, `banded earth courses`, `sun-dried mudbrick`, `earthen timber frame` |
| `styles/brick-creamclay.json` | **Pale kiln-brick and cream tile** — sunny medieval market-town `claybricks` (`cream`/`tan`/`gray`/`orange`) with limestone quoins & birch/maple woodwork beneath warm `creamclay` & `tanclay` roofs | `cream kiln-brick`, `pale timber brick`, `whitewash over brick`, `ashlar-quoin brick` |

## Added Modules (`+4`, Library Total: `978`, Recipes: `775`)

| Module | Companion-Mod / Role | Footprint & Medieval Design |
|---|---|---|
| `gully/tidal-mill-wharf` | Horizons & Hulls tidal mill & loading wharf (`land=bay`, `foot=posts`, `trades miller carpenter`) | `9×11`, `high 4`, `roof gable north 9`, timber millroom housing a **validated twin-quern mechanical power train** (`Q` + `│` vertical spindles + `╬`/`═`/`Φ` loft bevel gears!) opening onto a covered waterfront flour-cask wharf over bay pilings |
| `tower/signal-semaphore-belfry` | Atlas Core & RopeWerks medieval signal watch-belfry | `9×9`, `high 20`, `sides yard`, stone guardroom & flared eaves skirt (`cap skirt 0-8,0-8 4 1`) supporting a windowed wooden spiral-stair tower rising to an open fire-brazier gallery with projecting timber semaphore arms (`T@0,4 T@8,4`) beneath a gabled belfry roof (`cap gable north 0-8,0-8 15 #`) |
| `barn/oxen-wain-barn` | Atlas Core & Kin & Craft draft-oxen cart barn | `11×9`, `sides yard`, `covered`, `high 9`, `cap gable north 0-10,0-7 3 #`, stone-flagged central cartway flanked by double hay mows, harness crates, axle-grease barrels & heavy overhead tie-beams |
| `outdoors/abbey-rose-labyrinth` | Medieval monastic contemplative garden court | `11×11`, `sides yard`, `high 4`, low drystone perimeter curbs with four glowing corner stone lantern piers, sunlit lavender & cornflower herb beds on grass, four oak benches & a lantern-lit central stone plinth |

## Added Recipes (`+4`)
1. `Horizons tidal mill and wharf` (`recipes/gully.txt`, `for trade=miller land=bay foot=posts`)
2. `Atlas semaphore signal watch-belfry` (`recipes/tower.txt`)
3. `Draft-oxen and Atlas wain barn` (`recipes/barn.txt`)
4. `Walled abbey lavender labyrinth court` (`recipes/outdoors.txt`)

## Polish-Test-First Verification Evidence
- **Polish Fixes Caught & Resolved Before Push:**
  - `brick-creamclay.json`: replaced `"fire"` in `vary.brick` with `"orange"` (matching `brickcourse-four-*` availability) and added `"stonebricks-{rock}"` builder fallback to `wall`.
  - `rammed-bamboo.json`: added `"packeddirt"` builder fallback to `wall` and all earthen fronts.
  - `tower/signal-semaphore-belfry`: cleared ground-floor U-corridor (`B`/`K` removed from corner turns) so every ground tile and chest is fully walkable.
  - `gully/tidal-mill-wharf`: upgraded single bevel gear into a fully connected twin-quern mechanical gear train (`Q` + `│` + `╬═Φ` at `x=5`) with an unobstructed central cart avenue and walkable rear mill aisle.
- **Leak Audit (`deep_polish_audit.py`):** `0` residential leaks across all `978` modules.
- **38-Style Targeted Gate (`modules.exe --only ... --do level,land,looks,around,builder,fields --threads 6`):** **PASS (`26 s`, `0` FAIL)** — **`815,275` block codes**, `156` fronts, `228/228` level, `76/76` bay uneven-ground (mechanical gear train 100% PASS!), `20/20` fields, `342/342` looks, `12/12` builder (`0` stuck, `0` another order of work).
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):** **100% PASS (`0` FAIL)** across all `38` regional styles and `775` recipes.
- **Visual Inspection:** `batch77-38-styles-landmarks-sheet.png` (`4752×2380`) inspected at high resolution across both new styles (`rammed-bamboo` & `brick-creamclay`).
- **Hygiene:** `git diff --check` clean (`0`), `#635` restored (`kits/`, `modules/walls/`), `0` `.cs` diffs.
