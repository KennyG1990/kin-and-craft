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

This covers a single ordinary door on level ground. The approach reservation
lives only in the current server session. Reopening mid-crossing, arbitrary
building layouts and off-screen travel still need separate tests. If interrupted
after opening, inspect the door before continuing.
