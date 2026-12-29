using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

// #577. A building whose stairs begin directly behind an outer door is still recognized as rooms.
internal static class RoomFinderTests
{
    internal static void Run(Action<bool, string> check)
    {
        static View BuildView(Dictionary<Cell, Stuff> blocks)
        {
            var tops = new Dictionary<(int X, int Z), int>();
            foreach (var (c, what) in blocks)
                if (what != Stuff.Air)
                    tops[(c.X, c.Z)] = Math.Max(c.Y, tops.TryGetValue((c.X, c.Z), out int t) ? t : int.MinValue);
            bool Sky(Cell c) => c.Y > (tops.TryGetValue((c.X, c.Z), out int t) ? t : -1);
            return new View(
                c => blocks.TryGetValue(c, out var what) ? what : (c.Y < 0 ? Stuff.Wall : Stuff.Air),
                Sky,
                Sky,
                c => c.Y < 0,
                _ => null);
        }

        static Dictionary<Cell, Stuff> BoxShell(int x0, int x1, int y0, int y1, int z0, int z1)
        {
            var b = new Dictionary<Cell, Stuff>();
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    for (int y = y0; y <= y1; y++)
                    {
                        bool wall = x == x0 || x == x1 || z == z0 || z == z1 || y == y0 || y == y1;
                        b[new Cell(x, y, z)] = wall ? Stuff.Wall : Stuff.Air;
                    }
                }
            return b;
        }

        // 1. Single-room cellar with descending stairs right behind the outer door (door at y=0, stairs at z=1,2 down to y=-2).
        {
            var b = BoxShell(0, 6, -3, 3, 0, 6);
            // Carve pit air down to y=-2 inside, leaving outer frame at z=0 with door at (3,0,0) and (3,1,0).
            for (int y = -2; y <= 2; y++)
                for (int x = 1; x <= 5; x++)
                    for (int z = 1; z <= 5; z++)
                        b[new Cell(x, y, z)] = Stuff.Air;
            b[new Cell(3, 0, 0)] = Stuff.Door;
            b[new Cell(3, 1, 0)] = Stuff.Door;
            b[new Cell(3, -1, 1)] = Stuff.Stairs;
            b[new Cell(3, -2, 2)] = Stuff.Stairs;
            // Walls frame the 1-wide stairwell at z=1 so only the cellar below forms a room.
            foreach (int x in new[] { 1, 2, 4, 5 })
                for (int y = -2; y <= 2; y++)
                    b[new Cell(x, y, 1)] = Stuff.Wall;
            var found = new RoomFinder(BuildView(b)).Find(new[] { new Cell(3, 0, 0) });
            check(found.Count == 1 && found[0].Rooms.Count == 1 && found[0].Outside(0) == 1,
                "single-room cellar with stairs right behind outer door is found");
        }

        // 2. Two-room sunken building (entrance side room at y=0 beside stairs + sunken cellar at y=-2) with stairs directly behind outer door.
        {
            var b = BoxShell(0, 8, -3, 3, 0, 7);
            for (int y = -2; y <= 2; y++)
                for (int x = 1; x <= 7; x++)
                    for (int z = 1; z <= 6; z++)
                        b[new Cell(x, y, z)] = Stuff.Air;
            // Door at (2, 0, 0), stair shaft framed at x=1 and x=3? Keep (2,y,1) descending, while x=4..7 has a y=0 upper gallery/entrance floor!
            b[new Cell(2, 0, 0)] = Stuff.Door;
            b[new Cell(2, 1, 0)] = Stuff.Door;
            for (int y = -2; y <= 2; y++)
            {
                b[new Cell(1, y, 1)] = Stuff.Wall;
                b[new Cell(1, y, 2)] = Stuff.Wall;
            }
            b[new Cell(2, -1, 1)] = Stuff.Stairs;
            b[new Cell(2, -2, 2)] = Stuff.Stairs;
            // Upper floor at y=-1 (standing height y=0) directly right of the stair cell (x=3..7, z=1..2), closed along z=3.
            for (int x = 3; x <= 7; x++)
            {
                for (int z = 1; z <= 2; z++)
                    b[new Cell(x, -1, z)] = Stuff.Wall;
                for (int y = -2; y <= 2; y++)
                    b[new Cell(x, y, 3)] = Stuff.Wall;
            }
            var found = new RoomFinder(BuildView(b)).Find(new[] { new Cell(2, 0, 0) });
            check(found.Count == 1 && found[0].Rooms.Count == 2 &&
                  found[0].Links.Any(l => l.Kind == "door" && l.B < 0) &&
                  found[0].Links.Any(l => l.Kind == "stairs"),
                "two-room sunken building with stairs touching both rooms right behind outer door is found");
        }

