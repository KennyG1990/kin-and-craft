using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #885. The order of a house says that somebody gets to every part when it is its turn. With several people one part may be left out for a moment, because somebody stands in the way
    // or is on the way to it. When others then build around it, nobody gets to it any more.
    internal sealed partial class Construction
    {
        (Cell Exit,Cell[] Cells)? reach;
        const int Wide=5; // From so far somebody can still reach a part.
        Cell[] Reach(Cell exit)
        {
            if (reach?.Exit!=exit) reach=(exit,ways(fill,Array.Empty<Piece>(),exit).Nearest().ToArray());
            return reach.Value.Cells;
        }

        // Whether somebody who starts at the exit can put this part in its place now.
        internal bool Gets(Piece part,Cell exit)
        {
            return Ready(new[] {part}).Any() && From(Reach(exit),part);
        }
        bool From(Cell[] cells,Piece part)
        {
            var ground=new Ground(fill); var takes=part.Takes().ToArray();
            return cells.Any(c=>Math.Abs(c.X-part.At.X)<=Wide && Math.Abs(c.Z-part.At.Z)<=Wide && Math.Abs(c.Y-part.At.Y)<=Wide+2 && ground.Feet(c) is var feet && !float.IsNaN(feet) &&
                !takes.Any(t=>t==c || t==c with {Y=c.Y+1} || t==c with {Y=c.Y-1}) && Sees(c,feet,part.At));
        }

        // Whether one of the parts that come before it would be out of reach as soon as this one stands.
        internal bool Shuts(Piece piece,IEnumerable<Piece> earlier,Cell exit)
        {
            if (piece.Clears || piece.Stage!=0) return false;
            var others=earlier.Where(p=>p!=piece && !p.Clears && p.Stage==0).ToArray();
            if (others.Length==0) return false;
            var takes=piece.Takes().ToHashSet(); var put=Put(piece);
            var then=new Construction(c=>takes.Contains(c) ? put : fill(c),(f,more,from)=>ways(f,more.Append(piece),from));
            // Only a part that goes where somebody walks can change how far they get, and then it may be about a place at the other end of the house. A look at that takes the longest.
            var cells=Reach(exit); bool way=cells.Any(c=>takes.Contains(c) || takes.Contains(c with {Y=c.Y+1}) || takes.Contains(c with {Y=c.Y+2}));
            return others.Any(p=>(way || Off(p,piece)<=Wide) && !then.From(way ? then.Reach(exit) : cells,p) && Gets(p,exit));
        }

        static int Off(Piece a,Piece b) => Math.Max(Math.Abs(a.At.X-b.At.X),Math.Abs(a.At.Z-b.At.Z));

        // When it has happened already: one of the parts that came too early goes, and comes again afterwards. Think finds an order for what is missing, given what stands and the ground.
        internal static (int[] Order,Piece Off)? Reopen(Plan plan,int[] order,Piece[] missing,Cell exit,Func<Cell,Fill> fill,Func<Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways> ways,Func<Piece[],Func<Cell,Fill>,int[]> think)
        {
            const int Tries=8, Looks=48;
            if (order==null) return null;
            var turn=order.Where(n=>n>=0 && n<plan.Pieces.Length).Select((n,i)=>(plan.Pieces[n],i)).ToDictionary(p=>p.Item1,p=>p.i);
            var gone=missing.ToHashSet(); var stands=plan.Pieces.Where(p=>!gone.Contains(p)).ToArray(); var now=new Construction(fill,ways);
            Func<Cell,Fill> Without(Piece off) { var takes=off.Takes().ToHashSet(); return c=>takes.Contains(c) ? new(true,float.NaN) : fill(c); }
            var ideas=(from part in missing.Where(p=>p.Stage==0 && !p.Clears && turn.ContainsKey(p)).Take(12).Where(p=>!now.Gets(p,exit)).Take(3)
                from off in stands.Where(p=>p.Stage==0 && !p.Clears && !p.Opens && turn.TryGetValue(p,out int at) && at>turn[part]).OrderBy(p=>Off(p,part)+Math.Abs(p.At.Y-part.At.Y)).ThenByDescending(p=>turn[p]).Take(Looks)
                where now.Next(exit,new[] {Growth.Away(off)},exit)!=null
                orderby new Construction(Without(off),ways).Gets(part,exit) ? 0 : 1, turn[part], Math.Max(Off(off,part),Math.Abs(off.At.Y-part.At.Y))<=2 ? 0 : 1, turn[off] descending select off).Distinct().Take(Tries);
            foreach (var off in ideas) if (think(stands.Where(p=>p!=off).ToArray(),Without(off)) is { } next) return (next,off);
            return null;
        }
    }
}
