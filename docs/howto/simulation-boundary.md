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

## What is still duplicated

- [Actions.cs](../../Villagers/Actions.cs) starts a new decision context per execution with
  fresh levels. The dialogue memory slot is separate. Sharing an actor ID does not create
  one continuous day.
- [Delivery.cs](../../Villagers/Delivery.cs) supplies a fixed sequence and a rest alternative.
  The simulation selects from those offers. [ResidentActions.cs](../../Villagers/ResidentActions.cs)
  and [Resident.cs](../../Villagers/Resident.cs) also update energy. Outside the isolated
  fixture an older local shift can run. Do not extend these paths to another trade.
- [Agreements.cs](../../Villagers/Agreements.cs) assigns incentives and filters counteroffers.
  Keep the game's permission checks. Move social evaluation to the simulation.
- The engine [already schedules actors](https://github.com/KennyG1990/society-sim/blob/83e6f12e8c97c0f393980e212c6877f3f41cab54/docs/autonomy.md).
  [Commitments and progress](https://github.com/KennyG1990/society-sim/issues/48) are newer
  than this mod's pin. [Route learning](https://github.com/KennyG1990/society-sim/issues/47)
  and [procedure planning](https://github.com/KennyG1990/society-sim/issues/49) belong upstream.
  Check the published engine contract before using them. Never implement a local substitute.

## Check the boundary

After the README setup, run `python -B tests/host_autonomy.py`. In temporary engine saves,
the same observed sites and grants permit both work and rest. Only the initial energy differs.
The simulation chooses the trip and activity, applies need changes and handles a refused action
and repeated receipts across reconnects. This diagnostic supplies synthetic physical results.
A game trial must independently measure actual effects before returning those receipts.
