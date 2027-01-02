using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample.Library;

namespace VillageSample
{
    // #875. When a trade of a community that nobody owns wants a building out of the pattern book, and what follows from it. Without game types, so that all of it can be checked offline.
    // A new workshop keeps the name of the open shelter (see Membership.Occupy): people work in the last one of that name that stands, so they move by themselves once it is finished,
    // and as long as it is not they stay where they are.
    internal static class ClosedShop
    {
        // Nobody asks for one as long as this is off, and it is off until somebody has watched a move in the game. Ready: the trades for which every step that can be checked without the game is checked (tests/modules, --do moves).
        // Not ready: the cook, the butcher, the builder and the arborist have no shelter that they could move out of. All potteries of the book are too large for one of the three rough lands of the check. The glassmaker takes the furnace apart after every fire, and nobody has seen yet
        // where the glass falls between walls. A breeder looks after one trough only, and nobody leads animals from one pen to another.
        internal static bool On=false;
        internal static readonly HashSet<string> Ready=new() {"baker","smith"};

        internal sealed record Move(string Duty,string Plan,string Purpose,string Main,params string[] Chests);
        internal static readonly Move[] Moves=
        {
            new("baker","bakehouse","closed workshop for baker","oven","supply","store"), new("smith","smithy","closed workshop for smith","anvil","yard","bench","store"),
            new("glass","glassworks","closed workshop for glass","bloomery","supply","store"), new("potter","kiln","closed workshop for potter","pit","supply","store"),
            new("breeder","pen","stable","manger","supply")
        };
        internal const int Days=2; // So long they work in the open one first.

        // What somebody wants next, or null. Trades: those that live there. Works: whether somebody works in this building. Crowded: whether no more animals fit into it. Due: whether they may think of a building with this name again.
        internal static Move Wants(IReadOnlyCollection<string> trades,IEnumerable<Building> buildings,double hour,double day,Predicate<Building> works,Predicate<Building> crowded,Predicate<string> due,Predicate<string> ready=null)
        {
            var all=(buildings ?? Array.Empty<Building>()).Where(b=>!b.Quit && !b.Razes).ToArray();
            // Since: an older save does not know it, and then it was long ago.
            return Moves.FirstOrDefault(m=>(ready ?? (d=>On && Ready.Contains(d)))(m.Duty) && trades.Contains(m.Duty) && due(m.Plan) && all.Where(b=>b.Plan==m.Plan).ToArray() is [{ Done: true, Pattern: null } open] &&
                (hour-open.Since>=Days*day || hour<open.Since) && works(open) && (m.Duty!="breeder" || crowded(open)));
        }

        // Where the trade works in this building: the station, and a chest for each use, the nearest ones first. Null when something is not there.
        internal static (Cell Main,Cell[] Chests)? Places(Move move,Plan plan,bool near)
        {
            var main=move.Main=="pit" ? plan.Pits.Select(p=>p with {Y=p.Y+1}).ToArray() : plan.Pieces.Where(p=>p.Role==move.Main).Select(p=>p.At).ToArray(); // The flame cell of a kiln.
            if (main.Length==0) return null;
            var chests=plan.Pieces.Where(p=>p.Role=="chest").Select(p=>p.At).ToArray();
            if (near) chests=chests.OrderBy(c=>Math.Abs(c.X-main[0].X)+Math.Abs(c.Z-main[0].Z)+4*Math.Abs(c.Y-main[0].Y)).ToArray(); // Not on another floor, when there is a choice.
            return chests.Length<move.Chests.Length ? null : (main[0],chests);
        }

