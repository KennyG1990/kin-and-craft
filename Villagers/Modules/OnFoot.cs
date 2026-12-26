using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // Where people get to on foot, in and around a building that is only thought of. The assembler asks for the way to the
    // doors, and the check for everything else.
    internal static class OnFoot
    {
        // Nobody walks into water, and the ground is solid where nobody has dug.
        internal static Fill In(Building b,Shared shared,Cell c) => b.Taken.TryGetValue(c,out var p) ? shared.Roles[p.Role].In : b.Dug.Contains(c) || !b.Land.Solid(c) && !b.Land.Wet(c) ? new(true,float.NaN) : new(false,b.Land.Solid(c) ? 1 : float.NaN);

        // Whether somebody who stands here gets away from the building without going through it.
        internal static bool Outside(Building b,Shared shared,Cell at)
        {
            var edge=Edge(b,5); var ground=new Ground(c=>In(b,shared,c));
            foreach (int up in new[] {0,-1,1})
                if (at with {Y=at.Y+up} is var c && !float.IsNaN(ground.Feet(c)))
                    return Walk(c=>In(b,shared,c),Array.Empty<(Cell,string)>(),c,edge).Everywhere().Keys.Any(k=>k.X==edge.West || k.X==edge.East || k.Z==edge.North || k.Z==edge.South);
            return false;
        }

        // Everywhere that somebody gets to on foot, also through doors. The same steps as the villagers of the mod take.
        internal static Ways Walk(System.Func<Cell,Fill> fill,IEnumerable<(Cell At,string Side)> doors,Cell start,(int West,int North,int East,int South) edge,IReadOnlySet<Cell> ladders=null)
        {
            var ground=new Ground(fill);
            var open=doors.GroupBy(d=>d.At).ToDictionary(d=>d.Key,d=>d.First().Side is "north" or "south");
            IEnumerable<Ways.Link> Links(Cell c)
            {
                float here=ground.Feet(c); if (float.IsNaN(here) && c==start) here=c.Y; // Whoever lies in bed can get up (#349).
                if (ladders!=null && ladders.Contains(c))
                {
                    int top=c.Y; while (ladders.Contains(c with {Y=top+1})) top++; // A hatch belongs to its ladder.
                    for (int y=c.Y+2;y<=top+1;y++)
                        foreach (var n in Ways.Sides(c with {Y=y}).Append(c with {Y=y})) if (ground.Feet(n)==y) yield return new(n,3);
                }
                foreach (var side in Ways.Sides(c).Where(s=>s.X>=edge.West && s.X<=edge.East && s.Z>=edge.North && s.Z<=edge.South))
                {
                    if (ground.Step(c,here,side.X-c.X,side.Z-c.Z) is { } next) { yield return new(next); continue; }
                    // A door can be a step higher or lower than the floor before it.
                    for (int up=-1;up<=1;up++)
                    {
                        var sill=side with {Y=side.Y+up};
                        if (!open.TryGetValue(sill,out bool along) || along!=(side.X==c.X)) continue;
                        float level=ground.Sill(sill);
                        if (Math.Abs(level-here)<=1 && ground.Step(sill,level,side.X-c.X,side.Z-c.Z) is { } far) yield return new(far,2,sill);
                    }
                }
            }
            return new(start,Links,40000);
        }

        internal static (int West,int North,int East,int South) Edge(Building b,int margin) =>
            (b.Taken.Keys.Min(c=>c.X)-margin,b.Taken.Keys.Min(c=>c.Z)-margin,b.Taken.Keys.Max(c=>c.X)+margin,b.Taken.Keys.Max(c=>c.Z)+margin);
    }
}
