using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #225. Blocks that a builder stands on to get higher, and takes away again. They are in the order of a building: a
    // number below zero is a place for such a block. The first time it goes there, and the next time it comes away.
    internal static class Footholds
    {
        internal const string Role="step";
        internal const int Highest=7;
        const int Edge=8, Span=128;

        internal static int Number(Plan plan,Cell c) => -1-(c.X-plan.Corner.X+Edge+Span*(c.Z-plan.Corner.Z+Edge+Span*(c.Y-plan.Corner.Y+Edge)));
        internal static Cell Place(Plan plan,int number)
        {
            int n=-1-number;
            return new(n%Span-Edge+plan.Corner.X,n/Span/Span-Edge+plan.Corner.Y,n/Span%Span-Edge+plan.Corner.Z);
        }
        internal static Piece Piece(Cell at) => new(at,Role);

        // All places where such a block stands at some time.
        internal static Cell[] Places(int[] order,Plan plan) => (order ?? Array.Empty<int>()).Where(n=>n<0).Distinct().Select(n=>Place(plan,n)).ToArray();

        // Those that have to stand now, before the first part that is missing. The lowest one first.
        internal static Cell[] Due(int[] order,Plan plan,IEnumerable<Piece> missing)
        {
            if (order==null || !order.Any(n=>n<0)) return Array.Empty<Cell>();
            var due=new List<int>();
            foreach (int n in Before(order,plan,missing).Now) if (n<0 && !due.Remove(n)) due.Add(n);
            return due.Select(n=>Place(plan,n)).ToArray();
        }
        static (IEnumerable<int> Now,IEnumerable<int> Later) Before(int[] order,Plan plan,IEnumerable<Piece> missing)
        {
            var gone=missing.ToHashSet();
            int next=Array.FindIndex(order,n=>n>=0 && gone.Contains(plan.Pieces[n]));
            return next<0 ? (order,Array.Empty<int>()) : (order[..next],order[next..]);
        }

        // What is missing, and before a part each block that somebody needs to stand on and has not brought yet. So many
        // of them stand already.
        internal static IEnumerable<Piece> With(int[] order,Plan plan,IReadOnlyCollection<Piece> missing,int standing)
        {
            if (order==null || !order.Any(n=>n<0)) { foreach (var p in missing) yield return p; yield break; }
            var gone=missing.ToHashSet();
            var (now,later)=Before(order,plan,missing);
            var up=Due(order,plan,missing).Select(c=>Number(plan,c)).ToHashSet();
            int most=standing;
            for (;most<up.Count;most++) yield return Piece(Place(plan,up.First()));
            foreach (int n in later)
                if (n>=0) { if (gone.Contains(plan.Pieces[n])) yield return plan.Pieces[n]; }
                else if (!up.Remove(n))
                {
                    up.Add(n);
                    if (up.Count>most) { most=up.Count; yield return Piece(Place(plan,n)); }
                }
        }
    }

    internal sealed partial class Construction
    {
        // The next of these blocks to take away, the highest first. They do not stand on it, and get back to the exit.
        internal Move? Take(Cell me,IReadOnlyCollection<Cell> steps,Cell exit)
        {
            var ground=new Ground(fill);
            var cells=ways(fill,Array.Empty<Piece>(),me).Nearest().Where(c=>!float.IsNaN(ground.Feet(c))).ToArray();
            foreach (var step in steps.OrderByDescending(s=>s.Y).ThenBy(s=>Math.Abs(s.X-me.X)+Math.Abs(s.Z-me.Z)))
            {
                Fill Then(Cell c) => c==step ? new(true,float.NaN) : fill(c);
                foreach (var cell in cells)
                    if (!(cell.X==step.X && cell.Z==step.Z) && Sees(cell,ground.Feet(cell),step) && ways(Then,Array.Empty<Piece>(),cell).To(exit)!=null && Frees(Then,Array.Empty<Piece>(),exit)) return new(Footholds.Piece(step),cell) {Away=true};
            }
            return null;
        }

        // #829. Takes down higher footholds from the top until one of targets can be taken away.
        // Returns the ordered peel sequence ending in a target cell, or null if no sequence reaches any target.
        internal Cell[] Unbury(Cell me, IReadOnlyCollection<Cell> steps, IReadOnlyCollection<Cell> targets, Cell exit)
        {
            if (steps.Count == 0 || targets.Count == 0) return null;
            var left = steps.ToHashSet();
            var want = targets.Where(left.Contains).ToHashSet();
            if (want.Count == 0) return null;
            var removed = new List<Cell>();
            var cur = me;
            Fill Now(Cell c) => left.Contains(c) ? fill(c) : steps.Contains(c) ? new(true, float.NaN) : fill(c);
            while (left.Count > 0)
            {
                var work = new Construction(Now, ways) { Others = Others };
                var hit = want.Where(left.Contains).ToArray();
                if (hit.Length == 0) return null;
                if (work.Take(cur, hit, exit) is { } got)
                {
                    removed.Add(got.What.At);
                    return removed.ToArray();
                }
                var above = left.Except(hit).ToArray();
                if (above.Length == 0 || work.Take(cur, above, exit) is not { } off) return null;
                left.Remove(off.What.At);
                removed.Add(off.What.At);
                cur = off.From;
            }
            return null;
        }

        // Where to put blocks to stand on, the lowest first, when nobody reaches any of these parts from anywhere. The
        // place is as low as possible, and as many parts as possible are in reach from there. Null when nothing helps.
        internal Cell[] Climb(IReadOnlyCollection<Piece> ready,Cell exit,System.Predicate<Cell> free)
        {
            var ground=new Ground(fill);
            var all=ways(fill,Array.Empty<Piece>(),exit).Everywhere().Keys.Where(c=>ground.Feet(c)-c.Y<=.25f).ToArray();
            var at=all.ToLookup(c=>(c.X,c.Z));
            bool Open(Cell c) => fill(c).Free;
            bool Room(Cell foot,int high) => foot!=exit && Enumerable.Range(0,high).All(h=>free(foot with {Y=foot.Y+h})) && Enumerable.Range(0,high+2).All(h=>Open(foot with {Y=foot.Y+h}));
            static IEnumerable<Cell> Column(Cell foot,int high) => Enumerable.Range(0,high).Select(h=>foot with {Y=foot.Y+h});
            // The columns beside this one that lead up to it, with as few blocks as possible.
            Cell[] Stair(Cell from,int level,Cell[] before)
            {
                Cell[] best=null;
                foreach (var side in Ways.Sides(from))
                    foreach (var foot in at[(side.X,side.Z)])
                    {
                        if (before.Any(b=>b.X==foot.X && b.Z==foot.Z) || foot.Y>level) continue;
                        int rise=level-1-foot.Y;
                        if (rise<=0) return Array.Empty<Cell>();
                        if (rise>Footholds.Highest || !Room(foot,rise)) continue;
                        var column=Column(foot,rise).ToArray();
                        if (Stair(foot,level-1,before.Append(foot).ToArray()) is { } more && (best==null || more.Length+column.Length<best.Length)) best=more.Concat(column).ToArray();
                    }
                return best;
            }
            const float far=Arm+1;
            var near=all.Where(c=>ready.Any(p=>Math.Abs(p.At.X-c.X)<far && Math.Abs(p.At.Z-c.Z)<far)).ToArray();
            for (int high=1;high<=Footholds.Highest;high++)
            {
                var places=near.Where(c=>Room(c,high)).Select(c=>(Foot:c,Sees:ready.Count(p=>!p.Takes().Any(t=>t.X==c.X && t.Z==c.Z && t.Y>=c.Y && t.Y<=c.Y+high+1) && Sees(c with {Y=c.Y+high},c.Y+high,p.At))))
                    .Where(c=>c.Sees>0).OrderByDescending(c=>c.Sees).ThenBy(c=>Math.Abs(c.Foot.X-exit.X)+Math.Abs(c.Foot.Z-exit.Z)).ThenBy(c=>c.Foot.X).ThenBy(c=>c.Foot.Z);
                foreach (var (foot,_) in places.Take(12))
                {
                    if (Stair(foot,foot.Y+high,new[] {foot}) is not { } more) continue;
                    var steps=more.Concat(Column(foot,high)).OrderBy(c=>c.Y).ToArray();
                    var them=steps.ToHashSet();
                    Fill Then(Cell c) => them.Contains(c) ? new(false,1) : fill(c);
                    var stand=foot with {Y=foot.Y+high};
                    if (ways(Then,Array.Empty<Piece>(),exit).To(stand)!=null && new Construction(Then,ways).Next(stand,ready.ToArray(),exit)!=null) return steps;
                }
            }
            return null;
        }
    }
}
