# Two loaves with a measured water reserve

[Bakery trial #125](https://github.com/KennyG1990/vs-villagers/issues/125) uses Otto, a bed,
an accessible clay oven and two separate closed chests. An order makes one spelt loaf.
The second order must name the previous ticket. It keeps the original agreement and fatigue.

| Supply slot | Contents |
| --- | --- |
| 1 | One spelt flour per loaf |
| 2 | One wooden working bucket |
| 3 | Four firewood per loaf |
| 4 | A firestarter with more than one use left at the start of each bake |
| 5 | Optional single wooden reserve bucket holding at least one litre of fresh water |

If slot 2 holds enough water, baking proceeds normally. When it is empty, the mod
reports the refill requirement and supply location to Society Sim. The game executes
the refill only on a matching decision at the chest. It checks the agreement, bucket
identities, contents and other supplies again. It measures one litre using the game's
liquid operations before changing the two slots. The dough recipe then consumes
that litre. A partly filled working bucket below one litre is refused.

This tests stored water. Finding a well and replenishing the village reserve remain separate.

## Repeat in a disposable Oak

Hold the Villagers build and vs-live game locks. Use a fresh offline engine home from
the README in `vs-villagers/run/baker125x`, with semantic services disabled. Keep the same
environment for all steps. From vs-live, with the isolated Oak layout available, run

```powershell
python -B scripts/harness/paired/condition.py run/paired/loose446-bakerx start
python -B ../vs-villagers/tests/in_game_baker_repeat.py loose446-bakerx install setup first
python -B ../vs-villagers/tests/in_game_baker_repeat.py loose446-bakerx check1 second
python -B ../vs-villagers/tests/in_game_baker_repeat.py loose446-bakerx reopen
```

Use a new suffix on both paths for each run. The fixture adjusts Otto's starting
energy through Compile before spawning him and controls calendar speed for observation.
It checks missing and wrong supplies before work starts. No supplies are added between
orders. Inspect both inventories, the occupied bed, work memories and paired receipts
before and after the explicit save. Keep the matching save and simulation together.

For the separate failure check, run the same test script with `stale` after `reopen`.
It delays a third order and swaps the reserve for an identical copy before work begins.
Expect a stopped order, no third delivery and no change to the water balance.
Keep that world separate from the successful two-loaf checkpoint.
