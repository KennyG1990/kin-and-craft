# Two millers and one workshop door

[Trial #71](https://github.com/KennyG1990/vs-villagers/issues/71) uses one enclosed
workshop, two private querns, one oak door and two assigned beds outside. Society Sim
chooses when each person walks, mills or rests. It knows their individual endpoints
and grants. Vintage Story resolves the actual path between them.

The first resident reserves the approach. The second waits, then checks the same
door and its current state. Each interaction checks permission, both halves of the
door, room to stand and an empty threshold. The resident closes a door they opened
after reaching the other side. Ending an agreement cancels that person's path.
A refusal must leave the other person's grant intact.

## Repeat in isolated worlds

Take the Villagers build and vs-live game locks. Use a fresh simulation home from
the [README](../../README.md#development-setup) with semantic retrieval disabled.
Use the [editor harness with PassageWatch](https://github.com/KennyG1990/vs-live/commit/f5613f0bd22ec7b8c1e90353f40b67b704d190ec)
or a compatible revision. Each interval records only the passage events, world,
process and log offsets. A change of process invalidates an unfinished observation.
Start from vs-live with no editor or game running. Use a new suffix for each world.

```powershell
python -B -u ../vs-villagers/tests/in_game_entrance.py day71-first start workshop evening night morning reopen
```

Expect six paired entry and exit events before sleep, including the first visits
to learn the sites. Both residents should have one flour and one grain in their
own quern. Reopen during sleep. End the first agreement on the morning approach.
Only the second resident should cross and make another flour. Reopen again and
compare both inventories, bed occupants and Society Sim commitments.

To recheck the evening after Stop, run
`python -B ../vs-villagers/tests/in_game_entrance.py day71-first audit` in the
same environment. This reads the saved events and positions from that trial.
The current server log may belong to another world.

Keep the traces under `run/paired/day71-first`, the matching disposable world and
its simulation directory together. Save and stop the owned session before the
second trial. The next trial deliberately changes the door while the workers move.

```powershell
python -B -u ../vs-villagers/tests/in_game_entrance.py day71-change start workshop changed
```

The fixture opens the door as the first resident approaches. Expect a refusal,
one crossing by the waiting peer, four grain untouched and an open door.

## Interrupt a crossing

Use the same locks and a fresh world per pair of commands. Close the first
session through the editor before starting the second.

```powershell
python -B ../vs-villagers/tests/in_game_entrance.py day71-interruptone start workshop
python -B ../vs-villagers/tests/in_game_interruption.py day71-interruptone interrupt reopen settle
```

End the agreement while a worker occupies the open doorway. The reply should
describe the entrance using the coordinates shown in game. When the waiting
worker still cannot pass after three seconds, the owner should get one request
to clear it. The former worker has no further permission to operate the door.
The [stop check](https://github.com/KennyG1990/vs-villagers/issues/86) compares
the server entry token and the occupied doorway with Society Sim's saved stop.
Reopen after the interruption and check for duplicate notices and interactions.
At the due tick, the first worker should remain at that stop and the waiting
worker should report a blocked trip from the origin. Neither receives arrival
credit. Both querns should still contain two grain each.

```powershell
python -B ../vs-villagers/tests/in_game_entrance.py day71-interrupttwo start workshop
python -B ../vs-villagers/tests/in_game_interruption.py day71-interrupttwo clear work
```

The test player briefly stands in an open doorway. Both workers should wait,
then pass without a complaint. Once they are outside, the fixture closes the
door. Expect each worker to return, make one flour and reach their own bed.

The trial covers one ordinary door on level ground. A former worker may still
physically block the door. There is no forced relocation. The host checks for
a living resident, the same journey and door, and the actual occupied block.
If it cannot establish that stop or confirm the worker stayed at the origin,
the day suspends for review. Preserve the matching world and simulation data.
Saving during an active crossing, changing building layouts, permanent loss
and off-screen travel still need separate tests.

## Missing traveller

Use a third disposable world and a new offline home named `run/stop86loss1`.
The following check removes one newly spawned test resident as it enters the
doorway. The world and simulation suffixes must match. Keep this suspended
fixture separate from the two completed trials.

```powershell
python -B ../vs-villagers/tests/in_game_entrance.py day71-interrupt86loss1 start workshop
python -B ../vs-villagers/tests/in_game_interruption.py day71-interrupt86loss1 loss
```

Expect a suspended day, two pending trips, four grain and an unchanged
checkpoint. A missing resident supplies no evidence of arrival, a verified
doorway stop or the permanent end of a resident's timeline.
