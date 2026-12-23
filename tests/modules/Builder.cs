using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // Whether the builder of the mod can put up a building, with the mod's own Rehearsal. Nothing is copied from it.
    internal static class Builder
    {
        internal static readonly HashSet<string> Today=new() {"wall","window","roof","ridge","door","bed","chest"};

        internal static string[] Learn(Building b) => b.Parts.Values.Select(p=>p.Role).Where(r=>!Today.Contains(r)).Distinct().ToArray();

        // The nearest thing that the builder knows, or null for what nobody walks into. It shows whether the order of
        // work and the reach of an arm would do, once the builder can place everything.
        static Put Like(Put p,Shared shared)
        {
            if (Today.Contains(p.Role)) return p;
            string kind=shared.Roles[p.Role].Fill switch
            {
                "solid" or "low" or "stairs" => "wall", _ when p.Role=="fence" => "window", "slope" or "valley" => "roof", "cap" => "ridge", "door" or "gate" => "door", "open" or "water" => null, _ => "chest"
            };
            if (kind=="door") return p.Role=="biggate" ? null : p with {Role="chest",Look=""};
            return kind==null ? null : new(p.At,kind,kind is "roof" or "ridge" or "chest" ? p.Side=="" ? "north" : p.Side : "");
        }

        static Ways From(System.Func<Cell,Fill> fill,IEnumerable<Piece> doors,Cell start,(int,int,int,int) edge) =>
            Check.Walk(fill,doors.Where(d=>d.Role=="door").Select(d=>(d.At,d.Side)),start,edge);
        static Fill Flat(Cell c) => c.Y<0 ? new(false,1) : new(true,float.NaN);

        // Two steps before a door to the outside. A plan of today takes the first door that it finds.
        static Cell Exit(Building b)
        {
            foreach (var j in b.Joins.Where(j=>j.B<0 && j.From.Cells[0].Y==0)) return Dir.Step(j.From.Cells[0],j.From.Side,2);
            return new(Check.Edge(b,3).West,0,Check.Edge(b,3).North);
        }

        // Null when it can be built, or else what is left. With everything the builder only has to know new parts.
        internal static string Build(Building b,Shared shared,bool everything)
        {
            var parts=b.Parts.Values.Select(p=>everything ? Like(p,shared) : p).Where(p=>p!=null && p.At.Y>=0).ToArray();
            var plan=Plan.Read(Export.Plan(b,shared,parts));
            var edge=Check.Edge(b,5);
            int west=b.Taken.Keys.Min(c=>c.X), north=b.Taken.Keys.Min(c=>c.Z);
            var exit=Exit(b); exit=new(exit.X-west,0,exit.Z-north);
            var stuck=new Rehearsal(Flat,(f,d,s)=>From(f,d,s,(edge.West-west,edge.North-north,edge.East-west,edge.South-north))).Build(plan,exit,out int left);
            return stuck==null ? null : $"{left} of {plan.Pieces.Length} pieces are left, such as {stuck.Role} at {stuck.At.X},{stuck.At.Y},{stuck.At.Z}";
        }

        // One more room beside a house that stands: walls and roof but for a gap, the gap from outside, then the doorway, then the
        // furniture. Null when that works.
        internal static string Grow(Building before,Building after,Shared shared)
        {
            var old=before.Parts.Values.Select(p=>Like(p,shared)).Where(p=>p is {At.Y:>=0}).ToHashSet();
            var now=after.Parts.Values.Select(p=>Like(p,shared)).Where(p=>p is {At.Y:>=0}).ToHashSet();
            foreach (var set in new[] {old,now}) foreach (var p in set.ToArray()) { set.Remove(p); set.Add(p with {Look=""}); }
            var gone=old.Except(now).ToArray(); var more=now.Except(old).ToArray();
            var room=after.Modules[^1];
            var door=after.Joins.First(j=>j.B==after.Modules.Count-1);
            var way=door.From.Cells.SelectMany(c=>new[] {c,Dir.Step(c,"up")}).ToHashSet();
            var edge=Check.Edge(after,5);
            Piece P(Put p) => new(p.At,p.Role,p.Side);
            // Where the gap can be: in an outer wall of the new room, with a free cell on both sides.
            var gaps=more.Where(p=>p.At.Y==0 && p.Role is "wall" or "window" && room.Rim(p.At.X,p.At.Z)).Where(p=>more.Any(q=>q.At==Dir.Step(p.At,"up") && q.Role is "wall" or "window"))
                .Where(p=>Dir.All.Any(d=>!now.Any(q=>q.At.Y<2 && (q.At with {Y=0}==Dir.Step(p.At,d) || q.At with {Y=0}==Dir.Step(p.At,Dir.Back(d)))) && !after.Modules.Any(m=>m.Over(Dir.Step(p.At,d).X,Dir.Step(p.At,d).Z)) && room.Over(Dir.Step(p.At,Dir.Back(d)).X,Dir.Step(p.At,Dir.Back(d)).Z)))
                .OrderBy(p=>Math.Abs(p.At.X-door.From.Cells[0].X)+Math.Abs(p.At.Z-door.From.Cells[0].Z)).ToArray();
            string why="there is no place for a gap in its outer walls";
            foreach (var gap in gaps.Take(1).Concat(gaps.Skip(gaps.Length/2).Take(1)).Concat(gaps.TakeLast(1)).Distinct())
            {
                var cells=new Dictionary<Cell,Fill>();
                foreach (var p in old) foreach (var c in P(p).Takes()) cells[c]=Construction.Put(P(p));
                Fill Now(Cell c) => cells.TryGetValue(c,out var f) ? f : Flat(c);
                var doors=old.Where(p=>p.Role=="door").Select(P).ToArray();
                Ways Through(System.Func<Cell,Fill> f,IEnumerable<Piece> also,Cell s) => From(f,doors.Concat(also),s,edge);
                // The edge of the old roof that is in the way goes first. What closes the doorway stays.
                var shut=gone.Where(p=>way.Contains(p.At) || p.Role=="window").ToArray();
                foreach (var p in gone.Except(shut)) cells.Remove(p.At);
                var last=more.Where(p=>P(p).Last || way.Contains(p.At) || shut.Any(s=>s.At==p.At)).ToArray();
                var close=more.Where(p=>p.At==gap.At || p.At==Dir.Step(gap.At,"up")).ToArray();
                // Two steps outside the gap, so nobody closes themself in.
                var step=Dir.All.Select(d=>Dir.Step(gap.At,d)).First(c=>!after.Modules.Any(m=>m.Over(c.X,c.Z)));
                bool Stage(IEnumerable<Put> parts,Cell exit)
                {
                    var list=parts.ToArray();
                    if (list.Length==0) return true;
                    var plan=Of(list.Select(P).ToArray());
                    if (new Rehearsal(Now,Through).Build(plan,exit,out int left) is { } stuck) { why=$"{left} of {list.Length} pieces are left, such as {stuck.Role} at {stuck.At.X},{stuck.At.Y},{stuck.At.Z}"; return false; }
                    foreach (var p in plan.Pieces) foreach (var c in p.Takes()) cells[c]=Construction.Put(p);
                    return true;
                }
                if (!Stage(more.Except(last).Except(close),step) || !Stage(close,step)) continue;
                foreach (var p in shut) cells.Remove(p.At);
                if (Stage(last,Exit(before))) return null;
            }
            return why;
        }

        static readonly System.Reflection.FieldInfo pieces=typeof(Plan).GetField("<Pieces>k__BackingField",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        // Pieces of a plan that are not a whole building, so without the edges that a plan file has.
        static Plan Of(Piece[] some)
        {
            var plan=Plan.Read("""{"name":"stage","signs":{},"levels":[["."]]}""");
            pieces.SetValue(plan,some);
            return plan;
        }
    }
}
