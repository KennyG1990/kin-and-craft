# Multi-Storey Townhouses, Shop-Houses & Urban Row Homes

As a Vintage Story settlement matures into a market town, ground along the main square becomes scarce and buildings climb upward. Multi-storey urban shop-houses pair glazed street-level trade frontages (`g`, `ttt`, `Y`) with warm private apartments upstairs, and snap side-by-side through party-wall doors (`3` and `4`) into continuous high-street rows.

## Design Principles

- **Glazed street shopfronts:** `loft/merchant-shophouse` and `loft/baker-shophouse` frame their south street doors (`1`) with full-height two-block glass shop windows (`g@1-2,10 g@4-5,10` on `y1` and `y2`) showcasing counters (`ttt`) and display stands (`Y`), while keeping the baker's clay oven (`$`) and hearth (`CF`) safely ventilated along the west chimney wall (`C@0,3`).
- **Continuous high-street terraces:** Matching `7×11×7` footprints and aligned east/west ports (`3`/`4`) let `merchant-shophouse` and `baker-shophouse` link side-by-side (`Market street row of shop-houses`) into a cohesive two-gable market terrace.
- **Hip-roofed corner anchors:** `loft/corner-townhouse` wraps a `9×9×7` hipped roof over a dual-frontage ground parlour (`south` & `east` doors) and splits the upper floor via an interior partition (`##{###{##`) into two completely private twin bedrooms (4 beds, zero walk-throughs).
- **Three-storey vertical guild houses:** `loft/stepped-rowhouse` (`7×9×11`) places stone storage at street level (`underfoot stone`), a stone-padded hearth dining hall on the second floor (`O` pad on `map3` directly under `F@3,4,1`), and a sunlit 3-bed garret on the third floor, with paired windows on every storey so all tall facades pass `Bare.Check`.

## Modules in This Tradition

- `loft/merchant-shophouse` — 7×11×7 glazed ground shopfront with 2-bed family apartment above
- `loft/baker-shophouse` — 7×11×7 street bakery with clay oven, bread counter, and 2-bed baker's home above
- `loft/corner-townhouse` — 9×9×7 hip-roofed dual-frontage corner house with 2 separate private bedrooms upstairs
- `loft/stepped-rowhouse` — 7×9×11 three-storey narrow urban guild townhouse with middle hearth hall and 3-bed garret
