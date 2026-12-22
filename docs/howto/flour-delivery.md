# Reproduce the milling trial

Use the disposable single-player setup in the [README](../../README.md). Start Society Sim
and [confirm a milling agreement](village-agreement.md) as village owner. Use a clear,
same-floor route, two different unlocked, closed wooden chests, and an empty manual quern.
Put spelt grain in the first supply slot. Leave space for one flour at the destination.

1. Aim at the destination within five blocks and enter `/villagepact store`.
2. Aim at the source and enter `/villagepact supply`.
3. Aim at the quern and enter `/villagepact quern`. Approach the resident within 12 blocks.
4. Within two minutes enter `/villagepact deliver <entityID>`. Keep the returned order ID.
   Selections are consumed on success. You can omit step 3 if still aiming at the quern
   when giving the order and the resident is close enough.

Verify a net loss of one grain, an empty quern, an empty carrier slot and a net gain of
one flour in the selected chest. Compare server and client container contents. Use the
editor's server-side `vs_entities` villager inventory to check custody independently of text.

## Refusal and recovery

- Fill the store **after** pickup in the test fixture. The worker should stop with the goods.
  Make room and use `/villagepact retry <entityID>` nearby during the same session.
- For the reload test, pause with `/village pause <entityID>` during the final walk. Confirm
  one flour in hand and no unsettled effect. Save the disposable world with its matching
  simulation files. Reopen it, select the original store again, then use
  `/villagepact recover <entityID> <order>` near the worker. A different destination, wrong
  order or repeat after success must fail. An expired agreement cannot authorize recovery.
- Recovery checks the original position and block code. It cannot distinguish a replacement
  chest of the same type at the same position after reload. Leave the test layout intact.
  An earlier stage or an uncertain transfer needs manual reconciliation. Never issue another
  batch to compensate for an unconfirmed effect.

This [integration trial](simulation-boundary.md) exercises one registered recipe and one
ticket. Society Sim selects the operation or next site. Its route observations cover a
single attempt. Recovery starts a fresh attempt after the server verifies the carried flour.

## Repeat the isolated trial

Run the [README setup](../../README.md) with the default offline options. Use a sibling
vs-live checkout with built binaries, the paired harness and the local hash-checked
navigation archive. Reserve the game lock and ensure no game or editor is running.
From vs-live, run `python -B ../vs-villagers/tests/in_game_mill.py`. It creates a fresh
disposable world and checks delivery, a full store, refusal and a retry from beside the
store. The script leaves that session open for inspection. Evidence goes under the
printed `run/paired/mill34-…` directory. Save and stop only this session through the editor.
