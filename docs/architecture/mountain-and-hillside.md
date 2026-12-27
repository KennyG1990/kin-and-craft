# High-Altitude Mountain & Hillside Architecture

Rock-cut cliff sanctuaries, timber-shored mine galleries, and two-level bank-cut agricultural buildings expand Kin & Craft's alpine and steep-slope vernaculars without breaking the subterranean ventilation or bank-access rules.

## Design Principles

1. **Living-Rock Vaulting (`mountain/*`, `land=cliff`):**
   - `mountain/cliff-monastery` cuts a four-pier vaulted nave behind a `mountain-gate`, placing twin stone altars (`++`), two-tier library shelves (`k` on `y0` and `y1`), and four monk reading bays (`at`/`ta`) around a 2-wide central processional aisle.
   - `mountain/ore-gallery` models a **Fracture & Foundry** mine-sorting and assay hall: four timber shoring posts (`I`) carry full-span overhead crossbeams (`T` at `y3`), paired with a vented bloomery (`!` + `U` ceramic flue at `y1` + `C` rock chimney shaft at `y0..y3`), coal heaps (`▪`), ore crates (`K`), ingot molds (`m`), and an assay table with overhead tool rack.
   - Deep mountain complexes (>22 steps from the entrance) require either a `back-door` or a `crossing-with-a-light-shaft` for light and air.

2. **Two-Level Bank-Cut Agriculture (`hillside/*`, `land=steep-slope`):**
   - `hillside/vineyard-press` (`9×9`, `high 7`, `roof gable north 9`) embeds a cool stone wine-aging cellar (`%`, barrels `B`, vessels `v`, crates `K`, south door `1`) into the lower bank while an interior stair rises along the south wall to a sunlit twin-press vintner loft (`/` presses, tasting table, panoramic windows, north door `2` onto the upper terrace).
   - `hillside/stepped-granary` (`7×9`, `high 7`, `roof gable north 7`) pairs a narrower gable profile with the same two-door hillside transition: stone root cellar below and dry timber grain/hay loft opening directly onto the upper hillside fields.

## Modules & Recipes

- `mountain/cliff-monastery`, `mountain/ore-gallery` → *Cliff monastery*, *Mountain mining gallery*, *Grand mountain cloister* (`land=cliff`)
- `hillside/vineyard-press`, `hillside/stepped-granary` → *Hillside vineyard press*, *Stepped hillside granary* (`land=steep-slope`)
