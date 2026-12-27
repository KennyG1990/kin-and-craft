# Harbor, Lighthouse & Coastal Fishing Villages

Coastal settlements in Vintage Story — and shipborne trade hubs in **Horizons & Hulls** and **Watershed** — sit right where dry stone banks meet deep navigable bays (`land=bay foot=posts`). Rather than pushing fishing cottages and shipwright facilities inland, these modules anchor directly onto the bay's steep drop-off while giving coastal villages distinct waterfront silhouettes.

## Design Principles

- **North-bank / south-water bay alignment:** Both `tower/harbor-lighthouse` and `gully/drydock-slip` follow the `Waters.cs` `bay` fixture orientation (`bbb` dry land north, `www` deep water south, `foot=posts`), entering cleanly from the dry coastal road on the north while projecting piers, pilings, and beacon decks directly over the water.
- **Fireproof stone beacon gallery:** `tower/harbor-lighthouse` adapts the banded spiral masonry climb of `tower/bell-tower` with a north shore entry (`1@6,0`), a full stone deck (`O`) on `map11` beneath the central beacon brazier (`F@4,12,4`) so zero sparks fall on timber boards, and open four-sided stone piers (`map13-14`) below a hipped cap (`cap hip 1-7,1-7 15`) so the beacon fire shines across the harbor in every direction.
- **Dual-zone repair slipway:** `gully/drydock-slip` splits a 9×11 gable hall cleanly across the shoreline — enclosed tackle, caulking, and beam storage on the north bank (`1=wide north` cart door) opening via `{` onto a wide, roofed over-water repair deck (`floor =@0-8,5-10`) lined with keel cradle beams (`T`) and tar barrels (`B`).
- **Buildable coastal vernacular:** `workshop/net-loft` and `living/fishermans-cottage` stay compact (7×9, zero digging/water roles) so the live builder can raise an entire fishing quarter immediately alongside the waterfront works.

## Modules in This Tradition

- `tower/harbor-lighthouse` — 9×9×20 coastal beacon tower perched on `land=bay` with spiral climb and open brazier gallery
- `gully/drydock-slip` — 9×11×4 deep-bay timber shipwright repair slipway on pilings
- `workshop/net-loft` — 7×9 coastal net-mending and cordage workshop
- `living/fishermans-cottage` — 7×9 snug two-bed seaside home with hearth, fish crocks, and salt barrels
