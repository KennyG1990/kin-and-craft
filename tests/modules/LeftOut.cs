using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #885. Several people build a home that a community thinks of. A part close to the roof is left out for a while, because somebody stands there, and the others go on with what comes after it.
    internal static class LeftOut
    {
        static Fill Flat(Cell c) => c.Y<0 ? new(false,1) : new(true,float.NaN);

        internal static void Told(Shared shared,IReadOnlyDictionary<string,Module> modules,Style[] every,int tastes,ParallelOptions few,Action<bool,string,IEnumerable<string>> say)
        {
            const int Parts=16; // So many of each home.
            var bad=new ConcurrentBag<string>(); int homes=0, left=0, shut=0, before=0, opened=0; long slow=0, plain=0;
            Parallel.ForEach(from s in every.Where(s=>s.Land) from taste in Enumerable.Range(0,tastes) select (s,taste),few,j=>
            {
                var mind=new Architect(shared,modules,j.s,Handwork.Can,j.taste*37+5,Builder.Can,new(),Builder.Adds,Look.Of(j.s,j.taste%5,j.taste*16+1));
                foreach (var idea in mind.Lasting(Wish.Home(1+j.taste%4,true),true).Take(2))
                {
                    var plan=idea.Plan; var exit=plan.Front[1]; string which=$"{plan.Name}, {j.s.Name}, taste {j.taste}";
                    var first=new Rehearsal(Flat,(p,f,more,from)=>Construction.Around(p,f,more,from)); if (first.Build(plan,exit,out _)!=null) continue;
                    Interlocked.Increment(ref homes);
                    var row=first.Order.Where(n=>n>=0).Select(n=>plan.Pieces[n]).ToArray(); var roof=row.Where(p=>Material.Roof(p.Role)).ToArray(); var random=new Random(j.taste*91+7);
                    foreach (var part in row.Where(p=>p.Stage==0 && !Material.Roof(p.Role) && roof.Any(r=>Math.Abs(r.At.X-p.At.X)<=1 && Math.Abs(r.At.Z-p.At.Z)<=1 && Math.Abs(r.At.Y-p.At.Y)<=1)).OrderBy(p=>p.Look=="corner" ? 0 : 1).ThenBy(_=>random.Next()).Take(Parts))
                    {
                        Interlocked.Increment(ref left);
                        foreach (bool careful in new[] {true,false})
                        {
                            var up=new HashSet<Piece>(); var built=new Dictionary<Cell,Fill>(); var steps=new HashSet<Cell>();
                            foreach (int n in first.Order.TakeWhile(n=>n<0 || plan.Pieces[n]!=part))
                                if (n>=0) { up.Add(plan.Pieces[n]); foreach (var c in plan.Pieces[n].Takes()) built[c]=Construction.Put(plan.Pieces[n]); }
                                else if (Footholds.Place(plan,n) is var at && steps.Add(at)) built[at]=new(false,1); else { steps.Remove(at); built.Remove(at); }
                            Fill World(Cell c) => built.TryGetValue(c,out var f) ? f : Flat(c);
                            Ways Ways(Func<Cell,Fill> f,IEnumerable<Piece> more,Cell from) => Construction.Around(plan,f,plan.Pieces.Where(p=>p.Opens && up.Contains(p)).Concat(more),from);
                            bool had=new Construction(World,Ways).Gets(part,exit); var log=new List<string>{$"at first {had}, steps {string.Join(" ",steps)}"};
                            for (int turn=0;turn<60;turn++)
                            {
                                var missing=row.Where(p=>!up.Contains(p)).ToArray(); var work=new Construction(World,Ways); long began=Environment.TickCount64;
                                var next=Together.Section(first.Order,plan,missing,new[] {part}).Where(p=>p.Stage==0).Take(12).Where(p=>!careful || !work.Shuts(p,missing.TakeWhile(q=>q!=p),exit));
                                var move=work.Next(exit,next.Take(1),exit) ?? work.Next(exit,next,exit); long took=Environment.TickCount64-began;
                                lock (bad) if (careful) slow=Math.Max(slow,took); else plain=Math.Max(plain,took);
                                if (move is not { } put) break;
                                up.Add(put.What); foreach (var c in put.What.Takes()) built[c]=Construction.Put(put.What); bool has=new Construction(World,Ways).Gets(part,exit); if (has!=had) log.Add($"turn {turn}: {has} after {put.What.Kind} {put.What.At} from {put.From}"); had=has;
                            }
                            if (new Construction(World,Ways).Gets(part,exit)) continue;
                            if (careful) { Interlocked.Increment(ref shut); bad.Add($"{which}: with the rule nobody gets to {part.Kind} at {part.At}; {string.Join("; ",log)}"); continue; }
                            Interlocked.Increment(ref before);
                            int[] Think(Piece[] stands,Func<Cell,Fill> land) { var again=new Rehearsal(land,(p,f,more,from)=>Construction.Around(p,f,more,from)); return again.Build(plan,exit,out _,stands,steps)==null ? again.Order : null; }
                            if (Construction.Reopen(plan,first.Order,row.Where(p=>!up.Contains(p)).ToArray(),exit,World,Ways,Think)!=null) Interlocked.Increment(ref opened);
                            else bad.Add($"{which}: nobody can open the place of {part.Kind} at {part.At} again; {string.Join("; ",log)}");
                        }
                    }
                }
            });
            say(homes>0 && left>0 && shut==0,$"in {homes} homes {left} parts close to the roof were left out for a while, and nobody closed one in. One look for the next part takes {slow} ms at most, and {plain} ms without the rule",bad.OrderBy(b=>b).Take(12));
            say(before>0 && opened*100>=before*95,$"without the rule {before} of them were closed in, and {opened} times somebody can take one part away and finish the home",bad.OrderBy(b=>b).Take(12));
        }
    }
}
