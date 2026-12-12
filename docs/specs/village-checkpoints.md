# Village checkpoints

[Scratch save isolation #193](https://github.com/KennyG1990/vs-live/issues/193) ·
[Paired rewind #194](https://github.com/KennyG1990/vs-live/issues/194)

The experiment pairs two real game saves with Society Sim's identity and memory modules.
It uses two stable points in a single order. Orin is paused beside a quern containing
one grain, then he has finished and the quern contains one flour. Only the latter state
has a completed-order observation. Nell receives no observation from the miller.

## Test

Use the game lock, the local editor build, Python 3.12 and PowerShell 7 on .NET 10.
Set `SOCIETY_SIM_SOURCE` to a clean local checkout of the [pinned hosting sources](https://github.com/KennyG1990/society-sim/tree/33254e1447ef989d6601353bbbc2b104fbea06fa/src/SocietySim/Hosting).
Use a new directory for every run. From the repository root run the following commands.

```powershell
python -B scripts/harness/paired/world.py run/paired/first start
python -B scripts/harness/paired/world.py run/paired/first isolation
python -B scripts/harness/paired/checkpoints.py run/paired/first
```

The test supplies a generated world name in `VSLIVE_TEST_WORLD`. Its database lives under
`run/editor/test-saves/<world>`. A different target must fail before launch. The ordinary
editor's Apply on save setting is inherited. Changing it in this test lasts only for the
current editor process, including Stop and Play. Run `overlap.py <fresh-folder> isolation`
after `world.py <fresh-folder> start` to test that boundary and failed imports together.
Use a separate fixture for the rewind experiment. The ordinary
game paths for the installation and login stay in place. The rewound world remains open
for the MCP smoke check and normal Save and Stop.

## What the test checks

* The adapter binds each resident by saved `village:identity`. An Outliner ID is a
  convenient command argument in a running world. It can be reused in a different world.
* After stopping the game, the harness pairs the closed database with a durable
  Society Sim checkpoint. It writes the manifest last. It checks all file digests and
  the simulation payload hash, then compares the reopened game with the recorded state.
* A crossed simulation generation and an incomplete manifest must fail before launch.
  Rewind retains the later database and restores an independent copy of the earlier one.

## Limits

This is an external harness. It reads confirmed work at a paused or completed boundary.
It cannot reconstruct missed orders from the single latest memory or synchronize a live
autosave. The demonstration uses the order number as its event sequence. A continuous
adapter needs a durable record of confirmed actions, a world clock, and a common save
boundary. The game owns physical inventory. No model or simulated economy is enabled.
