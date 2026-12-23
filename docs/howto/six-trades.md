# Six trades in one Oak shift

[Shared trial #116](https://github.com/KennyG1990/vs-villagers/issues/116) uses the same
Village mod and the same Society Sim checkpoint for every worker. One order per resident.
The player founds Oak and negotiates six full-day agreements. In the isolated test world,
`/villagepact startat 20:20` sets a release time within the next hour for subsequent specialist
orders. It changes neither an existing job nor the right to work. This is an in-session
dispatch control. An order that is interrupted, also by closing the game, goes on by itself.
See [interrupted orders](interrupted-orders.md).

The potter and glassmaker start earlier because a pit kiln and a bloomery run on calendar
time. When the rest window opens, monitoring can stop without completing the firing step.
Society Sim receives an interruption on the existing order. After sleep, the worker must
inspect the real firing result again. The inventory, tool damage and heat belong to the game.

The trial first leaves a wooden fence within reach of the pit fire. Site selection must
refuse it with no order or loss of supplies. Only the fixture may replace that fence
with granite during setup. Fire spread remains enabled. See [#117](https://github.com/KennyG1990/vs-villagers/issues/117).

The potter also refuses full-day orders when rain can reach the flame. The setup
leaves one hole over the pit until the refusal and unchanged stock are verified.
It then closes the stone roof and checks the native rain map. The potter rechecks
cover before taking supplies and building the kiln. See [#119](https://github.com/KennyG1990/vs-villagers/issues/119).

## Run the checks

From vs-villagers, build the transport tests in the README. Use a fresh offline engine home
and run `dotnet run --no-build --project tests/Transport.csproj -- six`. This uses synthetic
observations, unequal elapsed times and two orders per actor. It exercises the shared clock
and rejects duplicate confirmations. It does not run the game.

For the physical test, hold the build and editor game locks. Use the pinned engine in a
new `vs-villagers/run/smith23-sixNN/engine` directory, set `VILLAGE_SOCIETY_HOME` to its
absolute parent and `VILLAGE_SEMANTIC=0`. From vs-live, with the paired Oak layout archive
and no active editor, replace NN with a new number in each command.

```powershell
python -B ../vs-villagers/tests/in_game_six.py smith23-sixNN start village bind hire order record
python -B ../vs-villagers/tests/in_game_six.py smith23-sixNN check
python -B ../vs-villagers/tests/in_game_six.py smith23-sixNN reopen verify
```

For [the low-energy control](https://github.com/KennyG1990/vs-villagers/issues/121),
use a second fresh run number and insert `tired` between `bind` and `hire` in the first
command. Compile changes only the six starting values in the isolated arrivals file to
32 before spawning. Both sides must apply that file in the same process. The test checks
24 after enrollment, two energy spent per operation and a single gain of 60 during rest
up to the cap of 100. The standard control begins at 90. Compare the `energy` entries
in `verified-shift.json` and check the tired run's `tired-compile.json`.

Inspect the paired run directory, game logs and viewport guards before handoff.
Leave any failed order intact and preserve its save with its own simulation snapshot.
Never replenish inputs, move workers, reissue an order or load a different engine generation
to finish a shift. The sole planned reload comes after delivery. The two-order low-energy
game trial and adverse cases remain separate under #108.
