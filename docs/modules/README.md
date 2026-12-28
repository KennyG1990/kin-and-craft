# Module Library Expansion — Documentation Space (Gemini)

This folder is the per-topic documentation space for expanding the Kin & Craft modular building library beyond the RC7 baseline (`667 modules`, `17 styles`, `codex/kin-and-craft-rc7-handbook` at `65b961f`) on branch `gemini/modules`.

- **GitHub Project 66 (V4 source of truth):** [Kin & Craft — Modules](https://github.com/users/KennyG1990/projects/66) (`Surface: Modules`, `Modules` board view, plus `Coverage` board column `Modules`). Every batch is a **project-only draft spec card** with its goal, scope, acceptance checks, claimed files, commit SHA, and evidence.
- **No monolithic logs:** Each batch gets one small file here (`batch-NN-<theme>.md`) plus one short tradition doc in [docs/architecture](../architecture) when introducing a new vernacular tradition.

## Reconciliation Checklist (Run Before Every Batch)

1. Read existing files in `docs/modules/` and check `tests/modules/make/notes/*.txt` to avoid duplicate module names or redundant footprints.
2. Check Project 66 `Surface: Modules` drafts (`Todo` / `In Progress` / `Review`) and update the active spec card in place before editing.
3. Preserve unrelated files — in particular, restore `Villagers/assets/kinandcraft/config/villagermodules/kits/` and `modules/walls/` after running `modules.py` due to known bug `#635` (where `walls.main()` rewrites draw-gate files).
4. Run full verification with `modules.exe` (`--do level,looks,around,wrong,bare,builder`, plus `--homes` for residential batches), render isometric exteriors and cutaways with `draw.py` + `sheet.py`, visually inspect every sheet, and verify `git diff --check`.
5. Commit on `gemini/modules`, update the Project 66 draft card in place (`Review`, `Awaiting: Ken`, commit SHA, evidence), reopen and verify the saved card, then advance to the next batch.

## Completed & Active Batch Notes

- [batch-01-horizons-sail-and-shipwright.md](batch-01-horizons-sail-and-shipwright.md) — Horizons & Hulls: `workshop/sail-loft`, `workshop/shipwright-shed` (`fb5014f`)
- [batch-02-residential-variety.md](batch-02-residential-variety.md) — Live-builder residential variety: `living/{hearth-alcove,stove-hall,veranda-cottage}`, `bedroom/{corner-bedroom,bay-bedroom}`, `empty/empty-t` (`68ed0d5`)
- [batch-03-missing-vs-craft-rooms.md](batch-03-missing-vs-craft-rooms.md) — Missing Vintage Story craft rooms: `workshop/{casting-room,cooperage,brewhouse}`, `community/apothecary` (`d8697b9`)
- [batch-04-horizons-airshipyard.md](batch-04-horizons-airshipyard.md) — Horizons & Hulls airshipyard: `workshop/{balloon-hall,rigging-store,propeller-shop}`, `tower/mooring-tower` (`cf9e159`)
- [batch-05-attics-lofts-dining.md](batch-05-attics-lofts-dining.md) — Multi-storey residential variety: `attic/{dormer-bedroom,gable-study}`, `dining/{hearth-dining,bay-dining}`, `loft/chalet-loft`, `kitchen/hearth-scullery` (`b6fd3a2`)
- [batch-06-watershed-and-frontier.md](batch-06-watershed-and-frontier.md) — Watershed & Wild Pulse: `gully/{watermill-house,wharf-store}`, `community/coaching-inn`, `living/hunters-lodge`, `storage/game-larder` (`fd57cd0`)
- [batch-07-iron-and-axle.md](batch-07-iron-and-axle.md) — Iron & Axle industrial halls: `workshop/{sawmill-shed,stamp-mill,millwright-hall}`, `storage/freight-depot` (`30a0e40`)
- [batch-08-compact-vernacular.md](batch-08-compact-vernacular.md) — Compact live-builder vernacular homes & empty shells: `empty/{empty-corner,empty-bay}`, `living/{stave-cottage,engawa-house,narrow-townhouse}`, `bedroom/alcove-bedroom` (`936f9ba`)
- [batch-09-civic-landmarks.md](batch-09-civic-landmarks.md) — Civic landmarks: `community/{guildhall,market-arcade,alms-hall}`, `tower/bell-tower` (`7e8e23d`)
- [batch-10-deep-craft-cellars.md](batch-10-deep-craft-cellars.md) — Fracture & Foundry deep craft & cellars: `workshop/{assay-office,clockwork-study}`, `cellar/{cheese-cave,wine-vault}` (`437126c`)
- [batch-11-orchards-conservatories.md](batch-11-orchards-conservatories.md) — Orchards, apiaries & conservatories: `glasshouse/herb-conservatory`, `farm/{apiary-house,orchard-press-house,threshing-barn}` (`9709c59`)
- [batch-12-terrain-and-crossings.md](batch-12-terrain-and-crossings.md) — Bridges, hillside cottages, cliff refuge & road outpost: `bridge/shop-bridge`, `hillside/terraced-cottage`, `mountain/rock-refuge`, `outpost/customs-gatehouse` (`dd895c2`)
- [batch-13-courtyards-cloisters.md](batch-13-courtyards-cloisters.md) — Courtyards, colonnades, U-villa & banquet hall: `outdoors/pergola-court`, `hall/colonnade-gallery`, `living/courtyard-villa`, `community/banquet-hall` (`6195cd6`)
- [batch-14-artisan-guilds.md](batch-14-artisan-guilds.md) — Specialized artisan guilds & archive: `workshop/{bookbindery,chandlery,cartwright-yard}`, `community/village-archive` (`5dce516`)
- [batch-15-harbor-and-coast.md](batch-15-harbor-and-coast.md) — Harbor, headland lighthouse & fishing quarter: `tower/harbor-lighthouse`, `gully/drydock-slip`, `workshop/net-loft`, `living/fishermans-cottage` (`80fe1dc`)
- [batch-16-urban-townhouses.md](batch-16-urban-townhouses.md) — Multi-storey townhouses & shop-houses: `loft/{merchant-shophouse,baker-shophouse,corner-townhouse,stepped-rowhouse}` (`2295be3`)
- [batch-17-fortifications.md](batch-17-fortifications.md) — Fortifications, barbicans & beacons: `defence/{barbican-gate,bastion-tower,garrison-barracks,signal-beacon}` (`29960eb`)
- [batch-18-world-vernaculars.md](batch-18-world-vernaculars.md) — World vernacular homes: `living/{alpine-chalet,adobe-terrace-house,timber-longhouse,loggia-house}` (`aca53ba`)
- [batch-19-watershed-settlements.md](batch-19-watershed-settlements.md) — Watershed river, marsh & canal architecture: `bridge/{toll-bridge,marsh-stilt-house}`, `gully/{water-forge,canal-house}` (`7b691eb`)
- [batch-20-grand-civic.md](batch-20-grand-civic.md) — Grand civic institutions: `community/{thermal-bathhouse,scriptorium-hall}`, `outdoors/village-amphitheatre`, `tower/observatory-tower` (`4221ff0`)
- [batch-21-agricultural-processing.md](batch-21-agricultural-processing.md) — Agricultural processing: `farm/{oast-kiln,creamery-dairy,root-barn}`, `barn/smokehouse-yard` (`e569820`)
- [batch-22-styles-and-cottages.md](batch-22-styles-and-cottages.md) — 4 new architectural house styles (`laid-logs-thatch`, `log-sod`, `plaster-terracotta`, `copper-ashlar`) & 4 `Handwork.Can` survival cottages (`empty/empty-u-nook`, `living/{peat-crofters-hut,twin-gable-cottage}`, `bedroom/double-alcove-bedroom`) (`0ad46e2`)
- [batch-23-ropewerks-mills.md](batch-23-ropewerks-mills.md) — RopeWerks & Iron-and-Axle mechanical mills: `workshop/{fulling-mill,hoist-warehouse,lime-kiln-works,winch-house}` (`6fc728d`)
- [batch-24-subterranean-vaults.md](batch-24-subterranean-vaults.md) — Subterranean vaults, crypts & cisterns: `cellar/{ice-house,smugglers-vault}`, `basement/stone-ossuary`, `tunnel/cistern-gallery` (`b9f89bd`)
- [batch-25-frontier-and-review.md](batch-25-frontier-and-review.md) — Wild Pulse frontier lodges & V4 25-Close Process Review Pilot: `outpost/{ranger-watchpost,wayfarers-shrine}`, `living/trappers-cabin`, `storage/fur-drying-shed` (`9070098`)
- [batch-26-styles-and-shops.md](batch-26-styles-and-shops.md) — 2 new regional styles (`timber-redwood`, `sandstone-cream`) & 4 buildable-today shops/guest wing (`workshop/{herbalists-stall,cobblers-shop,jewelers-bench}`, `loft/inn-wing`) (`0d54009`)
- [batch-27-mountain-hillside.md](batch-27-mountain-hillside.md) — High-altitude mountain & hillside architecture: `mountain/{cliff-monastery,ore-gallery}`, `hillside/{vineyard-press,stepped-granary}` (`86b1973`)
- [batch-28-bridges-belfry.md](batch-28-bridges-belfry.md) — Bridges, boathouse slipway & guild clock belfry: `bridge/{covered-footbridge,mill-bridge}`, `gully/boathouse-slip`, `tower/clock-belfry` (`c3fef1a`)
- [batch-29-plazas-styles.md](batch-29-plazas-styles.md) — 2 new regional styles (`basalt-larch`, `chalk-slate`) & 4 cultural civic plaza modules (`outdoors/market-fountain`, `community/{town-court,music-pavilion}`, `hall/clock-arcade`) (`4574dc7`)
- [batch-30-docks-and-audit.md](batch-30-docks-and-audit.md) — Horizons & Hulls grand maritime docks (`gully/harbor-crane-wharf`, `tower/beacon-spire`, `workshop/compass-maker`, `storage/sail-warehouse`) + Milestone 30 Full-Library Sweep & V4 10-Close Safeguard Audit (`9493e36`, pushed to `origin/gemini/modules`)
- [batch-31-harvest-commons.md](batch-31-harvest-commons.md) — Seasonal harvest commons & rural barns: `outdoors/maypole-green`, `barn/dutch-hay-barn`, `farm/cider-mill`, `community/harvest-hall` (`ccad72c`)
- [batch-32-survival-styles.md](batch-32-survival-styles.md) — 2 new `"land": true` survival styles (`laid-logs-wood`, `cob-wood` → 8 survival styles, all 5 shelters) & 4 `Handwork.Can` modules (`empty/empty-l-wing`, `living/{long-croft-cottage,porch-cabin}`, `bedroom/hearth-side-bedroom`) (`983daf6`)
- [batch-33-desert-oases.md](batch-33-desert-oases.md) — 2 new regional styles (`bauxite-acacia`, `clinker-walnut` → 16 regional + 8 survival = 24 styles) & 4 desert/oasis modules (`community/caravanserai-gate`, `outdoors/oasis-court`, `living/courtyard-riad`, `workshop/spice-bazaar`) (`5d7aa7d`)
- [batch-34-woodland-crafts.md](batch-34-woodland-crafts.md) — Woodland timber crafts & alpine waystations (Edge & Sinew / Wild Pulse): `living/foresters-stead`, `workshop/{fletchers-lodge,charcoal-burners-hut}`, `outpost/mountain-waystation` (`83b1f3c`, pushed to `origin/gemini/modules` & handed off on `#730`)
- [batch-36-watershed-locks.md](batch-36-watershed-locks.md) — Watershed aqueducts, RopeWerks drawbridge gate, canal lock house & Atlas Core ferry landing (+ [companion-mod-gaps.md](../architecture/companion-mod-gaps.md)): `bridge/{aqueduct-arch,drawbridge-gate}`, `gully/{lock-keepers-house,ferry-landing}` (`d7c480a`)
- [batch-37-horizons-skyports.md](batch-37-horizons-skyports.md) — Horizons & Hulls skyports, VOR wind-beacon & airship/boat framing yards: `tower/{sky-cargo-tower,wind-beacon-tower}`, `workshop/{wing-wrights-hall,boiler-works}` (`3d75aa6`)
- [batch-38-ropewerks-lifting.md](batch-38-ropewerks-lifting.md) — RopeWerks chain forge, compact cordage shed, cliff hoist & mine headframe: `workshop/{chain-smithy,cordage-shed,mine-headframe}`, `mountain/cliff-hoist` (`2259955`)
- [batch-39-atlas-heavyworld.md](batch-39-atlas-heavyworld.md) — Atlas Core / HeavyWorld structural yards, airship mooring pad, Horizons boarding quay & 9th survival style (`styles/log-wood.json`, completing 9/9 `Handwork.all` matrix -> 25 house styles): `workshop/masons-lodge`, `storage/cargo-transfer-bay`, `outdoors/airship-pad`, `gully/boarding-quay` (`f8be03b`)
- [batch-40-heavyworld-audit.md](batch-40-heavyworld-audit.md) — HeavyWorld timber flumes & retaining terraces, Horizons sky-control tower & rotor yard + Milestone 40 Sweep & V4 10-Close Safeguard Audit: `hillside/retaining-terrace`, `gully/log-flume-landing`, `tower/sky-control-tower`, `workshop/rotor-test-yard` (`f7574ca`)
- [batch-41-carriages-sleds.md](batch-41-carriages-sleds.md) — Horizons draft-elk harness barns, coach-houses, winter wolf-sled kennels & carriage ramps: `barn/{coach-house,sled-kennel}`, `workshop/harness-maker`, `way/wagon-ramp` (`f7fa33d`)
- [batch-42-vtol-alpine.md](batch-42-vtol-alpine.md) — Horizons helicopter pads, canyon VTOL supply depot, HeavyWorld snow-shedding alpine barn & VOR beacon mast: `outdoors/heli-landing-pad`, `outpost/canyon-heli-outpost`, `barn/alpine-snow-barn`, `tower/sky-beacon-mast` (`a4c86c4`; `#755` `Charcoal pit` coverage & `#750` padding hygiene at `3445412`)
- [batch-35-strongholds.md](batch-35-strongholds.md) — Subterranean strongholds & Fracture-and-Foundry caverns: `mountain/{rock-tavern,rock-foundry}`, `tunnel/mine-gallery`, `cellar/alchemists-vault`
