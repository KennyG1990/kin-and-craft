using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // A door or gate that leads outside. Out is the cell in front of it.
    internal sealed record WayIn(Cell At,Cell Out,KnownRoom Room);

    // #229. Where a building meets the village. It is the door that guests would take, or the one that the player chose.
    internal static class Fronts
    {
        internal static IReadOnlyList<WayIn> Of(KnownBuilding b,System.Func<string,string> group,(int X,int Z) middle)
        {
            if (b.Shape==null) return Array.Empty<WayIn>();
            KnownRoom Room(RoomShape shape) => b.Rooms.First(r=>r.Shape==shape);
            double Off(Cell c) => Math.Sqrt(Math.Pow(c.X-middle.X,2)+Math.Pow(c.Z-middle.Z,2));
            var ways=b.Shape.Links.Where(l=>l.B<0 && l.Out!=null).Select(l=>new WayIn(l.At,l.Out.Value,Room(b.Shape.Rooms[l.A]))).ToList();
            // An opening without a door in it.
            foreach (var gap in b.Shape.Gaps.Where(g=>g.What=="door"))
                for (int f=0;f<4;f++)
                    if (b.Shape.Rooms.FirstOrDefault(r=>r.Floor.Contains(View.To(gap.At,f))) is { } inside) { ways.Add(new(gap.At,View.To(gap.At,View.Back(f)),Room(inside))); break; }
            // A roof on posts is open all around.
            if (ways.Count==0) return b.Shape.Rooms.SelectMany(r=>r.Floor.Select(c=>(r,c))).OrderBy(p=>Off(p.c)).ThenBy(p=>(p.c.X,p.c.Y,p.c.Z)).Take(1).Select(p=>new WayIn(p.c,p.c,Room(p.r))).ToArray();
            int low=ways.Min(w=>w.At.Y);
            return ways.OrderByDescending(w=>Is(w,b.Front)).ThenBy(w=>w.Room.Shape.Cover==Cover.Yard).ThenBy(w=>Rank(w.Room.Kind,group)).ThenBy(w=>w.At.Y>low+1).ThenBy(w=>Off(w.Out)).ThenBy(w=>(w.At.X,w.At.Y,w.At.Z)).ToArray();
        }

        internal static bool Is(WayIn way,int[] place) => place is {Length: 3} && way.At==new Cell(place[0],place[1],place[2]);

        // Guests come into the living room or the workshop. A door of a bedroom or a store is a back door, and so is the gate of a garden.
        static int Rank(string kind,System.Func<string,string> group) => kind switch
        {
            "home" or "livingroom" or "entrancehall" or "hallway" or "lobby" or "greathall" or "diningroom" or "tavern" => 0,
            "childrensroom" or "couplesbedroom" or "privatebedroom" or "sharedbedroom" => 3,
            null or "empty" or "yard" or "balcony" or "veranda" or "walk" => 2,
            _ => group(kind) switch {"community" or "work" => 0, "farm" or "storage" => 2, _ => 1}
        };
    }
}
