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

## Reports from the game

The [engine update](https://github.com/KennyG1990/society-sim/commit/b6275e15603fcdefbd98ab173277adf8fdeba407)
adds four operations. Setup checks for all four. The shared day uses the first
when a worker loses permission inside a verified doorway. The other three await integration.

| Operation | What the host must verify |
| --- | --- |
| [stopJourney](https://github.com/KennyG1990/vs-villagers/issues/86) | The resident actually stopped along this route. A generic refusal leaves them at the origin. |
| [retireActor](https://github.com/KennyG1990/vs-villagers/issues/69) | Permanent loss after resolving outstanding work and custody. A dismissed worker can still live here. |
| [reportReach](https://github.com/KennyG1990/vs-villagers/issues/55) | The player can receive a request here and now. Society Sim chooses whom to ask. |
| [permitOffer](https://github.com/KennyG1990/vs-villagers/issues/68) | The player authorized these exact terms. The resident can decline or counter. |

Use the [interrupted crossing trial](shared-entrance.md#interrupt-a-crossing) to
check the live caller. Each grant has private endpoints and its own stop at the
observed block. Both links through that stop are closed to future travel under
the expired grant. Society Sim retains the original trip and the last stop.

For a historical comparison only, use a retained [pre-integration fixture](https://github.com/KennyG1990/vs-villagers/commit/a2b40cf9eeb8a7feb78e25cb84ebf5f5709fb046)
and its matching simulation home. Run this from the mod repository.

```powershell
python -B tests/host_update.py ../vs-live/run/paired/day71-interruptone
```

The test compares the recorded refusal with a stop on a disposable copy of the same
checkpoint. It checks the original token, door position, peer and reopened state.
It leaves the paired game save and simulation checkpoint untouched.

## Freight and stock

The [pinned engine](https://github.com/KennyG1990/society-sim/blob/b6275e15603fcdefbd98ab173277adf8fdeba407/docs/procurement.md)
can choose a replacement supplier or willing carrier for a funded order. A carrier change
after pickup requires a handover from the current holder. The village runs with commerce
and economy disabled. Its milling agreement pays in lodging and its flour stays in game
inventory. A blocked delivery still belongs to the original resident and store.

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
  These limits apply to individual orders. The shared day below is a separate opt-in trial.

## Two millers on one clock

[Day](../../Villagers/Day.cs) uses the engine's host execution mode and a single batch counter.
Each worker starts beside one preloaded manual quern. A reviewed 24-hour agreement covers
two work windows and six hours of sleep. The second schedule starts two hours later.
The mod supplies the windows, two authorized locations per person and elapsed calendar time.
During a live rebuild, [the outgoing server system](../../Villagers/Village.cs)
retires its day through [DayHost](../../Villagers/DayHost.cs). A settled day
releases the writer before the new system opens the saved checkpoint. Pending work
keeps its lease until it settles. A busy writer, unmatched checkpoint or inconsistent
bed passenger can suspend the day for review. Never erase the writer or replay a
mill operation to force a resume.
Each commitment gets [directions](https://github.com/KennyG1990/society-sim/blob/409be6bf42ed6c7a43456760b21783f9f76f28bd/docs/commitments.md)
from that person's agreement. The directions expire at the end of the window. A report
does not establish a visit or guarantee that the destination is available.
Society Sim chooses trips and actions. The server checks actual arrival, bed occupancy,
permission and the registered spelt recipe. It calls the game's grinding operation only after
the minimum work time, the engine deadline and a durable claim for that step.

Run `dotnet run --no-build --project tests/Transport.csproj -- day` after the README setup.
That check simulates physical outcomes. For the game trial reserve both locks, use a fresh
suffix and run from vs-live with the same isolated simulation home.

```powershell
python -B ../vs-villagers/tests/in_game_day.py day56-new start fixture hire stock denials launch evening
python -B ../vs-villagers/tests/in_game_day.py day56-new overnight again morning products expire
```

The fixture accelerates the calendar, changes each return route and reopens during sleep.
Compare both native bed occupants, the two inventories, resident IDs and elapsed steps in
`run/paired/day56-new`. Keep the save with its matching `days` directory. An unmatched
checkpoint or interrupted inventory effect requires review. Never retry by deleting a claim.
When one agreement ends, the server checks the original signed record, stops that
resident's physical work and releases their bed without awarding unfinished sleep.
Society Sim deactivates that ticket's commitments and directions. These two sites
belong exclusively to the ticket in this fixture. A shared workshop would need
per-person access checks. Pending requests receive a refusal when the engine asks
for an outcome. A milling effect with uncertain custody still requires review.

### Check withdrawal and expiry

Use fresh suffixes under the same locks as above. Run one world at a time, then
save and close it before starting another. In the first trial end one agreement
while both people sleep. In the second, give the first worker an eight-hour shift.

```powershell
python -B ../vs-villagers/tests/in_game_day.py day56-63new start fixture hire stock launch evening
python -B ../vs-villagers/tests/in_game_withdrawal.py day56-63new release reload reload finish returned
python -B ../vs-villagers/tests/in_game_withdrawal.py day56-63short short finish returned closed
```

Expect one remaining grain, three flour and one completed rest across both people.
The trial does not renew rights or run the thirty-person settlement. Asking a
resident for a [new agreement](https://github.com/KennyG1990/society-sim/issues/77)
from a player and [permanent removal](https://github.com/KennyG1990/society-sim/issues/78)
from the simulation have separate requirements. Ending a shift leaves the actor's history intact.

For a separate interruption check run
`python -B ../vs-villagers/tests/in_game_withdrawal.py day56-63early short interrupt`.
This ends the first agreement after the worker begins milling but before the
recipe consumes grain. Expect both grains in that quern and one flour in the other.

### Isolate the effect of directions

The staggered trial allows a scouting trip before work. To remove that opportunity,
run `python -B ../vs-villagers/tests/in_game_directions.py day56-control` from vs-live
under the same locks in a fresh session. The harness changes only a scratch copy.
Both millers start immediately with the same hours. Each has a separate bed and
quern. Only the first receives directions to the bed. Check the first visit, actual
occupant, energy and completed windows against the saved simulation in
`comparison-final.json`. An occupied bed alone cannot prove completed sleep.

## Who can ask for help

`tests/day_capabilities.py` checks Society Sim's [help decisions](https://github.com/KennyG1990/society-sim/blob/409be6bf42ed6c7a43456760b21783f9f76f28bd/docs/help-seeking.md)
with simulated host replies. Delivery to a nearby idle peer leaves the need unmet until the
host confirms relief. A busy, distant or unauthorized peer receives nothing. The actual game
still uses [owner notices](resident-notices.md) for observed blockages. The player has no
autonomous simulation schedule. [External listeners](https://github.com/KennyG1990/society-sim/issues/74)
are an open request. Do not enroll a second actor to impersonate the player.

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
