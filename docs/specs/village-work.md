# A shift at the mill

[Village goal #162](https://github.com/KennyG1990/vs-live/issues/162) · [First scenario #163](https://github.com/KennyG1990/vs-live/issues/163)

The sample under `samples/Villagers` is a development mod for a disposable Creative world.
It uses original characters and the game's cloth textures. Each resident stores a personal ID,
story, formative event, opinion, skills, interests and work state on the entity. The server
chooses a preferred task from interests and a past event. Proficiency affects work time.
Nell is better at milling but prefers a garden. Orin remembers being fed by a miller.

## Try a shift

1. Open the sample alongside another mod in a disposable `vs-live-` world. Face level ground,
   release the mouse and open **Output → Outliner**. Select `villagersample:resident-orin`
   and press **Spawn ahead**. This places Orin three blocks in front of the player. Turn
   toward a different clear spot and repeat for `villagersample:resident-nell`. Select each
   resident and scroll to their story. For exact test coordinates use `vs_spawn_entity`.
2. Place an unpowered quern one horizontal block beside Orin, at foot level. Stand within five
   blocks. As the local operator, use `/village assign`. An empty quern leaves him waiting.
3. Put one spelt grain in the hotbar. Use `/village load`, then `/village pause` before the shift
   finishes. Inspect the quern with `vs_get_block`. Save, stop and play again.
4. Check for the same grain and no flour. Use `/village resume`. After about seven seconds,
   `/village stock` and both inventories should show one flour and no grain.
   Reopen and check the result again. The job must stay complete.

For a longer trip, stand within twelve blocks of Orin and look at an available quern
within five blocks of you. Use `/village send` instead of `/village assign`. The game
pathfinder looks for a standing place beside it. Watch the activity and coordinates
in **Output → Outliner**. If every route is blocked, clear a path and send him again.
Pausing stops the walk. Resuming plans a fresh route from the current position.

The sample reads the input's game grinding recipe and transfers stacks in the actual quern.
It supplies its own work timer. It does not drive the quern animation, arbitrate mechanical
power, grow plants, or recruit residents autonomously.
With several willing millers nearby, add the numeric Outliner ID to every shift command,
for example `/village assign 5` and `/village load 5`. A loaded resident reserves the quern
for one order, even during a break. Use separate querns for two simultaneous shifts.
Life events and opinions are authored. The completed work updates energy and memory.

## Try a tired arrival

In the sample copy, edit `assets/villagersample/config/arrivals.json`. Use an integer
from 0 to 100 for each resident. Set `orin` to 22, then Compile. Check the values with
`/villageenergy` on the server and `.villageenergy` on the client. Spawn a new Orin.
Changes affect future arrivals. Existing residents keep their own energy.

Work costs eight energy over a shift. At 20 or below, Orin rests at the mill until he
reaches 60, then continues. A manual pause freezes both work and recovery. The sample
simulates this while the resident is loaded. It does not advance time offline.

The live compiler accepts additions and edits to JSON under the current mod's own
`assets/<modid>/config/`. Consumers that read the asset again see the change.
Settings cached at startup still need a mod-specific refresh. Deletion is unsupported.

## Regression

With the game lock and a new directory below `run/village162`, run
`python -B scripts/harness/village162/creatures.py <directory> start`, then repeat with `test`.
Use the same directory with `shift.py` in order with `setup`, `return`, `finish`, then `verify`.
The first script intentionally rejects a duplicate definition and a change to an existing type.
Keep the camera on the quern when returning. This catches [#165](https://github.com/KennyG1990/vs-live/issues/165).
The final world stays open for MCP smoke and normal save and stop.

For [the route test](https://github.com/KennyG1990/vs-live/issues/175), use a separate
fresh directory under `run/travel`. Run `python -B scripts/harness/village162/travel.py <directory> start`
and then repeat with `return`. This builds test walls, checks a blocked trip and pauses
a second trip before saving. No test command moves the resident after spawning.

For [Outliner placement](https://github.com/KennyG1990/vs-live/issues/181), use
`python -B scripts/harness/inspect173/place.py run/place/<new-folder> start` and repeat
with `test` and `reopen`. Check the captured panel and the selected resident in the game.

For [rest](https://github.com/KennyG1990/vs-live/issues/183) and
[settings](https://github.com/KennyG1990/vs-live/issues/188), use a new folder under
`run/rest`. Run the scripts in `scripts/harness/village162` with that folder as the first
argument. Run `rest.py` with `start`, `settings.py` with `edit`, `rest.py` with `interrupt`
then `return`, and finally `settings.py` with `check`.
