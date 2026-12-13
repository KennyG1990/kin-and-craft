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
the save automatically.

## Normal speed and fixed observer

Start in a fresh disposable world with the same setup. Reserve the game slot throughout.
Allow the current fuel to finish burning between shifts. Each shift needs a new agreement.
The fixture supplies raw materials and a handle before each new order. Previously unused
charcoal stays in the yard. Leave the player controls alone.

```powershell
python -B ../vs-villagers/tests/in_game_smith.py smith23-demo start village bind employ unattended
python -B ../vs-villagers/tests/in_game_smith.py smith23-demo clean
python -B ../vs-villagers/tests/in_game_smith.py smith23-demo guard
```

- `unattended` checks refusal with a missing bench tool, restores it, then deliberately
  submits a duplicate and a competing order during smelting. Both must fail.
- `clean` issues one successor order. No commands, camera adjustments or time changes
  are allowed from acceptance through delivery. Check the native firepit charge, full
  mold, hot forge, anvil shapes, two door cycles and 16 distinct action receipts.
  The observer stands clear of the storage chest to avoid being pushed as Bera leaves.
- For a third shift, insert `still` before `guard`. Expect three full tools and 386 uses
  remaining on the borrowed one. All positions and input counters must stay fixed.
- Run `reopen` after `guard` only for an approved persistence test. This explicitly saves
  and stops the game, copies the isolated save, source and simulation state, and reopens
  it. Compare identity, last ticket, completed orders, pack, stock, door and durability.
  A failed assertion requires inspecting the saved evidence before another order.

## Check the outfit after loading a saved smith

Once `reopen` passes, use `resume` once in that same session. This offers a new shift
and starts a fresh order with the saved ticket. It does not resume an interrupted batch.
The pack and the tools already delivered must match the recorded state before restocking.

The native carrier exposes slots 0 and 1 as hands. Slot 3 holds a firestarter. Its shape
does not belong on the outfit. The check reads the client log and the native server slots.
Inspect the printed gameplay frame to confirm the hammer is visible in Bera's hand and
her clothes are intact. A clean log by itself cannot demonstrate either visual detail.

## Compare carrier inventories

With the paired client reader from [VS Live #355](https://github.com/KennyG1990/vs-live/issues/355),
run `floor` after `resume` to check a full shift with level work positions. Then run `cargo` once
in the same session. This starts a new order after checking the previous inventory. Each stage
needs two consecutive matching samples. The test checks the returning firewood, remaining
charcoal, ingot, borrowed hammer, copper head and newly assembled hammer, then requires the
original pack to match on both sides at delivery. A temporarily different reading is counted.
A missing client inventory fails the check. The last picture can catch the matching deposit
receipt still in flight on the client. The separate end readings recorded before the next
command must show the same order settled on both sides, with the original pack and view.
Keep the recording and inspect the receipt before retrying a failed check.
Run `review-cargo` alone in place of `cargo` to recheck a recorded sixth delivery without
issuing commands to the game. It requires the original receipts and tool readings.
