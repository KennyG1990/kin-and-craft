# A second glass order at Oak

This [isolated trial](https://github.com/KennyG1990/vs-villagers/issues/123) starts with
one assembled bloomery. Enno has a day agreement, a bed and two separate chests.
Stock the supply chest with quartz, charcoal, a firestarter, a copper pickaxe and fired
firebricks, in any slots. Leave room for recovered bricks. Each firing uses four quartz and one
charcoal, wears both tools once, and delivers two plain glass blocks.

Use `/villagepact glass <id>`. Enno [finds the bloomery and both chests](workplaces.md).
After delivery, repeating that command prints the last order number without starting work.
Use `/villagepact glass <id> <last-order>` for an explicit second request. Without another
bloomery in the village, Enno builds a new one where the last one stood. To choose that
place, look at the top face of the floor under it.

The game determines the recipe, physical access, inventory and tool costs. Society Sim
receives the operation prerequisites and issues the next action, including travel and
rest. The replacement base needs eight firebricks and the chimney needs four. Recovery
varies. Only drops observed during Enno's own break can enter his pack. A blocked site,
insufficient stock or changed equipment requires inspection before further work.

## Reproduce in a disposable world

Use the editor game lock, matching build locks, and a fresh offline simulation copy
at `vs-villagers/run/glass123a/engine`. Set `VILLAGE_SOCIETY_HOME` to its parent and
`VILLAGE_SEMANTIC=0`. Run from vs-live with the
[drop observation change](https://github.com/KennyG1990/vs-live/issues/442).
Choose an unused suffix for both folders. Keep each run's paired save and simulation.

```powershell
python -B scripts/harness/paired/condition.py run/paired/drop442a start
python -B ../vs-villagers/tests/in_game_glass_repeat.py drop442a install setup first watch1
python -B ../vs-villagers/tests/in_game_glass_repeat.py drop442a second watch2 reopen
```

The trial sets starting energy to 32 through the live editor before spawning Enno.
The observer moves the camera and changes calendar speed. Inspect the two traces,
matched drops, exact supply and storage changes, bed occupancy and restored state.
The separate `lost-chimney` step deliberately damages a third firing after saving
the completed pair. It requires at least 12 remaining bricks. Preserve the suspended
case separately. No automatic resupply or mid-order recovery is claimed.
