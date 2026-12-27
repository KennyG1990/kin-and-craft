# Batch 26 — Redwood & Sandstone Regional Styles + Compact Village Shops

- **Branch / Base:** `gemini/modules` (after Batch 25 `9070098`)
- **Project 66 Spec:** [Batch 26 Draft Card](https://github.com/users/KennyG1990/projects/66/views/21?pane=issue&itemId=358955242)
- **Theme:** Expand Kin & Craft's regional architectural palette from **10 to 12 styles** (`timber-redwood` and `sandstone-cream`) while adding four compact, buildable-today village shops and a modular two-storey inn guest wing.
- **Architecture guide:** [redwood-sandstone-shops.md](../architecture/redwood-sandstone-shops.md)

## Architectural Styles Added (`Villagers/assets/kinandcraft/config/villagermodules/styles/`)

| Style | Kind | Palette & Roofs | Front Variations |
|---|---|---|---|
| `timber-redwood` | Regional village | Rich red-brown `redwood` planks and peeled logs (`redwood`/`larch`/`walnut`/`pine`), dark `basalt`/`slate`/`granite`/`andesite` masonry foundations, `slate`/`redwood`/`aged`/`blackclay` gable roofs | `redwood boards`, `framed redwood`, `basalt below`, `peeled logs` |
| `sandstone-cream` | Regional village | Golden carved `sandstone`/`limestone`/`chalk`/`andesite` ashlar with `rockpolished` bands and quoins, `acacia`/`oak`/`baldcypress`/`walnut` joinery, `creamclay`/`tanclay`/`fireclay`/`orangeclay` hipped tile roofs | `carved sandstone`, `banded stone`, `stucco crown`, `colonnette pillars` |

## Modules Added (All 100% Buildable Today)

| Module | Category | Footprint (W×D×H) | Storey | Roof | Ports | Key Design Notes |
|---|---|---:|---|---|---|---|
| `herbalists-stall` | `workshop` | 7×7×3 | `ground` | `gable north 7` (`sides open`) | `1=door north shut` | Open-fronted street herbalist pavilion backed by dry shelves (`E`/`W`), sealed crocks (`v`), and chests, with a lantern-lit twin display table and flower planters; **buildable today**. |
| `cobblers-shop` | `workshop` | 7×7×3 | `ground` | `gable north 7` | N, S, E, W doors | Compact street-corner shoemaker & leatherworker's shop with glazed south display windows (`g`), cured hide (`▧`), barrel (`B`), cobbler bench (`ta`), display stands (`Y`), and chests; **buildable today**. |
| `jewelers-bench` | `workshop` | 5×7×3 | `any` | `gable north 5` | S, N, W doors | Narrow fireproof stone silversmith & lapidary studio (`edge stone`, `underfoot stone`) with lantern-lit display stand (`Y` + `,`), reference bookshelf (`k`), chasing desk (`ta`), and twin chests; **buildable today**. |
| `inn-wing` | `loft` | 7×9×7 | `ground` | `gable north 7` | N, S, W, E doors | Two-storey modular traveler's inn wing: hearth taproom (`CF`), barrels, and dining tables below, with a wall-hugged stair rising to a railed two-bed guest chamber (`bb`/`""`) and study nook above; **buildable today**. |

## Recipes Added (`recipes/workshop-trades.txt`)

- `Street herbalist's stall` (`herbalists-stall`)
- `Village cobbler's shop` (`cobblers-shop`)
- `Silversmith's lapidary bench` (`jewelers-bench`)
- `Two-storey inn guest wing` (`inn-wing`, `people=2`)
- `Market street cobbler and inn` (`inn-wing` + `cobblers-shop` + `jewelers-bench`, `people=2`)

## Verification & Visual Inspection

- `modules.exe --threads 6 --only "Street herbalist's stall|Village cobbler's shop|Silversmith's lapidary bench|Two-storey inn guest wing|Market street cobbler and inn" --random 0 --do level,looks,around,wrong,bare,builder`:
  - **PASS** 785 modules in 36 categories and **12** regional styles, **269,838** style block codes verified against 13,875 game blocks
  - **PASS** 120/120 level buildings (5 recipes × 12 styles × 4 turns), 180/180 look variations across **52 fronts**, 0 bare walls
  - **PASS** **4/5 recipes buildable today** (102/120 live builder rehearsal without ladders; `Market street cobbler and inn` needs only `ladder` for its upper inn roof)
- Visually inspected `batch26-styles-shops-sheet.png` across both new styles (`timber-redwood` and `sandstone-cream`).

## After-Action Note

- **Routine:** Placing `inn-wing`'s east door port `4` at `z=6` (clear of the `y0..y2` stair rising along `x=5, z=5..3`) and flipping the NE upper chest from `c` to `d` (`chest west`) resolved both compile checks cleanly.
