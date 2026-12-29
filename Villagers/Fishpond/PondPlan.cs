using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #703. How people wall off a bay. One row of loose stone goes from shore to shore, with the gate in it at the surface. Nobody gets across an open
    // gate, so on the side of the pond stand two piers with a plank between them, a little higher than the wall. From there the fisher works too.
    internal static class PondPlan
    {
        internal const string Wall="pondwall", Gate="fishgate", Name="fishpond";
        internal const int Down=3; // From the top of the wall they reach three blocks down. The piers hold on to the wall, so they need not go any deeper.
        internal const string Walls="kinandcraft:kuapa-", Gates="kinandcraft:makaha-", Stone=Walls+"loose-whole-*", Slots=Gates+"standard-clear-north";

        // Everything that is put down. First: whether they begin at the first column of the wall, or at its other end.
        internal static Piece[] Pieces(Bay bay,int top)
        {
            var all=new List<Piece>(); var gate=bay.Wall[bay.Gate];
            for (int n=0;n<bay.Wall.Length;n++)
            {
                var (x,z,deep)=bay.Wall[n];
                for (int y=top-deep+1;y<=top;y++) all.Add(n==bay.Gate && y==top ? new(new(x,y,z),Gate,bay.Along ? "north" : "east") : new(new(x,y,z),Wall));
            }
            return all.ToArray();
        }
        // Where the piers stand, and the plank between them. Deep: how deep the water is there.
        internal static Piece[] Bridge(Bay bay,int top,Func<int,int,int?> deep)
        {
            var (gx,gz,_)=bay.Wall[bay.Gate]; var all=new List<Piece>();
            (int X,int Z) At(int along) => bay.Along ? (gx+along,gz+bay.Side) : (gx+bay.Side,gz+along);
            foreach (int along in new[] {-1,1}) { var (x,z)=At(along); for (int y=top-Math.Min(Down,deep(x,z) ?? 0)+1;y<=top+1;y++) all.Add(new(new(x,y,z),Wall)); }
            var (px,pz)=At(0); all.Add(new(new(px,top+1,pz),"deck"));
            return all.ToArray();
        }

        // The bay with its gate where the piers leave the pond in one piece, or null when there is no such place. Depth is that of BaySearch.
        internal static Bay Fit(Bay bay,int top,Func<int,int,int?> depth)
        {
            foreach (int n in bay.Gates)
            {
                var at=bay with {Gate=n}; var g=at.Wall[n];
                var stands=Pieces(at,top).Concat(Bridge(at,top,depth)).ToDictionary(p=>p.At,p=>p.Role);
                Matter At(int x,int y,int z) => stands.TryGetValue(new(x,y,z),out var role) ? role==Gate ? new(Matter.Gate) : new(Matter.Solid,1,1) :
                    y>top ? new(Matter.Air) : y>top-(depth(x,z) ?? 0) ? new(Matter.Sea) : new(Matter.Solid,.05f,3);
                var pond=PondScan.Look(new[] {(g.X,top,g.Z)},at.Along,At);
                if (pond.Problem=="" && pond.Volume>=bay.Volume*.9) return at;
            }
            return null;
        }

        // The order of the work: column by column away from where they begin, each from the bed of the sea up. The one behind the gate and the piers come before
        // the one of the gate, because nobody sees down there any more when that stands. Over the plank they get to the rest, and the gate itself comes last.
        internal static Func<Piece,int> Rows(Bay bay,bool first)
        {
            int last=bay.Wall.Length-1, gate=first ? bay.Gate : last-bay.Gate;
            var place=Enumerable.Range(0,last+1).ToDictionary(n=>(bay.Wall[n].X,bay.Wall[n].Z),n=>first ? n : last-n);
            return p=>p.Role==Gate ? 10*(last+2) : p.Role=="deck" ? 10*gate+4 : !place.TryGetValue((p.At.X,p.At.Z),out int n) ? 10*gate+2 : n==gate+1 ? 10*gate+1 : n==gate ? 10*gate+3 : 10*n;
        }

        // Where they can stand on the shore at one end of the wall before they begin, the closest place first. Stand: whether somebody can stand there.
        internal static IEnumerable<Cell> Shores(Bay bay,int top,bool first,Func<int,int,int,bool> stand)
        {
            var (x,z,_)=first ? bay.Wall[0] : bay.Wall[^1]; int back=first ? -1 : 1;
            foreach (var (along,off) in new[] {(1,0),(1,1),(1,-1),(2,0)})
                foreach (int y in new[] {top+1,top+2})
                {
                    var c=bay.Along ? new Cell(x+along*back,y,z+off) : new Cell(x+off,y,z+along*back);
                    if (stand(c.X,c.Y,c.Z)) { yield return c; break; }
                }
        }
        // #844. Where somebody can stand on the shore to close a hole in it, the closest place first.
        internal static IEnumerable<Cell> Beside((int X,int Y,int Z)[] hole,int top,Func<int,int,int,bool> stand)
        {
            var columns=hole.Select(p=>(p.X,p.Z)).ToHashSet(); const int near=2;
            int Far(int x,int z) => columns.Min(c=>Math.Abs(c.X-x)+Math.Abs(c.Z-z));
            return from c in (from x in Enumerable.Range(columns.Min(c=>c.X)-near,columns.Max(c=>c.X)-columns.Min(c=>c.X)+2*near+1)
                    from z in Enumerable.Range(columns.Min(c=>c.Z)-near,columns.Max(c=>c.Z)-columns.Min(c=>c.Z)+2*near+1) where !columns.Contains((x,z)) select (X:x,Z:z,Far:Far(x,z)))
                where c.Far<=near orderby c.Far,c.X,c.Z
                from y in new[] {top+1,top+2} where stand(c.X,y,c.Z) select new Cell(c.X,y,c.Z);
        }
        // They close it from where they stand outwards, each column from the bed of the sea up.
        internal static Func<Piece,int> Outward(Plan plan)
        {
            var from=plan.Front[1]; int low=plan.Pieces.Min(p=>p.At.Y);
            return p=>64*(Math.Abs(p.At.X-from.X)+Math.Abs(p.At.Z-from.Z))+p.At.Y-low;
        }

        // Buildings where the parts come in rows, and in no other order.
        internal static bool InRows(string plan) => plan==Name || Ringwork.OfWall(plan);

        internal static (string Drawing,Plan Plan) Draw(Piece[] pieces,Cell from,IReadOnlyDictionary<string,string[]> style=null)
        {
            var corner=new Cell(Math.Min(pieces.Min(p=>p.At.X),from.X),Math.Min(pieces.Min(p=>p.At.Y),from.Y),Math.Min(pieces.Min(p=>p.At.Z),from.Z));
            Cell To(Cell c) => new(c.X-corner.X,c.Y-corner.Y,c.Z-corner.Z);
            string drawing=Plan.Draw(Name,pieces.Select(p=>p with {At=To(p.At)}).ToArray(),new[] {To(from)},To(from),style,way:Plan.Here);
            return (drawing,Plan.Read(drawing).Moved(corner));
        }
    }
}
