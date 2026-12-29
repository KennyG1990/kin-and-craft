# Batch 82 — Balanced Live Bedrooms (`Handwork.Can` `5/5/5` & Regional `6/6/6`)

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 82 — Balanced Live Bedrooms (Handwork 5/5/5 & Regional 6/6/6, 998 Modules)` (`Surface: Modules`, `Review / Ken`)
- **Totals after Batch 82:** **998 modules** across 36 categories (`+4`), **792 recipes** (`+3`, **3/3 buildable today!**), **40 regional + 9/9 survival = 49 house styles**, **164 fronts**, **856,176 block codes**.

## Architectural Motivation

1. **Perfect `5 / 5 / 5` `Handwork.Can` survival bedroom balance:** Raises pure hand-worked 1-bed, 2-bed, and 3-bed atomic bedroom pools from `4 / 4 / 4` to `5 / 5 / 5` across distinct roof axes and footprints (`7×7` north-gable single & triple, `7×5` east-gable double), all verified across all `9/9` survival `"land": true` styles in `--making`.
2. **Perfect `6 / 6 / 6` regional upper/any `Architect.cs` bedroom balance:** Adds `bedroom/hip-triple-chamber` (`7×7`, `roof hip 7`, zero `Spare`, `all|any`) so 1-bed, 2-bed, and 3-bed regional bedroom pools stand in exact `6 / 6 / 6` parity — immediately lifting live 16-village home diversity by `+5` modules (`234 -> 239` distinct modules across `288` autonomous homes!).

## Modules Added (`+4` -> `998`)

| Module | Category | Footprint / Roof | Role & Live AI Eligibility |
|---|---|---|---|
| `bedroom/north-single-croft` | `bedroom` | `7×7`, `roof gable north 7`, `all\|any` | Pure `Handwork.Can` 1-bed (`HW 1-bed = 5`), 4 doors, zero `Spare`. |
| `bedroom/east-double-croft` | `bedroom` | `7×5`, `roof gable east 5`, `all\|any` | Pure `Handwork.Can` 2-bed (`HW 2-bed = 5`), twin separated beds across central north-south passage, 4 doors, zero `Spare`. |
| `bedroom/north-triple-croft` | `bedroom` | `7×7`, `roof gable north 7`, `all\|any` | Pure `Handwork.Can` 3-bed (`HW 3-bed = 5`), 3 separated beds around open cross-aisles, 4 doors, zero `Spare`. |
| `bedroom/hip-triple-chamber` | `bedroom` | `7×7`, `roof hip 7`, `all\|any` | Regional `Architect.cs` 3-bed (`6/6/6` balance!), 3 separated beds + bookcase, writing table, chair, chest & lanterns, 4 doors, zero `Spare`. |

## Recipes Added (`+3` -> `792`)

- `North-gable survival family homestead` (`recipes/home.txt`, **buildable today!**)
- `East-double survival croft for four` (`recipes/home.txt`, **buildable today!**)
- `Two-storey hipped-chamber scholar manor` (`recipes/home.txt`, 7-room two-storey 8-person manor — **buildable today!**)

## Polish & Verification Evidence

- **Polish fixed before shipping:** Connected `north-triple-croft` by gable-end port `2` (instead of eave port `3`) onto `hearth-hall-croft` in `North-gable survival family homestead` for a 100% gutter-free hip/gable junction across all 40 styles.
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks.
- **40-Style Targeted Gate (`level,land,looks,around,builder`):** `PASS 240` level, `PASS 360` looks, **`240/240` builder finished (`0` stuck, `0` too high without a ladder, `3/3` recipes buildable today!)**.
- **`--making` (All 9/9 Survival Styles):** `14,742` cases (`1,638` × 9 styles) 100% PASS (`89–124 / 1000` balanced selection across all 9 `"land": true` styles).
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 669` level, `PASS 123` uneven, `PASS 4199` bare, `PASS 480` village buildings (**`0` twins & only `2` near-twins in `6,960` pairs**, most frequent main room dropped to **`1.9`**, **`0` cross-village home shape repeats**, **live home diversity jumped `234 -> 239` distinct modules across `288` homes!**), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch82-balanced-bedrooms-sheet.png` across `claystone-brownclay`, `rammed-bamboo`, and `sandstone-copper` — gutter-free hip/gable rooflines and clean 7-room two-storey verdigris-copper manor cutaways.
