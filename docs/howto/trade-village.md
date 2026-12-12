# Populated village trial

Use the README's offline setup, the editor game lock and the local navigation
archive. Start with no game or editor running. From the sibling vs-live checkout
use a fresh folder name for each independent trial.

```powershell
foreach ($step in 'start','populate','mill','equip','audit') {
    python -B ../vs-villagers/tests/in_game_trades.py trades36-example $step
    if ($LASTEXITCODE) { throw $step }
}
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

The trial uses a local geometry import. It omits live terrain, crops and animals.
The extra equipment is installed after the first mill order. Repeat delivery in
the final layout before claiming that those routes still work.
