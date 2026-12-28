# Batch 37 — Horizons & Hulls Skyports, VOR Wind-Beacon & Airship/Boat Framing Yards

- **Project 66 Draft:** `[MODULES] Batch 37 — Horizons & Hulls Skyports, VOR Wind-Beacon & Airship/Boat Framing Yards` (`PVTI_lAHODy9vBc4BvnC4zhVroAM`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guides:** [horizons-skyports.md](../architecture/horizons-skyports.md), [companion-mod-gaps.md](../architecture/companion-mod-gaps.md)

## Added Modules (`+4`, library total: `825`)

| Module | Category | Storey / Features |
|---|---|---|
| `tower/sky-cargo-tower` | `tower` | `11×11`, `high 21`, `ports 1=path south path; 2=berth north`, `Skies.cs` cargo docking tower: `9×9` stone freight warehouse below, banded hoist shaft, cantilevered `y16` cargo platform with north berth & hoist cross-arm |
| `tower/wind-beacon-tower` | `tower` | `9×11`, `high 19`, `cap hip 1-7,1-7 15`, Horizons `beacon.md` VOR navigation tower: working south windmill sails (`y7`) driving bevel gear & central spindle (`Q`) beneath a `y12` panoramic fire-and-lantern beacon gallery |
| `workshop/wing-wrights-hall` | `workshop` | `11×13`, `high 5`, `roof gable north 11`, `trades carpenter`, Horizons `shipwright` framing barn with twin opposing wide end doors (`11`/`22`), timber/ribwork racks, shaping benches, cloth stacks & twin chandeliers |
| `workshop/boiler-works` | `workshop` | `9×11`, `high 5`, `roof gable north 9`, `trades smith`, `edge stone`, `underfoot stone`, Horizons marine steam-engine & riveted-sheet foundry with forge, firepit chimney, anvil, molds, quenching barrels & 6-dial gauge bench |

## Added Recipes (`+6`, library total: `636`)

1. **Skyport cargo docking tower** — `sky-cargo-tower` (closed railing check)
2. **Skyport cargo docking tower open for a berth** — `sky-cargo-tower` (`out a.2`, open 3-wide berth check)
3. **Wind-driven navigation beacon tower** — `wind-beacon-tower`
4. **Wing and hull framing hall** (`trade=carpenter`) — `wing-wrights-hall` (`out a.1 a.2`)
5. **Marine boiler and hull-plate smithy** (`trade=smith`) — `boiler-works` (`out a.1`)
6. **Airshipyard framing hall and boiler works** (`trade=smith`) — `wing-wrights-hall` + `boiler-works` (`out a.1 a.2 b.1`)

## Validation Evidence

- `modules.exe --threads 6 --only "Skyport cargo docking tower|Skyport cargo docking tower open for a berth|Wind-driven navigation beacon tower|Wing and hull framing hall|Marine boiler and hull-plate smithy|Airshipyard framing hall and boiler works" --random 0 --do level,looks,around,wrong,bare,builder,skies`: **PASS (64 s)** — `825` modules, `351,082` verified block codes, **`192/192` level** across 16 regional styles × 4 rotations, **`288/288` looks**, **`128/128` `Skies.cs` sky-berth checks** (`sky-cargo-tower 16 blocks up`, both closed-rail and 3-wide open berth with 9-block clear air), `48/48` bare-wall, `176/176` negative + `10/10` broken checks, `83/96` builder (`2/6` recipes buildable today: *Marine boiler and hull-plate smithy*, *Wing and hull framing hall*; `48/48` above-ground).
- Visual inspection of `batch37-horizons-sheet.png` across regional styles.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
