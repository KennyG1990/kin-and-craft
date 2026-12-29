# Medieval Vintage Story Design Charter & Profession Gap Roadmap

This charter establishes the standing architectural direction for all Kin & Craft module and house-style expansion work on `gemini/modules` (per Ken's direction, 2026-12-27).

## Core Aesthetic Rules

1. **Strictly Medieval / Pre-Industrial Vintage Story Vernacular**
   - Grounded in earth, fieldstone, cob, hand-hewn timber, wattle-and-daub, thatch, sod, slate, clay tile, and warm lanterns/braziers.
   - **Never build modern archetypes:** no hotels, no apartment blocks, no high-rises, no modern glass control towers, no concrete airport/heliport styling.
   - Inns and guesthouses are rustic 1–2 storey medieval alehouses, coaching taverns, or abbey guest-wings with exposed timber rafters and hearths.
   - **Active companion-mod scope (strictly 4 mods):** **Kin & Craft**, **Atlas Core**, **RopeWerks**, and **Horizons & Hulls** — always styled as grounded medieval craft architecture (wooden carrack slipways, hemp ropewalks, hand-cranked timber capstans, drawbridges, fire-brazier harbor beacons, timber-framed rigging barns, and stone-and-timber mooring belfries). Exclude discontinued/unrelated mod concepts (`Edge & Sinew`, `Fracture & Foundry`, `Iron & Axle`, `Watershed`, `Wild Pulse`).
   - **Ironclad Atomic-Module Rule (No Pre-Baked Whole Houses):** Never author whole monolithic multi-room houses as single modules. Every residential module MUST be an atomic, combinable room (`living` hearth room with `bed: 0` and multi-side doorway ports, `bedroom` with 1–3 beds and zero firepit, `hall` / `stairs` / `landing` connector, or `empty` room shell) so `Architect.cs` dynamically snaps rooms together at doorways and grows homes room-by-room. Single-module footprints are only for standalone single-purpose shelters, parks, fields, pens, or single-room trade workshops.

2. **Living Medieval Public Spaces (Parks, Fountains, Greens & Shrines)**
   - Give villages organic civic beauty players love discovering without having to design every square themselves: roofed timber well-greens, tiered stone fountain plazas, village duck ponds with arched footbridges, walled monastic herb cloisters, market crosses, wayside shrines, archery butts, and shady oak-tree bench squares.

3. **Full Kin & Craft Profession Coverage (`Arrivals.cs` & `villagerrooms.json`)**
   Audited baseline at `849` modules (`1e7f107`) — dedicated non-empty trade modules per profession:

| Profession | Baseline Dedicated Modules | Priority Medieval Architecture Needed |
|---|---:|---|
| `arborist` | **0** | Forester's sapling nursery, woodman's sawpit, orchardman's lodge, bark-and-timber yard |
| `builder` | **1** | Stone-carver's yard, mason's tracing house, lime-mortar & scaffold shed |
| `tailor` | **2** | Medieval draper's & tailor's guildhall, seamstress cottage, wool-dyer's vat court |
| `guard` | **3** | Medieval town watchhouse, gate-captain's quarters, archery butts & militia hall |
| `butcher` | **4** | Covered medieval shambles market hall, salt-meat & sausage curing loft |
| `tanner` | **4** | Brookside bark-tannery (`gully`), medieval currier's hide-loft |
| `woodcutter` | **4** | Split-log woodshed, forester's sawpit, winter firewood yard |
| `cook` | **5** | Abbey refectory kitchen, village alehouse hearth-kitchen, communal soup-hall |
| `miller` | **5** | Medieval timber post-windmill, brookside overshot watermill, maltster's house |
| `potter` / `glass` | **7** each | Potter's wheelhouse & pugging yard, stained-window glazier's lodge |
| `weaver` / `ropemaker` | **8** each | Open medieval hemp ropewalk, cloth-bleaching yard, medieval sailmaker's loft |
| `gardener` | **9** | Walled cloister herb gardens, rustic seed-keeper's cold-frame lodge |
| `baker` / `carpenter` / `smith` | **11–21** | Communal village bread-oven pavilion, wheelwright & wainwright yards, village farrier |
