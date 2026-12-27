# Survival Wood-Roof Vernaculars & Handwork Cottages II

Reconciling directly against `Villagers/Handwork.cs` and `tests/modules/Making.cs` shows that villagers building purely from hand-worked camp materials (`"land": true`) can craft three wall types (`planks-{wood}-ud`, `log-placed-{wood}-{axis}`, `cob-none`) and three roof types (`thatch`, `sod`, `{wood}` board shingles). Batch 32 completes the survival architectural matrix by adding wood-roofed log and cob traditions (`6 → 8` survival `"land": true` styles) alongside four new 100% `Handwork.Can` residential and empty-shell modules.

## New `"land": true` Survival Styles (`8` total survival styles)

1. **`styles/laid-logs-wood.json` ("Laid logs and wood roof"):**
   - All-timber deep-forest log cabin: horizontal laid logs (`log-placed-{wood}-{axis}`) between corner posts topped with sawn board roofs (`slantedroofing-{wood}-{side}-free`), needing neither sod nor thatch (ideal for dense woodland biomes with scarce grass).
   - Uses `"ends": ["gable", "gable", "half-hip"]` to prevent hip-pyramid roof churn during house growth.
2. **`styles/cob-wood.json` ("Cob and wood roof"):**
   - Hand-packed earthen cob walls (`cob-none`) framed by log corner posts beneath weatherproof sawn board roofs (`slantedroofing-{wood}-{side}-free`).
   - Both styles are registered in all 5 camp shelter configs (`store-shelter`, `bakehouse-shelter`, `glassworks-shelter`, `kiln-shelter`, `smithy-shelter`).

## New 100% `Handwork.Can` Modules (`Architect`-Eligible)

- `empty/empty-l-wing` (`11×9`, `empty 47`, crossed `gable north 7` + `gable east 5`): Generous L-shaped empty room (`> 36` cells) for craft halls and spacious starter homes.
- `living/long-croft-cottage` (`7×11`, `gable north 7`, `people=2`): Nordic-style survival longhouse with side-by-side north double bed (`bb`/`""`), centered ridge firepit (`up = 6 > 5`, zero chimney required), and four doorways.
- `living/porch-cabin` (`9×7`, `gable east 7`, `people=1`): East-west gabled pioneer hearth cabin giving early survival villages fresh perpendicular ridge orientations.
- `bedroom/hearth-side-bedroom` (`7×5`, `gable east 5`): Compact 5-deep east-west couple bedroom add-on with side-by-side beds and three doorways for low-churn wing growth.