        // 3. Ascending stairs directly behind outer door (Stairs at (3,0,1), air above at (3,1,1) & (3,2,1), upper floor at z=2..5, y=0).
        {
            var b = BoxShell(0, 6, -1, 4, 0, 6);
            b[new Cell(3, 0, 0)] = Stuff.Door;
            b[new Cell(3, 1, 0)] = Stuff.Door;
            b[new Cell(3, 0, 1)] = Stuff.Stairs;
            for (int x = 1; x <= 5; x++)
                for (int z = 2; z <= 5; z++)
                    b[new Cell(x, 0, z)] = Stuff.Wall;
            b[new Cell(3, 3, 1)] = Stuff.Air; // Remove box roof at y=3? Keep y=4 roof instead so headroom over stair y=1..2 is free:
            for (int x = 0; x <= 6; x++)
                for (int z = 0; z <= 6; z++)
                {
                    if (b.TryGetValue(new Cell(x, 3, z), out var cur) && x > 0 && x < 6 && z > 0 && z < 6)
                        b[new Cell(x, 3, z)] = Stuff.Air;
                    b[new Cell(x, 4, z)] = Stuff.Wall;
                }
            var found = new RoomFinder(BuildView(b)).Find(new[] { new Cell(3, 0, 0) });
            check(found.Count == 1 && found[0].Rooms.Count == 1 && found[0].Outside(0) == 1,
                "ascending stairs right behind outer door are entered and found");
        }

        // 4. Ascending stair right behind door with blocked headroom at y+1 must not leak or match a false room.
        {
            var b = BoxShell(0, 6, -1, 4, 0, 6);
            b[new Cell(3, 0, 0)] = Stuff.Door;
            b[new Cell(3, 1, 0)] = Stuff.Door;
            b[new Cell(3, 0, 1)] = Stuff.Stairs;
            b[new Cell(3, 1, 1)] = Stuff.Wall;
            var found = new RoomFinder(BuildView(b)).Find(new[] { new Cell(3, 0, 0) });
            check(found.Count == 0, "ascending stair without headroom behind door is not passable");
        }

        // 5. Normal flat-floor house regression.
        {
            var b = BoxShell(0, 5, -1, 3, 0, 5);
            b[new Cell(2, 0, 0)] = Stuff.Door;
            b[new Cell(2, 1, 0)] = Stuff.Door;
            var found = new RoomFinder(BuildView(b)).Find(new[] { new Cell(2, 0, 0) });
            check(found.Count == 1 && found[0].Rooms.Count == 1 && found[0].Outside(0) == 1,
                "flat-floor room behind door still works");
        }

        // 6. #597. Long narrow open roofed workshop (24x6 climbing kiln rising 1 block every 8 blocks) is found as a Shelter.
        {
            var b = new Dictionary<Cell, Stuff>();
            for (int x = -1; x <= 24; x++)
                for (int z = -1; z <= 6; z++)
                {
                    int rise = Math.Clamp(x, 0, 23) / 8;
                    b[new Cell(x, rise - 1, z)] = Stuff.Wall;
                    b[new Cell(x, rise + 3, z)] = Stuff.Wall; // Open-sided roof with 1-block overhang.
                }
            var kilnThing = new Cell(2, 0, 2);
            b[kilnThing] = Stuff.Thing;
            var found = new RoomFinder(BuildView(b)).Find(Array.Empty<Cell>(), new[] { kilnThing });
            check(found.Count == 1 && found[0].Rooms.Count == 1 && found[0].Rooms[0].Cover == Cover.Shelter &&
                  found[0].Rooms[0].Floor.Contains(new Cell(2, 0, 2)) && found[0].Rooms[0].Floor.Contains(new Cell(22, 2, 2)),
                "24x6 stepped open kiln workshop is found as one shelter");
        }

        // 7. #597. Wide 32x32 open canopy (forest or cave) is still ignored as null.
        {
            var b = new Dictionary<Cell, Stuff>();
            for (int x = 0; x <= 31; x++)
                for (int z = 0; z <= 31; z++)
                {
                    b[new Cell(x, -1, z)] = Stuff.Wall;
                    b[new Cell(x, 3, z)] = Stuff.Wall;
                }
            var centerThing = new Cell(16, 0, 16);
            b[centerThing] = Stuff.Thing;
            var found = new RoomFinder(BuildView(b)).Find(Array.Empty<Cell>(), new[] { centerThing });
            check(found.Count == 0, "wide 32x32 open canopy is still rejected as a shelter");
        }

