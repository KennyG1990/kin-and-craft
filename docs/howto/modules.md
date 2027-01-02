# Building modules

The library of [#200](https://github.com/KennyG1990/kin-and-craft/issues/200). A module is one room, yard, stair or piece of wall.
A recipe joins modules at matching doorways, and the check says whether people can live and work in the result.
Villagers choose from it when they [think of a house](houses.md). They take only modules whose parts a builder knows.

| Where | What |
|---|---|
| `Villagers/assets/kinandcraft/config/villagermodules/modules/<category>/<name>.json` | one module |
| `.../villagermodules/edgings/<name>.json` | what goes along the outside of a house: balconies, verandas, terraces |
| `.../villagermodules/styles/<style>.json` | which blocks a village builds with |
| `.../villagermodules/shared.json` | signs that every map may use, and what each part (role) does |
| `.../villagermodules/patterns.json` | the pattern book: finished buildings of several modules, each with a name. Written from `tests/modules/make/recipes/` |
| `Villagers/Modules/` | game code: reader, assembler, ground (`Land.cs`), balconies (`Edging.cs`), looks (`Look.cs`), walking (`OnFoot.cs`) |
| `tests/modules/` | check, pictures and villages |
| `tests/modules/make/` | the short notes that all modules and recipes are written from, see its README |

Whole walls around a village have their own page: [wall kits](wall-kits.md).

What we learned from real buildings is in [docs/architecture](../architecture), one short file for each tradition, with the modules that came from it.

## A module

Look at [bakery.json](../../Villagers/assets/kinandcraft/config/villagermodules/modules/workshop/bakery.json) first.

- `levels`: one map per level from the ground up, rows north to south, x to the east. A room has three levels, one level makes an
  attic, seven make a hall with a mezzanine. `floor` is the layer under the feet where it is not plain ground.
- The outermost cells are its walls. Joined modules share one wall, so the free floor is two smaller than the map.
- `.` is free, a space is outside the module, `"` is the other half of a bed or door, and a digit is a port. Other signs are in
  `shared.json`, or in the module's own `signs`, such as `"c": "chest east"`. The side is where the front looks.
- `holds` counts beds, chests and work stations. The reader compares it with the map.
- `storey`: `ground`, `upper`, `any`, `under` (a cellar) or `rock` (cut out of a mountain). `sides`: `open` for a shed (a wall inside it that reaches the ceiling goes up to the roof by itself, so a shed can hold a closed room), `yard` for something without a roof. Default is a closed room.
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
| `b` | a dry bank to step onto, at most one block higher or lower | `s` | water within reach |
| `B` | a bank that is one or two blocks higher | | |

In a `rock` module, `█` stays living rock where there is rock and becomes a stone wall where there is none. If the module has a `roof`, it gets that
roof wherever the mountain does not cover it. [workshops.md](workshops.md) says how a room fits into a cliff that is not straight. `¤` in `above` is a shaft for light,
up to 14 blocks high. A chimney goes up through the mountain, up to 16.

## Bridges and ways

Everything in the category `bridge` has `spans`: it leads over something, so the ground and the water below it stay as they are. What it draws in its lowest map goes on
down to the bed, at most nine blocks: posts, stone, cobble, earth. Water has to find its way between them. Banks may differ in height, and `ground` says at which end.

The pieces in `way` join with ports of the kind `path`, one block wide, in the layer under the feet. Where two pieces share a row, the paving of the first one stays, low
walls and hedges go on, and flowers make room. A piece keeps the row of its port free, and steps and ramps have two level rows at their foot, so that the
roof of the next piece is not in the way. Steps are drawn from below: `level` is 0 at their foot.

The check has land for them in `Waters.cs`: `ditch`, `brook`, `stream`, `river`, `broad river`, `brook with a higher bank`, `brook with a high bank`, `marsh`, `pond`, `lake`,
`high shore`, `meadow`, `low bank`, `bank` and `high bank`. North is on the other side of the water or up the slope.

What the game does with the ground, from its own files (1.22.7):

- Gravel and sand fall as soon as nothing is under them. Soil, clay and peat do not.
- Rock falls only when all its neighbours are gone, or when the world setting `caveIns` is on. It is off by default and on in the
  wilderness survival preset. Four solid blocks on top of each other carry the rock around them: 2 blocks far for soft stone such as limestone,
  4 for slate and 6 for granite. The check asks for a support within 3.
- Drifters appear at light 7 or less. Light loses 1 per block: an oil lamp gives 11, a torch holder 14.

## Farms

The categories `pen`, `barn`, `field` and `glasshouse` are for animals and the harvest. Nobody thinks up a home from them. `"keeps": ["sheep","goat"]` names the animals that
live in a module, and `"covered": true` says that it draws its roof in its own levels.

What the game does with animals and plants, from its own files (1.22.7):

- Hens, pigs, wolves and hares step up one block, sheep two, goats, deer and elk three. None of them steps onto a fence, a gate, a palisade or a trough, so one fence
  holds a goat. But a rock, hay, a low roof or a wall of whole blocks near it lets the goat out. A wolf that leaps needs two blocks and a door.
- Grown sheep, elk and wolves are more than one block wide. They get through an opening between two fences, but not between two walls.
- A bed is moist when water lies at its own level at most three blocks away, also around a corner. Rain only counts under the open sky, so glass and the edge of a roof keep a bed dry.
- The sun gives 22 and loses one with each block that it goes sideways. Below 19 a crop grows more slowly.
- A greenhouse is a closed room of at most 14 blocks each way, with more places under glass than under a roof.

## Towers, cellars, tunnels, mazes and secret rooms

The categories `spiral`, `tower`, `hearth`, `basement`, `tunnel`, `outpost`, `maze`, `secret` and `antechamber`. They join at doorways like all others, but nobody thinks up a
home from them yet: a planner has to know first when a village wants a tower or a tunnel.

- A stair that winds needs two free blocks above each step and three where the next step is higher. It has `connects` and doorways at two heights at least.
- Below ground the map draws no wall where the earth is the wall (`edge rock`). Every free cell needs light 8, from the lamps of the room itself and beside any
  neighbour, because the next room may have no lamp near the door. In a passage one block wide a lamp hangs on level 2, and not over
  the place before a step.
- A basement joins with `stairs down`, a tunnel with `door`. All of them lie four below the ground, and `tunnel-steps` leads one storey deeper.
- A way out below the open sky, such as `hill-mouth` or `thicket-exit`, is a ground module with `level 4` and the tunnel in its lower maps.
- A maze has a way in and another way out. No bed, no workplace and no food lies in it or behind it.
- A secret room has two ways. Nothing in the game looks like a wall and opens, so what hides a way in is what stands before it. Villagers do not climb ladders, so a room below a
  trapdoor needs a tunnel too. New ones have to be named in `Passages.Secrets`: where everybody is, where the hidden room is, and which cells are its ways.
- `berth east` is a port of 3 x 3 in the railing of a platform in the sky. Unused it is railing. `out a.2` opens it for a bridge that comes later. `sky-keep`, `sky-stave` and
  `sky-spiral` have one.
- From the second floor up a visible piece of wall of one block is never larger than 4 x 3. A band of beams, a corner post or a window breaks it up.

## The pattern book

`patterns.json` holds every recipe as a finished design, and the game reads it from there ([#875](https://github.com/KennyG1990/kin-and-craft/issues/875)). Homes are still thought up room by room. The book is
for what a community wants as a whole: a closed workshop, a granary, a hall.

- `PatternBook.cs` says for a design who works in it, which animals live in it, what stands inside, how large it is, how many blocks have to be dug out, and what nobody there can make. A design is only put
  together when somebody thinks of it.
- `Purposes.cs` has the names that somebody can ask for. Every group of the book has one, so a new group needs a line there. The finer ones, such as `closed workshop for smith` or `stable`, choose by what the modules say.
- `Architect.Patterns(book, purpose)` gives the designs one after the other, what the villager likes best first and what stands there already last. For each that stays in the book it says why.
- A design with something to dig out, or with a part that no builder knows, stays in the book. What stands inside comes out of a chest. Paths, beds of a garden and what grows in them are left to whoever walks or works there.
- `ClosedShop.cs` has the first wish: after two days in its open shelter a trade wants walls. `ClosedShop.On` is the switch for it. **It is off** until somebody has watched a move in the game.

`--do patterns` lists for every purpose how many designs people can build who own nothing but their land, and what the others lack. `--do moves` walks the whole way of a trade into a closed workshop, as far
as that goes without the game. `--do chosen` counts the modules that villagers can come to, with and without the book.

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
| `land` | `true` when a community can make all of it by hand from what the land gives. Their houses are only of such styles, except for the first one, which they bring along |

A village in a forest takes `log-shingle`, one on bare rock `dressed-stone`, one without wood `mudbrick-flat`.

### Styles from the land

| Style | Walls | Roof | It takes a lot of |
|---|---|---|---|
| `log-thatch` | boards | thatch | grass |
| `cob-thatch` | cob | thatch | grass |
| `cob-sod` | cob | sod | earth |
| `laid-logs` | logs that lie along the wall | sod | wood |

A community takes the one that it likes best among those that its land has enough of. `laid-logs` takes over a hundred logs, so it needs a forest.
A new one needs `"land": true`, and people have to know the recipe of each of its blocks (`Handwork.cs`). The part `making` of the check tells
when they do not. A wall block with `{axis}` in its name lies along the wall, also at a corner and in a gable.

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
dotnet run -c Release --project tests/modules -- --do faces --face hollow
dotnet run -c Release --project tests/modules -- --do poor
dotnet run -c Release --project tests/modules -- --do cross,ways,handmade --why
dotnet run -c Release --project tests/modules -- --do herds,fields
dotnet run -c Release --project tests/modules -- --do passages,skies,bare
```

The first line is the full check and takes about four minutes. `--do` runs only parts of it, such as `--do level,used`. `--one` takes each recipe in one style only,
and `--only` takes the recipes with these names. `--build` tries one building, and `--levels` prints it as maps.
`--do fit` tries every building for level ground in another place, and `--why` says what stands in the way.
`--do faces` tries cliffs and slopes that are round, hollow, ragged or slanting. `--do poor` looks whether people who own nothing can build the recipes
that say `hand=yes`.
`--do cross` walks over every bridge, `--do ways` joins every end of a way to every other one, and `--do handmade` counts how many modules of each kind a camp could make by hand.
`--do herds` lets the animals of each pen and stable look for a way out, and `--do fields` looks at every bed, tree, channel and glasshouse.
`--do passages` walks through every maze, tunnel and secret room, `--do skies` climbs the towers with a platform, and `--do bare` looks for bare walls on upper floors.
Set `VINTAGE_STORY` if the game is not in its usual folder.

## What the check refuses

It looks only at the finished building: a free cell, bed, chest or station that nobody reaches on foot from outside, a blocked doorway,
stairs without headroom or that lead nowhere, parts in one place or in the air, a roof over nothing, a room with a hole, too few beds, and
a workplace that the mod's own trade rules would refuse. Smoke has to get out: a fire, a glass furnace or a kiln in a closed room needs a chimney beside or above it, or
six blocks of height, or a pipe through a flat roof. A floor under a wall is refused. Rooms below ground need light 8 on every free cell. `Wrong.cs` holds examples that must be refused, each for its own reason.

On uneven ground also: water that runs in, a house in water, gravel over a room, rock that nothing carries, digging into another building or
right below one, a dark cell in the mountain, a hall more than 24 steps deep without a shaft or a second way out, and an edge without a
railing over a drop of more than one block.

A bridge that nobody crosses on nothing but the bridge, that leads over dry land, that dams the water, or that somebody falls off is refused (`Crossings.cs`). So is a piece
of a way that does not join another one, or whose paving stops (`Meetings.cs`). A gate has to shut the way that leads through it. Both files hold their own broken examples.
A maze without a way through, a tunnel that has fallen in, a secret room that somebody sees from afar or that has only one way, and two flights that should not meet but do are
refused in `Passages.cs`. A platform in the sky that nobody reaches, or with a gap in its railing, is refused in `Skies.cs`.

Cellars and greenhouses follow the game's room rules, as the wiki pages [Room](https://wiki.vintagestory.at/Room) and
[Greenhouse](https://wiki.vintagestory.at/Greenhouse) and the game's room code give them. In short:

- A room is closed on every side and at most 14 blocks long, wide and high.
- A cellar is at most 7 each way, or 9 one way if it has no more than 150 cells. Stone, earth and clay keep it cool, and wood does not. Here it
  also needs a door towards its stairs.
- More than half of a greenhouse has glass or open sky above it, and no storey.

`Builder.cs` lets the mod's own rehearsal build each house, and says what the builder has to learn for the others.
It works on level ground only: all digging, foundations and steps are still ahead of it. Stairs count as full blocks for walking.
