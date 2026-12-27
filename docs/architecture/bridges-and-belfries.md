# Bridges, Boathouse Slipways & Civic Clock Belfries

Batch 28 pairs riverine infrastructure (a timber-truss footbridge and a French *pont-moulin* bridge watermill) with a coastal harbor boathouse featuring an open water slip channel and a towering guild clock belfry.

## Design Principles

1. **Structural Bridges (`bridge/*`, `land=stream foot=posts`):**
   - `bridge/covered-footbridge` (`7×11`, `high 6`, `roof gable north 7`) rests timber posts directly over four stone pier bents (`%TT%TT%`), creating a sheltered boardwalk with half-height board wainscots, twin viewing benches, and hanging chandeliers.
   - `bridge/mill-bridge` (`9×11`, `high 7`, `roof gable north 9`, `trades miller`) divides its span cleanly into an open west pedestrian gallery (`x=1..3`) and an east stone-backed mill room (`x=4..8`) accessed through a wide open archway. Twin millstones (`Q`) drive vertical spindles (`│` at `y3..y4`) into an overhead closed bevel-gear train (`╬`/`═`/`Φ` at `y5`) directly above the stream.

2. **Open-Channel Boathouse Slipway (`gully/boathouse-slip`, `land=bay foot=posts`):**
   - Unlike `gully/drydock-slip` (solid work deck), `gully/boathouse-slip` (`9×11`, `high 4`) cuts an open `3×5` central bay-water channel (`x=3..5, z=6..10`) between twin boarded boarding piers (`x=0..2` and `x=6..8`) beneath overhead hoisting beams (`T` at `y3`), backed by an enclosed shore tackle house with side doors (`2`, `3`) that connect cleanly to riverside workshops such as `workshop/net-loft`.

3. **Guild Clock Belfry (`tower/clock-belfry`, `all|ground`, `high 19`):**
   - A `9×9` banded stone-and-timber belfry with a clockwise winding stair encircling a solid timber bell-post core (`I`), rising past two tiers of four-sided 3-wide glazed clock-face bays (`g`) to an open stone-piered lantern chime chamber with corner lanterns (`,`), a hanging bronze bell chandelier (`@` under `y15 T@2-6,4`), and a steep pyramidal spire (`cap hip 1-7,1-7 15`).