        // 8. #606. Crooked underground passage with chained 3-cell nooks splits identically across all 4 rotations and mirror.
        {
            var baseFloor = new List<Cell>();
            void Rect(int x0, int x1, int z0, int z1)
            {
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                        baseFloor.Add(new Cell(x, 0, z));
            }
            Rect(0, 2, 0, 0);   // 3-cell dead-end nook
            baseFloor.Add(new Cell(2, 0, 1)); // 1-cell doorway
            Rect(2, 4, 2, 2);   // 3-cell corner nook
            baseFloor.Add(new Cell(4, 0, 3)); // 1-cell doorway
            Rect(4, 6, 4, 5);   // 6-cell hallway
            baseFloor.Add(new Cell(6, 0, 6)); // 1-cell doorway
            Rect(6, 8, 7, 9);   // 9-cell chamber
            var baseDoor = new Cell(7, 0, 10);

            string Signature(Func<Cell, Cell> map)
            {
                var floors = baseFloor.Select(map).ToHashSet();
                var door = map(baseDoor);
                int minX = floors.Min(c => c.X) - 1;
                int maxX = floors.Max(c => c.X) + 1;
                int minZ = floors.Min(c => c.Z) - 1;
                int maxZ = floors.Max(c => c.Z) + 1;
                var b = new Dictionary<Cell, Stuff>();
                for (int x = minX; x <= maxX; x++)
                    for (int z = minZ; z <= maxZ; z++)
                        for (int y = -1; y <= 3; y++)
                        {
                            var c = new Cell(x, y, z);
                            bool isFloor = y is 0 or 1 && floors.Contains(new Cell(x, 0, z));
                            bool isDoor = y is 0 or 1 && x == door.X && z == door.Z;
                            b[c] = isDoor ? Stuff.Door : isFloor ? Stuff.Air : Stuff.Wall;
                        }
                var found = new RoomFinder(BuildView(b)).Find(new[] { door });
                return found.Count + ":" + string.Join(",", found.SelectMany(f => f.Rooms).Select(r => r.Floor.Count).OrderBy(n => n));
            }

            var refSig = Signature(c => c);
            var rot1 = Signature(c => new Cell(-c.Z, c.Y, c.X));
            var rot2 = Signature(c => new Cell(-c.X, c.Y, -c.Z));
            var rot3 = Signature(c => new Cell(c.Z, c.Y, -c.X));
            var mir = Signature(c => new Cell(-c.X, c.Y, c.Z));
            check(refSig.StartsWith("1:") && !refSig.EndsWith(":") && refSig.Contains(",") &&
                  rot1 == refSig && rot2 == refSig && rot3 == refSig && mir == refSig,
                $"crooked passage splits identically across rotations/mirror (base={refSig}, r1={rot1}, r2={rot2}, r3={rot3}, m={mir})");
        }

