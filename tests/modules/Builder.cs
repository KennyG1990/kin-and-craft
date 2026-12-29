using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // Whether the builder of the mod can put up a building, with the mod's own Rehearsal. Nothing is copied from it.
    internal static class Builder
    {
        internal static string[] Learn(Building b) => b.Parts.Values.Select(p=>p.Role).Where(r=>!Material.Known(r) && !Material.Spare(r)).Distinct().ToArray();

        // The nearest thing that the builder knows, or null for what nobody walks into. It shows whether the order of
        // work and the reach of an arm would do, once the builder can place everything.
        static Put Like(Put p,Shared shared)
        {
            if (Material.Known(p.Role)) return p;
            if (Material.Spare(p.Role)) return null;
            string kind=shared.Roles[p.Role].Fill switch
            {
                "solid" or "low" or "stairs" or "half" => "wall", _ when p.Role=="fence" => "window", "slope" or "valley" => "roof", "cap" => "ridge", "door" or "gate" => "door", "open" or "water" => null, _ => "chest"
            };
            if (kind=="door") return p.Role=="biggate" ? null : p with {Role="chest",Look=""};
            return kind==null ? null : new(p.At,kind,kind is "roof" or "ridge" or "chest" ? p.Side=="" ? "north" : p.Side : "");
        }

        static Ways From(System.Func<Cell,Fill> fill,IEnumerable<Piece> doors,Cell start,(int,int,int,int) edge) =>
            Check.Walk(fill,doors.Where(d=>d.Opens).Select(d=>(d.At,d.Side)),start,edge);
        static Fill Flat(Cell c) => c.Y<0 ? new(false,1) : new(true,float.NaN);

        // Two steps before a door to the outside. A plan of today takes the first door that it finds.
        static Cell Exit(Building b)
        {
            foreach (var j in b.Joins.Where(j=>j.B<0 && j.From.Cells[0].Y==0)) return Dir.Step(j.From.Cells[0],j.From.Side,2);
            return new(Check.Edge(b,3).West,0,Check.Edge(b,3).North);
        }

        // The same for a drawing.
        internal static Piece Stuck(Plan plan,out int left) => new Rehearsal(Flat,(f,d,s)=>From(f,d,s,(-6,-6,plan.Wide+5,plan.Deep+5))).Build(plan,plan.Front[1],out left);
        internal static bool Can(Plan plan) => new Rehearsal(Flat,(f,d,s)=>From(f,d,s,(-6,-6,plan.Wide+5,plan.Deep+5))).Build(plan,plan.Front[1],out _)==null;

        // #199. One more room for a house that stands.
        internal static bool Adds(Plan plan,Plan old) => Growth.Can(plan,old,Beside);

        // The same on ground that is not flat. Level is where somebody stands at a place.
        internal static bool Can(Plan plan,System.Func<int,int,int?> level,(int West,int North,int East,int South) edge) => Stuck(plan,level,edge,out _)==null;
        internal static Piece Stuck(Plan plan,System.Func<int,int,int?> level,(int West,int North,int East,int South) edge,out int left,System.Predicate<Cell> free=null,System.Func<Piece,int> rank=null) =>
            new Rehearsal(c=>c.Y<(level(c.X,c.Z) ?? 99) ? new(false,1) : new(true,float.NaN),Beside,free) {Rank=rank ?? (p=>p.Stage)}.Build(plan,plan.Front[1],out left);
        static Ways Beside(Plan p,System.Func<Cell,Fill> f,IEnumerable<Piece> d,Cell s) => From(f,d,s,(p.Corner.X-6,p.Corner.Z-6,p.Corner.X+p.Wide+5,p.Corner.Z+p.Deep+5));

        // #379. What somebody sees does not depend on the compass. Everything around them turned or mirrored, they see the same.
        internal static void Sight(System.Action<bool,string,IEnumerable<string>> say)
        {
            var bad=new List<string>(); int looks=0; var luck=new Random(379);
            var near=(from x in Enumerable.Range(-5,11) from y in Enumerable.Range(-3,10) from z in Enumerable.Range(-5,11) select new Cell(x,y,z)).ToArray();
            for (int land=0;land<300;land++)
            {
                double share=.04+.05*(land%5); float feet=land%2==0 ? 0 : .5f; var here=new Cell(luck.Next(-900,900),0,luck.Next(-900,900));
                var walls=near.Where(c=>!(c.X==0 && c.Z==0 && c.Y is 0 or 1) && luck.NextDouble()<share).ToArray();
                bool[] Seen(System.Func<Cell,Cell> to)
                {
                    Cell At(Cell c) => to(c) is var t ? new(here.X+t.X,here.Y+t.Y,here.Z+t.Z) : c;
                    var full=walls.Select(At).ToHashSet();
                    var work=new Construction(c=>full.Contains(c) ? new(false,1) : new(true,float.NaN),null);
                    return near.Select(c=>work.Sees(here,here.Y+feet,At(c))).ToArray();
                }
                var first=Seen(c=>c); looks+=first.Count(s=>s);
                foreach (var (name,to) in new (string,System.Func<Cell,Cell>)[] {("turned once",c=>new(-c.Z,c.Y,c.X)),("turned twice",c=>new(-c.X,c.Y,-c.Z)),("turned three times",c=>new(c.Z,c.Y,-c.X)),("mirrored",c=>new(-c.X,c.Y,c.Z))})
                    if (Seen(to) is var then && Enumerable.Range(0,near.Length).Where(n=>then[n]!=first[n]).ToArray() is {Length: >0} other)
                        bad.Add($"{name}, feet at {feet}: {other.Length} cells, such as {near[other[0]].X},{near[other[0]].Y},{near[other[0]].Z}");
            }
            say(bad.Count==0,$"{looks} times a builder sees a cell between blocks, and sees it too when everything is turned or mirrored",bad.Take(12).Prepend($"{bad.Count} of 1200 are different"));
        }

        // #197. The work of a builder from the first load to the last, with the mod's own rules for what they take along and what
        // comes next. Only walking and putting down are done here. Fetch says how much of a material comes into the chest when they
        // ask for it, and other(n) that somebody stands in the way at the n-th part, so that another one comes first.
        internal static string Work(Plan plan,System.Func<string,int> fetch,System.Func<int,bool> other=null,Cell? start=null,bool exact=false,bool late=false,Plan old=null)
        {
            Ways Around(System.Func<Cell,Fill> f,IEnumerable<Piece> d,Cell s) => From(f,d,s,(plan.Corner.X-6,plan.Corner.Z-6,plan.Corner.X+plan.Wide+5,plan.Corner.Z+plan.Deep+5));
            var exit=start ?? plan.Front[1];
            // #199. What stands already of the house that gets one more room.
            var before=old?.Pieces.Select(p=>(p.At,p.Role)).ToHashSet() ?? new(); var stood=plan.Pieces.Where(p=>before.Contains((p.At,p.Role))).ToArray();
            var stands=stood.ToHashSet();
            var built=(old?.Pieces ?? Array.Empty<Piece>()).Where(p=>!p.Floor).SelectMany(p=>p.Takes().Select(c=>(c,Construction.Put(p)))).ToDictionary(p=>p.c,p=>p.Item2);
            Fill Now(Cell c) => built.TryGetValue(c,out var h) ? h : Flat(c);
            // Under a bed that came first the ground stays as it is, as in Resident.Bare.
            Piece[] Left(VillageSample.Building b)
            {
                foreach (var p in plan.Pieces.Where(p=>p.Floor && !Now(p.At with {Y=p.At.Y+1}).Free)) stands.Add(p);
                return b.InOrder(plan).Where(p=>!stands.Contains(p)).ToArray();
            }
            var first=new Rehearsal(Flat,Beside);
            if ((old!=null ? Growth.Order(plan,stood,exit,Now,Beside) : first.Build(plan,exit,out _)==null ? first.Order : null) is not { } order) return "cannot be built at all";
            var house=new VillageSample.Building(Guid.NewGuid().ToString("N"),"home",Guid.NewGuid().ToString("N"),new(0,0,0,0),0,new()) {Order=order};
            var steps=new Dictionary<Cell,string>();
            // Another order for the rest, as in Resident.Rethink. Later: the parts where somebody stands.
            int[] Think(Piece[] later)
            {
                foreach (int wait in later==null ? new[] {0} : Rehearsal.Waits)
                {
                    var again=new Rehearsal(Now,Beside) {Later=later,Wait=wait};
                    if ((old!=null ? Growth.Order(plan,stands,exit,Now,Beside,steps:steps.Keys,later:later,wait:wait) : again.Build(plan,exit,out _,stands,steps.Keys)==null ? again.Order : null) is { } then) return then;
                }
                return null;
            }
            var chest=new Dictionary<string,int>(); int asked=0,parts=0,thought=0,lifted=0;
            // #308. A camp brings what its first house takes and some earth, and nothing comes after it.
            var later=new Dictionary<string,int>();
            if (exact)
            {
                (chest,later,var made)=Load.Brought(plan,house.InOrder(plan),0,game.Append("firewood").Append("drygrass").ToArray(),out _);
                house=house with {Used=made};
            }
            // They began before there was any earth, and stand on parts of the wall.
            if (exact && late && chest.Remove("packeddirt",out int earth)) later["packeddirt"]=earth;
            while (true)
            {
                var missing=Left(house);
                if (missing.Length==0) return steps.Count==0 ? null : $"leaves {steps.Count} blocks behind that they stood on";
                var load=Load.OrSwap(chest,steps.Select(s=>(s.Key,s.Value)).ToArray(),missing,(goods,standing)=>Load.Of(Footholds.With(house.Order,plan,missing,standing),house.Used,goods,_=>64,plan.Style),
                    c=>new Construction(Now,(f,more,from)=>Around(f,stands.Where(p=>p.Opens).Concat(more),from)).Take(exit,new[] {c},exit)!=null,
                    targets=>new Construction(Now,(f,more,from)=>Around(f,stands.Where(p=>p.Opens).Concat(more),from)).Unbury(exit,steps.Keys,targets,exit));
                if (load.Goods.Count==0 && !Load.Bare(house.Order,plan,missing,steps.Keys))
                {
                    if (load.Lacks.Count==0) return $"does not say what is missing, with {missing.Length} parts left";
                    if (later.Count>0) { foreach (var (code,count) in later) chest[code]=chest.GetValueOrDefault(code)+count; later.Clear(); continue; }
                    if (exact) return $"has not enough: {load.Wanting(c=>c)}, with {missing.Length} parts left and {string.Join(" ",steps.Values)} to stand on";
                    if (++asked>400) return $"asks for ever for {load.Wanting(c=>c)}, that is {string.Join(" ",load.Lacks.Keys.Select(k=>k+"="+(load.Kinds.GetValueOrDefault(k) ?? Goods(k.Split('.')[0]))))} and it uses {string.Join(" ",house.Used.Select(u=>u.Key+"="+u.Value))}";
                    foreach (string role in load.Lacks.Keys)
                        if ((load.Kinds.GetValueOrDefault(role) ?? Goods(role.Split('.')[0])) is { } code) chest[code]=chest.GetValueOrDefault(code)+Math.Max(1,fetch(code));
                    continue;
                }
                house=house with {Used=load.Used};
                var pack=new Dictionary<string,int>(load.Goods); int put=0; var me=exit;
                var unbury=new Queue<Cell>();
                foreach (var (code,count) in pack) if ((chest[code]-=count)<0) return $"takes {code} that is not there";
                while (true)
                {
                    missing=Left(house);
                    var usable=Load.Usable(missing,p=>p.Clears || Load.For(p,pack,house.Used)!=null && (p.Floor || p.Takes().All(c=>Now(c).Free))).Take(12).ToArray(); // What goes has to go first, as in Resident.Raise.
                    var work=new Construction(Now,(f,more,from)=>Around(f,stands.Where(p=>p.Opens).Concat(more),from));
                    // The blocks to stand on, as in Resident.Raise.
                    var due=Footholds.Due(house.Order,plan,missing);
                    var away=steps.Keys.Except(due).ToArray();
                    while (unbury.Count>0 && !steps.ContainsKey(unbury.Peek())) unbury.Dequeue();
                    bool peeling=false;
                    if (unbury.Count>0)
                    {
                        away=new[] {unbury.Peek()};
                        peeling=true;
                    }
                    else if (away.Length+usable.Length==0 && due.All(steps.ContainsKey))
                    {
                        var standingNow=steps.Select(s=>(s.Key,s.Value)).ToArray();
                        if (Load.Swap(standingNow,missing,pack,house.Used,c=>work.Take(me,new[] {c},exit)!=null) is { } lent)
                            away=new[] {lent};
                        else if (Load.SwapPath(standingNow,missing,pack,house.Used,targets=>work.Unbury(me,steps.Keys,targets,exit)) is { Length: >0 } peel)
                        {
                            foreach (var cell in peel) unbury.Enqueue(cell);
                            away=new[] {unbury.Peek()};
                            peeling=true;
                        }
                    }
                    if (away.Length>0 && work.Take(me,away,exit) is { } off)
                    {
                        if (unbury.Count>0 && unbury.Peek()==off.What.At) unbury.Dequeue();
                        me=off.From; built[off.What.At]=new(true,float.NaN);
                        steps.Remove(off.What.At,out string back); pack[back]=pack.GetValueOrDefault(back)+1;
                        if (++lifted>5000) return "carries blocks to stand on up and down for ever";
                        continue;
                    }
                    if (peeling) { unbury.Clear(); break; }
                    if (due.Where(c=>!steps.ContainsKey(c)).Select(Footholds.Piece).ToArray() is {Length: >0} up)
                        usable=Load.Stand(missing,pack,house.Used)!=null ? up[..1] : usable[..0];
                    if (usable.Length==0) break;
                    // Somebody stands there. They think of an order in which others come first, or wait until that one is gone.
                    if (other?.Invoke(parts)==true && usable[0].Role!=Footholds.Role) { parts++; if (Think(usable[..1]) is { } past) { house=house with {Order=past}; put++; } continue; } // They may have to fetch something else for it.
                    if (work.Next(me,usable.Take(1),exit) is not { } move)
                    {
                        // They think again, as in Resident.Rethink.
                        var then=Think(null);
                        if (++thought>40 || then==null || then.SequenceEqual(house.Order)) return $"is stuck with {missing.Length} parts left, and {(then==null ? "knows no other way" : thought>40 ? "thinks for ever" : "thinks of the same way")}. Next: {string.Join(", ",missing.Take(12).Select(p=>(p.Goes ? "away with the "+p.Look : p.Role+" "+p.Side)+$" at {p.At.X},{p.At.Y},{p.At.Z}"))}";
                        house=house with {Order=then};
                        continue;
                    }
                    me=move.From; put++; parts++;
                    if (move.What.Clears) { built[move.What.At]=new(true,float.NaN); stands.Add(move.What); continue; }
                    if (!move.What.Floor && move.What.Takes().FirstOrDefault(c=>!Now(c).Free) is var way && move.What.Takes().Any(c=>!Now(c).Free)) return $"puts a {move.What.Role} at {way.X},{way.Y},{way.Z}, where something stands";
                    string took=move.What.Role==Footholds.Role ? Load.Stand(missing,pack,house.Used) : Load.For(move.What,pack,house.Used); pack[took]--;
                    if (move.What.Role==Footholds.Role) { steps[move.What.At]=took; built[move.What.At]=Construction.Put(move.What); continue; }
                    foreach (var c in move.What.Takes()) built[c]=Construction.Put(move.What);
                    stands.Add(move.What);
                }
                if (put==0) return $"walks for nothing with {string.Join(" ",load.Goods.Select(g=>g.Value+" "+g.Key))}, {missing.Length} parts left";
                foreach (var (code,count) in pack) chest[code]+=count;
            }
        }
        static readonly string[] goods={"cobblestone-granite","glass-plain","slantedroofing-thatch-east-free","slantedroofingridge-thatch-ns-free","slantedroofingcornerinner-thatch-east-free",
            "slantedroofingcornerouter-thatch-east-free","door-solid-oak","bed-wood-head-north","chest-east","drygrass","firewood","planks-oak-ud"};
        // Something of the game that will do for a part.
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string,string> found=new();
        static string Goods(string role) => goods.FirstOrDefault(g=>Material.Fits(role,g)) ?? found.GetOrAdd(role,_=>game.Where(g=>Material.Fits(role,g))
            .OrderByDescending(g=>g.Split('-').Contains("thatch")).ThenByDescending(g=>g.Split('-').Any(w=>w is "oak" or "granite")).ThenBy(g=>g,StringComparer.Ordinal).FirstOrDefault());
        internal static string[] game=Array.Empty<string>();

        // How much of what a drawing needs, and how many blocks to stand on at the same time.
        internal static string Told(Plan plan)
        {
            var mind=new Rehearsal(Flat,(f,d,s)=>From(f,d,s,(-6,-6,plan.Wide+5,plan.Deep+5)));
            if (mind.Build(plan,plan.Front[1],out int left) is { } stuck) return $"{left} of {plan.Pieces.Length} parts are left, such as {stuck}";
            int now=0,most=0; var there=new HashSet<int>();
            foreach (int n in mind.Order.Where(n=>n<0)) most=Math.Max(most,now+=there.Add(n) ? 1 : there.Remove(n) ? -1 : 0);
            return $"{plan.Pieces.Length} parts, {most} blocks to stand on. "+string.Join(", ",plan.Pieces.GroupBy(p=>p.Kind).OrderByDescending(g=>g.Count()).Select(g=>$"{g.Key} {g.Count()} ({Goods(g.First().Role)})"));
        }

        // The same for a building of the library. Null too when nobody can build it.
        internal static string Finish(Building b,Shared shared,System.Func<string,int> fetch,System.Func<int,bool> other,out int most)
        {
            most=0;
            var plan=Plan.Read(Export.Plan(b,shared,b.Parts.Values.Where(p=>!Material.Spare(p.Role) && p.At.Y>=0).ToArray()));
            int west=b.Taken.Keys.Min(c=>c.X), north=b.Taken.Keys.Min(c=>c.Z);
            var exit=Exit(b); exit=new(exit.X-west,0,exit.Z-north);
            var mind=new Rehearsal(Flat,(f,d,s)=>From(f,d,s,(-6,-6,plan.Wide+5,plan.Deep+5)));
            if (mind.Build(plan,exit,out _)!=null) return null;
            int now=0; var there=new HashSet<int>();
            foreach (int n in mind.Order.Where(n=>n<0)) { now+=there.Add(n) ? 1 : there.Remove(n) ? -1 : 0; most=Math.Max(most,now); }
            return most==0 ? null : Work(plan,fetch,other,exit);
        }

        // Null when it can be built, or else what is left. With everything the builder only has to know new parts.
        internal static string Build(Building b,Shared shared,bool everything)
        {
            var parts=b.Parts.Values.Select(p=>everything ? Like(p,shared) : Material.Spare(p.Role) ? null : p).Where(p=>p!=null && p.At.Y>=0).ToArray();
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
                var doors=old.Where(p=>p.Role is "door" or "gate").Select(P).ToArray();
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
