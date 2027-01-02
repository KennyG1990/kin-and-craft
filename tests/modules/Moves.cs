using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #875. The way of a trade from its open shelter into a closed workshop of the pattern book, as far as it can be walked without the game: they think of one, find a place for it, gather and make
    // what it takes, build it, put the things in, and find their places there. In every style for the land.
    internal static class Moves
    {
        static readonly Dictionary<string,int> rich=new() {["stone-granite"]=4000,["clay-blue"]=500}, poor=new() {["stone-granite"]=56,["clay-blue"]=12}, none=new();
        static readonly Func<int,int,int?>[] lands={(x,z)=>5,(x,z)=>5+(x&7)/6,(x,z)=>5+(x+z&15)/9};
        static Architect Mind(Shared shared,IReadOnlyDictionary<string,Module> modules,Style s,int taste) => new(shared,modules,s,Patterns.Stony,taste,Builder.Can,new(),Builder.Adds,Look.Of(s,taste%5,taste*16+1));

        internal static void Told(string json,Shared shared,IReadOnlyDictionary<string,Module> modules,Style[] every,Blocks blocks,ParallelOptions few,Action<bool,string,IEnumerable<string>> say)
        {
            var lands=every.Where(s=>s.Land).ToArray(); var book=new PatternBook(json,shared,modules);

            // First how long one search takes, with nothing known before, and alone on this thread.
            var slow=new List<(string What,double Seconds,double Held,double Sum)>();
            foreach (var move in ClosedShop.Moves)
            {
                GC.Collect(); GC.WaitForPendingFinalizers(); long held=GC.GetTotalMemory(true), most=held, sum=GC.GetAllocatedBytesForCurrentThread(); var done=false; var watch=Stopwatch.StartNew();
                var look=Task.Run(async ()=>{ while (!done) { most=Math.Max(most,GC.GetTotalMemory(false)); await Task.Delay(20); } });
                var ideas=Mind(shared,modules,lands[0],7).Patterns(new(json,shared,modules),Purposes.Of(move.Purpose),null,null,p=>ClosedShop.Against(move.Purpose,p,rich)).Take(4).ToArray();
                slow.Add(($"{Purposes.Of(move.Purpose).Called} ({ideas.Length} ideas)",watch.Elapsed.TotalSeconds,0,(GC.GetAllocatedBytesForCurrentThread()-sum)/1048576.0)); done=true; look.Wait();
                slow[^1]=slow[^1] with {Held=(most-held)/1048576.0};
            }
            foreach (var s in slow) Console.WriteLine($"     {s.What}: {s.Seconds:0.0} s, at most {s.Held:0} MB more held at once, {s.Sum:0} MB used and given back in all");
            say(slow.All(s=>s.Seconds<10 && s.Held<300),$"a search in the book for four ideas takes at most {slow.Max(s=>s.Seconds):0.0} s and {slow.Max(s=>s.Held):0} MB",slow.Where(s=>s.Seconds>=10 || s.Held>=300).Select(s=>s.What));

            foreach (var move in ClosedShop.Moves)
            {
                var purpose=Purposes.Of(move.Purpose); var bad=new ConcurrentBag<string>(); var told=new ConcurrentBag<string>(); var used=new ConcurrentDictionary<string,byte>(); var left=new ConcurrentDictionary<string,string>(); var fits=new ConcurrentDictionary<(string,int),byte>(); int places=0, all=0;
                Parallel.ForEach(from s in lands from taste in new[] {3,58} select (s,taste),few,j=>
                {
                    var why=new Dictionary<string,string>();
                    var ideas=Mind(shared,modules,j.s,j.taste).Patterns(book,purpose,null,why,p=>ClosedShop.Against(move.Purpose,p,rich)).ToArray();
                    foreach (var (name,w) in why) left[name]=w;
                    if (ideas.Length==0) bad.Add($"{j.s.Name}, taste {j.taste}: no idea");
                    // A large workshop does not fit everywhere, and they think of the next one then. So each kind of ground needs a place for one of them.
                    var room=new bool[Moves.lands.Length];
                    foreach (var idea in ideas)
                    {
                        string which=$"{idea.Pattern}, {j.s.Name}, taste {j.taste}"; used.TryAdd(idea.Pattern,0); System.Threading.Interlocked.Increment(ref all);
                        void Bad(string what) => bad.Add($"{which}: {what}");
                        foreach (string w in Check.Of(idea.House,shared,blocks).Wrong) Bad(w);
                        var plan=idea.Plan; var order=new Rehearsal(c=>c.Y<0 ? new(false,1) : new(true,float.NaN),(p,f,d,s)=>Check.Walk(f,d.Where(q=>q.Opens).Select(q=>(q.At,q.Side)),s,(p.Corner.X-6,p.Corner.Z-6,p.Corner.X+p.Wide+5,p.Corner.Z+p.Deep+5)));
                        if (order.Build(plan,plan.Front[1],out _)!=null) { Bad("nobody can finish it"); continue; }
                        // The things come when the walls and the roof stand. So none of them may be in the way before that.
                        var row=order.Order.Where(n=>n>=0).Select(n=>plan.Pieces[n]).ToArray(); int last=Array.FindLastIndex(row,p=>Material.Frame(p.Role) || p.Floor), first=Array.FindIndex(row,p=>PatternBook.Thing(p.Role) && !Handwork.Can(p.Role));
                        if (first<last || first<0) Bad($"{row[Math.Max(first,0)].Role} comes before {row[last].Role} stands");
                        if (!ClosedShop.Stands(row[(last+1)..]) || ClosedShop.Stands(row[last..])) Bad("nobody knows when the things have to come");
                        if (Goods(plan,out string note) is { } lacks) Bad(lacks); else if (j.taste==3) told.Add($"{idea.Pattern}, {j.s.Name}: {note}");
                        foreach (int load in new[] {64,10}) if (Builder.Work(plan,_=>load) is { } stops) Bad($"with {load} at a time the builder stops: {stops}");
                        if (Trades(move,plan) is { } lost) Bad(lost);
                        for (int ground=0;ground<Moves.lands.Length;ground++)
                        {
                            var land=Moves.lands[ground];
                            var plots=Plots.Find(plan,(0,0),24,land,Array.Empty<(int,int)>(),soft:(_,_)=>new(3));
                            if (plots.Count==0) { if (ground==0) Bad("no place on level land"); else fits.TryAdd((idea.Pattern,ground),0); continue; }
                            room[ground]=true;
                            System.Threading.Interlocked.Add(ref places,plots.Count); var p=plots[0]; var there=plan.Turned(p.Turn).Moved(p.Corner); there=there.Levelled(Plots.Ground(there,land));
                            if (Builder.Stuck(there,land,(p.Corner.X-6,p.Corner.Z-6,p.Corner.X+there.Wide+5,p.Corner.Z+there.Deep+5),out int rest) is { } stuck) Bad($"on rough land nobody gets to {stuck.Role} at {stuck.At}, {rest} are left");
                        }
                    }
                    for (int ground=0;ground<room.Length;ground++) if (ideas.Length>0 && !room[ground]) bad.Add($"{j.s.Name}, taste {j.taste}: none of them has a place on ground {ground}");
                    // Where little stone lies only small chimneys come to mind, and without any none at all.
                    foreach (var idea in Mind(shared,modules,j.s,j.taste).Patterns(book,purpose,null,null,p=>ClosedShop.Against(move.Purpose,p,poor)).Take(1))
                        if (idea.Plan.Pieces.Count(p=>Masonry.Must(p.Kind))*4>56) bad.Add($"{idea.Pattern}: they begin it with 56 stones");
                    if (Mind(shared,modules,j.s,j.taste).Patterns(book,purpose,null,null,p=>ClosedShop.Against(move.Purpose,p,none)).FirstOrDefault(i=>i.Plan.Pieces.Any(p=>Masonry.Must(p.Kind))) is { } air) bad.Add($"{air.Pattern}: they begin it without a stone");
                });
                bool ready=ClosedShop.Ready.Contains(move.Duty);
                Console.WriteLine($"     {purpose.Called}: {string.Join(", ",used.Keys.OrderBy(n=>n))}. Not for them: {string.Join("; ",left.OrderBy(l=>l.Key).Select(l=>$"{l.Key}, {l.Value}"))}");
                if (!fits.IsEmpty) Console.WriteLine($"     too large for some rough ground in one style at least: {string.Join(", ",fits.Keys.OrderBy(f=>f).Select(f=>f.Item1+" on ground "+f.Item2))}");
                foreach (string t in told.OrderBy(t=>t).Where((_,n)=>n%lands.Length==0)) Console.WriteLine("       "+t);
                if (ready) say(bad.IsEmpty && all>0,$"{move.Duty}: {all} closed workshops from {used.Count} designs are thought of, built with their own hands and stone of the land, at {places} places, and everything for the trade is found in them",bad.OrderBy(b=>b));
                else { Console.WriteLine($"NOTE {move.Duty}, who is not ready for it: {all} buildings from {used.Count} designs, with {bad.Count} problems"); foreach (string b in bad.OrderBy(b=>b).Take(12)) Console.WriteLine("       "+b); }
            }
        }

        // From an empty chest: gather what is missing, make what can be made, until the builder has everything. The things that stand inside come out of their packs.
        static string Goods(Plan plan,out string note)
        {
            note="";
            if (Masonry.Needed(plan,rich) is not { } stones || plan.Pieces.Where(p=>Masonry.Must(p.Kind)).Any(p=>stones.GetValueOrDefault(p.Kind)!="cobblestone-granite")) return "a part that has to be of stone is not";
            var tight=Masonry.Needed(plan,new Dictionary<string,int> {["stone-granite"]=4*plan.Pieces.Count(p=>Masonry.Must(p.Kind))+12,["clay-blue"]=400});
            if (tight==null || tight.Keys.Any(k=>!Masonry.Must(k)) && plan.Pieces.Count(p=>tight.ContainsKey(p.Kind))>plan.Pieces.Count(p=>Masonry.Must(p.Kind))+3) return "with stone for the chimney only they lay other parts of it too";
            var used=new Dictionary<string,string>(stones); foreach (var (part,of) in Masonry.Earthen(plan)) used.TryAdd(part,of);
            var chest=ClosedShop.Brings(plan,Builder.game,out var nothing); if (nothing.Length>0) return $"the game has no {string.Join(", ",nothing)}";
            int kinds=chest.Count, made=0; var gathered=new Dictionary<string,int>();
            for (int round=0;round<900;round++)
            {
                var load=Load.Of(plan.Pieces,used,chest,_=>64,plan.Style,grows:c=>Handwork.Of(c)!=null && Handwork.Suits(c,plan.Style) && Handwork.Rock(c)==null && !c.Contains("-aged"));
                if (load.Lacks.Count==0) { note=$"{string.Join(", ",gathered.OrderBy(g=>g.Key).Select(g=>g.Value+" "+g.Key))}, made in {made} rounds, {kinds} kinds of things brought"; return null; }
                var needs=new Dictionary<string,int>();
                foreach (var (kind,count) in load.Lacks)
                {
                    if (Handwork.For(kind,load.Kinds,plan.Style,"birch") is not { } code) return $"nobody makes {kind}, {count} are missing";
                    needs[code]=(needs.TryGetValue(code,out int some) ? some : chest.GetValueOrDefault(code))+count;
                }
                var (raw,now,little)=Handwork.Plan(needs,chest,null,"birch",c=>c=="clay-blue");
                if ((now ?? (raw.Count==0 ? little : null)) is { } step)
                {
                    foreach (var (code,each) in step.Work.From) chest[code]-=each*step.Times;
                    chest[step.Work.Makes]=chest.GetValueOrDefault(step.Work.Makes)+step.Times*step.Work.Count; made++;
                    continue;
                }
                if (raw.Keys.FirstOrDefault(c=>c is not ("drygrass" or "log-placed-birch-ud" or "stone-granite" or "clay-blue" or "stick") && c!=Handwork.Turf) is { } no) return $"the land gives no {no}";
                foreach (var (code,count) in raw) { int some=Math.Min(count,code=="clay-blue" ? 4 : 32); chest[code]=chest.GetValueOrDefault(code)+some; gathered[code]=gathered.GetValueOrDefault(code)+some; }
            }
            return "after 900 rounds it is still missing something";
        }

        // Whether somebody of this trade finds everything in the finished building, by the rules of the game for a workplace.
        static string Trades(ClosedShop.Move move,Plan plan)
        {
            if (ClosedShop.Places(move,plan,true) is not { } places) return "no place for the trade";
            var trade=Trade.All[move.Duty]; Site At(Cell c) => new(c.X,c.Y,c.Z,0); var solid=plan.Pieces.Where(p=>Material.Frame(p.Role)).SelectMany(p=>p.Takes()).ToHashSet();
            int Roof(Cell c) => Enumerable.Range(1,24).Select(n=>c.Y+n).Where(y=>solid.Contains(c with {Y=y})).DefaultIfEmpty(int.MaxValue).First();
            var parts=plan.Pieces.Where(p=>p.Role=="chest" || p.Role==trade.Kind || trade.Stations.Any(s=>s.Kind==p.Role)).Select(p=>new Part(p.Role=="manger" ? "trough" : p.Role,At(p.At),null,p.Role=="chest" ? Enumerable.Repeat(default(Stock),16).ToArray() : null,Roof:Roof(p.At))).ToList();
            if (move.Main=="pit") parts.AddRange(plan.Pits.Select(p=>new Part("pit",At(p with {Y=p.Y+1}),Roof:Roof(p with {Y=p.Y+1}))));
            if (move.Main=="manger") parts.AddRange(plan.Pieces.Where(p=>p.Role=="manger").Select(p=>new Part("trough",At(p.At),Roof:Roof(p.At))));
            var wants=move.Chests.Select((u,i)=>(u,At(places.Chests[i]))).Append((trade.Place,At(places.Main))).ToDictionary(w=>w.Item1,w=>w.Item2);
            var home=TradePlaces.Home(At(plan.Front[0]),trade,parts,s=>$"{s.X} {s.Z}",new Chosen("they").With(wants)).Places;
            var lost=trade.Keeps.Where(k=>k.Kind!="floor" && home?.ContainsKey(k.Place)!=true).Select(k=>k.Name).ToArray();
            return lost.Length>0 ? $"{move.Duty} finds no {string.Join(", ",lost)}" : wants.FirstOrDefault(w=>home[w.Key]!=w.Value) is { Key: { } other } ? $"the {other} is somewhere else" : null;
        }
    }
}
