# Batch 39 — Atlas Core / HeavyWorld Structural Yards, Airship Pad, Boarding Quay & 9th Survival Style (`log-wood`)

- **Project 66 Draft:** `[MODULES] Batch 39 — Atlas Core / HeavyWorld Structural Yards, Airship Pad, Boarding Quay & 9th Survival Style (log-wood)` (`PVTI_lAHODy9vBc4BvnC4zhVroCc`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guides:** [atlas-structural-yards.md](../architecture/atlas-structural-yards.md), [companion-mod-gaps.md](../architecture/companion-mod-gaps.md)

## Added `"land": true` Survival Style (`+1`, library total: `9` survival + `16` regional = `25` house styles)

| Style | Title | Palette & Camp Shelters |
|---|---|---|
| `styles/log-wood.json` | Boards and wood roof | Sawn `planks-{wood}-ud` walls + `log-placed-{wood}-ud` corners + flush-eave (`overhang: 0`) `slantedroofing-{wood}-*` roofs (`ends: ["gable", "gable", "half-hip"]`); registered in all 5 camp shelters — completes the full **9/9** `Handwork.all` survival matrix |

## Added Modules (`+4`, library total: `833`)

| Module | Category | Land / Features |
|---|---|---|
| `workshop/masons-lodge` | `workshop` | `9×9`, `roof gable north 9`, `trades builder`, `edge stone`, `underfoot stone`, HeavyWorld structural mason's workshop with centering timbers, dressed-stone crates, mortar barrels, drafting table & load ledgers; **buildable today** |
| `storage/cargo-transfer-bay` | `storage` | `11×11`, `high 5`, `roof gable north 11`, `underfoot stone`, Atlas Core / RopeWerks drive-through wagon-and-sling transfer dock with twin wide end doors, staged cargo racks & triple overhead gantry beams |
| `outdoors/airship-pad` | `outdoors` | `11×11`, `sides yard`, `high 6`, Horizons / Atlas Core open cobbled village airship landing pad with 4 lanterned stone tie-down bollards, fuel/water provisioning stacks & tall timber wind-vane mast |
| `gully/boarding-quay` | `gully` | `9×11`, `high 4`, `roof gable north 9`, `land=bay`, Horizons `berth` & `boardingladder` waterfront quay with harbor-master shelter & stone bollard rim spaced for berth arms and boarding ladders |

## Added Recipes (`+5`, library total: `646`)

1. **Master mason's structural lodge** (`trade=builder`) — `masons-lodge` (`out a.1`)
2. **Wagon and sling cargo transfer bay** — `cargo-transfer-bay` (`out a.1 a.2`)
3. **Cargo transfer bay and mason's lodge** (`trade=builder`) — `cargo-transfer-bay` + `masons-lodge` (`out a.1 a.2 b.1`)
4. **Village airship mooring pad** — `airship-pad`
5. **Waterfront boarding quay** (`land=bay foot=posts`) — `boarding-quay` (`out a.1`)

## Validation Evidence

- `modules.exe --threads 6 --only "Master mason's structural lodge|Wagon and sling cargo transfer bay|Cargo transfer bay and mason's lodge|Village airship mooring pad|Waterfront boarding quay" --random 0 --do level,land,looks,around,wrong,bare,builder`: **PASS (45 s)** — `833` modules, `351,323` verified block codes, **`186/186` looks**, `176/176` negative + `9/9` broken checks, **`97/97` builder (`3/5` recipes buildable today: *Master mason's structural lodge*, *Wagon and sling cargo transfer bay*, *Cargo transfer bay and mason's lodge*)**, `32/32` above-ground, `0` ladders needed.
- `modules.exe --threads 6 --shelters`: **PASS** across all **9** `"land": true` survival styles (`36×6` camp shelters + `180` pens + `1,152` gardens).
- `modules.exe --threads 6 --making`: **PASS** (`9 × 756 = 6,804` cases, balanced `89–124 / 1,000` across all 9 survival styles; flush-eave `overhang: 0` on `log-wood` keeps smithy-shelter log consumption safely within the `60`-log camp budget).
- Visual inspection of `batch39-atlas-sheet.png` and `batch39-log-wood-sheet.png` (`--houses 3 --style log-wood`).
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
