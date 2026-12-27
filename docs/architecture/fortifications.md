# Fortifications, Barbicans & Frontier Beacons

Defensive architecture in Kin & Craft (and future **Edge & Sinew** combat villages) follows strict curtain-wall geometry: wall-walks (`walk west` / `walk east`) run two blocks wide at `y=4` (`z=1..2`), stone foundations carry heavy masonry battlements (`edge stone`, `underfoot stone`), and rooftop watch braziers (`F`) always rest on full stone decks (`O`) so sparks never threaten timber floors below.

## Design Principles

- **Seamless curtain-wall interoperability:** Both `defence/barbican-gate` (`11×5×7`) and `defence/bastion-tower` (`9×9×10`) expose standard two-wide `walk west` and `walk east` ports at `y=4, z=1..2`, snapping cleanly onto existing `defence/rampart` and `defence/rampart-stairs` runs (`Curtain wall with barbican and bastion`).
- **Twin-chambered road security:** `defence/barbican-gate` expands the compact 7×5 `defence/gatehouse` with flanking west and east stone guard chambers opening onto the central 2-wide cart tunnel via interior doors (`D`), topped by a roofed fighting gallery (`roof gable east 5`) overlooking both the approach and the inner village.
- **Self-contained crenellated watchtowers:** `defence/bastion-tower` (9×9×10) and `defence/signal-beacon` (7×7×10) use `sides yard` crenellated stone crowns (`map8–map9`) with full `O` stone pads on `map7` beneath open watch braziers (`F`), fenced stairwells, and banded exterior slit windows passing `Bare.Check`.
- **Buildable garrison housing:** `defence/garrison-barracks` (`9×13×4`) houses six guards in a stone-walled hall with armour stands (`†`), weapon racks (`(`/`)`), hearth (`CF`), mess tables, and overhead tie beams (`T@y3`), buildable today by the live builder.

## Modules in This Tradition

- `defence/barbican-gate` — 11×5×7 twin-chamber stone cart gatehouse with roofed wall-walk fighting gallery
- `defence/bastion-tower` — 9×9×10 heavy crenellated curtain-wall stone bastion with ground armory, mid wall-walk floor, and roof brazier
- `defence/garrison-barracks` — 9×13×4 stone 6-bed guard barracks with armour stands, weapon racks, and mess hearth
- `defence/signal-beacon` — 7×7×10 compact frontier stone watchtower with mid-level watchman's bunk and crenellated signal fire
