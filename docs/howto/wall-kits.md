# Wall kits

[#540](https://github.com/KennyG1990/kin-and-craft/issues/540). A kit is one kind of wall: straight pieces, slopes, corners, towers, gates, stairs and water gates in one look.
Every kit also has a narrow wall, one block wide, for places where nothing else has room.
Give `Ramparts.Lay` a line around a village, and it picks and places the pieces. Every piece is a [module](modules.md) like all others.

| Where | What |
|---|---|
| `.../villagermodules/kits/<kit>.json` | which piece is for what, how high the walk is, what carries the wall below its foot |
| `.../villagermodules/modules/walls/` | the pieces |
| `.../villagermodules/styles/wall-*.json` | the blocks, with `"walls": true`. Houses never get such a style |
| `Villagers/Modules/Kits.cs` | reads a kit and refuses one that is not complete or does not fit together |
| `Villagers/Modules/Ramparts.cs` | lays a kit along a line |
| `tests/modules/make/walls/` | the notes that all of it is written from, see the README there |
| `tests/modules/Rings.cs`, `RealLands.cs`, `WrongWalls.cs` | the check |

## The kits

What every ten blocks of a whole ring take, with towers, gates and narrow stretches. In brackets: a plain piece of eight blocks, for ten blocks.

| Kit | Walk | Takes | Can villagers do it today? |
|---|---|---|---|
| [earth-bank](../architecture/ring-forts.md) | 3 | 70 packed dirt (90), 57 logs (44), 18 thatch roofing, 3 blocks of planks | Yes, where enough stones of one rock and enough clay lie around. The earth comes from a ditch. It takes a saw and an axe |
| [hill-fort](../architecture/hill-forts-japan.md) | 3 | 38 blocks of planks (43), 37 logs (26), 31 packed dirt (33), 24 thatch roofing (10), 8 bars (10) | Yes. The earth for the bank comes from a ditch in front of it. It takes a saw and an axe |
| [log-stockade](../architecture/log-forts.md) | 3 | 78 logs (49), 31 blocks of planks (30), 23 thatch roofing, 8 bars (10) | Yes. It takes a saw and an axe |
| [curtain-wall](../architecture/castle-walls.md) | 5 | 123 stone bricks (79), 35 polished rock (30), 35 cobblestone (41), 14 stairs and slabs of stone (24), 6 slate roofing | No. Nobody cuts stone or makes mortar. The builder can place the parts when somebody brings them |
| [rammed-earth-wall](../architecture/chinese-city-walls.md) | 5 | 123 rammed earth (140), 76 grey bricks (68), 48 stone bricks (40), 22 stairs and slabs of stone (19), 10 logs, 14 tiles, 4 plaster | No. Nobody rams earth or fires bricks, and the builder does not know rammed earth, clay bricks and plaster as walls yet ([#561](https://github.com/KennyG1990/kin-and-craft/issues/561)) |

The first three are for people who own little. One log makes three blocks of planks.

## How a community gets one

`Villagers/FineWalls.cs` chooses, and `Villagers/Walls.cs` has it built.

- **What they can make.** `Made` asks `Handwork` for every kind of part. A kit with a part that nobody makes by hand is left out.
- **What they like.** Each community has its own order of the kits that are left.
- **What the land has.** The trees that the wood cutter gets to, up to 88 blocks from the middle, count six logs each. When that is less than the wall takes, the next kit comes, and after the last one the plain bank with trunks. The log says why.
- **The ditch.** A bank of packed dirt gets its soil from a ditch. It begins one row in front of the wall, is three rows wide and one block deep, and two in its middle. Nobody digs up a way or the ground at a
  gate. Each piece brings the soil for itself and a little more, and what is left goes to the next one. When the soil outside is not enough, the whole bank is of logs.
- **The gate.** Every kit has gatehouses with a draw gate and gatehouses with doors. The bars and the winch are lashed with rope, and `DrawLine` in `Walls.cs` counts how many ropes the reeds around give, at six
  reeds each. `Kit.Gated(ropes)` leaves only the gatehouses with a draw gate when that is enough for one, and only those with doors when there is no rope at all.
- **The pieces.** `WallJobs.Of` cuts the ring into the jobs of one builder. Each job is rehearsed once more right before it begins. The builder starts where the job begins, on the wall or behind it.

`dotnet modules.dll <villagermodules> --do ramparts --real <folder with lands> --fine` does all of that on the land of real communities.

## What every kit agrees on

- The drawing has the enemy in the north. The walk goes from port 1 in the west to port 2 in the east, so a ring runs clockwise and the village is on the right hand.
- `walk` is how high feet are over the foot of the wall. The *line* is the row of the outer wall, and `lane` is how many rows the walk is behind it. The walk is two wide.
- All kits so far have `lane` 1. The wall is four to six rows thick with everything that stands out.
- Pieces share the column where they meet, and both draw the same blocks there. The reader compares them.
- A piece of every kind: `straight`, `up1`, `up2`, `corner-out`, `corner-in`, `tower`, `corner-tower`, `lookout`, `gate`, `postern`, `stairs`, `brook`, `river`, `end`, `stub`, `narrow-gate`.
  Straight pieces have at least three lengths, one of them in several looks, and together they fill every length from two blocks on.
- Up is drawn from west to east. For down the piece is mirrored.
- A kit needs a `gate` without a draw gate, for people who have no rope. One with a draw gate has its bars (role `bars`) in the row of the line, side by side from the ground up in a whole rectangle, and as
  many free rows above them as they are high. One winch (role `winch`) stands on the ground inside, within six blocks. Leave the side of the room above open where the bars hang, so that people see them.
- `l` in `ground` marks the way through a gate, where the ground has to be level.
- Where the ground is too low, the wall goes down to it in the material of its foot, up to five blocks. It may lie four blocks deep in a hill.

## Where the wall is narrow

A line around a real village bends all the time and runs between trees and houses. A full wall stands where the line is straight and its whole width is free. Everywhere else the wall is one
block wide, and guards walk on the ground behind it.

- `narrow` in the kit says how each column looks where the line is straight, where it slants and where it bends. All of its blocks are full ones. The block at `star` comes as often as it has to.
- A narrow wall is at least three blocks higher than the ground right outside, with its corners, and at least two higher than any place from where somebody jumps across. On steep land that can be up to
  eight blocks.
- Nobody gets through a slant, where two columns only touch at a corner, and no column leaves a step up from outside.
- `end`: here the walk of a full stretch stops, and the narrow wall goes on from the outer row. There is one with steps down to the ground and one without. A bank of earth needs no steps.
- `stub`: a stretch of its own, for three or for four free columns. It has its way up in it.
- `narrow-gate`: two doors one block deep. A second look may have a roof that stands out by a block on both sides.
- Every full stretch has a way down. One without room for that becomes narrow too.

Which stretches are full is a matter of price. A full piece costs about 1, its two ends cost 3 each, and a column of narrow wall costs 2.4. So a full stretch pays from about five columns on, and a
gatehouse may stand up to twelve columns farther away than a narrow gate.

## Water

Bars go from the arch down to the bed, and planks lie just above the water behind them. Builders stand on the planks, and later people cross there.

- **What stops somebody:** a player is 0.6 wide and 1.85 high, a drifter 0.6 wide and 0.6 high when it crawls, a wolf 1.2 wide. These numbers are from the files of the entities. A fence between two
  solid blocks or other fences fills the whole width, and fences one above the other leave no gap. So nobody gets through, swimming or diving.
- **Why water still flows:** a block keeps water out only on sides that are solid, and a fence has none. A full block takes the place of the water. This is from the code of the game, and nobody has watched it in a running game yet.
- `ironfence` and the palisades of the game have no recipe, so no kit uses them.
- **Three blocks of water at most.** A builder stands on the planks, does not dive, and reaches about 4.5 blocks from the eyes. `Lay` finds no way through deeper water.
- A line that would close more than half of a brook with solid wall gets no wall.

## Laying a wall

```csharp
var ring=Ramparts.Lay(kit,shared,corners,ground,gate,seed,out string why);   // null: why says what is wrong
```

- `corners`: all columns of the line, or only its turns, in order and either way around. Every run goes along x, along z or along a diagonal. The line that `Ringwork.Find` gives is good as it is.
- `ground(x,z)`: the cell where feet are (on the bed, where there is water), and how many blocks of water are above. Null where nothing may be built, such as in a house, a trunk or over a mine.
- `tight(x,z)` is one more argument at the end. True where a narrow wall fits and a full one does not, such as under the crown of a tree.
- `gate`: where people want to go through. The gate comes as close as possible, on level ground and never in a corner.
- The same `seed` gives the same wall.
- `ring.Order` is the order to build in: the stairs beside the gate first, then around the village. Every full stretch begins at its own way up. Each `Section` has its `Parts`, with what carries
  them down to the ground. `Narrow` sections have no piece, and at most eight columns.
- Where to begin: at `Foot` when the section is a stub, because whoever stands behind it would be shut in. At a narrow section begin at a cell of `Guard`, in the middle and not much higher or lower than
  the others. `Guard` is where a guard goes: on the walk, or on the ground behind a narrow wall.
- `ring.Cliffs` are columns right below a cliff, from where somebody can leap over any wall. The line should not go there ([#587](https://github.com/KennyG1990/kin-and-craft/issues/587)).
- Build each section in two halves. Parts with `Upper(cell)` false come first, from the ground inside. The others come from the walk, which people reach over the pieces before.
  Give the rehearsal `Rank=p=>section.Rank(p.At,p.Role) is var r and not 0 ? r : p.Stage`, as `Rings.cs` does.

## The check

```
modules.exe --threads 3 --do ramparts --kit log --rings 12 --rehearse 12 --pictures run/log.json
python draw_walls.py run/log.json run/pictures
modules.exe --do ramparts --kit log --ring "brook in hills:2" --at 4,1,-3    # one ring as text
```

It thinks up lines on flat land, hills, brooks and rivers, with slants and trees in the way, and looks only at the blocks. Nobody who walks, climbs one block, jumps over a gap of three, swims or dives
gets in while the gates are closed. With open gates people get in. A guard gets up from inside, all the way around, and to the ground behind every narrow stretch. Water runs through. With `--rehearse`
builders put up every piece in order.
It also breaks each kit in up to 34 ways, such as a gap in the bars, a slant with one column missing or a full stretch without steps, and all of them have to be refused.

```
modules.exe --threads 3 --do ramparts --real "<folder>" --kit log --pictures run/real.json    # the lines of saved communities
modules.exe --do ramparts --real "<folder>" --kit log --ring <beginning of its name>          # one of them as text
```

`--real` reads communities that a trial has saved, finds the line with `Ringwork.Find` as the mod does, and lays every kit along it. It prints which stretches are full (`end 3 end`) and how many columns
are narrow (`_15_`). Add `--quick` to leave the builders out.

What the check does not know: trees outside that somebody climbs, and columns in `Cliffs`.

## A new kit

1. Write `tests/modules/make/walls/<kit>.txt` and a style `wall-<look>.json` with `"walls": true`.
2. Run `python modules.py` in `tests/modules/make`, build the check, and run it with `--kit <kit>`.
3. Draw it, look at every piece, and add a line to the table above. The check prints the numbers as `COST`.
