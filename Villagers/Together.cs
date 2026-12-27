using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #349. Several people of a camp build one house. Nobody brings what somebody else already has with them for it, and nobody
    // goes for a part that somebody else is on the way to.
    internal static class Together
    {
        internal const int Lot=48; // So many parts one of them takes along, so that the others have something to do too.
        internal static int Most(Building house) => house.Was==null ? 3 : 2; // So many people at one house, with the builder. At a new room a third one is only in the way (#434).

        // The parts for which nobody has anything with them yet. What somebody carries is for those that come first.
        internal static Piece[] Open(IEnumerable<Piece> missing,IEnumerable<KeyValuePair<string,int>> carried,IReadOnlyDictionary<string,string> used)
        {
            var pack=new Dictionary<string,int>();
            foreach (var (code,count) in carried) pack[code]=pack.GetValueOrDefault(code)+count;
            return missing.Where(p=>pack.Count==0 || !Load.Spend(p,pack,used)).ToArray();
        }

        // What somebody takes along. The builder also brings the blocks that they stand on, and the others only parts of the house.
        internal static Load Take(Building house,Plan plan,Piece[] missing,IEnumerable<KeyValuePair<string,int>> carried,int standing,IReadOnlyDictionary<string,int> chest,
            System.Func<string,int> stack,int? soil,System.Func<string,bool> grows,int most,bool lead)
        {
            IEnumerable<Piece> open=Open(missing,carried,house.Used);
            if (lead)
            {
                var all=Footholds.With(house.Order,plan,open.ToArray(),standing).ToList();
                // What the others are bringing may need some too.
                for (int short_=Footholds.Due(house.Order,plan,missing).Length-standing-all.Count(p=>p.Role==Footholds.Role);short_>0;short_--) all.Insert(0,Footholds.Piece(default));
                open=all;
            }
            return Load.Of(open,house.Used,chest,stack,plan.Style,soil,grows,most,Ringwork.OfWall(house.Plan));
        }

        // The parts that can come before somebody needs other blocks to stand on, without those that somebody goes for.
        internal static Piece[] Section(int[] order,Plan plan,Piece[] missing,IReadOnlyCollection<Piece> claimed)
        {
            if (order?.Any(n=>n<0)==true)
            {
                var gone=missing.ToHashSet(); var now=new HashSet<Piece>();
                foreach (int n in order.SkipWhile(n=>n<0 || !gone.Contains(plan.Pieces[n])))
                    if (n<0) break; else if (gone.Contains(plan.Pieces[n])) now.Add(plan.Pieces[n]);
                missing=missing.Where(now.Contains).ToArray();
            }
            missing=missing.Where(p=>!claimed.Contains(p)).ToArray();
            // #434. People sleep in the house that gets one more room. Nobody opens it before all that comes first is there, whoever carries it.
            int opens=Array.FindIndex(missing,p=>p.Goes);
            return opens>0 ? missing[..opens] : missing;
        }

        const int Ahead=16; // So many parts somebody leaves out for whoever has what they are made of.
        // Of those the ones that somebody can put down with what they have. They leave out what the others have with them.
        internal static IEnumerable<Piece> Usable(Piece[] section,System.Func<Piece,bool> can,System.Func<Piece,bool> has,IEnumerable<KeyValuePair<string,int>> carried,IReadOnlyDictionary<string,string> used,System.Func<Piece,bool> lost=null,bool kept=false)
        {
            var pack=new Dictionary<string,int>();
            foreach (var (code,count) in carried) pack[code]=pack.GetValueOrDefault(code)+count;
            var theirs=new HashSet<Piece>();
            if (pack.Count>0) foreach (var p in section.Where(p=>!p.Last && !p.Clears && !has(p)).Take(Ahead)) if (!Load.Spend(p,pack,used)) break; else theirs.Add(p);
            return Load.Usable(section.Where(p=>!theirs.Contains(p)),can,lost,kept);
        }
    }

    internal sealed partial class Construction
    {
        // Where the others stand who build here too. They can get away as well.
        internal Cell[] Others {get;init;}=Array.Empty<Cell>();
        Cell[] held;
        bool Frees(System.Func<Cell,Fill> then,Piece[] more,Cell exit)
        {
            if (Others.Length==0) return true;
            // Somebody in bed, or halfway over an edge, stands nowhere. What counts then is the ground beside them.
            var now=new Ground(fill);
            held??=Others.Select(o=>Ways.Sides(o).Prepend(o).FirstOrDefault(c=>!float.IsNaN(now.Feet(c)),o)).Where(o=>!float.IsNaN(now.Feet(o)) && ways(fill,Array.Empty<Piece>(),o).To(exit)!=null).ToArray();
            var ground=new Ground(then);
            return held.All(o=>!float.IsNaN(ground.Feet(o)) && ways(then,more,o).To(exit)!=null);
        }
        // Whether this part can still come when it is their turn. Somebody may have walked in since they set out, or closed the other way
        // out. Me is whoever puts it there.
        internal bool Safe(Piece piece,Cell exit,Cell me)
        {
            var takes=piece.Takes().ToHashSet(); var put=Put(piece);
            Fill Then(Cell c) => takes.Contains(c) ? put : fill(c);
            return !float.IsNaN(new Ground(Then).Feet(me)) && ways(Then,new[] {piece},me).To(exit)!=null && Frees(Then,new[] {piece},exit);
        }
    }
}
