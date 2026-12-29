# Polish & Cleanup Pass — Zero Residential Leaks, Style Fixes, Pre-Directive Prune, Horde Air-Docks & Full 23-Part Suite Certification

- **Project 66 Draft:** `[MODULES] Polish & Cleanup — Fix Leaks, Styles, Pre-Directive Prune, Horde Air-Docks & Residential Unlocks` (`PVTI_lAHODy9vBc4BvnC4zhVuvNY`, `itemId=359578838`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — Strictly medieval Vintage Story vernacular, strictly 4 active mods (**Kin & Craft**, **Atlas Core**, **RopeWerks**, **Horizons & Hulls**), **100% atomic combinable residential modules** (`0` monolithic houses).
- **Post-Polish Library Totals:** **`882` modules** (`36` categories), **`687` recipes** (`573` level + `114` uneven), **`25` house styles** (`9/9` survival `"land": true` + `16` regional medieval, `352,287` verified block codes).

## Issue 1 — Zero Non-Residential Leaks into `Architect.cs` Housing (`38` Modules Fixed)

- Audited every closed non-`Apart` module with `trades: []` against `Architect.cs:122` (`living` `firepit >= 1, chest >= 2, bed == 0`; `pantry` `chest >= 2, firepit == 0, bed == 0`; 1-room studio `bed 1–2, firepit >= 1`).
- Tagged all **38** leaking closed non-residential modules across `workshop`, `farm`, `storage`, `community`, `defence`, `hillside`, `loft/inn-wing`, and `loft/merchant-shophouse` with valid Kin & Craft `trades` (`smith`, `baker`, `potter`, `carpenter`, `glass`, `weaver`, `cook`, `miller`, `builder`, `arborist`, `gardener`, `ropemaker`, `butcher`, `guard`, `woodcutter`, `tanner`, `tailor`).
- Post-fix audit: **0** living-room, pantry, or studio leaks remain.

## Issue 2 — Survival & Regional Style Bug Fixes

- **Dead `"posts in the walls"` front fixed:** Added missing `"wall.frame": ["log-placed-{wood}-ud"]` (required by `Look.cs:102`) in `styles/cob-wood.json`, `styles/cob-sod.json`, and `styles/cob-thatch.json`.
- **Original `styles/log-thatch.json` enriched:** Added `"ends": ["gable", "gable", "half-hip"]` and 2 `"fronts"` (`"plain boards"`, `"posts in the walls"`).
- **Verified `styles/log-wood.json` `"overhang": 0`:** Tested `overhang: 1` against `--making`; board-roof overhang pushed camp shelters to `64–72 > 60` logs, confirming `"overhang": 0` is intentional and required for survival log budgets.
- All 9 `"land": true` survival styles dynamically spread **`89–124 / 1,000`** villages (`Making.Chosen` PASS).

## Issue 3 — Pre-Directive Prune (`-10` Modules, `-15` Recipes) & WoW Horde-Style Zeppelin Air-Docks (`+2` Modules)

- **Pruned 10 pre-directive modern / VTOL / VOR / discontinued-mod modules** (`notes/`, `recipes/`, `modules/`): `outdoors/heli-landing-pad`, `outpost/canyon-heli-outpost`, `workshop/rotor-test-yard`, `tower/sky-control-tower`, `tower/sky-beacon-mast`, `tower/wind-beacon-tower`, `workshop/wing-wrights-hall`, `workshop/boiler-works`, `workshop/stamp-mill`, `mountain/rock-foundry` (and `15` recipes; updated `Subterranean stronghold complex` to `ore-gallery`).
- **Cleaned flavor wording** (`HeavyWorld`, `apartment`, `boiler`, `skyport`) from medieval buildings (`barn/alpine-snow-barn`, `gully/log-flume-landing`, `hillside/retaining-terrace`, `workshop/masons-lodge`, `gully/canal-house`, `loft/merchant-shophouse`, `outdoors/airship-pad`, `tower/sky-cargo-tower`).
- **Built 2 new WoW Horde-style medieval Zeppelin Air-Docks** for **Horizons & Hulls**:
  - `tower/zeppelin-air-dock` (`15×11`, `high 24`, `cap hip 1-9,1-9 19`, `ports 1=path south path; 2=berth east`) — fortified stone gatehouse, banded timber shaft, flared brackets, protruding east wooden gangplank with flanking lanterns, pitched hipped timber canopy (`Skies.cs` `768/768` PASS).
  - `outdoors/airship-mooring-yard` (`11×11`, `sides yard`, corner raised timber boarding gangway, stone tie-down bollards, wind-flag mast, unobstructed N–S/E–W cobbled crossroads).

## Issue 4 — Unlock All `18` Blocked / Dead Residential Modules & Full-Suite Structural Bug Fixes

- **Stripped `Material.Spare` (`rug`/`hide`)** from 7 rooms: `attic/dormer-bedroom`, `attic/gable-study`, `bedroom/alcove-bedroom`, `living/fishermans-cottage`, `living/hunters-lodge`, `living/trappers-cabin`, `hillside/terraced-cottage` (`0` Spare-blocked residential modules remain).
- **Fixed chest/hearth minimums:** `kitchen/hearth-scullery` (`chest: 1 -> 2`), `dining/bay-dining` (added wall hearth + 2nd chest).
- **Converted 10 dead monolithic (`bed >= 3`) / open-sided early rooms into `Architect.cs`-eligible atomic rooms** (`sides closed`, zero `floor`, zero `Spare`, `bed: 0` living halls / closed arcade hallway): `living/{foresters-stead,courtyard-riad,timber-longhouse,engawa-house,loggia-house,alpine-chalet,courtyard-villa,adobe-terrace-house}`, `loft/{corner-townhouse,stepped-rowhouse}`, `hall/colonnade-gallery`, and updated modular recipes (`recipes/home.txt`, `recipes/community.txt`) to attach separate bedrooms. Regional `Architect.cs` `bed: 0` living pool expanded to **31** rooms!
- **Full-suite structural bug fixes uncovered & resolved across the entire 882-module library:**
  - `bridge/covered-footbridge`: replaced `'` rail with `f` (`cross` `593/593` PASS).
  - `bridge/marsh-stilt-house`: raised deck (`level 2`, 2-block stilts) so it never dams water (`cross` `593/593` PASS).
  - `outdoors/pergola-court` & `outdoors/tiered-fountain-park`: replaced decorative `s` (`soil`) near fountain water with turf (`.`) (`fields` `556/556` PASS).
  - `outdoors/market-fountain`: raised corner `I` posts to `high 3` for non-empty `Variety.Solid` (`variety` `480/480`, `0` twins PASS).
  - `outdoors/duck-pond-park`: added full-height cobble `O@5,1 O@5,9` stair approaches (`18,250/18,250` level + `27,375/27,375` looks PASS).
  - `community/music-pavilion`: switched inset roof to `sides open` + `covered` + `cap hip 1-9,1-9 4` + `high 9` so `overhang: 0` styles (`copper-ashlar`, `dressed-stone`, `mudbrick-flat`) and all `43,076` `ways` pairs pass cleanly.
  - `storage/fur-drying-shed`: moved side drying-frame fences onto `x=0,6` with `fc...df` so zero outer side cells can be trapped in random `Chance` layouts (`378/378` PASS).
  - Gap 1 camp shelters (`gabled-camp-store`, `hip-camp-store`, `hip/lean-to-{smithy,bakehouse,kiln,glassworks}-shelter`): raised `hip`/`lean-to` shelters to `high 4` for 2-block eave headroom (`ways` `43,076/43,076` PASS) and compacted `lean-to-{smithy,kiln,glassworks}-shelter` to `5×5` so all 9 survival styles stay `<= 60` logs (`--making` `9 × 1,218 = 10,962` PASS).

## Full Offline Contract Suite Verification (`0` FAIL Lines Across Every Check)

- **`modules.exe --threads 6` (Complete 23-Part Suite, `1447 s`, exit `0`):**
  - `882` modules / `36` categories / `16` regional + `9` survival styles / `352,287` block codes — **PASS**
  - `level` (`18,250/18,250` across `573` recipes), `land` (`3,614/3,614` across `114` uneven recipes), `faces` (`2,560/2,560`), `poor` (`972/972`) — **PASS**
  - `cross` (`593/593` + `13` broken), `ways` (`43,076/43,076` + `6` broken), `herds` (`198/198` + `31` broken), `fields` (`556/556` + `22` broken) — **PASS**
  - `passages` (`11,598` door pairs + `10` mazes + `9` secrets + `16` broken), `skies` (`768/768` + `6` broken, incl. `zeppelin-air-dock` 16 blocks up), `bare` (`1,488/1,488`) — **PASS**
  - `wrong` (`176 + 1,402` refused), `around` (`613` balconies/verandas), `looks` (`68` fronts + `27,375/27,375` styled buildings) — **PASS**
  - `variety` (`480/480` buildings in `16` villages, `0` twins in `6,960` pairs, `288` homes), `chance` (`378/378` random 2–8 module assemblies) — **PASS**
  - `sight` (`121,353`), `builder` (`210` unreachable-from-ground, `10,298/10,872` builder-of-today, `263/837` recipes buildable today), `growth` (`52` rooms added), `rooms` (`14` empty rooms / `127` trades), `ramparts` (all `5` wall kits + `170` wrong walls), `used` (`882/882` modules covered) — **PASS**
- **`modules.exe --shelters --threads 6` (exit `0`):** `108` kilns, `108` bakehouses, `108` smithies, `108` glassworks, `72` charcoal pits, `108` stores, `180` pens, `1,440` gardens — **ALL PASS**.
- **`modules.exe --making --threads 6` (exit `0`):** All `9/9` survival styles (`cob-sod..log-wood`) 1–4 people + `9 × 1,218 = 10,962` shelter/pen cases + `Making.Chosen` (`89–124 / 1,000`) — **ALL PASS**.
- **Guards:** `git diff --check` exit `0`; `0` `.cs` edits and `0` `#635` (`kits/`, `modules/walls/`) diffs since `65b961f`.
- **Visual Inspections:** `survival-styles-polished-sheet.png`, `horde-air-docks-sheet.png`, `polish-unlocked-residential-sheet.png`, `bandstand-music-pavilion-copper-ashlar.png`, `village-duck-pond-park-timber-stone.png`, `frontier-trappers-cabin-log-shingle.png`.
- **Core Diagnostic Note (Non-Blocking, Zero C# Touched):** During intermediate testing, `Chance` pairing original `glasshouse/pit-glasshouse` (`turf` roof at `Y=2`) + original `workshop/turners-hut~` (`high 2`, gable overhang at `Y=4`) surfaced a pre-existing `Check.cs:79` edge case where an adjacent module's gable overhang above a covered `turf` roof flags `(3,3,9)` as an unreachable indoor floor cell. Left untouched per scope boundary (zero C# edits on `gemini/modules`).
