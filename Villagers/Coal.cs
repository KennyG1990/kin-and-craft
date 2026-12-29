using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #638. Smiths and glassmakers burn charcoal, and the wood cutter makes it in a pit of two by two, one deep. In there lies firewood up to
    // the ground. The fire burns on the first of the four piles, and earth covers all of it. It takes most of a day. This part only knows
    // where everything goes and what comes next, and nothing about the game.
    internal static class Coal
    {
        internal const string Name="charcoal pit", Good="charcoal", Order="charcoalpit"; // The plan, what comes out, and what they make when they work at it.
        internal const int Pits=4, Pile=32, Kindling=4, Least=16, Timber=48; // Pieces of firewood in one pile and for the fire on top. They burn more when less charcoal is left, and with so many logs.

        internal enum Next { Fill, Lay, Wait, Open }

        internal static Cell Fire(Cell[] pits) => pits[0] with {Y=pits[0].Y+1};
        // Where earth has to lie, the cell above the fire last. Otherwise the wood burns away, and the fire gets out.
        internal static Cell[] Cover(Cell[] pits)
        {
            var fire=Fire(pits);
            return Ways.Sides(fire).Concat(pits.Select(p=>p with {Y=p.Y+1})).Where(c=>c!=fire).Distinct().Append(fire with {Y=fire.Y+1}).ToArray();
        }
        // Beside it somebody can stand and reach everything. It is one of the cells that get covered, on the side away from the other piles.
        internal static Cell Front(Cell[] pits) => Ways.Sides(Fire(pits)).First(c=>!pits.Contains(c with {Y=c.Y-1}));

        // The ground that the wood touches, and the way from there to the wood. It has to be solid, and nothing that burns.
        internal static (Cell At,int X,int Y,int Z)[] Walls(Cell[] pits) => pits.SelectMany(p=>new[] {(-1,0,0),(1,0,0),(0,0,-1),(0,0,1),(0,-1,0)}
            .Select(w=>(At:new Cell(p.X+w.Item1,p.Y+w.Item2,p.Z+w.Item3),X:-w.Item1,Y:-w.Item2,Z:-w.Item3))).Where(w=>!pits.Contains(w.At)).ToArray();

        // Wood: how many pieces lie in each pit. Lit: whether the fire on top burns, null when there is none. Closed: whether earth lies everywhere.
        // Tight: whether the ground around it is still there. Without that, or without one of the piles, it never becomes charcoal, so they put it out.
        internal static Next After(IReadOnlyList<int> wood,bool? lit,bool closed,bool coal,bool earth,bool tight=true) =>
            lit!=null && (!tight || wood.Any(w=>w==0)) ? Next.Open : lit==true && closed ? Next.Wait : lit!=null || wood.All(w=>w>=Pile) ? Next.Lay : coal || earth ? Next.Open : Next.Fill;
    }
}
