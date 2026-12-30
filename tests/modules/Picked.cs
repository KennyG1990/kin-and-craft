using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace VillageSample.Library
{
    // Which modules villagers can come to by themselves in the game. The recipes use every module, but nobody in the game knows the recipes.
    // So this asks for exactly what a community asks for: homes, one more room, everything that a trade gets, and the walls.
    internal static class Picked
    {
        // What is asked for without a player: see Membership.Craft, ThinkOfHome and ThinkOfRoom.
        static readonly (string Why,Use Use)[] shelters={("kiln",new("kiln",("pit",1),("chest",2))),("pen",new("pen",("manger",1),("chest",1))),("store",new("store",("chest",4))),("garden",new(Garden.Name,("tilth",Garden.Beds))),
            ("field",new(Garden.Field,("tilth",Garden.Acre))),("bakehouse",new("bakehouse",("oven",1),("quern",1),("chest",2))),("smithy",new("smithy",("forge",1),("anvil",1),("mold",1),("firepit",1),("chest",3))),
            ("glassworks",new("glassworks",("bloomery",1),("flue",1),("chest",2))),("charcoal pit",new(Coal.Name,("pit",Coal.Pits))),("greenhouse",new(Glasshouse.Plan,("chest",1)))};

        internal static void Told(Shared shared,IReadOnlyDictionary<string,Module> modules,Style[] every,IEnumerable<string> walls,int tastes,PatternBook book,ParallelOptions four,Action<bool,string,IEnumerable<string>> say)
        {
            var could=new ConcurrentDictionary<string,byte>(); var did=new ConcurrentDictionary<string,ConcurrentDictionary<string,byte>>();
            void Took(string why,Building b) { foreach (var m in b.Modules) did.GetOrAdd(m.M.Name,_=>new()).TryAdd(why,0); }
            foreach (string w in walls) { could.TryAdd(w,0); did.GetOrAdd(w,_=>new()).TryAdd("wall",0); }
            var styles=every.Where(s=>!s.Walls).ToArray();
            Predicate<string> Can(Style s) => s.Land ? Handwork.Can : Material.Known;
            foreach (var s in styles)
            {
                var mind=new Architect(shared,modules,s,Can(s),1,_=>true,new());
                foreach (int people in Enumerable.Range(1,s.Land ? 4 : 6)) foreach (var use in Wish.Home(people,s.Land).Ways.SelectMany(w=>w)) foreach (string m in mind.Serve(use)) could.TryAdd(m,0);
            }
            var pairs=new ConcurrentDictionary<string,ConcurrentDictionary<string,bool>>();
            Parallel.ForEach(from s in styles from taste in Enumerable.Range(0,tastes) select (s,taste),four,j=>
            {
                var look=Look.Of(j.s,j.taste%5,j.taste*16+1);
                var mind=new Architect(shared,modules,j.s,Can(j.s),j.taste*7+3,Builder.Can,pairs.GetOrAdd(j.s.Name,_=>new()),Builder.Adds,look);
                foreach (var idea in mind.Lasting(Wish.Home(1+j.taste%(j.s.Land ? 4 : 6),j.s.Land),j.s.Land).Take(3)) Took("home",idea.House);
                if (j.s.Land) foreach (var (why,use) in shelters) foreach (var idea in new Architect(shared,modules,j.s,Handwork.Can,j.taste,Builder.Can).Shelters(use)) { could.TryAdd(idea.House.Modules[0].M.Name,0); Took(why,idea.House); }
            });
            foreach (string m in did.Keys) could.TryAdd(m,0);
            // #875. What the trades ask the pattern book for, which happens in the game only while the switch is on.
            var asks=new HashSet<string>();
            foreach (var move in ClosedShop.Moves.Where(m=>ClosedShop.Ready.Contains(m.Duty))) foreach (var s in styles.Where(s=>s.Land))
                foreach (var idea in new Architect(shared,modules,s,Patterns.Stony,1,_=>true).Patterns(book,Purposes.Of(move.Purpose),null,null,p=>ClosedShop.Unfit(move,p))) asks.UnionWith(idea.House.Modules.Select(m=>m.M.Name));
            if (ClosedShop.On) foreach (string m in asks) could.TryAdd(m,0);
            // And what the book could give them if somebody asked for everything in it: with their own hands, where stones and clay lie around too, and where they can get everything. Only on level ground.
            HashSet<string> Out(IEnumerable<Style> of,Predicate<string> can) => book.All.Where(p=>of.Any(s=>book.Lacks(p,s,can)==null)).SelectMany(p=>p.Modules).Select(m=>m.Name).ToHashSet();
            var land=styles.Where(s=>s.Land).ToArray(); var (hands,stony,rich)=(Out(land,Handwork.Can),Out(land,Patterns.Stony),Out(styles.Where(s=>!s.Land),Material.Known));
            var never=modules.Values.Where(m=>!could.ContainsKey(m.Name)).ToArray(); var rarely=modules.Values.Where(m=>could.ContainsKey(m.Name) && !did.ContainsKey(m.Name)).ToArray();
            Console.WriteLine($"     {"kind of module",-16}{"all",6}{"asked for",12}{"built",8}   | the book: {"by hand",8}{"with stones",13}{"with everything",17}{"asked if on",13}");
            foreach (var g in modules.Values.GroupBy(m=>m.Category).OrderByDescending(g=>g.Count()))
                Console.WriteLine($"     {g.Key,-16}{g.Count(),6}{g.Count(m=>could.ContainsKey(m.Name)),12}{g.Count(m=>did.ContainsKey(m.Name)),8}   |           {g.Count(m=>hands.Contains(m.Name)),8}{g.Count(m=>stony.Contains(m.Name)),13}{g.Count(m=>rich.Contains(m.Name)),17}{g.Count(m=>asks.Contains(m.Name)),13}");
            int Now(HashSet<string> more) => modules.Values.Count(m=>could.ContainsKey(m.Name) || more.Contains(m.Name));
            Console.WriteLine($"     asked for now: {Now(new())} of {modules.Count}. With the closed workshops of {string.Join(", ",ClosedShop.Ready.OrderBy(r=>r))}, which are {(ClosedShop.On ? "on" : "off")}: {Now(asks)}. With everything in the book for level ground: {Now(hands)} by hand, {Now(stony)} with stones and clay, {Now(rich)} with everything");
            foreach (var g in did.SelectMany(d=>d.Value.Keys.Select(why=>(why,d.Key))).GroupBy(p=>p.why).OrderBy(g=>g.Key)) Console.WriteLine($"     for {g.Key}: {g.Count()} modules");
            foreach (var g in rarely.GroupBy(m=>m.Category).OrderBy(g=>g.Key)) Console.WriteLine($"     asked for, not in {tastes} tastes for each style, {g.Key}: {string.Join(", ",g.Select(m=>m.Name).OrderBy(n=>n))}");
            say(never.Length==0,$"{modules.Count-never.Length} of {modules.Count} modules can be chosen by villagers in the game, and {did.Count(d=>modules.ContainsKey(d.Key))} were in {tastes} tastes for each of {styles.Length} styles",
                never.GroupBy(m=>m.Category).OrderByDescending(g=>g.Count()).Select(g=>$"nobody asks for {g.Count()} of {g.Key}: {string.Join(", ",g.Select(m=>m.Name).OrderBy(n=>n))}"));
        }
    }
}
