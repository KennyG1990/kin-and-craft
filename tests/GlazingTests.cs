using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

// #661. Which windows somebody may open to put glass in.
static class GlazingTests
{
    internal static void Run(Action<bool, string> check)
    {
        var plan = Plan.Read("""{"name":"lit","signs":{"#":"wall","o":"window"},"levels":[["###","#.#","###"],["#o#","o.o","###"],["###","#.#","#o#"]]}""");
        var panes = plan.Pieces.Where(p => p.Role == "window").Select(p => p.At).ToArray();
        var lies = panes.ToDictionary(c => c, _ => "packeddirt");
        var house = new Building("1", "lit", "n", new Site(0, 0, 0, 0), 0, new() { ["wall"] = "packeddirt" }) { Done = true };
        Cell[] Shut(Building b) => Glazing.Shut(b, plan, c => lies.GetValueOrDefault(c)).ToArray();
        check(panes.Length == 4 && Shut(house).ToHashSet().SetEquals(panes), "all four windows are closed with the wall");
        lies[panes[0]] = "glass-plain"; lies[panes[1]] = "cobblestone-granite"; lies[panes[2]] = null;
        check(Shut(house).SequenceEqual(new[] { panes[3] }), "a window with glass, one that somebody else changed and one out of sight stay as they are");
        check(Shut(house with { Done = false }).Length == 0, "nobody opens a house that is not finished");
        check(Shut(house with { Plan = Ringwork.WallPiece }).Length == 0 && Shut(house with { Plan = Ringwork.WallGate }).Length == 0, "nor the wall around the community");
        check(Shut(house with { Used = new() { ["roof"] = "packeddirt" } }).Length == 0, "nor one whose walls nobody knows");
        var window = new Cell(4, 7, 2);
        check(Glazing.Foot(window, _ => true) == window && Glazing.Foot(window, c => c.Y == 5) == window with { Y = 5 } && Glazing.Foot(window, c => c.Y == 2) == null, "they stand at most four blocks lower than the window");
        check(Glazing.Reaches(window with { Y = 5 }, window) && !Glazing.Reaches(window with { Y = 2 }, window) && !Glazing.Reaches(window with { Y = 8 }, window) && !Glazing.Reaches(window with { X = 5 }, window), "and reach only what is right above that place");
        for (int windows = 0; windows <= 40; windows++) for (int glass = 0; glass <= 40; glass++)
            if (Glazing.Rounds(windows, glass) is var n && (n is < 0 or > Glazing.Fires || (n == 0) != (windows == 0 || glass >= windows + Glazing.Spare) || n < Glazing.Fires && n > 0 && glass + 2 * n is var then && (then < windows + Glazing.Spare || then > windows + Glazing.Spare + 1)))
                check(false, $"{windows} windows and {glass} glass: {n} rounds");
        check(true, "one fire makes what is still missing, up to twelve blocks");
    }
}
