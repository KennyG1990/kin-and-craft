# Batch 40 — HeavyWorld Flumes & Retaining Terraces, Horizons Sky-Control & Rotor Yard + Milestone 40 Audit

- **Project 66 Draft:** `[MODULES] Batch 40 — HeavyWorld Timber Flumes & Retaining Terraces, Horizons Sky-Control Tower & Rotor Yard + Milestone 40 Audit` (`PVTI_lAHODy9vBc4BvnC4zhVr5qY`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guides:** [heavyworld-flumes-and-skycontrol.md](../architecture/heavyworld-flumes-and-skycontrol.md), [companion-mod-gaps.md](../architecture/companion-mod-gaps.md)

## Added Modules (`+4`, library total: `837`)

| Module | Category | Land / Features |
|---|---|---|
| `hillside/retaining-terrace` | `hillside` | `9×9`, `high 7`, `roof gable north 9`, `land=steep-slope`, HeavyWorld buried stone retaining vault below + interior stairs to sunlit upper timber surveyor's workshop |
| `gully/log-flume-landing` | `gully` | `9×11`, `high 4`, `roof gable north 9`, `land=bay`, HeavyWorld / RopeWerks floating-timber boom & open-channel log haul-out slipway beneath triple overhead winch beams |
| `tower/sky-control-tower` | `tower` | `11×11`, `high 22`, `ports 1=path south path; 2=berth east`, `Skies.cs` verified Horizons air-traffic control & east-berth docking tower crowned by a glazed beacon-lantern spire |
| `workshop/rotor-test-yard` | `workshop` | `11×11`, `high 5`, `roof gable north 11`, `trades carpenter`, Horizons `blades-you-shape` / `helicopters` blade-carving shop opening onto a roofed open-sided rotor balancing bay |

## Added Recipes (`+6`, library total: `652`)

1. **Retaining-wall hillside terrace** (`land=steep-slope`) — `retaining-terrace` (`out a.1 a.2`)
2. **Floating-timber log haul-out ramp** (`land=bay foot=posts`) — `log-flume-landing` (`out a.1`)
3. **Skyport air-traffic control tower** — `sky-control-tower` (closed rail)
4. **Skyport air-traffic control tower open for a berth** — `sky-control-tower` (`out a.2`, open 3-wide east berth)
5. **Rotor and airfoil balancing shed** (`trade=carpenter`) — `rotor-test-yard` (`out a.1`)
6. **Rotor test shed and boiler works** (`trade=smith`) — `rotor-test-yard` + `boiler-works` (`out a.1 b.1`)

## Validation Evidence & Milestone 40 Full-Library Sweep + V4 10-Close Safeguard Audit

- **Batch 40 Check (`--do level,land,looks,around,wrong,bare,builder,skies`):** **PASS (26 s)** — `837` modules, `351,323` verified block codes, **`128/128` level**, **`62/62` uneven ground**, **`128/128` `Skies.cs` sky-berth checks** (`sky-control-tower 16 blocks up`, closed & 3-wide open east berth), `32/32` bare-wall, `176/176` negative + `4/4` broken checks, **`192/192` looks**, `6/6` builder.
- **Milestone 40 Full-Library Sweep (`--do used` + `--do rooms`):**
  - `--do used`: **PASS** `837` modules across 36 categories & 16 regional styles, `351,323` verified block codes, **`1,743/1,743` uneven-ground buildings** across `110` terrain recipes, **`161/161` newly added modules** in live passing recipes (only pre-existing RC7 `charcoal-pit` unused).
  - `--do rooms`: **PASS** (`13` empty rooms × `117` trades).
  - `--shelters` & `--making` (Batch 39): **PASS** across all **9 `"land": true` survival styles** (`36×6` camp shelters + `180` pens + `1,152` gardens; `9 × 756 = 6,804` cases balanced `89–124 / 1,000`).
- **V4 10-Close Safeguard Audit (Batches 31–40):**
  - `#635` safeguard: **PASS** (`0` diffs in `kits/` and `modules/walls/` across all commits `65b961f..HEAD`).
  - Scope & merge safety: **PASS** (`0` C# file diffs across all commits `65b961f..HEAD`; zero overlap with Codex or Gemini Core).
  - Build & push lock discipline: **PASS** (`0` `dotnet build` runs under `#3 [LOCK] build`; only explicit Ken-authorized push at `83b1f3c` under `#2 [LOCK] push`, acquired & released cleanly).
  - Project 66 `Surface` integrity: **PASS** (`191` items with `Surface` intact across all 17 surfaces; all completed module drafts in `Review` / `Awaiting: Ken`).
- Visual inspection of `batch40-heavyworld-sky-sheet.png` across regional styles.
