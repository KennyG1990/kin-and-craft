# Batch 29 — Cultural Civic Plazas & 2 Regional Architectural Styles

- **Project 66 Draft:** `[MODULES] Batch 29 — Cultural Civic Plazas & 2 Regional Architectural Styles` (`PVTI_lAHODy9vBc4BvnC4zhVlfoA`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guide:** [civic-plazas-and-styles.md](../architecture/civic-plazas-and-styles.md)

## Added Regional Styles (`+2`, library total: `14` regional + `6` survival)

| Style | Title | Palette & Fronts |
|---|---|---|
| `styles/basalt-larch.json` | Nordic basalt and golden larch | Dark basalt/slate stone + golden larch timber + larch/slate/sod/ebony roofs (`golden larch`, `framed basalt`, `basalt below`, `nordic logs`) |
| `styles/chalk-slate.json` | Whitewashed chalk and coastal slate | Whitewashed plaster & sea-blue daub + pale chalk masonry + slate/grayclay/birch roofs (`whitewashed`, `coastal blue`, `chalk ashlar`, `framed chalk`) |

## Added Modules (`+4`, library total: `797`)

| Module | Category | Storey / Features |
|---|---|---|
| `outdoors/market-fountain` | `outdoors` | `11×11`, `sides yard`, central stone fountain basin, 4 corner market stalls (`t`, `K`, `B`, `v`, `u`), 4 benches, 8 lanterns, 4 cardinal paths |
| `community/town-court` | `community` | `11×11`, `high 5`, `roof hip 11`, stone courthouse with magistrate dais, 2-tier statute shelves, opposing counsel desks, public seating, hearth, twin chandeliers |
| `community/music-pavilion` | `community` | `9×9`, `high 4`, `roof hip 9`, `sides open`, open pillared bandstand stage with 4 entrances, corner lanterns, benches, hanging chandelier |
| `hall/clock-arcade` | `hall` | `7×11`, `high 4`, `roof gable north 7`, `connects hallway`, double-height glazed stone-floored civic arcade with benches, display tables, flowerpots, twin chandeliers |

## Added Recipes (`+5`, library total: `599`)

1. **Market fountain square** — `market-fountain` (`out a.1 a.2 a.3 a.4`)
2. **Village courthouse** — `town-court` (`out a.1`)
3. **Bandstand music pavilion** — `music-pavilion` (`out a.1 a.2 a.3 a.4`)
4. **Civic courthouse and arcade** — `town-court` + `clock-arcade` + `village-archive` (`out b.1`)
5. **Village market plaza with pavilion** — `market-fountain` + `music-pavilion` (`out a.2 a.3 a.4 b.1 b.3 b.4`)

## Validation Evidence

- `modules.exe --threads 6 --only "Market fountain square|Village courthouse|Bandstand music pavilion|Civic courthouse and arcade|Village market plaza with pavilion" --random 0 --do level,looks,around,wrong,bare,builder`
- `modules.exe --threads 6 --shelters` and `modules.exe --threads 6 --making` (verified all 6 survival styles & 14 regional styles)
- Visual inspection of `batch29-plazas-styles-sheet.png` showcasing `basalt-larch`, `chalk-slate`, and `plaster-terracotta`.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
