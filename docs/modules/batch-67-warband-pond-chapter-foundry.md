# Batch 67 — 3rd Horde Zeppelin Sky-Dock (West Berth), Miller's Pond Green, Abbey Chapter House & Bell-Founder's Foundry

- **Project 66 Draft:** `[MODULES] Batch 67 — 3rd Horde Zeppelin Sky-Dock (West Berth), Miller's Pond Green, Abbey Chapter House & Bell-Founder's Foundry` (`Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, active 4-mod scope (Kin & Craft + Horizons & Hulls), **WoW Horde-style medieval Zeppelin Air-Dock**, zero residential leaks, **Polish-Test-Push-First** standard.

## Added Modules (`+4`, Library Total: `938`, Recipes: `743`)

| Module | Live Pool / Companion Mod | Footprint & Medieval Design |
|---|---|---|
| `tower/horde-warband-air-dock` | Horizons & Hulls (`berth west`, `Skies.cs` 16 blocks up) | `15×11`, `cap gable east 5-13,1-9 20 #`, `high 25`, 3rd WoW Horde-style medieval Zeppelin Air-Dock completing all three cantilevered berth axes (`east` + `north` + `west`): crenellated stone keep, timber-braced spiral stair shaft, cantilevered west timber gangplank with beacon lanterns & steep east-west gabled boarding pavilion |
| `outdoors/millers-pond-green` | Medieval civic park landmark | `11×11`, asymmetric village watering green featuring a stone-curbed NW corner pond with boarded watering jetty & barrel, twin shade oaks, cobbled cross-paths, stone lantern wellhead, benches & lavender/cornflower beds |
| `community/abbey-chapter-house` | Medieval civic council hall (`trades builder tailor`, **buildable today**) | `9×9`, `high 5`, `roof hip 9`, fireproof stone vaulted chapter house with north hearth, charter bookcases, master's lectern, long guild council table, woven cloth banners, display case & hanging chandelier |
| `workshop/bell-founders-foundry` | Medieval metalcraft (`trades smith builder`, **buildable today**) | `9×7`, `high 4`, `roof gable east 7`, fireproof stone bronze-casting foundry with triple flues/chimneys (bloomery + flue, hearth forge, firepit), anvil, twin ingot molds, quenching barrel, overhead bell-hoist beam & tool racks |

## Added Recipes (`+5`)
1. `West-berth timber zeppelin air-dock` (`recipes/tower.txt`)
2. `West-berth timber zeppelin air-dock open for a berth` (`recipes/tower.txt`, `out a.2`)
3. `Miller's watering pond green` (`recipes/outdoors.txt`)
4. `Medieval abbey chapter house` (`recipes/community.txt`, `trade=builder`) — **buildable today**
5. `Bell-founder's bronze foundry` (`recipes/workshop-trades.txt`, `trade=smith`) — **buildable today**

## Polish-Test-First Verification Evidence
- **Leak Audit (`deep_polish_audit.py`):** `0` residential leaks across all `938` modules.
- **30-Style Targeted Gate (`modules.exe --only "West-berth timber zeppelin air-dock|Miller's watering pond green|Medieval abbey chapter house|Bell-founder's bronze foundry" --do level,land,looks,around,builder,skies,fields --threads 6`):** **PASS (`33 s`, `0` FAIL)** — `938` modules / `30` regional styles (`640,466` block codes); `300/300` level; `16/16` field/herb/water checks; **`240/240` `Skies.cs` sky-tower checks** (`horde-warband-air-dock 16 blocks up`); `260/260` balconies/verandas; `450/450` looks; **`120/120` builder (`0` ladder, `0` stuck)**; `2/5` buildable today (`Bell-founder's bronze foundry`, `Medieval abbey chapter house`).
- **Cross-Library Gate (`modules.exe --one --do level,land,used,variety,bare --threads 6`):** **PASS (`24 s`, `0` FAIL)** — `625` level + `118` uneven (`743` recipes), `2,940` new-module bare checks, `480` buildings across `16` villages (`0` twins, `0` cross-village home shape/room repeats), `every module is in a building of the recipes that passes`.
- **Visual Inspection:** `batch67-warband-pond-chapter-foundry-sheet.png` (`3408×2850`) inspected at high resolution — crisp west-cantilevered Horde Zeppelin Air-Dock & steep gabled sky pavilion, balanced asymmetric watering pond park with jetty & oaks, vaulted limestone chapter house, and triple-flue bronze bell foundry.
- **Hygiene:** `git diff --check` clean (`0`), `#635` restored (`kits/`, `modules/walls/`), `0` `.cs` diffs.
