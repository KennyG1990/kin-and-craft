# Kin & Craft

A development mod for **Vintage Story** about residents who have their own lives. Nell prefers
gardening even though she is the better miller. Orin can choose to rest before finishing your
order. Neither owes you a shift just because you found them.

[Project board](https://github.com/users/KennyG1990/projects/66) · [Milestones](https://github.com/KennyG1990/kin-and-craft/issues/1) · [Editor](https://github.com/KennyG1990/vs-live) · [Society Sim](https://github.com/KennyG1990/society-sim) · [Glossary](GLOSSARY.md)

**Private development build.** Tested on Windows with Vintage Story 1.22.7 and 1.22.8, in single-player worlds and
[on a dedicated server](docs/howto/server.md). It runs in every world, and there are
[release candidates](https://github.com/KennyG1990/kin-and-craft/releases) for a server: keep a copy of your save. The internal ID is `kinandcraft`. Up to 0.3.0-rc.6 it was `villagersample`, and worlds of that time are [converted when they open](docs/howto/server.md#from-an-older-version).

In the game, open the handbook (H) and search for **How to start a village**, or press **K → Village → How to start a village**.

## What you can try

| Area | Observed in the test village | Still to prove |
| --- | --- | --- |
| People | All 30 residents kept distinct bed assignments across a save and reopen. In a separate [two-miller trial](docs/howto/simulation-boundary.md#two-millers-on-one-clock), both slept in their assigned beds, woke at different times and returned to work. | Voluntary [requests to the player](https://github.com/KennyG1990/society-sim/issues/74) and independent daily routines for the whole village |
| Conversation | Address a nearby resident by name or through a chat panel | Sustained dialogue across changing world conditions |
| Membership | A resident can refuse or counter an offer. In [two-worker trials](docs/howto/simulation-boundary.md#check-withdrawal-and-expiry), one agreement expired or ended during sleep while the other worker finished their shift. | [New offers during a shared day](https://github.com/KennyG1990/kin-and-craft/issues/68), long-term contracts and management across villages |
| Work | Orin carried grain, milled it and delivered flour. Two millers [shared a workshop door](https://github.com/KennyG1990/kin-and-craft/issues/71). After one lost work access, the other returned and made another flour. | Autonomous planning across trades, changing terrain and recovery at every stage |
| Smith | [Bera in Oak](https://github.com/KennyG1990/kin-and-craft/issues/23) collected supplies, smelted copper, cast an ingot, worked the hot metal on the anvil, fitted a handle and stored a usable hammer. | Sourcing raw inputs, and work in normal worlds |
| Trades | [Populated trial](https://github.com/KennyG1990/kin-and-craft/issues/36) with two flour deliveries, an oak planted from seed, one linen from flax and 12 boards from an oak log with one point of saw wear | Tree survival, complete workshop equipment and [remaining orders](https://github.com/KennyG1990/kin-and-craft/issues/38) |
| Builder | [Thea](docs/howto/houses.md) put up a small stone house with a thatched roof from a plan, went on after the game was closed, and asked for the door that was missing. | Other plans, uneven ground in normal worlds, and houses that the village needs by itself |
| Playing together | [On a dedicated server](docs/howto/server.md) a village belongs to its founder and the helpers they choose. A house was finished while the founder was away, and the server was stopped and killed on the way. Nobody was lost, not even when the world was opened once without the mod. | Players who really join from another computer, and Linux |
| Living here | A world begins with a couple of small [camps](docs/howto/camps.md) that build a house by themselves, gather what lies around and dig a [mine](docs/howto/mines.md). You found a village of your own, and [people come on foot](docs/howto/first-evening.md) who look for a home, or because of a notice on your [hiring board](docs/howto/hiring-board.md). You hire them by [talking to them](docs/howto/talking.md). They stay for good and [choose their own work](docs/howto/own-work.md). Seven of them found work without an order, and stopped when there was enough. They [fetch what they need](docs/howto/shared-goods.md) from each other, and the wood cutter splits firewood for the village. They [run from drifters and wolves](docs/howto/danger.md), go inside before a storm, and finish their work later. Couples have [children](docs/howto/families.md) who grow up and take up a trade. An [animal breeder](docs/howto/animals.md) catches young animals for a pen and feeds them. | Clay, grain and ore that they find themselves, and a village that nobody looks after |

These are development observations from the [editor trials](https://github.com/KennyG1990/vs-live/issues/270).
The [trade plan](docs/specs/village-trades.md) defines what each profession needs to demonstrate.
Imported specs and their original issue numbers refer to the editor project. Follow the current
board decisions and the agreement guide for permissions.

## How a shift works

1. The game checks the agreement and observes usable locations, inventory and needs.
2. [Society Sim](Villagers/MillOrder.cs) chooses rest, travel, work and delivery from the milling
   recipe and reported facilities. Vintage Story finds a walkable path, handles
   [doors](Villagers/Passage.cs) and verifies the physical items at each step. The simulation
   learns journey times within one attempt. See the [remaining limits](docs/howto/simulation-boundary.md).
3. The game reports success or refusal. A missing receipt suspends uncertain work for review.
   The [memory integration](Villagers/Society.cs) separates people and saves.
4. Optional [Player2 dialogue](Villagers/Player2.cs) uses the simulation's compiled context.
   Dialogue cannot grant work rights or modify inventory.

## Development setup

Use PowerShell, Git, the .NET 10 SDK and a separate clean checkout of
[Society Sim v6.1.0-rc.2](https://github.com/KennyG1990/society-sim/tree/0c0fb2c660af14e258fd9d79ee0a873573612b72).
Start at this repository's root. The helper checks the revision and requires a fresh output path.

```powershell
. ./scripts/village-sim.ps1 -Source ../society-sim -Output ./run/local-01
dotnet build ./tests/Transport.csproj
python -B tests/offline.py ./tests/bin/Debug/net10.0 ./run/local-01/engine '<engine of an earlier version>'  # all groups
# Or one group by itself:
dotnet run --no-build --project ./tests/Transport.csproj -- session
dotnet run --no-build --project ./tests/Transport.csproj -- pairing
dotnet run --project ./tests/host/Hooks.csproj
dotnet run --no-build --project ./tests/Transport.csproj -- agreements
dotnet run --no-build --project ./tests/Transport.csproj -- actions
dotnet run --no-build --project ./tests/Transport.csproj -- orders
dotnet run --no-build --project ./tests/Transport.csproj -- simulation
dotnet run --no-build --project ./tests/Transport.csproj -- day
python -B tests/host_autonomy.py
python -B tests/day_capabilities.py
python -B tests/live/check.py
```

These contract checks use a test HTTP handler and disposable simulation data. The memory
test deliberately damages and restores a scratch checkpoint. Never point tests at a live
simulation directory. The full mod compiles inside the game through vs-live.

### In the editor

Use the published stable editor, never a development build. Open it once and leave it open while you
work. Every trial then runs inside it, each in a new disposable world, and ends only what it started.
It runs next to the development editor. A game needs about 3 GB of free memory.

```powershell
$env:VS_EDITOR_HOME = '../../../../apps/VintageStoryEditor-v1.0.0'   # your unpacked release
python -B tests/live/editor.py                         # only checks, starts nothing
python -B tests/live/editor.py open ./run/local-01/engine   # opens the editor for all trials
python -B tests/live/timber.py ./run/local-01/engine   # one arborist, two trees, an older save
python -B tests/live/trades.py ./run/local-01/engine cook   # one order, the villager finds everything alone
python -B tests/live/smith.py ./run/local-01/engine    # two smiths, each with their own workshop
python -B tests/live/village.py ./run/local-01/engine  # seven villagers with six trades, all at work at once
python -B tests/live/country.py ./run/local-01/engine  # the same on natural ground, in a world that the game made
python -B tests/live/share.py ./run/local-01/engine    # four villagers who need firewood, sticks and quartz from each other
python -B tests/live/walk.py ./run/local-01/engine     # one arborist, a long way to work with stairs and a door
python -B tests/live/furnish.py ./run/local-01/engine smith  # an empty room becomes a smithy; also cook, baker and glass
python -B tests/live/people.py ./run/local-01/engine   # traits, bedtimes and the windows of villagers
python -B tests/live/house.py ./run/local-01/engine    # a builder puts up a whole house
python -B tests/live/recovery.py ./run/local-01/engine forest   # orders interrupted by closing the game, or smithy
```

Without an open editor, a trial opens one for itself and closes it again. Reports and screenshots go to
`run/live`, those of earlier trials in its `earlier` folder. The editor accepts test worlds only inside its own `run`
folder, so the worlds stay there. The older `tests/in_game_*.py` trials still use the editor's source
checkout. Move each one to `tests/live` when its trade is next worked on.

To try things by hand, make the file for the `Mods` folder with `python scripts/package.py ./run/local-01/engine`, and
use a world that you can lose. Keep the repository itself outside the game's Mods directory. The
[server guide](docs/howto/server.md) says how to play with others, and [a trade from your own mod](docs/howto/trades-from-mods.md)
how the other mods by the same maker bring goods and a trade that villagers work in.

Villages begin by themselves in every world, and the mod has no chat commands. Press **K** and choose **Village** to found one of
your own. The trials bring a command of their own in `tests/live/Site`, so that they can give an order in one line.
Keep the save and matching simulation data together for recovery tests.

### Optional dialogue

Player2 is off until you choose *In your own words* in a talk and switch it on there. The
**Talk to villager** key defaults to V when available. Switched on, it may send questions, memories and character
details to a cloud service. *Turn off* in the same window stops it. The integration sends a health heartbeat first
and identifies this mod on every request. Semantic retrieval is separately opt-in through
the helper's `-Semantic` switch and may incur charges. Keep credentials out of this repository.

## Where work belongs

- [Mod board](https://github.com/users/KennyG1990/projects/66) tracks residents, village rules,
  trades, regressions and packaging. Start with [AGENTS.md](AGENTS.md) and [workflow v4](WORKFLOW.md).
- [Editor board](https://github.com/users/KennyG1990/projects/13) tracks live editing, diagnostics
  and harness capabilities. Reproduce editor failures there and rerun the mod scenario after the fix.
- [Society Sim issues](https://github.com/KennyG1990/society-sim/issues) track general simulation
  problems. Give the input, required output and a second example outside this game.

The game, third-party map, account data, simulation databases and generated evidence are excluded.
The mod is under the [MIT license](LICENSE): anybody may use, change and publish the code, as long as the copyright notice stays with it.
The Society Sim engine in a release file is a project of its own, see [NOTICE](NOTICE).
