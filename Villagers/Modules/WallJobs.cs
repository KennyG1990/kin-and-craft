using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #540. A wall of a kit as work for a builder, one job after the other. What lies below the walk comes from the ground inside, and what is above it from the walk
    // of the piece before. The check of the modules builds in this order too.
    internal static class WallJobs
    {
        internal sealed record Job(Ramparts.Section S,bool Upper,Put[] Parts,Cell From,string Drawing,Plan Plan)
        {
            // What has to come first, for each piece of the plan.
            internal Func<Piece,int> Rank => p=>S.Rank(p.At,p.Role) is var r and not 0 ? r : p.Stage;
        }

        // Stands is what of the wall is there already, and grows with each job. Land is everything else. Lost says to what nobody gets, and then no more jobs follow.
        internal static IEnumerable<Job> Of(Ramparts.Ring ring,Shared shared,Func<Cell,Fill> land,Func<int,int,(int Stand,int Water)?> ground,(int West,int North,int East,int South) edge,
            Dictionary<Cell,Put> stands,Action<string> lost,IReadOnlyDictionary<string,string[]> style=null)
        {
            Fill Now(Cell c) => stands.TryGetValue(c,out var p) ? Construction.Put(new(p.At,p.Role,p.Side,p.Look)) : land(c);
            var doors=new List<(Cell,string)>();
            var full=ring.Sections.Where(o=>!o.Narrow).ToArray(); var others=full.SelectMany(o=>o.Feet.Keys).ToHashSet();
            if (Behind(ring,ring.Sections[0],ground) is not { } start) { lost("nobody gets behind the gate"); yield break; }
            foreach (var s in ring.Order)
                foreach (bool upper in new[] {false,true})
                {
                    var parts=s.Parts.Where(p=>s.Upper(p.At)==upper).ToArray();
                    if (parts.Length==0) continue;
                    var home=OnFoot.Walk(Now,doors,start,edge).Everywhere();
                    // A narrow wall goes up and down with the ground.
                    double mx=s.Feet.Keys.Average(k=>k.X), mz=s.Feet.Keys.Average(k=>k.Z), my=s.Narrow ? s.Feet.Values.Average(f=>f.Stand) : s.At.Y;
                    // The ends of the walk, or right behind them where the neighbour is not there yet.
                    var ends=s.Narrow ? new() : s.M.Ports.SelectMany(p=>p.Cells.SelectMany(c=>new[] {c,Dir.Step(c,Dir.Back(p.Side)),Dir.Step(c,p.Side)})).Select(s.Placed.To).ToHashSet();
                    bool Under(Cell c) => Enumerable.Range(2,3).Any(up=>stands.ContainsKey(c with {Y=c.Y+up})); // Nobody begins below a walk that is there already, or they are shut in there.
                    bool Fits(Cell c) => upper ? ends.Contains(c) : !s.Feet.ContainsKey((c.X,c.Z)) && ring.Inside.Contains((c.X,c.Z)) && !full.Any(o=>c.Y>o.At.Y+1 && o.Feet.ContainsKey((c.X,c.Z)));
                    int Better(Cell c) => upper ? 0 : Under(c) ? 2 : (s.Narrow || !s.Piece.Water) && others.Contains((c.X,c.Z)) ? 1 : 0;
                    var from=home.Keys.Where(Fits).OrderBy(Better).ThenBy(c=>!upper && s.Piece?.Kind=="stub" && s.Foot is { } foot ? Math.Abs(c.X-foot.X)+Math.Abs(c.Z-foot.Z)+Math.Abs(c.Y-foot.Y) : 0)
                        .ThenBy(c=>(c.X-mx)*(c.X-mx)+(c.Z-mz)*(c.Z-mz)+Math.Abs(c.Y-my)*2).ThenBy(c=>c.X).ThenBy(c=>c.Z).Cast<Cell?>().FirstOrDefault();
                    if (from is not { } at) { lost($"nobody gets to {(upper ? "the walk of" : "the foot of")} {s.Name}"); yield break; }
                    var (drawing,plan)=Draw(s,parts,at,style);
                    yield return new(s,upper,parts,at,drawing,plan);
                    foreach (var p in parts) foreach (var c in p.Takes(shared.Roles[p.Role])) stands[c]=p;
                    doors.AddRange(parts.Where(p=>Kit.Opens(p.Role)).Select(p=>(p.At,p.Side)));
                }
        }

        // Its levels count from where the builder stands before, or from the lowest part when that is lower.
        static (string,Plan) Draw(Ramparts.Section s,Put[] parts,Cell from,IReadOnlyDictionary<string,string[]> style)
        {
            var pieces=parts.Select(p=>new Piece(p.At,p.Role,p.Side,p.Look)).ToArray();
            var corner=new Cell(Math.Min(pieces.Min(p=>p.At.X),from.X),Math.Min(pieces.Min(p=>p.At.Y),from.Y),Math.Min(pieces.Min(p=>p.At.Z),from.Z));
            Cell To(Cell c) => new(c.X-corner.X,c.Y-corner.Y,c.Z-corner.Z);
            string name=s.Kind is "gate" or "narrow-gate" ? Ringwork.WallGate : Ringwork.WallPiece;
            string drawing=Plan.Draw(name,pieces.Select(p=>p with {At=To(p.At)}).ToArray(),new[] {To(from)},To(from),style,way:Plan.Here);
            return (drawing,Plan.Read(drawing).Moved(corner));
        }

        // The closest place inside, where no wall comes.
        static Cell? Behind(Ramparts.Ring ring,Ramparts.Section s,Func<int,int,(int Stand,int Water)?> ground)
        {
            double mx=s.Feet.Keys.Average(c=>c.X), mz=s.Feet.Keys.Average(c=>c.Z); var taken=ring.Sections.SelectMany(o=>o.Feet.Keys).ToHashSet();
            return ring.Inside.Where(c=>!taken.Contains(c)).Select(c=>(c.X,c.Z,G: ground(c.X,c.Z))).Where(c=>c.G is {Water: 0}).Select(c=>new Cell(c.X,c.G.Value.Stand,c.Z))
                .OrderBy(c=>(c.X-mx)*(c.X-mx)+(c.Z-mz)*(c.Z-mz)).ThenBy(c=>c.X).ThenBy(c=>c.Z).Cast<Cell?>().FirstOrDefault();
        }
    }
}
