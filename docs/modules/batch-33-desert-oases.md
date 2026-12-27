# Batch 33 — Desert Caravanserai, Oases & 2 Arid/Clinker Regional Styles

- **Project 66 Draft:** `[MODULES] Batch 33 — Desert Caravanserai, Oases & 2 Arid/Clinker Regional Styles` (`PVTI_lAHODy9vBc4BvnC4zhVoJcI`, `Surface: Modules`, `Review` / `Awaiting: Ken`)
- **Tradition Guide:** [desert-oases-and-styles.md](../architecture/desert-oases-and-styles.md)

## Added Regional Styles (`+2`, library total: `16` regional + `8` survival = `24` house styles)

| Style | Title | Palette & Fronts |
|---|---|---|
| `styles/bauxite-acacia.json` | Desert bauxite and golden acacia | Warm bauxite/sandstone masonry + ochre daub + golden acacia timber + orangeclay/redclay/bamboo roofs (`desert ochre`, `bauxite ashlar`, `framed acacia`, `sunbaked plaster`) |
| `styles/clinker-walnut.json` | Clinker brick and dark walnut | Kiln clinker & uneven running-bond clay brick + volcanic peridotite/basalt plinths + dark walnut timber + ebony/blackclay roofs (`kiln clinker`, `rough clinker`, `walnut timbered`, `walnut above`) |

## Added Modules (`+4`, library total: `813`)

*Reconciled against existing `workshop/dye-house`, `tower/wind-tower`, and `barn/caravan-stable` to avoid overlap.*

| Module | Category | Storey / Features |
|---|---|---|
| `community/caravanserai-gate` | `community` | `11×9`, `high 5`, `roof gable east 9`, vaulted stone caravan gatehouse with wide south street portal, north court door, spice crates, silk bolts, customs counter, tea benches & twin chandeliers |
| `outdoors/oasis-court` | `outdoors` | `11×11`, `sides yard`, `high 4`, walled Persian garden courtyard with central fountain, four radiating reflecting water channels, corner timber trellises, planters, benches & lantern plinths |
| `living/courtyard-riad` | `living` | `11×11`, `high 7`, `roof hip 11`, two-storey enclosed riad built around a `3×3` central atrium light-well: stone hearth salon below + railed 3-bed upper gallery above |
| `workshop/spice-bazaar` | `workshop` | `9×9`, `high 4`, `roof hip 9`, stone-floored bazaar hall with spice amphorae, cloth bolts, display stands, twin market counters, apothecary shelves & hanging chandelier |

## Added Recipes (`+5`, library total: `620`)

1. **Desert caravanserai gatehouse** — `caravanserai-gate` (`out a.1`)
2. **Desert oasis garden court** — `oasis-court` + `caravanserai-gate` + `spice-bazaar` (`out b.1`)
3. **Two-storey desert riad** (`people=3`) — `courtyard-riad` (`out a.1`)
4. **Desert spice bazaar** — `spice-bazaar` (`out a.1`)
5. **Grand caravanserai oasis compound** (`people=3`) — `oasis-court` + `caravanserai-gate` + `courtyard-riad` + `spice-bazaar` (`out b.1`)

## Validation Evidence

- `modules.exe --threads 6 --only "Desert caravanserai gatehouse|Desert oasis garden court|Two-storey desert riad|Desert spice bazaar|Grand caravanserai oasis compound" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** `813 modules in 36 categories and 16 styles`, `351,082` verified block codes, `68` fronts
  - **PASS** `160/160` level buildings (5 recipes × 16 styles × 4 directions), `240/240` look variations, `96/96` buildable today (`3/5` recipes: *Desert caravanserai gatehouse*, *Desert spice bazaar*, *Two-storey desert riad*), `32/32` above-ground, `0` ladders needed
- `modules.exe --threads 6 --shelters`: **PASS** across all 8 survival land styles (`32×6` shelters + `160` pens + `1,024` gardens)
- Visual inspection of `batch33-oases-sheet.png` showcasing `bauxite-acacia` and `clinker-walnut`.
- `#635` safeguard verified (`kits/` & `modules/walls/` restored, zero diff).
