# Building modules

The library of [#200](https://github.com/KennyG1990/vs-villagers/issues/200). A module is one room, yard, stair or piece of wall.
A recipe joins modules at matching doorways, and the check says whether people can live and work in the result.
Villagers choose from it when they [think of a house](houses.md). They take only modules whose parts a builder knows.

| Where | What |
|---|---|
| `Villagers/assets/villagersample/config/villagermodules/modules/<category>/<name>.json` | one module |
| `.../villagermodules/edgings/<name>.json` | what goes along the outside of a house: balconies, verandas, terraces |
| `.../villagermodules/styles/<style>.json` | which blocks a village builds with |
| `.../villagermodules/shared.json` | signs that every map may use, and what each part (role) does |
| `Villagers/Modules/` | game code: reader, assembler, ground (`Land.cs`), balconies (`Edging.cs`), looks (`Look.cs`), walking (`OnFoot.cs`) |
| `tests/modules/` | check, pictures, villages, and `recipes.json` with the named buildings |
| `tests/modules/make/` | the short notes that all modules and recipes are written from, see its README |

What we learned from real buildings is in [docs/architecture](../architecture), one short file for each tradition, with the modules that came from it.

## A module

Look at [bakery.json](../../Villagers/assets/villagersample/config/villagermodules/modules/workshop/bakery.json) first.

- `levels`: one map per level from the ground up, rows north to south, x to the east. A room has three levels, one level makes an
  attic, seven make a hall with a mezzanine. `floor` is the layer under the feet where it is not plain ground.
- The outermost cells are its walls. Joined modules share one wall, so the free floor is two smaller than the map.
- `.` is free, a space is outside the module, `"` is the other half of a bed or door, and a digit is a port. Other signs are in
  `shared.json`, or in the module's own `signs`, such as `"c": "chest east"`. The side is where the front looks.
- `holds` counts beds, chests and work stations. The reader compares it with the map.
- `storey`: `ground`, `upper`, `any`, `under` (a cellar) or `rock` (cut out of a mountain). `sides`: `open` for a shed, `yard` for something without a roof. Default is a closed room.
- `room`: `cellar` or `greenhouse` turns on the rules below. `empty` gives the free floor of a room to furnish, and `trades` names the
  trades that fit in.

### Floors

As soon as builders know floors, the assembler digs out the ground under every free cell and under the doors, and lays boards (`woodfloor`) there. In every cell next to a
firepit, oven, forge, bloomery or pit kiln it lays stone (`stonefloor`). `"underfoot": "stone"` makes the whole floor of stone, and `"earth"` leaves the ground as
it is, which is right for stables, greenhouses, gardens and rooms cut into rock. Yards and rock have earth without a word, and
cellars have stone. Nothing goes under walls, posts, stairs, chimneys and fences, because a builder lays floors last and does not get under those.
On an upper floor the module draws the floor itself, with cobble (`O`) around a fire.
A fire that somebody puts into an empty room later gets its stones from `Assembler.Hearths`.

### Ports

`"2": "door west"` says that the cell marked 2 on the west side can open. Ports join when their kinds are the same, their sides are
opposite and their heights equal. The assembler turns and mirrors a module to make that so.

| Kind | Size | Meaning |
|---|---|---|
| `door`, `wide`, `arch` | 1x2, 2x2, 3x3 | between rooms, or to the outside. An arch never has a door |
| `portal` | 2x3 | the great openings of a mountain hall. Never has a door |
| `stairs up north`, `stairs down south` | 4 long | the stairs climb to the north. They come from the port, not from the map |
| `gate`, `walk`, `palisade`, `path` | | garden gate, wall walk, wooden wall, path |

An unused port becomes wall, or fence for a gate. `must` is for a port that has to be used. `shut` puts a door even between two rooms.
Put ports on the front and back in the middle of the gable. Otherwise the roofs do not meet in one line.

### Heights

A doorway has a height, which is the level where the port is drawn. Two modules join only where their doorways are at the same height, and the
steps from one height to another are always inside a module. That is the whole rule. It covers a hall two steps down, a dais, a house on half
storeys and a stair tower.

- `level` says which map is level with the ground outside. A smithy two steps down has `"level": 2`, its fire on map 0, and its door on map 2.
- People step up or down one block without stairs. An edge over a drop of more than one block needs a railing.
- Full storeys are four apart: three levels and the floor between them. `over` lets an upper room stand out over the one below, on beams.
- A stair needs two free levels over each step and one more over its first. A lamp counts.
- Stairs between storeys, `stairs up north`, need a module with the other half exactly above. Stairs inside one module, such as a spiral, have
  ordinary doorways at each height, and at least two heights must lead to a room.
- Ladders (`╥`, with a hatch `□` on top) are for stores only. Villagers do not climb them yet.
- A door to the outside has to be within three blocks of the ground.

### Ways between rooms

`"connects": "hallway"` is the mark for "this only leads from one room to others". A planner uses such a module between rooms, and never
counts it as a room for living, sleeping or work. The other words are `lobby`, `landing`, `stairs`, `entrance`, `porch`, `gateway` and `walk` (roofed,
with open sides). Every module in the category `hall` has the mark. The rules for it:

- It has at least two doorways, and a building uses at least two of them. Nobody builds a hallway to one room.
- It has a window, a lamp or an open side.
- It has no bed, fire or work station. A bench, a chest, coats and firewood are fine.

A hallway is five wide with its walls, which leaves three to walk in. Its side doors have to lead to rooms with roofs of the same width or less, or
with their gable to the hallway. Wide rooms go to its ends. `"private": true` in a recipe refuses a building where people walk through a
bedroom to reach another room.

### Roofs

`"roof": {"shape": "gable", "ridge": "north", "width": 7}`. Shapes are `gable`, `lean-to` (its `ridge` is the side it rises to), `hip` and
`flat`. The width includes the walls. A module with a storey above has none.

- Roofs of equal width and height with one ridge line become one roof.
- A narrower roof may run into the side of a wider one of the same height. A wider one may not.
- Two roofs that come down to the same wall would leave a gutter, so they are refused.
- Where a corner of the plan is cut off, the roof is cut off too. That is how a round room gets its roof, with the shape `hip`.
- A style may cover everything with flat roofs (`flatroof`) and a low wall around them. Rooms under a slope, such as attics, do not suit it.
- A lean-to climbs one block for each block of width. Behind it the wall has to be two higher than the lean-to is wide.

### Large gates

A gate two wide and three high also needs the row behind it, because the game's gate is two blocks deep. The reader, the assembler and the
check all keep that row free.

## Around a house

`"around": ["veranda a south", "gallery b.2 all"]` in a recipe puts one of the pieces in `edgings/` along the walls of a storey: from port 2 of
module b, all the way around. `all`, one or more sides, or a number of cells say how far. `roof-terrace b.1 over c` lies on the roof of c. Corners,
posts or brackets, railing and roof follow the shape of the house. A balcony without a door that leads to it is refused.

## Uneven ground

A recipe says where it belongs: `"land": "steep slope"` (or `gentle slope`, `gully`, `cliff`) and `"foot": "posts"`. Without posts, walls go down to the
ground in stone, at most five blocks. Posts reach nine and may stand in water. `Places.cs` tries places on the land and takes the one with
the least digging and filling. From each outside door, steps go down or up to the ground.

A module can say what it needs under and around itself: `ground` is a map one cell larger on every side.

| Sign | Needs | Sign | Needs |
|---|---|---|---|
| `r` | rock | `a` | open air |
| `e` | earth or rock | `d` | a drop of at least three below the floor |
| `h` | earth up to the roof | `w` | water somewhere below |
| | | `s` | water within reach |

In a `rock` module, `█` stays living rock where there is rock and becomes a stone wall where there is none. `¤` in `above` is a shaft for light,
up to 14 blocks high. A chimney goes up through the mountain, up to 16.

What the game does with the ground, from its own files (1.22.7):

- Gravel and sand fall as soon as nothing is under them. Soil, clay and peat do not.
- Rock falls only when all its neighbours are gone, or when the world setting `caveIns` is on. It is off by default and on in the
  wilderness survival preset. Four solid blocks on top of each other carry the rock around them: 2 blocks far for soft stone such as limestone,
  4 for slate and 6 for granite. The check asks for a support within 3.
- Drifters appear at light 7 or less. Light loses 1 per block: an oil lamp gives 11, a torch holder 14.

## A style

It gives blocks for roles, the best first. Later ones are for villages without the first. `{rock}`, `{wood}`, `{side}` and `{axis}` are filled in.
`wall.corner`, `wall.base`, `wall.band`, `wall.beam`, `wall.gable` and `wall.cellar` are special places of the same role.

| Key | Meaning |
|---|---|
| `good`, `needs` | for the player and the planner: what kind of place it suits, and what a village needs a lot of |
| `any` | words that the blocks use, such as `{"wood": "oak"}` |
| `vary` | other values for these words. Every house picks its own |
| `village` | the words that all houses of a village share, so that it looks like one place |
| `fronts` | ways to build the walls: boards over stone, dark posts with daub, and so on. Each changes some of the blocks |
| `ends` | how a gable may end: `gable`, `half-hip`, `hip` |
| `overhang`, `roofs`, `tops` | how far a roof stands out, whether roofs are flat, and what is around a flat roof |

There are eight. A village in a forest takes `log-shingle`, one on bare rock `dressed-stone`, one without wood `mudbrick-flat`.

## The same rooms, another house

`Look.Of(style, village, number)` gives a house its look: wood, stone and colour, the front, the ends of the roof, the direction of the ridge, up to
two cross gables, the height of the chimney, and the size of the windows. The same numbers always give the same house. Without a look a building is as its modules
are drawn. A look never changes a room, and every building with a look has to pass the same check.

`Variety.cs` thinks up whole villages of 30 buildings from their number: homes for one to six people, workshops, stores, farms and public
houses. It then looks for twins. Two buildings are twins when they have the same outer shape, or the same rooms in the same places, after any
turning and mirroring. Blocks, windows and the edges of roofs do not count. Whoever plans a house looks around first: a twin is thought up again,
and a main room that two homes have already is not chosen a third time.

Homes on more than one level are behind a switch (`--storeys`), because builders make only one level today. With it, more than a third of the homes have them.

```
dotnet run -c Release --project tests/modules -- --do variety --villages 40 --storeys
dotnet run -c Release --project tests/modules -- --do variety --villages 8 --village 6:houses.json
python tests/modules/village.py houses.json from-the-side.png from-above.png
```

## Add a module

1. Copy the note of a similar module in `tests/modules/make/notes/` and change it. `make/run.sh` writes the JSON.
2. Add a building with it to `tests/modules/make/recipes/`. In `"b=pantry~ 2 to a.3"`, port 2 of the mirrored (`~`) pantry joins port 3 of `a`.
   `out` lists the ports that lead outside.
3. Run the check, and then look at the pictures: `bash tests/modules/make/show.sh "part of its name"`.

```
dotnet run -c Release --project tests/modules
dotnet run -c Release --project tests/modules -- --build "a=cottage, b=pantry~ 2 to a.3" --out "a.1" --levels
dotnet run -c Release --project tests/modules -- --build "a=cottage" --out "a.1" --look 3:17 --pictures one.json
dotnet run -c Release --project tests/modules -- --do level --one --only "Hall house|Longhouse"
dotnet run -c Release --project tests/modules -- --do fit --land gully --why
```

The first line is the full check and takes about four minutes. `--do` runs only parts of it, such as `--do level,used`. `--one` takes each recipe in one style only,
and `--only` takes the recipes with these names. `--build` tries one building, and `--levels` prints it as maps.
`--do fit` tries every building for level ground in another place, and `--why` says what stands in the way.
Set `VINTAGE_STORY` if the game is not in its usual folder.

## What the check refuses

It looks only at the finished building: a free cell, bed, chest or station that nobody reaches on foot from outside, a blocked doorway,
stairs without headroom or that lead nowhere, parts in one place or in the air, a roof over nothing, a room with a hole, too few beds, and
a workplace that the mod's own trade rules would refuse. Smoke has to get out: a fire in a closed room needs a chimney beside or above it, or
six blocks of height, or a pipe through a flat roof. A floor under a wall is refused. Rooms below ground need light 8 on every free cell. `Wrong.cs` holds examples that must be refused, each for its own reason.

On uneven ground also: water that runs in, a house in water, gravel over a room, rock that nothing carries, digging into another building or
right below one, a dark cell in the mountain, a hall more than 24 steps deep without a shaft or a second way out, and an edge without a
railing over a drop of more than one block.

Cellars and greenhouses follow the game's room rules, as the wiki pages [Room](https://wiki.vintagestory.at/Room) and
[Greenhouse](https://wiki.vintagestory.at/Greenhouse) and the game's room code give them. In short:

- A room is closed on every side and at most 14 blocks long, wide and high.
- A cellar is at most 7 each way, or 9 one way if it has no more than 150 cells. Stone, earth and clay keep it cool, and wood does not. Here it
  also needs a door towards its stairs.
- More than half of a greenhouse has glass or open sky above it, and no storey.

`Builder.cs` lets the mod's own rehearsal build each house, and says what the builder has to learn for the others.
It works on level ground only: all digging, foundations and steps are still ahead of it. Stairs count as full blocks for walking.
