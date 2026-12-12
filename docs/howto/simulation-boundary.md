# Who decides and who acts

[Integration contract](https://github.com/KennyG1990/vs-villagers/issues/32) · [Upstream work](https://github.com/KennyG1990/society-sim/issues/51)

| Responsibility | Authority |
| --- | --- |
| Motives, current needs, preferences, decisions, learning, route familiarity, social responses, schedule, order planning and resumption | Society Sim |
| Opportunities and costs from actual terrain, tools, registered recipes, item condition and visible events | Vintage Story adapter |
| Last check of permission, location, reachability, inventory and safety, plus physical movement, doors, animation and inventory effects | Vintage Story server |
| Conversation | Society Sim owns evidence retrieval and prompt compilation. The mod supplies observable facts, enforces audience and renders dialogue. |
| Inspection | vs-live observes native state independently of the mod's reports. |

The host must report actual outcomes against the right save, actor and step. A missing response
leaves an unresolved effect. Never mint another item, simulate an outcome or use an LLM to grant
permission. The game owns physical stock. Do not run a virtual stock ledger against the same goods.

## What the mill uses

The [adapter](../../Villagers/MillOrder.cs) submits an unordered set of recipe transitions
and candidate sites to [procedures v1](https://github.com/KennyG1990/society-sim/blob/4a5b203a6ed0fb2df834df108bc12545b7f7d8fc/docs/procedures.md).
The order subject is a work ticket. The game checks the chest slot, hand or quern holding
the actual item before acting. The worker must stay at the quern while it holds the batch.
The engine now supports [stationary custody](https://github.com/KennyG1990/society-sim/blob/4a5b203a6ed0fb2df834df108bc12545b7f7d8fc/docs/stationary-custody.md).
The mod still needs to connect real processing stations to that contract.

The engine chooses the intent, including whether to rest at the start. The game supplies
elapsed travel ticks and confirms or refuses the step. Starting in reach of the target
skips the journey. [Route learning](https://github.com/KennyG1990/society-sim/blob/4a5b203a6ed0fb2df834df108bc12545b7f7d8fc/docs/route-learning.md)
records elapsed time between logical sites within this attempt. Alternate paths through
the building are still chosen by the game. No learned shortcut or multi-day recall is claimed.

## What is still duplicated

- [Actions.cs](../../Villagers/Actions.cs) starts a new decision context per execution with
  fresh levels. The dialogue memory slot is separate. Sharing an actor ID does not create
  one continuous day.
- Delivery and rest use confirmed engine levels. A confirmed grinding operation costs
  eight energy once per batch. The legacy standalone quern path still computes its own
  cost. Do not retry uncertain effects automatically.
- [Agreements.cs](../../Villagers/Agreements.cs) assigns incentives and filters counteroffers.
  Keep the game's permission checks. Move social evaluation to the simulation.
- Retry and reopen require new execution contexts. The game revalidates the original
  ticket and physical cargo. The earlier engine checkpoint remains evidence of that attempt.
  A shared persistent timeline is tracked separately in [#32](https://github.com/KennyG1990/vs-villagers/issues/32).

## Check the boundary

On a manual pause before the first grinding tick, the game rechecks the active
agreement, resident, physical quern, grain, empty output and free hand.
[Cancellation](../../Villagers/MillCancellation.cs) records the evidence and exact
request beside the simulation checkpoint. The simulation must confirm cancellation
without charging energy. Resume supplies a new station observation in the same order.
After grinding begins, pause holds the current step in memory. Missing evidence or
an ambiguous settlement requires review. A mid-grind game restart remains unsupported.

Use the [mill setup](flour-delivery.md#repeat-the-isolated-trial) with a fresh suffix.
From vs-live run `python -B ../vs-villagers/tests/in_game_cancel.py cancel58-new start interrupt partial finish reopen`.
This deliberately reopens after delivery. The test also replays the cancellation
against separate copies of its before and after checkpoints. Keep both with the
original action manifest in the disposable simulation home.

After the README setup, run `python -B tests/host_autonomy.py`. In temporary engine saves,
the same observed sites and grants permit both work and rest. Only the initial energy differs.
The simulation chooses the trip and activity, applies need changes and handles a refused action
and repeated receipts across reconnects. This diagnostic supplies synthetic physical results.
A game trial must independently measure actual effects before returning those receipts.
