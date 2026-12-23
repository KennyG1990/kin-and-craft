# Building modules

The library of [#200](https://github.com/KennyG1990/vs-villagers/issues/200). A module is one room, yard, stair or piece of wall.
A recipe joins modules at matching doorways, and the check says whether people can live and work in the result.
Nothing in the game reads the library yet.

| Where | What |
|---|---|
| `Villagers/assets/villagersample/config/villagermodules/modules/<category>/<name>.json` | one module |
| `.../villagermodules/styles/<style>.json` | which blocks a village builds with |
| `.../villagermodules/shared.json` | signs that every map may use, and what each part (role) does |
| `tests/modules/` | assembler, check, pictures, and `recipes.json` with the named buildings |

## A module

Look at [bakery.json](../../Villagers/assets/villagersample/config/villagermodules/modules/workshop/bakery.json) first.

- `levels`: one map per level from the ground up, rows north to south, x to the east. A room has three levels, one level makes an
  attic, seven make a hall with a mezzanine. `floor` is the layer under the feet where it is not plain ground.
- The outermost cells are its walls. Joined modules share one wall, so the free floor is two smaller than the map.
- `.` is free, a space is outside the module, `"` is the other half of a bed or door, and a digit is a port. Other signs are in
  `shared.json`, or in the module's own `signs`, such as `"c": "chest east"`. The side is where the front looks.
- `holds` counts beds, chests and work stations. The reader compares it with the map.
- `storey`: `ground`, `upper`, `any` or `under`. `sides`: `open` for a shed, `yard` for something without a roof. Default is a closed room.
- `room`: `cellar` or `greenhouse` turns on the rules below. `empty` gives the free floor of a room to furnish, and `trades` names the
  trades that fit in.

### Ports

`"2": "door west"` says that the cell marked 2 on the west side can open. Ports join when their kinds are the same, their sides are
opposite and their heights equal. The assembler turns and mirrors a module to make that so.

| Kind | Size | Meaning |
|---|---|---|
| `door`, `wide`, `arch` | 1x2, 2x2, 3x3 | between rooms, or to the outside. An arch never has a door |
| `stairs up north`, `stairs down south` | 4 long | the stairs climb to the north. They come from the port, not from the map |
| `gate`, `walk`, `palisade`, `path` | | garden gate, wall walk, wooden wall, path |

An unused port becomes wall, or fence for a gate. `must` is for a port that has to be used. `shut` puts a door even between two rooms.
Put ports on the front and back in the middle of the gable. Otherwise the roofs do not meet in one line.

### Roofs

`"roof": {"shape": "gable", "ridge": "north", "width": 7}`. Shapes are `gable`, `lean-to` (its `ridge` is the side it rises to), `hip` and
`flat`. The width includes the walls. A module with a storey above has none.

- Roofs of equal width and height with one ridge line become one roof.
- A narrower roof may run into the side of a wider one of the same height. A wider one may not.
- Two roofs that come down to the same wall would leave a gutter, so they are refused.
- A lean-to climbs one block for each block of width. Behind it the wall has to be two higher than the lean-to is wide.

## A style

It gives blocks for roles, the best first. Later ones are for villages without the first. `{rock}`, `{wood}` and `{side}` are filled in.
`wall.corner`, `wall.base`, `wall.band`, `wall.gable` and `wall.cellar` are special places of the same role. `overhang` and `roofs` change shapes.

## Add a module

1. Copy a module of the same category and change it. The file name is its `name`, and the folder is its `category`.
2. Add a building with it to `tests/modules/recipes.json`. In `"b=pantry~ 2 to a.3"`, port 2 of the mirrored (`~`) pantry joins port 3 of `a`.
   `out` lists the ports that lead outside.
3. Run the check, and then look at the pictures.

```
dotnet run -c Release --project tests/modules
dotnet run -c Release --project tests/modules -- --build "a=cottage, b=pantry~ 2 to a.3" --out "a.1" --levels
dotnet run -c Release --project tests/modules -- --random 0 --pictures p.json
python tests/modules/draw.py p.json pictures
```

`--random 3000 --seed 7` tries more buildings that nobody designed. `--build` tries one building and `--levels` prints it as maps.
Set `VINTAGE_STORY` if the game is not in its usual folder. `draw.py` needs Pillow and numpy.

## What the check refuses

It looks only at the finished building: a free cell, bed, chest or station that nobody reaches on foot from outside, a blocked doorway,
stairs without headroom or that lead nowhere, parts in one place or in the air, a roof over nothing, a room with a hole, too few beds, and
a workplace that the mod's own trade rules would refuse. `Wrong.cs` holds examples that must be refused, each for its own reason.

Cellars and greenhouses follow the game's room rules, as the wiki pages [Room](https://wiki.vintagestory.at/Room) and
[Greenhouse](https://wiki.vintagestory.at/Greenhouse) and the game's room code give them. In short:

- A room is closed on every side and at most 14 blocks long, wide and high.
- A cellar is at most 7 each way, or 9 one way if it has no more than 150 cells. Stone, earth and clay keep it cool, and wood does not. Here it
  also needs a door towards its stairs.
- More than half of a greenhouse has glass or open sky above it, and no storey.

`Builder.cs` lets the mod's own rehearsal build each house, and says what the builder has to learn for the others.
Stairs count as full blocks for walking, and all ground is level.
