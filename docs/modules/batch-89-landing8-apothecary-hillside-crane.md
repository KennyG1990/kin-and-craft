# Batch 89 — Live Upper Landing 8, Street Apothecary Shophouse, Hillside Smithy & Horizons Crane Wharf (`1,026` Modules)

- **Branch:** `gemini/modules`
- **Project 66 Spec Card:** `[MODULES] Batch 89 — Live Upper Landing 8, Street Apothecary Shophouse, Hillside Smithy & Horizons Crane Wharf (1,026 Modules)` (`Surface: Modules`, `Done / Nobody`)
- **Totals after Batch 89:** **`1,026` modules** across 36 categories (`+4`), **`817` recipes** (`690` level + `127` uneven, `+4`, `2/4` buildable today), **`48` regional + `9/9` survival = `57` total house styles**, **`196` fronts**, **`1,025,335` verified Vintage Story block codes**, **`0` twins AND `0` near-twins in `6,960` within-village pairs!**

## Architectural Motivation

1. **Live `Architect.cs` Upper Landing Pool (`7 -> 8`):** Adds `stairs/east-study-landing`, completing balanced north-gable, east-gable, and hipped zero-`Spare` upper stair landings for autonomous two-storey medieval homes.
2. **Lift `loft` (`11 -> 12`) & `hillside` (`11 -> 12`) + Horizons & Hulls / RopeWerks Bay Waterfront:** Adds a medieval glazed street-front apothecary shop-house (`loft/apothecary-shophouse`), a dramatic two-level stone blacksmith forge pinned into steep mountain terrain (`hillside/terraced-smith-forge`), and a timber gantry cargo crane wharf over bay pilings (`gully/timber-cargo-crane-wharf`).

## Modules Added (`+4` -> `1,026`)

| Module | Category | Footprint / Specs | Role & Live AI Eligibility |
|---|---|---|---|
| `stairs/east-study-landing` | `stairs` | `7×7`, `roof gable east 7`, `all\|upper`, `connects landing` | **Live `Arch upper landing (8)`**, zero `Material.Spare`, sunlit east-gable landing with timber stairwell balustrade, writing desk, chair, bookcase & clothes chest (`Builder.Can` buildable today). |
| `loft/apothecary-shophouse` | `loft` | `7×11`, `high 7`, `roof gable north 7`, `trades gardener cook` | Two-storey medieval street apothecary & herbalist shop-house with glazed remedy counter, hearth, crocks & drying herbs below and 2-bed loft quarters above (`Builder.Can` buildable today; `loft 12`). |
| `hillside/terraced-smith-forge` | `hillside` | `9×9`, `high 7`, `roof gable north 9`, `trades smith`, `land=steep-slope` | Two-level mountain smithy pinned into a steep slope: stone lower charcoal/ore vault opening to the valley path + fireproof stone-floored upper ridge forge hall with forge, firepit, anvil, casting mold & twin chests (`hillside 12`). |
| `gully/timber-cargo-crane-wharf` | `gully` | `9×11`, `high 5`, `roof gable east 9`, `trades ropemaker carpenter`, `land=bay` | Horizons & Hulls / RopeWerks waterfront cargo crane & winch wharf on masonry bay pilings with overhead timber gantry hoist beams, cargo crates, hemp barrels & boarding deck. |

## Recipes Added (`+4` -> `817`)

- `Two-storey east-study scholar manor` (`recipes/home.txt`, **buildable today!**)
- `Apothecary street shop-house` (`recipes/home.txt`, **buildable today!**)
- `Stepped hillside smithy forge` (`recipes/hillside.txt`)
- `Horizons timber cargo crane wharf` (`recipes/gully.txt`)

## Polish & Verification Evidence

- **Polish Fixes Verified Before Shipping:** Upgraded `hillside/terraced-smith-forge` upper floor to fireproof stone flagstone (`O`), added stone upper walls (`%`), paired forge `G` with heating firepit `F`, added both smithy chests (`c` & `d`) on the upper forge elevation (`<= 3` vertical blocks from anvil), and cleared mold placement so zero floor tiles are pinched — all 48 styles passed with `0` errors.
- **Scope & Hygiene:** `0` `.cs` diffs, `#635` restored, `git diff --check` clean, `0` residential leaks.
- **48-Style Targeted Gate (`level,land,looks,around,builder`):**
  - `PASS 1,026` modules in `36` categories and `48` styles; `PASS 1,025,335` block codes (`196` fronts).
  - `PASS 192` level buildings, `PASS 192` uneven-ground buildings (steep-slope & bay), `PASS 288` looks, `0` stuck builder pieces (`208/208` + `96/96` builder, `2/4` recipes buildable today).
- **Cross-Library `--one --do level,land,used,variety,bare`:** `PASS 690` level, `PASS 127` uneven, `PASS 5,279` bare, `PASS 480` village buildings (**`0` twins AND `0` near-twins across `6,960` within-village pairs**, `0` cross-village home shape repeats, `238` distinct home modules), `PASS every module is in a building of the recipes that passes`.
- **Visual Inspection:** Inspected high-resolution `batch89-landing8-apothecary-hillside-crane-sheet.png` across `peridotite-slate`, `chert-redclay`, `basalt-slate`, and `bauxite-tanclay` — crisp half-timber shop-house, overhead gantry bay crane wharf over water, steep-slope mountain basalt smithy, and 7-room olive-peridotite scholar manor.
