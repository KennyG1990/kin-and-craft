# Notes for modules and recipes

The JSON files of the module library are written from these notes. Change the notes, not the JSON.

```
bash tests/modules/make/run.sh                     # write the JSON, build the check, run all of it (about four minutes)
bash tests/modules/make/run.sh --do level,used     # only some parts of the check, see the top of Program.cs
bash tests/modules/make/show.sh "over the brook"   # check and draw the recipes with this text in their name
```

`PICS` is the folder for pictures (default `tests/modules/run`, which git ignores), `DETAILS=60` prints more lines, and `FRESH=1`
skips the build. `sheet.py` puts several pictures side by side, and `village.py` (one folder up) draws a whole village. Python needs Pillow and numpy.
The nine pieces that go around a house (`edgings/veranda.json` and others) have no note. They are edited by hand.

The walls around villages have notes of their own, see [walls/README.md](walls/README.md).

## notes/<category>.txt

```
@@bedroom/twin-bedroom|Twin bedroom|all|any      category/name, title, styles, storey
good Two beds and a chest.                       what it is good for
roof gable north 7                               shape, ridge, width, of=turf; two roofs with ; between them
ports 1=door west; 2=door south
map                                              level 0, one row per line, ends at an empty line
...
y1 o@2,0 J@1,3-4                                 single signs on level 1: a window at x 2 z 0, lamps at x 1 z 3 and 4
```

- Other lines: `high 4` (levels, default 3), `level 2` (which map is level with the ground outside), `edge stone`, `sides open` or
  `yard`, `room cellar`, `trades cook`, `empty 9`, `underfoot stone` (or `earth`, `wood`), `over 1`, `carries`, `connects hallway`,
  `inner walls` (walls and doors inside the plan go up to the ceiling).
- `°` in a map is a cell outside of the building, for a row that only sails or shafts reach.
- `map1` to `map9`, `mapfloor`, `mapabove` and `mapground` draw further layers. Levels without a map get the walls of the plan.
- `spans` in a bridge: see [the guide](../../../docs/howto/modules.md). In the categories `bridge` and `way` nothing rises by itself: draw every level.
- `keeps sheep goat` names the animals of a pen, and `covered` says that the module draws its own roof. `y1-3` puts signs on levels 1 to 3.
- `cap` draws a roof from one line: `cap hip 2-8,1-5 3` for x 2 to 8 and z 1 to 5 from level 3 on, `cap gable east 0-12,0-3 3 #` with `#` in its ends,
  `cap steep north …` of straw, `cap glass north …` of panes in steps, `cap pane …` that rises to the north, and `cap dome 0-10,0-10 2 g`. The signs of the roof have to be known in the file.
- `cap skirt 0-8,0-8 3 2` draws only the lowest two rows of a hip from level 3 on, around a wall that goes on. What is drawn by hand where a cap lies, stays: a chimney, a window in a gable.
- `map4-7` draws the same map on levels 4 to 7. High towers get short that way.
- The groups of [#569](https://github.com/KennyG1990/kin-and-craft/issues/569) (`DRAWN` in `modules.py`) are drawn level by level when they say `sides yard` or `covered`. Otherwise their walls rise by themselves.
- In `pen`, `field`, and the yards of `barn` and `glasshouse` nothing rises by itself either.
- A file can begin with signs of its own, one per line, before the first `@@`: `sign λ logs north`. They hold for this file only, because another file may use the same sign for something else.
- Signs are in `shared.json`, and those with a front in `SIGNS` in `modules.py`, such as `c` for a chest that looks east.

## recipes/<group>.txt

`workshop-rock.txt` belongs to the group `workshop` too: what comes after the first `-` is only for sorting.
They become `villagermodules/patterns.json`, the [pattern book](../../../docs/howto/modules.md#the-pattern-book) that the game reads. A new group needs a purpose in `Purposes.cs`.

```
Cottage for three
  a=cottage, b=twin-bedroom 2 to a.2            port 2 of b joins port 2 of a, and ~ mirrors a module
  out a.1                                       ports that lead outside
  around veranda a south                        balconies and verandas
  for people=3 trade=cook private=yes style=timber-stone land=steep-slope foot=posts hand=yes
```

`hand=yes` promises that people who own nothing but logs, grass, earth and loose stones can build it. `--do poor` holds it to that.
