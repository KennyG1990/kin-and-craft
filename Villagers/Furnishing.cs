using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #202. Where the things for a trade go in an empty room. It needs no game, so it can be tested with many rooms.
    // Floor is where somebody can stand now, and Doors are the doorways in the walls. Everything else is wall or
    // belongs to the player, and stays as it is.
    internal sealed record Chamber(IReadOnlySet<(int X, int Z)> Floor, IReadOnlySet<(int X, int Z)> Doors);

    // Something to put down. Place is what the trade calls it.
    internal sealed record Furniture(string Place, string Kind, string Name)
    {
        internal bool Hot => Kind is "forge" or "firepit" or "oven" or "bloomery";
        internal bool Chest => Kind == "chest";
        internal bool Bed => Kind == "bed"; // Takes two cells.
    }

    // Side is where the front looks. The foot of a bed lies on that side of its head.
    internal sealed record Placed(Furniture What, (int X, int Z) At, string Side)
    {
        internal IEnumerable<(int X, int Z)> Cells => What.Bed ? new[] { At, Furnishing.Step(At, Side) } : new[] { At };
    }

    internal sealed class Furnishing
    {
        internal static readonly (string Side, int X, int Z)[] Sides = { ("north", 0, -1), ("east", 1, 0), ("south", 0, 1), ("west", -1, 0) };
        internal static (int X, int Z) Step((int X, int Z) at, string side) => Sides.Where(s => s.Side == side).Select(s => (at.X + s.X, at.Z + s.Z)).First();
        static IEnumerable<(int X, int Z)> Beside((int X, int Z) at) => Sides.Select(s => (at.X + s.X, at.Z + s.Z));

        // In the order in which somebody uses them, so that the ways are short. The goods come from the first chest,
        // and what is made goes into the last one.
        static readonly IReadOnlyDictionary<string, string[]> Order = new Dictionary<string, string[]>
        {
            ["smith"] = new[] { "yard", "fire", "mold", "forge", "anvil", "bench", "store" },
            ["cook"] = new[] { "supply", "firepit", "store" },
            ["baker"] = new[] { "supply", "oven", "store" },
            ["glass"] = new[] { "supply", "bloomery", "store" },
            ["arborist"] = new[] { "tools", "store" },
            ["home"] = new[] { "bed", "chest" }
        };

        // What they call the room.
        internal static readonly IReadOnlyDictionary<string, string> Rooms = new Dictionary<string, string>
        {
            ["smith"] = "smithy", ["cook"] = "kitchen", ["baker"] = "bakery", ["glass"] = "glassworks", ["arborist"] = "wood store", ["home"] = "home"
        };

        // The things as parts to put down. The chimney of a bloomery comes on top of it.
        internal static Piece[] Pieces(IEnumerable<Placed> layout, int level) => layout.SelectMany(p =>
        {
            var at = new Cell(p.At.X, level, p.At.Z);
            var piece = new Piece(at, p.What.Kind, p.Side);
            return p.What.Kind == "bloomery" ? new[] { piece, new Piece(at with { Y = level + 1 }, "flue") } : new[] { piece };
        }).ToArray();

        // Null for a trade whose place is made in the ground outside.
        internal static Furniture[] For(string duty)
        {
            if (duty == "home") return new[] { new Furniture("bed", "bed", "bed"), new Furniture("chest", "chest", "chest") };
            if (!Order.TryGetValue(duty, out var order)) return null;
            var keeps = Trade.All[duty].Keeps.ToDictionary(k => k.Place);
            return order.Select(place => new Furniture(place, keeps[place].Kind, keeps[place].Name)).ToArray();
        }

        // The room as a grid with an edge around it, because every layout is walked through thousands of times.
        readonly Furniture[] things;
        readonly (int X, int Z)[] free; // Where something may stand. In front of a door nothing may.
        readonly int left, top, wide, first = -1;
        readonly bool[] floor, wall, kept;
        readonly int[] doors, next, far;
        readonly int open;

        Furnishing(Chamber room, Furniture[] things)
        {
            this.things = things;
            var all = room.Floor.Concat(room.Doors).ToArray();
            (left, top) = (all.Min(c => c.X) - 1, all.Min(c => c.Z) - 1);
            wide = all.Max(c => c.X) - left + 2;
            int size = wide * (all.Max(c => c.Z) - top + 2);
            (floor, wall, kept, next, far) = (new bool[size], new bool[size], new bool[size], new int[size], new int[size]);
            foreach (var c in room.Floor) floor[At(c)] = true;
            open = room.Floor.Count;
            doors = room.Doors.Select(At).ToArray();
            foreach (int door in doors)
                foreach (int c in Beside(door)) if (floor[c]) (kept[c], first) = (true, first < 0 ? c : first);
            free = room.Floor.Where(c => !kept[At(c)]).OrderBy(c => c.X).ThenBy(c => c.Z).ToArray();
            // A wall reaches to the outside. A pillar does not, so what stands beside it would stand in the middle.
            var edge = new Queue<int>(Enumerable.Range(0, size).Where(c => c < wide || c >= size - wide || c % wide == 0 || c % wide == wide - 1));
            foreach (int c in edge) wall[c] = true;
            while (edge.TryDequeue(out int c))
                foreach (int n in new[] { c - 1, c + 1, c - wide, c + wide, c - wide - 1, c - wide + 1, c + wide - 1, c + wide + 1 })
                    if (n >= 0 && n < size && !wall[n] && !floor[n]) { wall[n] = true; edge.Enqueue(n); }
            foreach (int door in doors) wall[door] = false;
        }

        int At((int X, int Z) c) => c.X - left + (c.Z - top) * wide;
        int[] Beside(int c) => new[] { c - wide, c + 1, c + wide, c - 1 }.Where(n => n >= 0 && n < floor.Length).ToArray();

        // Where everything goes, or null and what there is no room for.
        internal static (Placed[] Layout, string Problem) Plan(Chamber room, Furniture[] things)
        {
            if (!room.Doors.SelectMany(Beside).Any(room.Floor.Contains)) return (null, "This room has no door.");
            if (new Furnishing(room, Array.Empty<Furniture>()).Cost(new()) == null) return (null, "Not every part of this room can be reached.");
            var best = new Furnishing(room, things).Best();
            if (best != null) return (best, null);
            // The most that fits, in the order in which they need it. What is left has no room.
            var fits = new List<Furniture>();
            foreach (var thing in things) if (new Furnishing(room, fits.Append(thing).ToArray()).Best() != null) fits.Add(thing);
            return (null, $"This room is too small. There is no room for the {string.Join(" and the ", things.Except(fits).Select(t => t.Name).Distinct())}.");
        }

        // Whether everybody still gets everywhere with these things, when the room has got another door. (#311)
        internal static bool Still(Chamber room, IEnumerable<Piece> things)
        {
            var layout = things.Where(t => t.Role != "flue").Select((t, n) => new Placed(new Furniture(t.Role + (n + 1), t.Role, t.Role), (t.At.X, t.At.Z), t.Side == "" ? "south" : t.Side)).ToList();
            var here = new Furnishing(room, layout.Select(p => p.What).ToArray());
            return here.first >= 0 && layout.SelectMany(p => p.Cells).All(c => room.Floor.Contains(c) && !here.kept[here.At(c)]) && here.Cost(layout) != null;
        }

        Placed[] Best()
        {
            Placed[] best = null;
            double least = double.MaxValue;
            // From a few different beginnings, because the first thing that goes into a corner decides a lot.
            var couples = Couples();
            for (int start = 0; start < 4 + couples.Length; start++)
            {
                var layout = start < 4 ? new List<Placed>() : couples[start - 4].ToList();
                foreach (var thing in start % 2 == 0 || start >= 4 ? things : things.Reverse())
                    if (!layout.Any(p => p.What == thing) && !Put(layout, thing, start < 4 ? start / 2 : 0)) break;
                if (layout.Count < things.Length && (start >= 4 || !Squeeze(layout, start))) continue;
                double cost = Cost(layout).Value;
                for (bool better = true; better;)
                {
                    better = false;
                    foreach (var one in layout.ToArray())
                    {
                        layout.Remove(one);
                        Put(layout, one.What, 0);
                        double now = Cost(layout).Value;
                        if (now < cost - 1e-9) (cost, better) = (now, true);
                        else { layout.RemoveAt(layout.Count - 1); layout.Add(one); }
                    }
                }
                if (cost < least) (best, least) = (layout.ToArray(), cost);
            }
            return best == null ? null : things.Select(t => best.First(p => p.What == t)).Select(p => Turned(best, p)).ToArray();
        }

        // The best places for a double bed. One bed after the other would never get there.
        Placed[][] Couples()
        {
            var beds = things.Where(t => t.Place is "bed1" or "bed2").ToArray();
            if (beds.Length < 2) return Array.Empty<Placed[]>();
            var none = new List<Placed>();
            return Spots(none, beds[0]).SelectMany(a => Beside(a.At).Select(at => new Placed(beds[1], at, a.Side))
                    .Where(b => !a.Cells.Intersect(b.Cells).Any() && b.Cells.All(free.Contains)).Select(b => new[] { a, b }))
                .Select(p => (Pair: p, Cost: Cost(p.ToList()))).Where(p => p.Cost != null).OrderBy(p => p.Cost).Take(4).Select(p => p.Pair).ToArray();
        }

        // One after the other does not work in a small room. Then every combination is tried, the tightest places first.
        bool Squeeze(List<Placed> layout, int start)
        {
            if (start > 0) return false;
            int tries = 0;
            layout.Clear();
            bool Next(int n)
            {
                if (n == things.Length) return true;
                var used = layout.SelectMany(p => p.Cells).Select(At).ToHashSet();
                foreach (var spot in Spots(layout, things[n]).OrderBy(p => p.Cells.Sum(c => Beside(At(c)).Count(b => floor[b] && !used.Contains(b)))).ToArray())
                {
                    if (++tries > 20000) return false;
                    layout.Add(spot);
                    if (Cost(layout) != null && Next(n + 1)) return true;
                    layout.RemoveAt(layout.Count - 1);
                }
                return false;
            }
            return Next(0);
        }

        IEnumerable<Placed> Spots(List<Placed> layout, Furniture thing)
        {
            var used = layout.SelectMany(p => p.Cells).ToHashSet();
            var here = free.Where(c => !used.Contains(c)).ToArray();
            return !thing.Bed ? here.Select(at => new Placed(thing, at, "south")) :
                here.SelectMany(at => Sides.Select(s => new Placed(thing, at, s.Side)).Where(p => here.Contains(Step(at, p.Side))));
        }

        bool Put(List<Placed> layout, Furniture thing, int skip)
        {
            var good = new List<(double Cost, Placed Spot)>();
            double best = double.MaxValue;
            foreach (var spot in Spots(layout, thing))
            {
                layout.Add(spot);
                if (Cost(layout, skip == 0 ? best : double.MaxValue) is { } cost)
                {
                    good.Add((cost, spot));
                    best = Math.Min(best, cost);
                }
                layout.RemoveAt(layout.Count - 1);
            }
            if (good.Count == 0) return false;
            layout.Add(good.OrderBy(g => g.Cost).ElementAt(Math.Min(skip * good.Count / 3, good.Count - 1)).Spot);
            return true;
        }

        // How far everything is from these places. Returns how many places can be reached.
        int Walk(int[] from, bool[] used)
        {
            Array.Fill(far, -1);
            int seen = 0, done = 0;
            foreach (int c in from) if (floor[c] && !used[c] && far[c] < 0) (far[c], next[seen++]) = (0, c);
            while (done < seen)
            {
                int c = next[done++];
                void Go(int n) { if (floor[n] && !used[n] && far[n] < 0) (far[n], next[seen++]) = (far[c] + 1, n); }
                Go(c - 1); Go(c + 1); Go(c - wide); Go(c + wide);
            }
            return seen;
        }

        // How bad a layout is. Null if somebody could not get everywhere, or not stand beside something, or if it is
        // worse than the limit.
        double? Cost(List<Placed> layout, double limit = double.MaxValue)
        {
            var used = new bool[floor.Length];
            var cells = layout.Select(p => p.Cells.Select(At).ToArray()).ToArray();
            int taken = 0;
            foreach (int c in cells.SelectMany(c => c)) (used[c], taken) = (true, taken + 1);
            // The room has to hang together, and every door has to lead into it.
            if (Walk(new[] { first }, used) != open - taken || doors.Any(d => !Beside(d).Any(c => far[c] >= 0))) return null;
            var stands = cells.Select(own => own.SelectMany(Beside).Where(c => floor[c] && !used[c]).Distinct().ToArray()).ToArray();
            if (stands.Any(s => s.Length == 0)) return null;
            // Nobody gets into a bed without a place to stand at its head.
            if (layout.Where((p, n) => p.What.Bed && !Beside(cells[n][0]).Any(c => floor[c] && !used[c])).Any()) return null;

            // The first two who live there share a double bed. It stands with its head to the wall, and not along it.
            int one = layout.FindIndex(p => p.What.Place == "bed1"), two = layout.FindIndex(p => p.What.Place == "bed2");
            bool couple = one >= 0 && two >= 0 && layout[one].Side == layout[two].Side && Beside(cells[one][0]).Contains(cells[two][0]);
            double cost = -1.5 * Open(used) - (couple ? 6 : 0);
            for (int n = 0; n < layout.Count; n++)
            {
                var what = layout[n].What;
                int walls = cells[n].SelectMany(Beside).Distinct().Count(c => wall[c]);
                var around = Around(cells[n]);
                cost += what.Kind switch
                {
                    "chest" => walls == 0 ? 8 : walls > 1 ? -1 : 0,
                    "bed" => walls < (couple && (n == one || n == two) ? 1 : 2) ? 8 : 0,
                    "anvil" => Math.Max(0, 5 - around.Count(c => floor[c] && !used[c])) * .8, // Somebody swings a hammer here.
                    "mold" => walls == 0 ? 3 : 0,
                    _ => walls == 0 ? 4 : 0
                };
                for (int other = 0; other < layout.Count; other++)
                {
                    if (other == n) continue;
                    if (what.Hot && (layout[other].What.Bed || layout[other].What.Chest) && around.Any(cells[other].Contains)) cost += layout[other].What.Bed ? 12 : 5;
                    if (what.Chest && layout[other].What.Chest && Beside(cells[n][0]).Contains(cells[other][0])) cost -= .7;
                }
                if (what.Hot && around.Any(doors.Contains)) cost += 5;
            }
            // From one step of the work to the next, as far as both are here already.
            int last = -1;
            foreach (var thing in things)
            {
                int now = layout.FindIndex(p => p.What == thing);
                if (now < 0) continue;
                if (cost > limit) return null;
                if (last >= 0)
                {
                    Walk(stands[last], used);
                    cost += stands[now].Min(c => far[c]);
                }
                last = now;
            }
            return cost;
        }

        int[] Around(int[] cells) => cells.SelectMany(c => new[] { c - wide - 1, c - wide, c - wide + 1, c - 1, c + 1, c + wide - 1, c + wide, c + wide + 1 })
            .Where(c => !cells.Contains(c)).Distinct().ToArray();

        // The largest free square, so that the room does not look like a store.
        int Open(bool[] used)
        {
            int most = 0;
            Array.Clear(next);
            for (int c = wide + 1; c < floor.Length; c++)
                if (floor[c] && !used[c]) most = Math.Max(most, next[c] = 1 + Math.Min(next[c - 1], Math.Min(next[c - wide], next[c - wide - 1])));
            return Math.Min(4, most);
        }

        // Looks at a free place, best with a wall behind it.
        Placed Turned(Placed[] layout, Placed one)
        {
            if (one.What.Bed) return one;
            var used = layout.SelectMany(p => p.Cells).Select(At).ToHashSet();
            int here = At(one.At);
            return one with { Side = Sides.Where(s => here + s.X + s.Z * wide is var c && floor[c] && !used.Contains(c)).OrderBy(s => wall[here - s.X - s.Z * wide] ? 0 : 1).First().Side };
        }
    }
}
