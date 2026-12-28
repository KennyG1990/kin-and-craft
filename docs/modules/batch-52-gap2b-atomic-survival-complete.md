# Batch 52 — Gap 2B: Atomic `Handwork.Can` 1-Bed & 3-Bed Bedrooms, Bay Hearth, Hip Empty Shell & `log-wood` Fronts (Completes Priority 2 / Gap 2)

- **Project 66 Spec:** `[SPEC] 20x70 Gap 2` (`PVTI_lAHODy9vBc4BvnC4zhVtWAM` -> `Review` / `Awaiting: Ken`)
- **Project 66 Draft:** `[MODULES] Batch 52 — Gap 2B: Atomic Handwork.Can 1-Bed & 3-Bed Bedrooms + Survival Style Fronts` (`PVTI_lAHODy9vBc4BvnC4zhVtq0E`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Design Charter:** [medieval-design-charter.md](../architecture/medieval-design-charter.md) — **100% Atomic Combinable Rooms (ZERO monolithic whole houses)**

## Added Atomic `Handwork.Can` Modules (`+4`, library total: `882`, recipes: `694`) & Survival Style Fronts

| Module / Style | Category | Storey | Live `Architect.cs` + `Handwork.Can` Role & Medieval Silhouette |
|---|---|---|---|
| `bedroom/single-croft-bedroom` | `bedroom` | `any` | **Unlocks `Handwork.Can` 1-bed bedrooms (`0 -> 1`)**: `5×5` gable north 5, 1 bed, 3 doors (`N/S/W`), sunlit windows on all 4 sides; replaces bare `empty-small` in 3-person survival homes |
| `bedroom/triple-croft-bedroom` | `bedroom` | `any` | **Unlocks `Handwork.Can` 3-bed bedrooms (`0 -> 1`)**: `7×5` gable east 5, 3 beds (with side-by-side double bed `bb`/`""` for `Homes.cs` couple rule), 3 doors (`N/S/W`) |
| `living/bay-hearth-croft` | `living` | `ground` | **Boosts `Handwork.Can` living rooms (`bed: 0`: `2 -> 3`)**: `9×9` sunlit eastern cross-gabled window bay (`gable north 7` + `gable east 5`), central firepit (`up = 6 > 5`), 3 doors (`N/S/W`) |
| `empty/empty-hip-room` | `empty` | `any` | **First hip-roofed `empty/` room shell (`13 -> 14` empty rooms)**: `7×7`, `roof hip 7`, `empty 25`, 10 trades, 4 doors (`N/S/E/W`), usable on both ground and upper storeys |
| `styles/log-wood.json` | `style` | — | **Multi-front facades (`0 -> 2` fronts)**: `"plain boards"` and `"posts in the walls"` (`frame: [3, 4]`, `wall.frame: log-placed-{wood}-ud`), matching `log-sod` |

## Gap 2 Completion Scorecard (Batches 48 + 52)

| Live `Handwork.Can` Atomic Residential Pool | Baseline (Before Gap 2) | After Gap 2 (`882` modules) |
|---|---:|---:|
| Furnished atomic living rooms (`bed: 0, firepit: 1`) | **0** | **3** (`hearth-hall-croft`, `corner-hearth-croft`, `bay-hearth-croft`) |
| Enclosed timber hallways (`connects hallway`) | **1** (`link-passage`) | **3** (`link-passage`, `timber-breezeway`, `corner-croft-passage`) |
| Furnished 1-bed bedrooms (`storey: any`) | **0** | **1** (`single-croft-bedroom`) |
| Furnished 2-bed bedrooms (`storey: any`) | **3** | **3** (`twin-bedroom`, `double-alcove-bedroom`, `hearth-side-bedroom`) |
| Furnished 3-bed bedrooms (`storey: any`) | **0** | **1** (`triple-croft-bedroom`) |
| `empty/` shells (10 trades + survival rooms) | **13** | **14** (`+empty-hip-room`) |
| Survival styles with multi-front facades | **7/9** | **8/9** (`+log-wood` 2 fronts; RC7's `log-thatch` left untouched for clean RC merge) |

## Validation Evidence

- Live `Architect.cs` / `Handwork.Can` room audit: **`Handwork.Can` living rooms (`bed: 0`): `0 -> 3`**, **`Handwork.Can` hallways: `1 -> 3`**, **`Handwork.Can` 1-bed bedrooms: `0 -> 1`**, **`Handwork.Can` 2-bed bedrooms: `3`**, **`Handwork.Can` 3-bed bedrooms: `0 -> 1`**, **`Architect` regional living rooms (`bed: 0`): `21 -> 24`**.
- `--threads 6 --only "Bay-window croft" / "triple and single" --do level,looks,around,wrong,bare,builder`: **PASS** (`32/32` + `32/32` level, `48/48` + `48/48` looks, `32/32` + `32/32` buildable today — **`2/2` modular recipes buildable today**).
- `--threads 6 --do rooms`: **PASS** (`14` empty rooms × `127` trades, `+1` hipped `empty-hip-room`).
- `--one --threads 6 --do level,land,used`: **PASS** (`882/882` modules covered across `579` level + `115` uneven = `694` recipes, `0` unused, `351,805` verified block codes including `log-wood` multi-fronts, `14s`).
- `--threads 6 --making`: **PASS ALL 9/9 survival styles** (`9 × 1,218 = 10,962` shelter cases + multi-room survival homes across all 9 styles including `log-wood`'s new multi-fronts, `0` failures, balanced `89–124 / 1,000`).
- Visual inspection of `batch52-gap2b-atomic-rooms-sheet.png`.
