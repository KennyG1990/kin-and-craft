# Companion-Mod Architectural Gap Analysis — Atlas Core, RopeWerks & Horizons & Hulls

*Audit performed against `vs-atlas-core` (+ `run/hull/HeavyWorld`), `vs-ropewerks`, and `vs-horizons-hulls` vs. the Kin & Craft `817`-module / `24`-style baseline (`83b1f3c`). All proposed modules remain 100% vanilla Vintage Story blocks (`shared.json`) so Kin & Craft stays standalone while providing native architectural homes for every companion-mod trade and gameplay loop.*

## 1. Horizons & Hulls (`vs-horizons-hulls`)
- **Active Villager Trades & Systems:** `sailmaker` (`rigging`, `sail`, `balloon`, `canvas`), `shipwright` (`planking`, `plywood`, `timber`, `helm`, `capstan`, `rudder`, `propeller`, `hub`, `gearbox`, `crossgear`, `nacelle`, `stubwing`, `wingroot`, `millhead`, `ribwork`, `hoop`, `adze`), `smith` (`sheet-copper/iron/steel`, `mouth`, `engine`, `instruments`, `steersman`), plus `berth` docking blocks, `boardingladder` quay cleats, and windmill-driven `beacon` VOR navigation towers (`docs/design/beacon.md`).
- **Existing Coverage:** `workshop/{sail-loft,shipwright-shed,balloon-hall,rigging-store,propeller-shop,compass-maker}`, `storage/sail-warehouse`, `gully/{drydock-slip,boathouse-slip,harbor-crane-wharf}`, `tower/{sky-keep,sky-stave,sky-spiral,mooring-tower,harbor-lighthouse,beacon-spire}`.
- **Identified Architectural Gaps:**
  1. **Skyport Cargo Docking Tower (`tower/sky-cargo-tower`):** Only 4 `berth`-port sky towers exist (`Skies.cs`, platform ≥ 12 high, 3-wide open gap with 9 blocks clear air); none has a ground freight bay + hoisted shaft for inter-village airship trade.
  2. **Wind-Driven Navigation Beacon Tower (`tower/wind-beacon-tower`):** Horizons' VOR beacon (`beacon.md`) requires a windmill/axle-driven mechanism on a tall hill or tower; existing lighthouses/beacons are fire-only.
  3. **Wing, Ribwork & Rotor-Shroud Framing Hall (`workshop/wing-wrights-hall`):** Long-span `shipwright`/`carpenter` framing barn for carving 16-block wings, curved/V-hull planking, ribwork, and rotor shroud hoops.
  4. **Steam-Boiler & Riveted Metal-Sheet Foundry (`workshop/boiler-works`):** Dedicated `smith` marine/airship foundry for steam engines, riveted hull sheets, balloon `mouth` rings, and 6-dial gauge calibration.
  5. **Open Village Airship Ground-Mooring Pad (`outdoors/airship-pad`) & Boarding Quay (`gully/boarding-quay`):** Ground tie-down bollards + fuel/water stacks for landing inside villages, and a waterfront quay scaled for Horizons `berth` & `boardingladder` cleats.

## 2. RopeWerks (`vs-ropewerks`)
- **Active Villager Trades & Systems:** `ropemaker` (`coil-flax/reed/leather`, `ladder-flax/reed`), `smith` (`coil-iron/steel`, `winch`, `hinge`), plus real weighted/tensioned ropes, gearbox/brake winches, hinged drawbridges, multi-rope cargo slings, rappelling cliffs, and mine hoists.
- **Existing Coverage:** `workshop/{rope-house,rope-walk,rope-lean-to,rope-gallery,winch-house,hoist-warehouse,rigging-store}`, `bridge/rope-bridge`.
- **Identified Architectural Gaps:**
  1. **Hinged Drawbridge Gatehouse (`bridge/drawbridge-gate`):** RopeWerks' headline land build (twin hinge beams + overhead winch/chain loft over a stream/moat) is missing from `bridge/`.
  2. **Heavy Chain, Hinge & Winch Forge (`workshop/chain-smithy`):** Dedicated `smith` workshop for 10t/25t iron/steel chains, anchor weights, drawbridge hinges, and winch drums.
  3. **Compact Early-Village Cordage & Rope-Ladder Shed (`workshop/cordage-shed`):** Small, buildable-today `ropemaker` hut for coils and roll-up ladders (existing ropewalks are sprawling multi-module complexes).
  4. **Cliffside Sling & Basket Hoist (`mountain/cliff-hoist`) & Mine Shaft Winch Headframe (`workshop/mine-headframe`):** Land-only RopeWerks vertical lifting infrastructure (`rope-3-lifting.md`) for cliffs, quarries, and underground shafts.

## 3. Atlas Core & HeavyWorld (`vs-atlas-core` + `run/hull/HeavyWorld`)
- **Active Systems:** Walkable/mutable articulated multi-grid physics (`EntitySubGridBody`, `Hydrostatics`, `DeckWalk`), wheeled carriages/wagons, floating ferries, real structural weight/ground-anchoring & bending limits (`buildings-that-fall.md`), and roof snow loads.
- **Existing Coverage:** `barn/{cart-shed,caravan-stable}`, `workshop/{builders-yard,cartwright-yard}`, `storage/freight-depot`.
- **Identified Architectural Gaps:**
  1. **Floating-Ferry Slipway & Canal Lock House (`gully/ferry-landing`, `gully/lock-keepers-house`) & Stone Aqueduct Arch (`bridge/aqueduct-arch`):** Waterfront slip-apron + rope-ferry winch for floating multi-block ferries, sluice-lock control, and heavy masonry viaduct arches.
  2. **Master Mason's Structural Lodge (`workshop/masons-lodge`):** HeavyWorld stone-dressing, arch-centering timber jigs, and weight/balance yard (`trades builder`, buildable today).
  3. **Wagon & Sling Cargo-Transfer Bay (`storage/cargo-transfer-bay`):** Drive-through stone apron with raised bed-height loading platform and overhead gantry tie-beam for Atlas Core wheeled carts + RopeWerks slings.
  4. **Final Survival Style (`styles/log-wood.json`):** Completes the full `9/9` (`boards / laid logs / cob` × `thatch / sod / wood roof`) `"land": true` survival matrix in `Handwork.cs`.

## Remediation Batch Plan (Project 66, `Surface: Modules`)
- **Batch 36:** `bridge/{drawbridge-gate,aqueduct-arch}`, `gully/{lock-keepers-house,ferry-landing}`
- **Batch 37:** `tower/{sky-cargo-tower,wind-beacon-tower}`, `workshop/{wing-wrights-hall,boiler-works}`
- **Batch 38:** `workshop/{chain-smithy,cordage-shed,mine-headframe}`, `mountain/cliff-hoist`
- **Batch 39:** `styles/log-wood.json` + `workshop/masons-lodge`, `storage/cargo-transfer-bay`, `outdoors/airship-pad`, `gully/boarding-quay`
