using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #661. Where nobody has glass, a builder closes the openings of the windows with the wall. This finds those again when there is glass.
    internal static class Glazing
    {
        internal const string Glass="glass-plain", Work="glazing", Quartz="ore-quartz", Brick="burnedbrick-fire";
        internal const int Melt=4, Fires=6, Spare=4, Load=16, High=4; // Quartz for two blocks of glass, how often that goes into one furnace, glass that they keep for the next house, how much somebody takes along, and how far up they reach.
        internal const int Bricks=12, Spares=24; // #675. What a furnace takes, and what they bring along for the next ones. When somebody breaks one the game gives back nine or so.

        // How often four quartz go into the furnace for so many windows, with so much glass in the chests.
        internal static int Rounds(int windows,int glass) => windows==0 ? 0 : Math.Clamp((windows+Spare-glass+1)/2,0,Fires);

        // The openings of a house that its builder closed, with what the wall is made of. Lies: what is there now, or null when nobody can tell. Anything else
        // in there is of somebody else, and stays.
        internal static IEnumerable<Cell> Shut(Building house,Plan plan,Func<Cell,string> lies)
        {
            if (!house.Done || house.Quit || Ringwork.OfWall(house.Plan) || house.Used?.GetValueOrDefault("wall") is not { } wall) return Array.Empty<Cell>();
            return plan.Pieces.Where(p=>Material.Pane(p.Role) && Material.Fits(p.Role,Glass) && lies(p.At)==wall).Select(p=>p.At);
        }

        // The place that somebody goes to for a window: right under it, on a level where they can stand beside it.
        internal static Cell? Foot(Cell window,Func<Cell,bool> can) => Enumerable.Range(0,High+1).Select(n=>window with {Y=window.Y-n}).Where(can).Select(c=>(Cell?)c).FirstOrDefault();
        // Those that they reach from there.
        internal static bool Reaches(Cell foot,Cell window) => foot.X==window.X && foot.Z==window.Z && window.Y-foot.Y is >=0 and <=High;
    }
}
