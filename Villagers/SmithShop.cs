using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #144. Where a smith stands, without any game types so it can be checked offline.
    internal static class SmithShop
    {
        static readonly (int X,int Z)[] Sides={(0,-1),(1,0),(0,1),(-1,0)};

        static int Away(Site a,Site b) => Math.Abs(a.X-b.X)+Math.Abs(a.Z-b.Z);
        static IEnumerable<Site> Around(Site p) => Sides.Select(s=>p with {X=p.X+s.X,Z=p.Z+s.Z});
        internal static bool Beside(Site a,Site b) => Away(a,b)==1;
        // The game's walker can climb onto the edge of a low anvil. So a smith who stands beside it, or is
        // about to, first steps to a clear cell one further away. No neighbour of theirs touches the anvil.
        internal static Site Aisle(Site beside,Site anvil,Func<Site,bool> floor) =>
            Around(beside).FirstOrDefault(c=>c!=anvil && floor(c));

        // Where to stand at a station: the face nearest to the anvil, so the work stays close together. One that
        // touches the anvil needs a way around it.
        internal static (Site Face,Site Aisle) Stand(Site station,Site anvil,Func<Site,bool> floor)
        {
            foreach (var face in Around(station).Where(c=>c!=anvil && floor(c)).OrderBy(c=>Away(c,anvil)))
            {
                if (!Beside(face,anvil)) return (face,null);
                if (Aisle(face,anvil,floor) is { } aisle) return (face,aisle);
            }
            return (null,null);
        }
    }
}
