# Batch 79 — 4th WoW Horde Zeppelin Sky-Dock (`berth south`) & Terrain/Cellar Expansion

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 79 — 4th WoW Horde Zeppelin Sky-Dock (berth south) & Terrain/Cellar Expansion` (`Surface: Modules`, `Review / Ken`)
- **Totals after Batch 79:** **986 modules** across 36 categories (`+4`), **782 recipes** (`+5`), **38 regional + 9/9 survival = 47 house styles**, **156 fronts**, **815,275 verified VS block codes**.

## Architectural Motivation

1. **Complete all 4 compass berth orientations for Horizons & Hulls WoW Horde-style Zeppelin Sky-Docks:** Before Batch 79, the library had `tower/zeppelin-air-dock` (`berth east`), `tower/horde-bastion-air-dock` (`berth north`), and `tower/horde-warband-air-dock` (`berth west`). Adding `tower/horde-skyship-keep` (`berth south`, 16 blocks high, cantilevered timber sky-gangplank over the south bastion portal) completes all 4 cardinal skyship mooring bearings (`east`, `north`, `west`, `south`) under `Skies.cs`.
2. **Terrain-adapted medieval economy & subterranean craft variety:** Expands steep-slope (`hillside`), cliff-carved (`mountain`), and subterranean (`cellar`) pools with strictly pre-industrial Vintage Story craft spaces (`miller` hillside flour mill, rock-cut monastic scribe hermitage, and honey-mead fermentation cellar).

## Modules Added (`+4`)

| Module | Category | Footprint / Land | Role & Medieval Features |
|---|---|---|---|
| `tower/horde-skyship-keep` | `tower` | `11×15`, `high 25`, `cap hip` | 4th WoW Horde-style Zeppelin Sky-Dock (`1=path south path; 2=berth south`, `16 blocks up`): stone bastion keep with south timber hoarding deck, cantilevered boarding gangplank flanked by signal braziers, and hipped boarding pavilion. |
| `hillside/stepped-terraced-mill` | `hillside` | `9×9`, `high 7`, `steep-slope` | Two-level steep-slope flour mill (`trades miller`): cool lower stone flour vault opening onto the valley lane + interior stair rising to an east-gabled upper millroom with twin grinding querns, grain crocks, and storage chests. |
| `mountain/stone-hermitage` | `mountain` | `10×10`, `edge rock`, `cliff` | Rock-cut monastic anchorite hermitage carved into a cliffside with glowing hearth, twin beds, writing tables, and double-tier bookshelves. |
| `cellar/mead-brewing-vault` | `cellar` | `9×9`, `room cellar` | Four-piered stone honey-mead fermentation & tasting vault lined with oak casks, honey crocks, crates, and a vintner's bench. |

## Recipes Added (`+5`)

- `South-berth bastion zeppelin sky-dock` (`recipes/tower.txt`)
- `South-berth bastion zeppelin sky-dock open for a berth` (`out a.2`, `recipes/tower.txt`)
- `Stepped hillside flour mill` (`for trade=miller land=steep-slope`, `recipes/hillside.txt`)
- `Mountain anchorite hermitage` (`for people=2 land=cliff`, `recipes/mountain.txt`)
- `House over honey-mead cellar` (`recipes/levels.txt`)

## Polish & Verification Evidence

- **Polish fixed before shipping:** Cleared blocked corner cell `(1,4,6)` in `hillside/stepped-terraced-mill` `map4` (removed barrel at `(1,5)` beside the stairwell fence) so all `30/30` walkable cells on steep slopes are reachable across all 38 styles.
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` (`kits/`, `modules/walls/`) restored, `git diff --check` clean, `0` residential leaks.
- **38-Style Targeted Gate (`--threads 6 --do level,land,skies,looks,around,builder`):**
  - `PASS 986 modules in 36 categories and 38 styles can be read`
  - `PASS 815275 block codes of the styles are in the 13875 blocks of the game`
  - `PASS 228 buildings from 3 recipes, in 38 styles and four directions`
  - `PASS 152 buildings from 2 recipes for uneven ground find a place there`
  - `PASS 304 towers with a platform in the sky` (`NOTE horde-skyship-keep 16 blocks up`)
  - `PASS 342 buildings of the recipes, each with a look from its number`
  - `0` stuck builder pieces (`0 another order of work` across 190 builds)
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 659` level, `PASS 123` uneven, `PASS 3876` bare, `PASS 480` buildings in 16 villages (`0` twins in `6,960` pairs, `0` cross-village home shape repeats, `229` distinct modules in 288 homes), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Rendered and inspected at high resolution in `batch79-horde-south-terrain-sheet.png` across `suevite-grayclay`, `travertine-orangeclay`, `granite-sod`, and `brick-creamclay` — clean Horde skyship bastion silhouette, crisp hillside slope terrace stairs, cliff chimney venting cleanly through sod, and vaulted mead cellar pillars.
