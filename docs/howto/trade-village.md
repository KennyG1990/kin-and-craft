# Populated village trial

Use the README's offline setup, the editor game lock and the local navigation
archive. Start with no game or editor running. From the sibling vs-live checkout
use a fresh folder name for each independent trial.

```powershell
foreach ($step in 'start','populate','mill','equip','audit','repeat') {
    python -B ../vs-villagers/tests/in_game_trades.py trades36-example $step
    if ($LASTEXITCODE) { throw $step }
}
$trial = 'run/paired/trades36-example'
foreach ($step in 'hire','plant') {
    python -B ../vs-villagers/tests/in_game_garden.py trades36-example $step
    if ($LASTEXITCODE) { throw $step }
}
foreach ($step in 'hire','linen') {
    python -B ../vs-villagers/tests/in_game_spinning.py trades36-example $step
    if ($LASTEXITCODE) { throw $step }
}
foreach ($step in 'hire','order') {
    python -B ../vs-villagers/tests/in_game_carpentry.py trades36-example $step
    if ($LASTEXITCODE) { throw $step }
}
foreach ($step in 'place','challenge','house') {
    python -B ../vs-villagers/tests/in_game_housing.py trades36-example $step
    if ($LASTEXITCODE) { throw $step }
}
Select-String -Path "$env:APPDATA/VintagestoryData/Logs/server-main.log" -Pattern 'Village Society Sim|Village delivery|Village passage' |
    ForEach-Object Line | Set-Content "$trial/receipts.txt" -Encoding utf8
foreach ($step in 'reload','routes') {
    python -B ../vs-villagers/tests/in_game_housing.py trades36-example $step
    if ($LASTEXITCODE) { throw $step }
}
python -B ../vs-villagers/tests/trade_receipts.py $trial --linen --boards
if ($LASTEXITCODE) { throw 'receipts' }
python -B ../vs-villagers/tests/handbook_audit.py $trial
if ($LASTEXITCODE) { throw 'handbook' }
python -B ../vs-villagers/tests/in_game_routes.py trades36-example routes1
if ($LASTEXITCODE) { throw 'route survey' }
python -B ../vs-villagers/tests/trade_report.py $trial routes1
if ($LASTEXITCODE) { throw 'report' }
```

The retained evidence is in `run/paired/trades36-example`. Keep the editor open
for inspection, then save through the editor and close only this test session.

* Compare the server and client in `before36-entities.json`. The 30 professions
  are authored backgrounds. A resident needs a separate agreement before work.
* Check `unassisted36.json` and the initial and outcome inventories. The player
  selects the supply, destination and quern before issuing a single order.
  Society Sim decides the steps. The host reads the game's grinding recipe and
  performs the conversion in the real quern slots using its own work timer.
* `stock36-before.json` identifies the six original areas and installed recipe
  files. `trade-scope36.json` maps related chapters and extra station placements.
  Some operations have no dedicated chapter. An installed item, a chapter link
  or a profession label cannot establish a completed job.
* In the nursery, select a closed chest with oak seeds in its first slot using
  `/villagepact supply`. Look at the lit soil two blocks west of the chest and use
  `/villagepact plant <resident ID>` after a confirmed garden agreement. The
  gardener must be able to stand between the two. Check the saved seed after
  reopening. Tree growth and later survival need a longer observation.
* Elsa needs a confirmed `weave` agreement. Select her closed chest using
  `/villagepact supply` then issue `/villagepact linen <resident ID>`. Start
  with exactly 16 flax fibers in slot one and empty slots two and three.
  The server matches each two-by-two recipe on copied inputs, verifies
  consumption and applies the matching change to the chest. This uses the
  owner's crafting context for the two plain recipes with no trait requirement.
  The game needs no loom or tool for them. The adapter offers the action
  allowed by the current stock to Society Sim. The resident does not select
  a production goal independently. Inspect `weaver-observed.json` for
  the four intermediate twine batches and resulting linen. A missing receipt
  or partial batch needs inspection before another order.
* Use a `carpentry` agreement for Nico. The chest has a copper saw in
  slot one and a single vertical oak log in slot four. Slot five must be
  empty. Select the chest with `/villagepact supply` then request
  `/villagepact boards <resident ID>`. The plain grid recipe works on copies
  using the owner's crafting context. It must produce 12 boards and a saw
  with one less durability. The adapter transfers that result into the chest.
  Check the server-side [tool condition](https://github.com/KennyG1990/vs-live/issues/315)
  before and after work and after reload. No change to the hammer is expected.
* Housing adds two halls north of the four original beds. Each of the other
  26 residents gets a separate housing offer. Check `occupied-grants.json`
  against `restored-grants.json` for the identity, agreement, assigned bed,
  ticket and decision. These are temporary eight-hour terms. Run the test
  steps together to keep the agreements active. Do not replay a partially
  confirmed batch. Check the actual roster first. No work order follows from
  lodging alone. The bed route survey does not make anyone go to sleep.

The trial uses a local geometry import. It omits live terrain, crops and animals.
The extra equipment is installed after the first mill order. The repeat order
checks travel from storage to supply and back through the equipped mill.

The last step requires the [editor path probe](https://github.com/KennyG1990/vs-live/issues/313).
It asks the native pathfinder about every worker's current position, their
equipment and the shared store. Each side of a station records outbound and
return node counts. Zero means already there, minus one means no path found.
Check `routes1.json` for missing round trips. This checks geometry only. It
cannot demonstrate walking, opening a door, correct tool use or rights to work.