        // Why nobody could work there, or null: they stand on level ground beside each thing that they use.
        internal static string Unfit(Move move,Plan plan)
        {
            if (Places(move,plan,true) is not { } places) return "something that the trade needs is not in there";
            var (main,chests)=places; var trade=Trade.All[move.Duty]; Site At(Cell c) => new(c.X,c.Y,c.Z,0);
            var full=plan.Pieces.Where(p=>!p.Opens).SelectMany(p=>p.Takes()).ToHashSet(); var pits=plan.Pits.ToHashSet();
            bool Foot(Site s) => new Cell(s.X,s.Y,s.Z) is var c && !full.Contains(c) && !full.Contains(c with {Y=c.Y+1}) && (c.Y==0 ? !pits.Contains(c with {Y=-1}) : full.Contains(c with {Y=c.Y-1}));
            // The stations beside the main one are the nearest of their kind, as in TradePlaces.Settle.
            var used=trade.Stations.Where(s=>s.Kind!="floor").Select(s=>plan.Pieces.Where(p=>p.Role==s.Kind).Select(p=>p.At).OrderBy(c=>Math.Abs(c.X-main.X)+Math.Abs(c.Z-main.Z)+Math.Abs(c.Y-main.Y)).Select(c=>(Cell?)c).FirstOrDefault()).ToArray();
            if (used.Any(u=>u==null)) return "something that the trade needs is not in there";
            foreach (var c in used.Select(u=>u.Value).Concat(chests.Take(move.Chests.Length)))
            {
                if (!TradePlaces.Near(trade,At(c),At(main))) return "what the trade needs stands too far apart";
                if (move.Duty=="smith" ? SmithShop.Stand(At(c),At(main),Foot).Face==null : !Ways.Sides(c).Any(s=>Foot(At(s)))) return "there is no place to stand beside everything";
            }
            if (move.Duty=="smith" && !Ways.Sides(main).Any(s=>Foot(At(s)) && SmithShop.Aisle(At(s),At(main),Foot)!=null)) return "there is no place to stand at the anvil";
            if (move.Main!="pit") return Ways.Sides(main).Any(s=>Foot(At(s))) ? null : $"there is no place to stand at the {move.Main}";
            // The potter stands two steps from the fire. Nothing that burns is close to it, and no rain falls into it.
            if (!new[] {(1,0),(-1,0),(0,1),(0,-1)}.Any(d=>Enumerable.Range(1,2).All(n=>Foot(new(main.X+d.Item1*n,main.Y,main.Z+d.Item2*n,0))))) return "there is no place to stand at the kiln";
            if (plan.Pieces.FirstOrDefault(p=>!Masonry.Must(p.Kind) && p.Takes().Any(c=>Math.Abs(c.X-main.X)+Math.Abs(c.Y-main.Y)+Math.Abs(c.Z-main.Z)<3)) is { } near) return $"{Material.Name(near.Role,1)} would burn beside the kiln";
            return plan.Pieces.Any(p=>Material.Roof(p.Role) && p.At.X==main.X && p.At.Z==main.Z) ? null : "rain falls into the kiln";
        }

        // What of a building comes out of their packs, because nobody there makes it: the things that stand inside. Sold: what the game has.
        internal static Dictionary<string,int> Brings(Plan plan,string[] sold,out string[] none)
        {
            var inside=plan.Pieces.Where(p=>PatternBook.Thing(p.Role) && !Handwork.Can(p.Role)).ToArray();
            var (first,then,_)=Load.Brought(plan,inside,0,sold,out none);
            first.Remove("packeddirt"); // That is to stand on, and the builder has some.
            foreach (var (code,count) in then) first[code]=first.GetValueOrDefault(code)+count;
            return first;
        }
        // It comes when the walls and the roof are there. Before that it would only fill the chest that those come out of.
        internal static bool Stands(IEnumerable<Piece> missing) => missing.All(p=>!Material.Frame(p.Role) && !p.Floor && !p.Ground && !p.Goes);

        // All that speaks against this building for them, or null. Without lies nobody counts stones.
        internal static string Against(string purpose,Plan plan,IReadOnlyDictionary<string,int> lies) => (Moves.FirstOrDefault(m=>m.Purpose==purpose) is { } move ? Unfit(move,plan) : null) ?? (lies==null ? null : Stony(plan,lies));
        // Why their land does not give enough stone for this building, or null.
        internal static string Stony(Plan plan,IReadOnlyDictionary<string,int> lies) => Masonry.Needed(plan,lies)!=null ? null : $"it takes {plan.Pieces.Count(p=>Masonry.Must(p.Kind))} blocks of cobblestone, and there is not enough stone and clay around";
    }
}
