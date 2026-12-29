# Batch 42 — Horizons Helicopter Pads, Canyon Supply Ledges & HeavyWorld Snow-Shedding Alpine Halls

- **Project 66 Draft:** `[MODULES] Batch 42 — Horizons Helicopter Pads, Canyon Supply Ledges & HeavyWorld Snow-Shedding Alpine Halls` (`PVTI_lAHODy9vBc4BvnC4zhVsBGs`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guide:** [vtol-and-alpine-halls.md](../architecture/vtol-and-alpine-halls.md)

## Added Modules (`+4`, library total: `845`)

| Module | Category | Storey / Features |
|---|---|---|
| `outdoors/heli-landing-pad` | `outdoors` | `9×9`, `sides yard`, `high 3`, Horizons `helicopters.md` compact cobbled VTOL pad with 4 low lanterned corner bollards & zero overhead masts for 360-degree rotor clearance |
| `outpost/canyon-heli-outpost` | `outpost` | `9×9`, `high 5`, `roof hip 9`, `edge stone`, `underfoot stone`, tight-clearing stone VTOL refueling & belly-sling pickup depot with hearth, pilot bunk, chart desk & fuel; **buildable today** |
| `barn/alpine-snow-barn` | `barn` | `9×10`, `sides yard`, `covered`, `high 10`, `cap gable north 0-8,0-8 3 #`, HeavyWorld steep-pitched snow-shedding alpine timber barn with braced trusses & dry hay mows |
| `tower/sky-beacon-mast` | `tower` | `9×9`, `high 19`, `cap hip 1-7,1-7 15`, slender Horizons VOR repeater spire climbing around a central trunk mast to an open timber-pillared fire-and-lantern crown |

## Added Recipes (`+5`, library total: `662`)

1. **Compact VTOL helicopter pad** — `heli-landing-pad`
2. **High-altitude VTOL supply depot** (`people=1`) — `canyon-heli-outpost` (`out a.1`)
3. **Canyon VTOL depot and harness shop** (`people=1 trade=tanner`) — `canyon-heli-outpost` + `harness-maker` (`out a.1 b.1`)
4. **HeavyWorld snow-shedding alpine barn** — `alpine-snow-barn`
5. **Secondary VOR beacon repeater tower** — `sky-beacon-mast`

## Validation Evidence

- `.\tests\modules\bin\Release\net10.0\modules.exe --threads 6 --only "Compact VTOL helicopter pad|High-altitude VTOL supply depot|Canyon VTOL depot and harness shop|HeavyWorld snow-shedding alpine barn|Secondary VOR beacon repeater tower" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** `845` modules in `36` categories and `16` regional styles (`351,323` verified block codes).
  - **PASS** `160/160` level-ground builds (`5` recipes × `16` styles × `4` directions, `0` bedroom pass-throughs).
  - **PASS** `48/48` bare-wall upper-storey checks, `176/176` wrong-example rejections, `7/7` broken-building rejections.
  - **PASS** `240/240` procedural-look builds (`--do looks`).
  - **PASS** `64/64` builder checks (`2/5` recipes buildable today: *High-altitude VTOL supply depot*, *Canyon VTOL depot and harness shop*; `48/48` other above-ground recipes need `0` ladders).
- Visual inspection of `batch42-vtol-alpine-sheet.png` verified clean exterior silhouettes, VTOL pad rotor clearance, steep snow-shedding alpine barn truss pitch, canyon depot hearth/bunk layout, and VOR repeater beacon crown.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
