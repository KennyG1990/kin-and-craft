using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #349. Several people build one house, each of them with the mod's own rules. Whoever is done first acts next, so what one of
    // them decided is old when they get there. Minutes: how long it takes, as good as anybody can tell without the game.
    internal static class Crew
    {
        const string Soil="soil-medium-none"; // What comes out of the ditch.
        sealed class Hand
        {
            internal int Number; internal Cell Me; internal double Clock; internal Dictionary<string,int> Pack; internal Construction.Move? Goes; internal int Put; internal double Waits;
        }

        // #858. Level: how high the land lies there. Rows and steps are for a piece of the wall, whose ditch and bank they all dig and raise. Alone: only the builder does that. Stays: they wait wherever they stand. Few: five logs lie in the chest, and five more come each minute.
        const int Few=5;
        [ThreadStatic] internal static int lifts; // How often they needed a block to stand on.
        internal static string Work(Plan plan,int people,int seed,out double minutes,bool sleeper=false,Plan old=null,System.Func<int,int,int?> level=null,System.Func<Piece,int> rows=null,bool steps_=true,bool alone=false,bool stays=false,bool few=false)
        {
            var dice=new Random(seed); minutes=0;
            Fill Flat(Cell c) => c.Y<(level==null ? 0 : level(c.X,c.Z) ?? 99) ? new(false,1) : new(true,float.NaN);
            Ways Around(System.Func<Cell,Fill> f,IEnumerable<Piece> d,Cell s) =>
                Check.Walk(f,d.Where(p=>p.Opens).Select(p=>(p.At,p.Side)),s,(plan.Corner.X-6,plan.Corner.Z-6,plan.Corner.X+plan.Wide+5,plan.Corner.Z+plan.Deep+5));
            // Somebody who helped is asleep in a bed beside the house. There is no ground where they lie. The other one hangs over an edge.
            var bed=new Cell(plan.Corner.X-4,0,plan.Corner.Z+plan.Deep/2); var asleep=sleeper ? new[] {bed,new Cell(plan.Corner.X+plan.Wide+3,3,plan.Corner.Z)} : Array.Empty<Cell>();
            // #434. What stands already of the house that gets one more room.
            var before=old?.Pieces.Select(p=>(p.At,p.Role)).ToHashSet() ?? new(); var stood=plan.Pieces.Where(p=>before.Contains((p.At,p.Role))).ToArray();
            var exit=level==null ? plan.Front[1] : new Ground(Flat).Stand(plan.Front[1]); var stands=stood.ToHashSet(); var steps=new Dictionary<Cell,string>();
            var built=(old?.Pieces ?? Array.Empty<Piece>()).Where(p=>!p.Floor).SelectMany(p=>p.Takes().Select(c=>(c,Construction.Put(p)))).ToDictionary(p=>p.c,p=>p.Item2);
            Fill Now(Cell c) => built.TryGetValue(c,out var h) ? h : sleeper && c==bed ? new(false,float.NaN) : Flat(c);
            Rehearsal Think(System.Func<Cell,Fill> land,bool lift=false) => rows==null ? new(land,Around) : new(land,Around,_=>steps_ || lift) {Rank=rows};
            var mind=Think(Flat); int digs=plan.Pieces.Count(p=>p.Digs);
            if ((old!=null ? Growth.Order(plan,stood,exit,Now,(_,f,more,from)=>Around(f,more,from)) : mind.Build(plan,exit,out _)==null ? mind.Order : null) is not { } order) return "cannot be built at all";
            var house=new VillageSample.Building(Guid.NewGuid().ToString("N"),rows==null ? "home" : plan.Name,Guid.NewGuid().ToString("N"),new(0,0,0,0),0,new()) {Order=order};
            var (chest,later,made)=Load.Brought(plan,house.InOrder(plan).Where(p=>!stands.Contains(p)).ToArray(),digs,Builder.game.Append("firewood").Append("drygrass").ToArray(),out _);
            house=house with {Used=made};
            var short_=few ? chest.Where(c=>c.Key.Contains("log") && c.Value>Few).ToDictionary(c=>c.Key,c=>c.Value-Few) : new(); foreach (string log in short_.Keys) chest[log]=Few;
            int hours=0; // How often some have come.
            var crew=Enumerable.Range(0,people).Select(n=>new Hand {Number=n,Me=exit,Clock=n*20}).ToArray(); // The others come a little later.
            Piece[] Left()
            {
                foreach (var p in plan.Pieces.Where(p=>p.Floor && !Now(p.At with {Y=p.At.Y+1}).Free)) stands.Add(p);
                return house.InOrder(plan).Where(p=>!stands.Contains(p)).ToArray();
            }
            int thought=0, idle=0; lifts=0;
            for (int turn=0;turn<20000;turn++)
            {
                var hand=crew.OrderBy(h=>h.Clock).First(); var others=crew.Where(h=>h!=hand).ToArray(); bool lead=hand.Number==0;
                minutes=hand.Clock/60;
                for (;hours<(int)minutes;hours++) foreach (string log in short_.Keys.ToArray()) { int more=Math.Min(Few,short_[log]); chest[log]+=more; short_[log]-=more; if (more>0) idle=0; }
                if (idle>40*people) return $"nobody gets on any more, with {Left().Length} parts left: {string.Join(", ",Left().Take(4).Select(p=>$"{p.Kind} at {p.At.X} {p.At.Y} {p.At.Z}"))}, and {string.Join(" ",chest.Where(c=>c.Value>0).Select(c=>c.Value+" "+c.Key))} in the chest, {steps.Count} steps. {string.Join(". ",crew.Select(h=>$"{h.Number} at {h.Me} with {(h.Pack==null ? "nothing" : string.Join(" ",h.Pack.Select(p=>p.Value+" "+p.Key)))}"))}";
                var missing=Left();
                if (missing.Length==0 && steps.Count==0) return crew.Any(h=>Around(Now,stands.Where(p=>p.Opens),h.Me).To(exit)==null) ? "leaves somebody inside" : null;
                Construction At(Hand h) => new(Now,(f,more,from)=>Around(f,stands.Where(p=>p.Opens).Concat(more),from)) {Others=crew.Where(o=>o!=h).Select(o=>o.Me).Concat(asleep).ToArray()};
                if (hand.Pack==null)
                {
                    // At the chest. The builder brings what they all stand on.
                    Load Of(IReadOnlyDictionary<string,int> goods,int standing) => Together.Take(house,plan,missing,others.Where(o=>o.Pack!=null).SelectMany(o=>o.Pack),standing,goods,_=>64,digs==0 ? null : missing.Count(p=>p.Digs),null,Together.Lot,lead);
                    // #308. What they stand on may be what the next part is made of.
                    var load=lead ? Load.OrSwap(chest,steps.Select(s=>(s.Key,s.Value)).ToArray(),missing,Of,c=>At(hand).Take(exit,new[] {c},exit)!=null) : Of(chest,0);
                    // #858. Whoever helps comes for the ground too, with nothing in their pack.
                    bool ground=!lead && missing.Any(p=>p.Ground);
                    if (ground && (alone || !Together.Welcome(house.Plan,missing,()=>load.Goods.Values.Sum()))) { hand.Clock+=5; continue; }
                    if (!(ground && missing.Any(p=>p.Digs)) && load.Goods.Count==0 && !(lead && Load.Bare(house.Order,plan,missing,steps.Keys)) && !(lead && steps.Keys.Except(Footholds.Due(house.Order,plan,missing)).Any())) // What they stood on may be all the wood that is left.
                    {
                        if (later.Count>0 && others.All(o=>o.Pack==null)) { foreach (var (code,count) in later) chest[code]=chest.GetValueOrDefault(code)+count; later.Clear(); continue; }
                        hand.Clock+=5; idle++; 
                        continue;
                    }
                    house=house with {Used=load.Used};
                    foreach (var (code,count) in load.Goods) if ((chest[code]-=count)<0) return $"takes {code} that is not there";
                    (hand.Pack,hand.Put,hand.Waits)=(new(load.Goods),0,0);
                    hand.Clock+=12+dice.Next(4); 
                    continue;
                }
                var work=At(hand);
                if (hand.Goes is { } move)
                {
                    // They are there now, unless somebody closed the way meanwhile.
                    hand.Goes=null;
                    if (Around(Now,stands.Where(p=>p.Opens),hand.Me).To(move.From)==null) { hand.Clock+=2; idle++; continue; }
                    hand.Me=move.From;
                    if (move.What==null)
                    {
                        foreach (var (code,count) in hand.Pack) chest[code]=chest.GetValueOrDefault(code)+count;
                        if (hand.Put>0) idle=0;
                        hand.Pack=null; hand.Clock+=8;
                        continue;
                    }
                    if (move.Away)
                    {
                        if (work.Take(hand.Me,new[] {move.What.At},exit) is null) { hand.Clock++; idle++; continue; }
                        built[move.What.At]=new(true,float.NaN); steps.Remove(move.What.At,out string back); hand.Pack[back]=hand.Pack.GetValueOrDefault(back)+1; hand.Put++; hand.Clock+=1.5; idle=0;
                        continue;
                    }
                    if (move.What.Takes().Any(c=>others.Any(o=>o.Me==c || o.Me with {Y=o.Me.Y+1}==c)) || !work.Safe(move.What,exit,hand.Me)) { hand.Clock++; idle++; continue; }
                    if (move.What.Clears) { built[move.What.At]=new(true,float.NaN); stands.Add(move.What); hand.Clock+=2.2; hand.Put++; hand.Waits=0; idle=0; if (move.What.Digs) hand.Pack[Soil]=hand.Pack.GetValueOrDefault(Soil)+1; continue; }
                    if (!move.What.Floor && move.What.Takes().Any(c=>!Now(c).Free)) return $"puts a {move.What.Role} where something stands";
                    if ((move.What.Role==Footholds.Role ? Load.Stand(missing,hand.Pack,house.Used) : Load.For(move.What,hand.Pack,house.Used)) is not { } took) { hand.Clock++; idle++; continue; }
                    if (move.What.Role==Footholds.Role) { hand.Pack[took]--; steps[move.What.At]=took; } else Load.Spend(move.What,hand.Pack,house.Used);
                    foreach (var c in move.What.Takes()) built[c]=Construction.Put(move.What);
                    if (move.What.Role!=Footholds.Role) stands.Add(move.What);
                    hand.Put++; hand.Clock+=(move.What.Floor ? 2.2 : 1.4); hand.Waits=0; idle=0;
                    continue;
                }
                // What comes next?
                var pack=hand.Pack; foreach (string none in pack.Where(p=>p.Value<=0).Select(p=>p.Key).ToArray()) pack.Remove(none);
                var claimed=others.Where(o=>o.Goes?.What!=null).Select(o=>o.Goes.Value.What).ToArray();
                bool Has(Piece p) => p.Clears || Load.For(p,pack,house.Used)!=null;
                var usable=Together.Usable(Together.Section(house.Order,plan,missing,claimed),Has,Has,others.Where(o=>o.Pack!=null).SelectMany(o=>o.Pack),house.Used,null,Ringwork.OfWall(house.Plan)).Take(12).Where(p=>!p.Takes().Any(c=>others.Any(o=>o.Me==c || o.Me with {Y=o.Me.Y+1}==c))).ToArray();
                Construction.Move? next=null; bool waits=claimed.Length>0;
                if (lead)
                {
                    var due=Footholds.Due(house.Order,plan,missing);
                    var away=steps.Keys.Except(due).ToArray(); var up=due.Where(c=>!steps.ContainsKey(c)).Select(Footholds.Piece).ToArray();
                    if (away.Length+up.Length+usable.Length==0 && Load.Swap(steps.Select(s=>(s.Key,s.Value)),missing,pack,house.Used,c=>work.Take(hand.Me,new[] {c},exit)!=null) is { } lent) away=new[] {lent};
                    if (away.Length>0) next=work.Take(hand.Me,away,exit);
                    if (next==null && up.Length>0) usable=Load.Stand(missing,pack,house.Used)!=null && !up[0].Takes().Any(c=>others.Any(o=>o.Me==c || o.Me with {Y=o.Me.Y+1}==c)) ? up[..1] : usable[..0];
                }
                else if (Footholds.Due(house.Order,plan,missing).Any(c=>!steps.ContainsKey(c))) usable=usable[..0]; // The builder does that.
                if (next==null && usable.Length>0)
                {
                    next=work.Next(hand.Me,usable.Take(1),exit) ?? work.Next(hand.Me,usable,exit);
                    if (next==null && lead && !waits && others.All(o=>o.Goes==null))
                    {
                        var again=Think(Now);
                        var then=old!=null ? Growth.Order(plan,stands,exit,Now,(_,f,more,from)=>Around(f,more,from),steps:steps.Keys) : again.Build(plan,exit,out int left,stands,steps.Keys)==null ? again.Order : null;
                        if (then==null && old==null && Think(Now,true) is var up_ && up_.Build(plan,exit,out _,stands,steps.Keys)==null) (then,lifts)=(up_.Order,lifts+1); // #861. As in the mod, with a block to stand on when nothing else helps.
                        if (++thought>60) return "thinks again for ever";
                        if (then!=null && !then.SequenceEqual(house.Order)) { house=house with {Order=then}; hand.Clock+=2; continue; }
                    }
                }
                // #434. Until the new walls stand nobody opens the house that people sleep in.
                if (next is { What: { Goes: true } wall } && missing.TakeWhile(p=>p!=wall).FirstOrDefault(p=>!p.Goes && !claimed.Contains(p)) is { } open) return $"opens the old house at {wall.At} while a {open.Role} of the new room is missing at {open.At}";
                if (next is { } go) { hand.Goes=go; hand.Clock+=Math.Max(.3,(Math.Abs(go.From.X-hand.Me.X)+Math.Abs(go.From.Z-hand.Me.Z)+Math.Abs(go.From.Y-hand.Me.Y))/2.5)+dice.NextDouble(); continue; }
                // Somebody else carries what comes next. After a while they bring theirs back, and take something else.
                if (others.Any(o=>o.Pack!=null) && hand.Waits<(rows==null ? hand.Pack.Values.Sum()>0 ? 8 : 0 : missing.Any(p=>!p.Clears && Has(p)) ? 25 : 1) && (rows==null || stays || hand.Me==exit || !Together.InWay(house.Plan,hand.Me,missing))) { hand.Waits+=2; hand.Clock+=2; continue; }
                if (Around(Now,stands.Where(p=>p.Opens),hand.Me).To(exit)==null) return $"walls in number {hand.Number}, with {missing.Length} parts left";
                hand.Goes=new(null,exit); hand.Clock+=4;
            }
            return $"is not done after all these turns, with {Left().Length} parts left";
        }
    }
}
