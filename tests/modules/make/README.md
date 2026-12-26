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
- `map1` to `map9`, `mapfloor`, `mapabove` and `mapground` draw further layers. Levels without a map get the walls of the plan.
- Signs are in `shared.json`, and those with a front in `SIGNS` in `modules.py`, such as `c` for a chest that looks east.

## recipes/<group>.txt

```
Cottage for three
  a=cottage, b=twin-bedroom 2 to a.2            port 2 of b joins port 2 of a, and ~ mirrors a module
  out a.1                                       ports that lead outside
  around veranda a south                        balconies and verandas
  for people=3 trade=cook private=yes style=timber-stone land=steep-slope foot=posts
```
