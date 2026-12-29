# Workshops for every kind of ground

Which workshop belongs where, from [#568](https://github.com/KennyG1990/kin-and-craft/issues/568). How a module is written is in [modules.md](modules.md).
The notes are in `tests/modules/make/notes/`: `workshop.txt`, `workshop-level.txt` (level ground, water, and wings for a house),
`workshop-hill.txt`, `workshop-rock.txt`, `workshop-hand.txt` (for people who own nothing) and `workshop-trades.txt`. The recipes have the same names.

| Trade | Level ground | Part of a house | Steep slope | Cliff | By the water |
|---|---|---|---|---|---|
| Smith | camp-forge, smithy, open-forge, sunken-smithy, log-smithy, round-forge, shoeing-smithy | smithy, open-forge, forge-wing, forge-porch | coal-loft-smithy, bank-smithy | cliff-smithy, gabled-rock-smithy, ledge-forge | brook-smithy with water-deck |
| Baker | camp-oven, bakery, bakers-shop, oven-house, village-oven, bakers-shade with oven-yard | bakery, bread-wing, oven-porch | split-bakery | cave-bakery, rock-oven | none, flour has to stay dry |
| Potter | kiln-shelter, pottery, kiln-shed, sunken-pottery, potters-court | pottery, potters-studio, kiln-gallery, kiln-porch | climbing-kiln | cliff-pottery | brook-pottery with clay-deck |
| Glassmaker | glassworks, furnace-hall, forest-glasshouse, glass-cone | glass-gallery | slope-glasshouse | rock-glassworks | none, the furnace needs no water |
| Wood cutter, carpenter | woodcutters-shed, wheelwright, carpenters-shop, saw-yard with timber-rack, turners-hut | carpenters-shop | saw-bank | none | none, boards have to dry |
| Cook | cook-hall, long-hearth, great-kitchen, summer-kitchen | cook-hall | none | rock-kitchen | fish-kitchen with fish-deck |
| Miller | hand-mill, mill-room, mill-tower, quern-hut, quern-row, windmill | none | windmill, on a gentle slope | none | none yet. The game has a water wheel for it |
| Butcher | butchers-stall with smoke-hut, butchers-shop | butchers-shop | smoke-bank | none | none |
| Rope maker | rope-house with rope-walk, rope-lean-to, hemp-loft with rope-gallery | none | none, a rope walk is level | none | none |
| Weaver, tailor | weaving-room, loom-gallery, tailors-room, weavers-porch, tailors-booth | weavers-porch, tailors-booth | loom-bank | rock-loom | none |
| Tanner | tannery, tan-shed with tan-yard | none, it smells | none | none | tan-shed with tan-deck |
| Guard | guard-hut, armoury | none | guard-bank | none | none |

The workshops for level ground also stand on a gentle slope, on a base of stone.

## With their own hands

People who own nothing but logs, grass, earth and loose stones make 27 of these buildings themselves: no cut stone, no chimney, nothing to dig out
but the pit of a kiln. Smith, baker and potter have a home for two among them, with the forge, the oven or the kiln on a porch: forge-porch,
oven-porch and kiln-porch join any house with a door. A recipe says `hand=yes`, and `--do poor` builds each of them in the style of such people, in
all four directions, and looks whether everything in it can be made and whether the builder of today can finish it. What stands inside still has to
come from a chest.

- Smoke needs a chimney, and there is none. So the fire is in the open, or in the middle of a wide room with a pointed roof: more than five blocks of
  air above it are enough.
- Let the bare earth be the floor (`underfoot earth`). All their floors are of wood, and sparks fall around a fire.
- Walls of three blocks and roofs up to nine wide. For more they would need a ladder.
- On a slope there is always something to dig, so all these stand on level ground or, on posts, at the water.

`--do level,land,shops` says for every workshop which parts builders do not know yet, how much there is to dig, and what cannot be made by hand.
In the rock and on steep slopes everything waits for builders who dig ([#225](https://github.com/KennyG1990/kin-and-craft/issues/225)).

## In the rock

A cliff is hardly ever straight, so nobody knows beforehand where the rock ends. These rules make a room fit anyway:

- Draw all walls that may lie in the mountain with `█`. They stay rock where there is rock, and become stone where there is none.
- Give the module a `roof`, or a part of it with `from` and `to`. It is built only where the mountain does not reach, and it runs up to the rock.
  Without one, such a part gets a flat lid of stone.
- Ask for little. Three to five cells of rock in the middle of the back row and open air before the door are enough. A row of `r` along the whole width
  finds no place in a bay or on a corner.
- The front row is a real wall with a door and windows, and the fire stands near it. The chimney goes up through the roof or along the rock.
- Leave a pillar of rock within three blocks of every cell of a wide room.
- Every free cell needs light 8 at night. Hang a torch holder on every third or fourth wall cell.

`--do faces` puts every recipe for a cliff or a steep slope into five shapes of it: straight, bulging, hollow, ragged and slanting. Workshops have to
find a place in all of them. For other buildings it only says where they find none. `--face hollow` takes one shape.
The shapes are in `Faces.cs`, and `WrongShops.cs` has the workshops that must be refused. The same check looks whether the village map would find a
smithy, bakery, pottery or glassworks in each of them. A new workshop needs a line in `Rooms.cs` for that, also one on level ground (`--rooms`).

## On a slope

- `h` in `mapground`, in the middle of the three back rows, pushes a building into the hill. With `e` it only leans against it.
- A door above and a door below save a way around the house. Heavy things come in at the top and go down.
- One module can be one step of the hill, with a path at both ends. The next one joins above, as in the climbing kiln.

## A windmill

- `✳` are the sails, `═` a lying shaft, `╬` the gears and `│` the upright shaft down to the quern `Q`. Every end has to meet the next one, and the
  sails need five free blocks to all sides. `Mills.cs` refuses a building where one of the two is not so.
- The sails turn before the wall, past the edge of the roof. Draw such rows with `°` in `map`: nothing of the building stands there on the ground.
- Villagers do not put the machine in yet. Until then a miller turns the stone by hand.

## Fire and smoke

- A chimney beside the fire or above it. A glass furnace has a short chimney of its own, and needs a real one above that when the room is closed.
- A pit kiln stands under a roof, because rain puts it out, and at an open side. No wood within two blocks of it. Keep one row of floor between it and
  the edge of the roof. Two styles have roofs without an overhang, and a kiln at the very edge is not found as a pottery there.
- Walls next to a hearth are of stone (`%`), the others may be of wood.
