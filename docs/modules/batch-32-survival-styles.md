# Batch 32 — Survival Vernacular Styles & Handwork Cottages II

- **Project 66 Draft:** `[MODULES] Batch 32 — Survival Vernacular Styles & Handwork Cottages II` (`PVTI_lAHODy9vBc4BvnC4zhVlfyA`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guide:** [survival-wood-roofs.md](../architecture/survival-wood-roofs.md)

## Added `"land": true` Survival Styles (`+2`, library total: `8` survival + `14` regional = `22` house styles)

*Reconciled against `Villagers/Handwork.cs` and `tests/modules/Making.cs` (`wattle` and bare `stone` walls are outside `Handwork.all`; `laid-logs-wood` and `cob-wood` complete the hand-crafted timber/cob × wood/sod/thatch survival matrix).*

| Style | Title | Palette & Camp Shelters |
|---|---|---|
| `styles/laid-logs-wood.json` | Laid logs and wood roof | Horizontal `log-placed-{wood}-{axis}` walls + `slantedroofing-{wood}-*` board roofs (`ends: ["gable", "gable", "half-hip"]`); registered in all 5 camp shelters |
| `styles/cob-wood.json` | Cob and wood roof | Hand-packed `cob-none` walls + `slantedroofing-{wood}-*` board roofs (`ends: ["gable", "gable", "half-hip"]`); registered in all 5 camp shelters |

## Added 100% `Handwork.Can` Modules (`+4`, library total: `809`)

| Module | Category | Storey / Features |
|---|---|---|
| `empty/empty-l-wing` | `empty` | `11×9`, `empty 47`, crossed `gable north 7` + `gable east 5` L-wing shell (`10` trades, `4` doors) |
| `living/long-croft-cottage` | `living` | `7×11`, `gable north 7`, `people=2`, side-by-side double bed (`bb`/`""`), centered ridge firepit (`up = 6 > 5`), `4` doors; **buildable today** |
| `living/porch-cabin` | `living` | `9×7`, `gable east 7`, `people=1`, east-west gabled pioneer cabin with west bed, centered ridge firepit, `4` doors; **buildable today** |
| `bedroom/hearth-side-bedroom` | `bedroom` | `7×5`, `gable east 5`, compact east-west couple bedroom add-on (`bb`/`""`) with `3` doors for low-churn wing growth; **buildable today** |

## Added Recipes (`+6`, library total: `615`)

1. **Empty L-wing room** (`recipes/empty.txt`) — `empty-l-wing`
2. **Long croft survival cottage** (`people=2`, **buildable today**) — `long-croft-cottage`
3. **East-gable pioneer cabin** (`people=1`, **buildable today**) — `porch-cabin`
4. **Pioneer cabin with side bedroom** (`people=3`, `private=yes`, **buildable today**) — `porch-cabin` + `hearth-side-bedroom`
5. **Long croft family homestead** (`people=4`, `private=yes`, **buildable today**) — `long-croft-cottage` + `hearth-side-bedroom`
6. **Long croft homestead with porch** (`people=4`, `private=yes`) — `long-croft-cottage` + `hearth-side-bedroom` + `porch`

## Validation Evidence

- `modules.exe --threads 6 --do level,looks,around,wrong,bare,builder`: **PASS** `809` modules, `308,800` block codes, `140/140` level, `210/210` looks, `112/112` buildable today (`4/5` home recipes)
- `modules.exe --threads 6 --do rooms`: **PASS** `13` empty rooms × `117` trades
- `modules.exe --threads 6 --shelters`: **PASS** `32×6` camp shelters + `160` pens + `1,024` gardens across all **8** survival land styles
- `modules.exe --threads 6 --making`: **PASS** `8 × 756 = 6,048` cases across all 8 survival land styles, evenly chosen (`cob-sod 117, cob-thatch 129, cob-wood 131, laid-logs-thatch 128, laid-logs-wood 117, laid-logs 116, log-sod 135, log-thatch 127` of `1,000`)
- `modules.exe --threads 6 --homes 1`: **0 failures** on `laid-logs-wood`, `cob-wood`, or any of the 4 new `Handwork.Can` modules — **PASS** `357/357` couple beds, `438/438` across all 7 housing rules (`96` camp houses), `108/108` + `16/16` room growth, `5,256/5,256` terrain placements, `146/146` interrupted/camp-supply builds (only pre-existing RC7 `cob-sod`/`cob-thatch` `"hip"` churn and `5/6-person` taste-0 baseline lines remain, untouched per narrow scope)
- Visual inspection of `batch32-survival-cottages-sheet.png` and `batch32-land-styles-sheet.png` (`--houses 3` renders of `laid-logs-wood` and `cob-wood`).
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
