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
        // So many people at one house, with the builder. At a new room a third one is only in the way (#434). At a wall, where most of the work is earth, a fourth one still helps (#858).
        internal static int Most(Building house) => house.Plan==PondPlan.Name ? 1 : Ringwork.OfWall(house.Plan) ? 4 : house.Was==null ? 3 : 2;

        const int Least=6; // For less than that nobody walks to the house.
        // Whether there is something to do for one more. The builder levels the ground for a house alone. #858. The ditch and the bank are most of the
        // work at a wall, so there the others dig too. They need nothing for it, and what comes out of the ditch fills up the bank.
        internal static bool Welcome(string plan,Piece[] missing,System.Func<int> load) =>
            Ringwork.OfWall(plan) ? missing.Count(p=>p.Digs)>=Least || load()>=Least : missing.All(p=>!p.Ground) && load()>=Least;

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
            return Load.Of(open,house.Used,chest,stack,plan.Style,soil,grows,most,PondPlan.InRows(house.Plan),Glasshouse.Is(house.Plan));
        }

        // #434/#445. People sleep in the house that gets one more room. Nobody opens it before all that comes first is there, whoever carries it.
        internal static Piece[] Closed(Piece[] missing)
        {
            int opens=Array.FindIndex(missing,p=>p.Goes);
            return opens>0 ? missing[..opens] : missing;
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
            // Whoever carries the last part of a new room has not put it down yet. So what they go for still counts here. (#445)
            return Closed(missing).Where(p=>!claimed.Contains(p)).ToArray();
        }

        // #858. Whether somebody who has nothing to do for a moment waits elsewhere, because one of the next parts goes where they stand and the others may have nothing else to put down.
        // At a wall they always do. As long as somebody stands down in the ditch, nobody raises the bank that would close their way out.
        internal static bool InWay(string plan,Cell me,Piece[] missing) => Ringwork.OfWall(plan) || missing.Take(Soon).Any(p=>!p.Clears && p.Takes().Any(c=>c==me || c==me with {Y=me.Y+1}));
        const int Soon=24;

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

        // #559. Foothold cells that already have solid full-block footing count toward Due without fetching spare step blocks.
        internal static int EffectiveStanding(int[] order,Plan plan,IEnumerable<Piece> missing,IReadOnlyCollection<Cell> stand,System.Func<Cell,Fill> holds) =>
            stand.Count+Footholds.Due(order,plan,missing).Count(c=>!stand.Contains(c) && holds(c) is {Open: false,Top: 1});

        // True when the carried pack can either place a usable next piece/step or fill an open foothold.
        internal static bool Actionable(Building house,Plan plan,Piece[] missing,IReadOnlyCollection<Cell> stand,System.Func<Cell,Fill> holds,
            IReadOnlyDictionary<string,int> pack,IReadOnlyDictionary<string,string> used)
        {
            if (missing.Length==0 || pack.Count==0) return false;
            var due=Footholds.Due(house.Order,plan,missing);
            var up=due.Except(stand).Where(c=>holds(c) is not {Open: false,Top: 1}).ToArray();
            if (up.Length>0) return Load.Stand(missing,pack,used)!=null;
            return Load.Usable(Closed(missing),p=>p.Clears || Load.For(p,pack,used)!=null,null,PondPlan.InRows(house.Plan)).Any(p=>!p.Clears);
        }

        // Deterministic site + foothold signature so equal-count swaps never masquerade as unchanged work.
        internal static string SiteSignature(IEnumerable<Piece> missing,IEnumerable<Cell> steps)
        {
            string parts=string.Join(",",missing.Select(p=>$"{p.At.X}:{p.At.Y}:{p.At.Z}:{p.Kind}").OrderBy(s=>s,StringComparer.Ordinal));
            string feet=string.Join(",",steps.Select(c=>$"{c.X}:{c.Y}:{c.Z}").OrderBy(s=>s,StringComparer.Ordinal));
            return parts+"|"+feet;
        }

        internal static bool StaleLoadFault(int put,int taken,bool tired,bool resumed,bool another,int missingCount,bool hasHelper,int crewCount,
            string ladenSignature,string currentSignature) =>
            put+taken==0 && !tired && !resumed && !another && missingCount>0 && !hasHelper && crewCount==0 &&
            ladenSignature!=null && ladenSignature==currentSignature;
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
