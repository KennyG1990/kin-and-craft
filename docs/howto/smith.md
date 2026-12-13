# One smith in Oak

This is an isolated Villagers trial for [#23](https://github.com/KennyG1990/vs-villagers/issues/23).
It requires the imported workshop and the approved test world. The seven positions are fixed
in `Villagers/Smith.cs`. A player save cannot start this order.

Select the head of the free bed at 52, 4, 34. With Bera nearby, use the village agreement
commands to offer `smith`, review her answer and confirm the ticket. Then issue a single
`/villagepact hammer <entity-id>`. The store is inside the door at 51, 4, 28.

To order another hammer, append the previous order ID to the command. The owner sees
the exact command if they repeat an old request. The server checks the permission and
the expected previous order separately. A repeated, stale or understocked request must
leave the existing ticket and stock unchanged. A running order still checks the live
station at each operation.

## What has to happen

Society Sim takes a procedure, an order and fresh facility observations. Each journey or
operation needs a matching proposal and receipt. The mod checks the grant, reaches the
station, and tests the result before returning success. This trial uses a separate order
session. It does not establish a continuous daily routine.

- At the yard Bera collects one firewood, ten charcoal, twenty native copper nuggets and
  her tools. Later orders reuse her crucible, tongs and firestarter.
- The hearth burns the wood and receives six charcoal. The game smelts the charge. Bera
  pours 100 units into an ingot mold and waits for natural hardening.
- Bera borrows a hammer. Four charcoal go to the forge. The ingot must pass the game's
  workability check. An ordinary charcoal forge here tops out at 750 °C.
- The mod places the hot workpiece through a private game field because native placement
  expects a player. The smith follows a fixed copper hammer pattern using native anvil
  operations. Each blow must cost one durability. Only the game's completed item is collected.
- The registered grid recipe consumes a head and a stick. The borrowed hammer returns to
  the bench. The finished hammer goes into a free storage slot.

There is no logging, mining, charcoal production, arbitrary building discovery or general
recipe planning in this trial. A paused or interrupted batch needs inspection. Do not retry
ambiguous inventory changes. The first completed order can remain in storage for the next.

## Reproduction

From the sibling vs-live checkout with the build and game locks, use a new
`vs-villagers/run/smith23-<id>` simulation home containing the pinned CLI in `engine`.
Set `VILLAGE_SOCIETY_HOME` to that absolute folder and `VILLAGE_SEMANTIC` to `0`.
Use the same lowercase alphanumeric suffix in both paths. This example uses demo.

```powershell
python -B ../vs-villagers/tests/in_game_smith.py smith23-demo start village bind employ run
```

The harness controls the observer camera, records the viewport and advances the calendar
faster during cooling. Stay in Free mode. The fixture only provides buildings and supplies.
For a second order, use `/testdoor restock` after the first delivery, let the empty hearth
burn out, and run the harness again with `next repeat` in the same world. This advances
the calendar 18 hours and obtains a new agreement. Check both stored tools and the separate
workshop hammer. Run the harness with `guard` immediately after that second delivery to check the stale,
malformed and empty-yard requests. The server-side item condition inspection must show
424 of 500 uses on the workshop tool and 500 on each new one. The test does not reopen
the save.
