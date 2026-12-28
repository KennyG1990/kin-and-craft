# Batch 60 — Horizons & Hulls / Atlas Core Landmarks, 2 Regional Styles (`slate-redwood`, `andesite-larch`) & Milestone 60 Full Suite Sweep

- **Project 66 Draft:** `[MODULES] Batch 60 — Horizons & Hulls / Atlas Core Landmarks, 2 Regional Styles (slate-redwood & andesite-larch) & Full Suite Sweep` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, active 4-mod scope (Kin & Craft, Atlas Core, RopeWerks, Horizons & Hulls), WoW Horde-style medieval Zeppelin bastion architecture, zero residential leaks, **Polish-Test-Push-First** standard.

## Added Medieval Regional House Styles (`+2`, Regional Styles: `26`, Total Styles: `35`, Fronts: `108`)

| Style | Vernacular Palette | 4 Distinct Fronts |
|---|---|---|
| `styles/slate-redwood.json` | Blue-grey slate ashlar, whitewashed plaster & sea-blue daub framed in deep redwood half-timber under slate/grey clay roofs | `slate and plaster`, `redwood half-timber` (`frame [3,4]`), `misty slate ashlar`, `coastal blue daub` |
| `styles/andesite-larch.json` | Cool grey andesite masonry below whitewashed alpine plaster and warm golden larch upper storeys under grey clay/larch/sod roofs | `andesite and larch`, `alpine plaster`, `larch half-timber` (`frame [3,4]`), `grey andesite ashlar` |

## Added Landmarks & Workshops (`+4`, Library Total: `910`, Recipes: `715`)

| Module | Companion Mod / Trades | Live Pool Boost | Footprint & Medieval Design |
|---|---|---|---|
| `tower/horde-bastion-air-dock` | Horizons & Hulls (`berth north`) | 2nd distinct Horde Zeppelin Air-Dock | `11×15`, `high 24`, crenellated stone bastion keep, alternating stone-and-timber stair shaft, cantilevered north wooden gangplank (`3`-wide berth) flanked by twin prow beacon lanterns, gabled timber boarding pavilion (`cap gable north 1-9,5-13 19 #`) |
| `workshop/airship-riggers-hall` | RopeWerks + Horizons (`ropemaker weaver`) | `ropemaker 9 -> 10` | `9×7`, `high 4`, `roof gable east 7`, lofty rigging loft with stacked hemp bales, canvas cloth bolts, tar barrels, splicing post, cutting benches, wall racks & overhead tie-beams |
| `community/atlas-wayfarer-hall` | Atlas Core (`builder guard`) | `guard 8 -> 9` | `9×7`, `high 4`, `underfoot stone`, `edge stone`, `roof hip 7`, stout stone cartographer & road-warden hall with warming hearth, map-plotting benches, survey bookcases, waystone display case, 3 weapon racks & chests |
| `workshop/saddlers-leather-shop` | Kin & Craft (`tanner tailor`) | `tailor 5 -> 6`, `tanner 8 -> 9` | `7×7`, `roof gable north 7`, medieval saddler & harness-tailor's shop with oak tan barrels, folded saddlecloth bolts, harness display stand (`†`), stitching benches & leather chests |

## Added Recipes (`+5`)
1. `Fortified bastion zeppelin air-dock` (`recipes/tower.txt`)
2. `Fortified bastion zeppelin air-dock open for a berth` (`recipes/tower.txt`)
3. `Airship riggers and cordage hall` (`recipes/workshop-trades.txt`, `trade=ropemaker`)
4. `Saddler and leatherworker's shop` (`recipes/workshop-trades.txt`, `trade=tailor`)
5. `Atlas Core cartographer and road-warden hall` (`recipes/community.txt`, `trade=guard`)

## Polish-Test-First & Milestone 60 Full Suite Evidence
- **Residential Leak Audit (`deep_polish_audit.py`):** `0` leaks across all `910` modules; all new workshops/community halls carry valid Kin & Craft `trades`.
- **Targeted Gate (`modules.exe --only "..." --do level,looks,around,builder,skies,bare --threads 6`):**
  - `PASS 910 modules in 36 categories and 26 styles can be read` (**`557,998` block codes**, **`108` fronts** verified)
  - `PASS 260/260 buildings` across 26 styles & 4 directions (`PASS 390 looks`)
  - **`PASS 208/208 sky towers`** (`horde-bastion-air-dock` 16 blocks up, 3-wide open berth with 9 blocks clear air, zero headroom hits) + `PASS 52 bare`
  - **`PASS 156/156 today's builder (0 ladder, 0 another order of work)`** (`3/3` ground halls buildable today) + `52/52` air-dock builder (`0 ladder, 0 another order of work`).
- **Complete 23-Part Milestone 60 Offline Suite (`modules.exe --threads 6` — `2,614 s`, `FULL_SUITE_EXIT=0`, `0` FAIL):**
  - `31,114` level buildings (`600` recipes × `26` styles × 4), `5,946` uneven (`115` recipes), `4,160` cliff/slope workshops, `972` survival-material buildings, `973` bridges, `45,568` way pairs, `326` pens, `921` fields/gardens, `11,598` underground pairs + `10` mazes + `9` secret rooms, `1,456` sky towers, `2,470` bare-wall checks, `176` wrong + `1,495` broken refused, `686` balconies/verandas, `108` fronts & `46,671` looks, `480` village variety (`0` twins, `1.9` main room frequency), `377` chance buildings, `121,353` builder sightlines + `17,164` today's builder, all 5 wall kits + `170` broken walls refused, and `100%` module coverage (`every module is in a building of the recipes that passes`).
- **Survival Shelters Gate (`modules.exe --shelters --threads 6` — `SHELTERS_EXIT=0`):**
  - `108` kilns, `108` bakehouses, `108` smithies, `108` glassworks, `108` charcoal pits, `108` stores (`3,888` places each), `180` pens (`6,480` places), `1,440` gardens (`12,960` places).
- **Visual Inspection:** Rendered and inspected high-resolution exteriors & cutaways across `slate-redwood` and `andesite-larch` (`batch60-landmarks-styles-sheet.png`) — dramatic crenellated bastion zeppelin air-dock with pitched gabled pavilion and north gangplank, crisp slate/redwood and andesite/larch palettes, zero defects.
