using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #199. A house gets one more room. The larger house is drawn as a whole, and what stands of it already is done. Where the
    // roofs meet and where the new doorway comes, parts of the old house go first.
    internal static class Growth
    {
        internal const string Role="old";
        internal static Piece Away(Piece was) => new(was.At,Role,"",was.Role);

        // This house, on the place of the other one, with what has to go of that one.
        internal static Plan Over(this Plan plan,Plan old,string name=null)
        {
            var now=plan.Pieces.Where(p=>!p.Floor && !p.Ground).ToDictionary(p=>p.At,p=>p.Role);
            return plan.With(old.Pieces.Where(p=>!p.Floor && !p.Ground && p.Role!=Role && now.GetValueOrDefault(p.At)!=p.Role).Select(Away),name);
        }

        // Where it stands, so that its front door is where the one of the old house is.
        internal static Plan Onto(this Plan plan,int turn,Plan old)
        {
            var there=plan.Turned(turn); var (a,b)=(old.Front[0],there.Front[0]);
            return there.Moved(new(a.X-b.X,a.Y-b.Y,a.Z-b.Z));
        }

        // The order for somebody who works on it while people live there, or null. Best all new walls stand before the old ones are
        // opened. In a wide room nobody gets to the roof from outside, so then the doorway comes first, or everything.
        internal static int[] Order(Plan plan,IReadOnlyCollection<Piece> standing,Cell exit,Func<Cell,Fill> ground,Func<Plan,Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways> ways,Predicate<Cell> free=null,IEnumerable<Cell> steps=null,IReadOnlyCollection<Piece> later=null,int wait=0)
        {
            var gone=plan.Pieces.Where(p=>p.Goes).Select(p=>p.At).ToHashSet();
            bool keepClosed=later!=null && later.Count>0 && !standing.Any(p=>p.Goes); // #445
            var hold=keepClosed ? later.Concat(plan.Pieces.Where(p=>p.Goes)).Distinct().ToArray() : later;
            for (int way=0;way<3;way++)
            {
                int Rank(Piece p) => p.Stage!=0 ? p.Stage>0 ? p.Stage+9 : p.Stage :
                    p.Goes ? way==2 || way==1 && !Material.Roof(p.Look) ? 0 : 2 : gone.Contains(p.At) ? 3 : 1;
                var mind=new Rehearsal(ground,ways,free) {Rank=Rank,Later=hold,Wait=wait};
                if (mind.Build(plan,exit,out _,standing,steps)==null) return mind.Order;
                if (keepClosed) return null;
            }
            return null;
        }

        // #454. The order in which somebody takes a house down: the furniture, then everything from the top. Its doors open for as long as they
        // stand. Null when somebody would get stuck.
        internal static int[] Raze(Plan plan,Plan old,IReadOnlyCollection<Piece> gone,Cell exit,Func<Cell,Fill> ground,Func<Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways> ways,Predicate<Cell> free=null,IEnumerable<Cell> steps=null)
        {
            var doors=old.Pieces.Where(p=>p.Opens).ToArray();
            // What is in the ground around the last boards comes when they are gone, also when it looks as if it were there already.
            if (plan.Pieces.Any(p=>p.Goes && Boards(p.Look) && !gone.Contains(p))) gone=gone.Where(p=>p.Goes).ToArray();
            int Rank(Piece p) => !p.Goes ? 3 : Boards(p.Look) ? 2 : Material.Frame(p.Look) ? 1 : p.Look is "door" or "gate" ? 1 : 0;
            var mind=new Rehearsal(ground,(fill,more,from)=>ways(fill,more.Concat(doors.Where(d=>!fill(d.At).Free)),from),free) {Rank=Rank};
            return mind.Build(plan,exit,out _,gone,steps)==null ? mind.Order : null;
        }

        internal static bool Boards(string look) => look is "woodfloor" or "stonefloor";

        // Whether somebody could do it on a meadow, with everything of the old house in its place.
        internal static bool Can(Plan plan,Plan old,Func<Plan,Func<Cell,Fill>,IEnumerable<Piece>,Cell,Ways> ways)
        {
            old=old.Moved(new(0,0,0)); plan=plan.Onto(0,old);
            var there=new Dictionary<Cell,Fill>();
            foreach (var p in old.Pieces.Where(p=>!p.Floor)) foreach (var c in p.Takes()) there[c]=Construction.Put(p);
            var whole=plan.Over(old);
            var have=old.Pieces.Select(p=>(p.At,p.Role)).ToHashSet();
            return Order(whole,whole.Pieces.Where(p=>have.Contains((p.At,p.Role))).ToArray(),whole.Front[1],
                c=>there.TryGetValue(c,out var f) ? f : c.Y<0 ? new(false,1) : new(true,float.NaN),ways)!=null;
        }
    }
}
