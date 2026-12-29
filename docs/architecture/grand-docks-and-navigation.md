# Grand Maritime Docks, Fire-Beacon Spires & Navigation Workshops

Batch 30 completes the **Horizons & Hulls** grand harbor cluster while pushing the Kin & Craft modular library past **800 total modules (`801`)**: a timber cargo-crane quay over bay water, a three-tiered fire-beacon watch spire with twin overhanging roof skirts, a brightly glazed cartographer and compass-maker's workshop, and a wide stone-walled sailcloth and rigging warehouse.

## Design Principles

1. **Cargo Crane Quay (`gully/harbor-crane-wharf`, `land=bay foot=posts`):**
   - Mirrors the shoreline split of `drydock-slip` and `boathouse-slip` (`9×11`, `high 5`): an enclosed north customs & weighing shed (`1=wide north`, `2=door west`, `3=door east`) opening through `{` onto an over-water timber wharf spanned by twin heavy gantry hoist beams (`T` at `y4`) and a hanging quay hoist lantern (`@` at `y3`).
2. **Three-Tiered Beacon Watch Spire (`tower/beacon-spire`, `all|ground`, `high 20`):**
   - Uses two stacked `cap skirt 0-8,0-8 4 1` and `cap skirt 0-8,0-8 8 1` overhanging pent-roof skirts wrapping a stone-and-timber shaft, topped by a fireproof stone brazier deck (`O` at `map11`), open four-sided parapet lantern (`F` at `map12`, four cardinal lanterns `,` on `map13`), and a wide overhanging `9×9` pyramidal hip spire (`cap hip 0-8,0-8 15`).
3. **Nautical Instrument & Sail Loft Complex (`workshop/compass-maker`, `storage/sail-warehouse`):**
   - `workshop/compass-maker` (`7×9`, `high 4`, buildable today!) pairs double-height chartroom windows with drafting tables, star-chart bookshelves, an astrolabe display stand, and instrument chests.
   - `storage/sail-warehouse` (`9×9`, `high 4`, `underfoot stone`, `edge stone`) pairs wide double cart doors (`1=wide south`) with stacked canvas sailcloth bolts (`u`), rigging crates, cordage barrels, and a central cutting table, connecting directly to `compass-maker` via its west port (`a.3`).
