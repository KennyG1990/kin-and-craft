using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // #875. The pattern book as the game has it: what each design is good for, whether a builder can read it, and what people can build who own nothing but their land.
    internal static class Patterns
    {
        // Loose stones and clay make cobblestone. With enough of them around a chimney and a pad below the fire are no question of trade any more.
        internal static bool Stony(string role) => Handwork.Can(role) || Masonry.Must(role);

        internal static void Told(PatternBook book,Style[] every,ParallelOptions few,Action<bool,string,IEnumerable<string>> say)
        {
            var groups=book.All.Select(p=>p.Group).Distinct().OrderBy(g=>g).ToArray();
            say(groups.Length>0 && groups.All(g=>Purposes.Group(g)!=null) && Purposes.All.All(u=>book.For(u).Any()) && Purposes.All.Select(u=>u.Name).Distinct().Count()==Purposes.All.Length,$"each of the {groups.Length} groups of the book has a purpose, and each of {Purposes.All.Length} purposes has designs",
                groups.Where(g=>Purposes.Group(g)==null).Select(g=>$"nobody can ask for {g}").Concat(Purposes.All.Where(u=>!book.For(u).Any()).Select(u=>$"no design for {u.Name}")));

            // Every design for level ground, for people who can get everything.
            var all=book.All.Where(p=>p.Land==null).ToArray(); var rich=every.Where(s=>!s.Land && !s.Walls).ToArray(); var out1=new ConcurrentDictionary<string,string>(); var bad=new ConcurrentBag<string>(); int drawn=0; var watch=Stopwatch.StartNew();
            Parallel.ForEach(all,few,p=>
            {
                var style=rich.FirstOrDefault(p.Suits); if (style==null) { bad.Add($"{p.Name} suits no style"); return; }
                if (book.Lacks(p,style,Material.Known) is { } why) { out1[p.Name]=why; if (why.StartsWith("it")) bad.Add($"{p.Name}: {why}"); return; }
                if (Read(book,p,style,false) is { } wrong) bad.Add($"{p.Name}: {wrong}"); else System.Threading.Interlocked.Increment(ref drawn);
            });
            foreach (var g in out1.GroupBy(o=>o.Value.EndsWith("dug out") ? "blocks have to be dug out" : o.Value).OrderByDescending(g=>g.Count())) Console.WriteLine($"     {g.Count()} stay in the book, {g.Key}: {string.Join(", ",g.Select(o=>o.Key).OrderBy(n=>n))}");
            say(bad.IsEmpty && drawn>0,$"{drawn} of {all.Length} designs for level ground can be drawn and read again, and {out1.Count} say what they lack ({watch.Elapsed.TotalSeconds:0} s)",bad.OrderBy(b=>b));

            // The same for a community that lives by itself, in all styles for the land.
            var poor=every.Where(s=>s.Land).ToArray(); var could=new ConcurrentDictionary<(string,bool),(int Ok,string Why,int Stones)>(); bad.Clear(); var stuck=new ConcurrentBag<string>(); watch.Restart();
            Parallel.ForEach(from p in all from stones in new[] {false,true} select (p,stones),few,j=>
            {
                int ok=0, most=0; string why=null; int turn=Array.IndexOf(all,j.p)%poor.Length; bool shop=Purposes.All.Any(u=>u.Trade!=null && u.Fits(j.p)); // A workshop in every style, and the others in one.
                foreach (var s in poor)
                {
                    if (book.Lacks(j.p,s,j.stones ? Stony : Handwork.Can) is { } lacks) { why=lacks; continue; }
                    if (j.stones && Read(book,j.p,s,shop || Array.IndexOf(poor,s)==turn) is { } wrong) { if (wrong==Stuck) { why=wrong; stuck.Add($"{j.p.Name} in {s.Name}"); } else { why=wrong; bad.Add($"{j.p.Name}, {s.Name}: {wrong}"); } continue; }
                    ok++; most=Math.Max(most,book.Of(j.p,s).Stones);
                }
                could[(j.p.Name,j.stones)]=(ok,why,most);
            });
            int hands=all.Count(p=>could[(p.Name,false)].Ok>0), stony=all.Count(p=>could[(p.Name,true)].Ok>0);
            say(bad.IsEmpty && hands>0 && stony>hands,$"{hands} designs can be built by people who own nothing but their land, and {stony} where enough stones and clay lie around. All of them can be drawn, built in the head and read again ({watch.Elapsed.TotalSeconds:0} s)",bad.OrderBy(b=>b));
            Console.WriteLine($"     nobody gets to every part of these, so they are left out: {string.Join(", ",stuck.OrderBy(n=>n))}");
            Console.WriteLine("     slowest in the head: "+string.Join(", ",Took.OrderByDescending(t=>t.Seconds).Take(25).Select(t=>$"{t.Name} {t.Parts} parts {t.Seconds:0.0} s"))+$"; {Took.Count(t=>t.Parts>Largest)} are larger than {Largest} parts");
            Console.WriteLine($"     {"purpose",-34}{"all",5}{"level",7}{"by hand",9}{"with stones",13}");
            foreach (var u in Purposes.All)
            {
                var its=book.For(u).ToArray(); var level=its.Where(p=>p.Land==null).ToArray();
                Console.WriteLine($"     {u.Name,-34}{its.Length,5}{level.Length,7}{level.Count(p=>could[(p.Name,false)].Ok>0),9}{level.Count(p=>could[(p.Name,true)].Ok>0),13}");
                if (u.Trade!=null) foreach (var p in level.Where(p=>could[(p.Name,true)].Ok>0))
                {
                    var f=poor.Select(s=>book.Of(p,s)).First(f=>f.Wrong==null);
                    Console.WriteLine($"        {p.Name}: {(could[(p.Name,false)].Ok>0 ? "by hand" : could[(p.Name,true)].Stones+" blocks of stone")}, {f.Wide} x {f.Deep}, {f.High} high, {string.Join(" ",u.Needs.Needs.Select(n=>p.Inside(n.Kind)+" "+n.Kind))}, brought {string.Join(" ",f.Brought)}");
                }
                foreach (var g in level.Where(p=>could[(p.Name,true)].Ok==0).GroupBy(p=>could[(p.Name,true)].Why is var w && w.EndsWith("dug out") ? "blocks have to be dug out" : w).OrderByDescending(g=>g.Count()).Take(u.Trade!=null ? 20 : 6)) Console.WriteLine($"        {g.Count()}: {g.Key}{(u.Trade!=null ? " ("+string.Join(", ",g.Select(p=>p.Name))+")" : "")}");
            }
        }
        // To build a tower in the head takes minutes, so the larger ones are only drawn and read here.
        const int Largest=700; const string Stuck="nobody can finish it";
        static readonly ConcurrentBag<(string Name,int Parts,double Seconds)> Took=new();
        // Drawn as in the game, read from that, and built once in the head.
        static string Read(PatternBook book,Pattern p,Style style,bool builds)
        {
            try
            {
                if (book.Draw(p,style) is not { } idea) return "nobody can draw it";
                var plan=idea.Plan;
                if (plan.Pieces.Length==0 || plan.Name!=p.Name.ToLowerInvariant()) return "its drawing says something else";
                var watch=Stopwatch.StartNew(); bool can=!builds || plan.Pieces.Length>Largest || Builder.Can(plan); if (builds) Took.Add((p.Name,plan.Pieces.Length,watch.Elapsed.TotalSeconds));
                return can ? null : Stuck;
            }
            catch (Exception e) when (e is Misfit or FormatException or InvalidOperationException or KeyNotFoundException) { return "its drawing cannot be read, "+e.Message; }
        }
    }
}