        // 9. #606. Equal-tie chained passage (E-A-B-C-F-D-H) and equal-size multi-gap pair split identically across all 4 rotations and mirror.
        {
            var chainFloor = new List<Cell>();
            void ChainRect(int x0, int x1, int z0, int z1)
            {
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                        chainFloor.Add(new Cell(x, 0, z));
            }
            ChainRect(0, 4, 0, 0);   // E (5)
            chainFloor.Add(new Cell(4, 0, 1));
            ChainRect(4, 6, 2, 2);   // A (3)
            chainFloor.Add(new Cell(6, 0, 3));
            ChainRect(6, 8, 4, 4);   // B (3)
            chainFloor.Add(new Cell(8, 0, 5));
            ChainRect(8, 10, 6, 6);  // C (3)
            chainFloor.Add(new Cell(10, 0, 7));
            ChainRect(10, 14, 8, 8); // F (5)
            chainFloor.Add(new Cell(14, 0, 9));
            ChainRect(14, 16, 10, 10); // D (3)
            chainFloor.Add(new Cell(16, 0, 11));
            ChainRect(16, 17, 12, 13); // H (4)
            var chainDoor = new Cell(16, 0, 14);

            string ChainSig(Func<Cell, Cell> map)
            {
                var floors = chainFloor.Select(map).ToHashSet();
                var door = map(chainDoor);
                int minX = floors.Min(c => c.X) - 1, maxX = floors.Max(c => c.X) + 1;
                int minZ = floors.Min(c => c.Z) - 1, maxZ = floors.Max(c => c.Z) + 1;
                var b = new Dictionary<Cell, Stuff>();
                for (int x = minX; x <= maxX; x++)
                    for (int z = minZ; z <= maxZ; z++)
                        for (int y = -1; y <= 3; y++)
                        {
                            var c = new Cell(x, y, z);
                            bool isFloor = y is 0 or 1 && floors.Contains(new Cell(x, 0, z));
                            bool isDoor = y is 0 or 1 && x == door.X && z == door.Z;
                            b[c] = isDoor ? Stuff.Door : isFloor ? Stuff.Air : Stuff.Wall;
                        }
                var found = new RoomFinder(BuildView(b)).Find(new[] { door });
                return found.Count + ":" + string.Join(",", found.SelectMany(f => f.Rooms).Select(r => r.Floor.Count).OrderBy(n => n));
            }

            var refChain = ChainSig(c => c);
            var r1 = ChainSig(c => new Cell(-c.Z, c.Y, c.X));
            var r2 = ChainSig(c => new Cell(-c.X, c.Y, -c.Z));
            var r3 = ChainSig(c => new Cell(c.Z, c.Y, -c.X));
            var m = ChainSig(c => new Cell(-c.X, c.Y, c.Z));
            check(refChain.StartsWith("1:") && refChain.Contains(",") && r1 == refChain && r2 == refChain && r3 == refChain && m == refChain,
                $"equal-tie chained passage splits identically across all rotations/mirror (base={refChain}, r1={r1}, r2={r2}, r3={r3}, m={m})");

            // Equal-size multi-gap pair with asymmetric neighbor context: PocketL(4) -- Left(5) --[3 lintel gaps]--> Right(5) -- PocketR(6).
            var eqFloor = new List<Cell>();
            void EqRect(int x0, int x1, int z0, int z1)
            {
                for (int x = x0; x <= x1; x++)
                    for (int z = z0; z <= z1; z++)
                        eqFloor.Add(new Cell(x, 0, z));
            }
            EqRect(-2, -2, 0, 3); // PocketL (4 cells)
            EqRect(0, 0, 0, 4);   // Left (5 cells, deg 2, span 1x5)
            EqRect(2, 2, 0, 4);   // Right (5 cells, deg 2, span 1x5)
            EqRect(4, 4, 0, 5);   // PocketR (6 cells)
            var eqDoor = new Cell(0, 0, -1);
            string EqSig(Func<Cell, Cell> map)
            {
                var gaps = new[] { map(new(-1, 0, 0)), map(new(1, 0, 0)), map(new(1, 0, 2)), map(new(1, 0, 4)), map(new(3, 0, 0)) }.ToHashSet();
                var floors = eqFloor.Select(map).Concat(gaps).ToHashSet();
                var door = map(eqDoor);
                int minX = floors.Min(c => c.X) - 1, maxX = floors.Max(c => c.X) + 1;
                int minZ = floors.Min(c => c.Z) - 1, maxZ = floors.Max(c => c.Z) + 1;
                var b = new Dictionary<Cell, Stuff>();
                for (int x = minX; x <= maxX; x++)
                    for (int z = minZ; z <= maxZ; z++)
                        for (int y = -1; y <= 4; y++)
                        {
                            var c = new Cell(x, y, z);
                            var flat = new Cell(x, 0, z);
                            bool isAir = floors.Contains(flat) && (y is 0 or 1 || (y == 2 && !gaps.Contains(flat)));
                            bool isDoor = y is 0 or 1 && x == door.X && z == door.Z;
                            b[c] = isDoor ? Stuff.Door : isAir ? Stuff.Air : Stuff.Wall;
                        }
                var found = new RoomFinder(BuildView(b)).Find(new[] { door });
                return found.Count + ":" + string.Join(",", found.SelectMany(f => f.Rooms).Select(r => r.Floor.Count).OrderBy(n => n));
            }
            var e0 = EqSig(c => c);
            var e1 = EqSig(c => new Cell(-c.Z, c.Y, c.X));
            var e2 = EqSig(c => new Cell(-c.X, c.Y, -c.Z));
            var e3 = EqSig(c => new Cell(c.Z, c.Y, -c.X));
            var em = EqSig(c => new Cell(-c.X, c.Y, c.Z));
            check(e0.StartsWith("1:") && e1 == e0 && e2 == e0 && e3 == e0 && em == e0,
                $"equal-size multi-gap chambers split identically across all rotations/mirror (base={e0}, r1={e1}, r2={e2}, r3={e3}, m={em})");
        }
    }
}
