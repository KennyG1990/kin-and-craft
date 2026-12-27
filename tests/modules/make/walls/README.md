# Notes for the wall kits

One file for each kit. `python modules.py` in the folder above writes the pieces and the kit from them. What a kit has to have is in [docs/howto/wall-kits.md](../../../../docs/howto/wall-kits.md).

## Head

```
kit log-stockade | Log stockade | wall-logs       name | title | style
good ...            needs ...                     what it is good for, what it takes
walk 3              lane 1        foot palisade   height of the walk, rows from the line to the walk, what carries the wall below its foot
sign B wall.front; T logs east                    signs of this kit. The others are at the top of walls.py
line 0                                            which letter of a slice is the outer wall
column a P *P T P | P                             a column of the narrow wall, from the ground up
narrow straight=abaabb slant=cd bend=p            which columns take turns where the line is straight, slants and bends
```

In a column the star is at the block that comes again and again until the wall is high enough. When the wall is lower than the column, blocks at its foot stay away. What is after the bar goes on top, but
not on a wall of eight blocks.

A side is the one that it has in a wall with the enemy in the north. Lines that begin with `--` are remarks.

## slice <name>

A cut through the wall, one block thick. Rows go from the top down, and letters from the outside to the inside. A dot is air.

## @@name|title|kind

- `at 3`: how many rows are free in front of the first letter of a slice, for a tower that stands out.
- `run a b c+1 d+2`: slices side by side. `+1` stands one block higher and is filled below. `run south 8,10 a b` begins at another place and goes another way, for the second leg of a corner.
- `y4-5 #@1-7,0 ,@3,0`: single signs on these levels, at x and z. `.` leaves the cell free but keeps it part of the piece, `,` takes out what a slice drew.
- `map y0-1 4,3`: a map of these levels from x 4, z 3 on, until the next empty line.
- `ring y5-8 1-7,1-7 # inside=F cut=2 odd=0`: the edge of a rectangle. `cut` takes off its corners for a round tower, and `odd` leaves out every second block for merlons.
- `hip y8 1-7,1-7 levels=1`: a roof that slopes to all sides. With `levels` it is only a skirt around a higher storey. `gable y7 2-6,0-5 east`: a roof with a ridge.
- `level 4:4,-1:9`: where the ground has to be level.
- `ports 1 west y5 0,2-3; 2 east y5 8,2-3`: the ends of the walk. An `end` has only the first one, and a `stub` and a `narrow-gate` have none.
- `row 1`: which row of a narrow gate is the outer wall, when it is not the one of the slices.
