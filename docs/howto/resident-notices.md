# What the resident can report

In the [isolated village](village-agreement.md), the current owner receives a chat
message when a resident finds a problem with their assigned bed or flour delivery.
Coordinates use the game's displayed X, Y and Z. The server sends each message to the
owner alone. The text describes observed game conditions. No model call is involved.

Bed selection, offer review, supply and store selection, quern selection and delivery
status use the same coordinates as these messages. The server still checks the original
block and dimension. Selecting another chest while recovering a delivery leaves the
flour with the worker. Select the chest named in the alert and use the original order ID.
Diagnostic logs and the test room survey use absolute world positions.

* **Housing.** An absent bed head or a block above it triggers a request. Restore the
  bed and leave headroom and a clear standing space beside its head. The resident checks
  local access again before reporting the repair. This does not test the entire route
  or put the resident to sleep. A housing-only agreement permits this report.
* **Work.** If the destination fills while the miller is carrying flour, the miller
  reports the chest location after Society Sim confirms refusal. Free a slot, close
  the chest and [retry the delivery](flour-delivery.md#refusal-and-recovery).
  After reopening, select the original store and use the recovery command with the
  existing order ID. The miller acknowledges delivery only after the transfer and
  its completion receipt. Making room alone doesn't move the goods.

Only loaded residents with active agreements can report. A private marker on the
resident suppresses repeats across a save. There is no backlog for an offline owner.
Personal wants, other trades and a general village inbox remain outside this test.

## Reproduce

Use the [offline setup](../../README.md#development-setup), a built sibling vs-live
with the paired plot guard, its local navigation archive and the game lock. From vs-live
with no game or editor running, choose an unused suffix and run

```powershell
python -B ../vs-villagers/tests/in_game_notices.py notices55-new start block reopen repair
```

The test compares the selected bed with the reviewed offer and checks freight
coordinates during two trips to different stores. It deliberately saves and
reopens once while blocked and again after repair. Check the chat captures, screenshots,
carrier and both sides of each chest in `run/paired/notices55-new`. Save and stop only
the test session through the editor after inspection.
