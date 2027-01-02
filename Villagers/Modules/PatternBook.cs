using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace VillageSample.Library
{
    // #875. One design of the pattern book: a finished building of several modules, with everything that its modules say about it.
    internal sealed class Pattern
    {
        internal Recipe Recipe; internal Module[] Modules; internal Edging[] Around;
        internal string Name => Recipe.Name;
        internal string Group => Recipe.Group;
        internal string Land => Recipe.Land; // The ground that it was made for. Null: level ground.
        internal string[] Trades; // Whoever has one of these can work in it.
        internal string[] Keeps;  // The animals that can live in it.
        internal bool Lives => Modules.Any(m=>m.Holds.ContainsKey("bed"));
        internal int Of(string kind) => Modules.Sum(m=>m.Holds.GetValueOrDefault(kind));
        // Whether so much of this stands in closed rooms, where neither rain nor wind comes in.
        internal int Inside(string kind) => Modules.Where(m=>m.Closed).Sum(m=>m.Holds.GetValueOrDefault(kind));
        internal IEnumerable<string> Names => Modules.Select(m=>m.Name).Concat(Around.Select(e=>e.Name));
        internal bool Suits(Style style) => (Recipe.Style==null || Recipe.Style==style.Name) && Modules.All(style.Suits) && Around.All(e=>e.Styles.Contains("all") || e.Styles.Contains(style.Name));
        // Its parts as they are drawn, before anything is put together. What closes an unused doorway is wall or fence.
        internal IEnumerable<string> Drawn => Modules.SelectMany(m=>m.Parts.Concat(m.Below)).Select(p=>p.Role).Distinct();
        internal bool Says(string word) => Name.Contains(word,StringComparison.OrdinalIgnoreCase) || Modules.Any(m=>m.Name.Contains(word.Replace(' ','-'),StringComparison.OrdinalIgnoreCase));
    }

    // What a builder has to know about a design before they begin, in one style. Parts: of what it is, and how many of each. Wrong: why nobody can put it together, or null.
    internal sealed record Facts(int Wide,int Deep,int High,int Digs,IReadOnlyDictionary<string,int> Parts,string Wrong)
    {
        internal string[] Brought => Parts.Keys.Where(PatternBook.Thing).OrderBy(r=>r,StringComparer.Ordinal).ToArray(); // What has to lie in their chest already.
        internal int Stones => Parts.Where(p=>Masonry.Must(p.Key)).Sum(p=>p.Value); // Blocks that nothing but stone will do for.
    }

    // #875. All designs, by what they are good for. Reading them costs little. A building is only put together when somebody thinks of it.
    internal sealed class PatternBook
    {
        readonly Shared shared; readonly Assembler assembler; readonly ConcurrentDictionary<(string Style,string Pattern),Facts> known=new();
        internal readonly Pattern[] All;
        internal const int Reach=7; // Up to this height somebody gets with blocks to stand on. A flat roof above it needs no low wall.

        static readonly JsonSerializerOptions how=new() {PropertyNameCaseInsensitive=true,ReadCommentHandling=JsonCommentHandling.Skip};
        internal static Recipe[] Designs(string json) => JsonSerializer.Deserialize<Recipe[]>(json,how);

        internal PatternBook(string json,Shared shared,IReadOnlyDictionary<string,Module> modules)
        {
            this.shared=shared; assembler=new(shared,modules);
            All=Designs(json).Select(r=>
            {
                var rooms=r.Parts.Select(p=>p.Split(' ')[0].Split('=')[1].TrimEnd('~')).Select(n=>modules.GetValueOrDefault(n) ?? throw new FormatException($"The design {r.Name} uses the unknown module {n}.")).ToArray();
                return new Pattern {Recipe=r,Modules=rooms,
                    Around=(r.Around ?? Array.Empty<string>()).Select(a=>a.Split(' ')[0]).Select(n=>shared.Edgings.GetValueOrDefault(n) ?? throw new FormatException($"The design {r.Name} uses the unknown edging {n}.")).ToArray(),
                    // An empty room only says for whom it is big enough, and a store who may keep something there.
                    Trades=rooms.Where(m=>!m.Bare && m.Category is not "storage").SelectMany(m=>m.Trades).Append(r.Trade).Where(t=>t!=null).Distinct().ToArray(),
                    Keeps=rooms.SelectMany(m=>m.Keeps).Distinct().ToArray()};
            }).ToArray();
            if (All.GroupBy(p=>p.Name).FirstOrDefault(g=>g.Count()>1) is { } twice) throw new FormatException($"Two designs are called {twice.Key}.");
        }

        internal Pattern this[string name] => All.FirstOrDefault(p=>p.Name==name);
        internal IEnumerable<Pattern> For(Purpose purpose) => All.Where(p=>purpose.Fits(p));

        // What stands inside comes out of a chest: a community that has nobody for it brings it along or gets it from a player. (#568)
        static readonly HashSet<string> things=new() {"anvil","forge","mold","oven","bloomery","flue","quern","chest","table","chair","barrel","crate","vessel","shelf","rack","lamp","sconce","chandelier","lantern","planter","press","churn","skep","sign","display","firepit","books","hay","stand","hide"};
        internal static bool Thing(string role) => things.Contains(role);
        // On the ground, but no part of the building: beds of a garden with everything that grows there, the water between them, and a path. Somebody plants the beds later, and paths
        // are laid by whoever walks there (see StonePaths). Until then it is grass.
        internal static bool Grown(string role) => role is "soil" or "crop" or "herb" or "water" or "tilth" or "path" or "greens" or "roots" or "rice" or "flax" or "sunflower" or "berry" or "bramble" or "fruittree" or "lily" or "vines" or "vinetip";
        // Whatever lies right under the feet is a floor for the builder, who digs one block for it.
        static bool Floor(Put p) => p.At.Y==-1 && p.Role is "woodfloor" or "stonefloor" or "floor" or "boards" or "deck" or "stone" or "cobble";

        // The parts that nobody there makes and that come from no chest.
        internal static string[] Unmade(IEnumerable<string> roles,Predicate<string> can) => roles.Distinct().Where(r=>!can(r) && !Material.Spare(r) && !(Thing(r) && Material.Known(r)) && !Grown(r) && r!="pit").OrderBy(r=>r,StringComparer.Ordinal).ToArray();

        internal Building Make(Pattern p,Style style,Look look=null)
        {
            var b=assembler.Start(p.Recipe,look?.Style ?? style); b.Look=look; b.Reach=Reach; b.Name=p.Name.ToLowerInvariant();
            assembler.Finish(b);
            return b;
        }
        // How many blocks have to come out of the ground, besides the pits of a kiln and one layer for the floor.
        internal static int Digs(Building b) => b.Dug.Count(c=>!b.Pits.Contains(c))+b.Parts.Values.Count(p=>p.At.Y<0 && b.Land.Solid(p.At) && !Floor(p) && !Grown(p.Role));

        internal Facts Of(Pattern p,Style style)
        {
            Facts Think()
            {
                Building b;
                try { b=Make(p,style); } catch (Misfit e) { return new(0,0,0,0,new Dictionary<string,int>(),e.Message); }
                var over=b.Taken.Keys.Where(c=>c.Y>=0).ToArray(); var plan=b.Modules.SelectMany(m=>m.M.Ground.Select(g=>(X:g.X+m.X,Z:g.Z+m.Z))).Concat(over.Select(c=>(c.X,c.Z))).ToArray();
                return new(plan.Max(c=>c.X)-plan.Min(c=>c.X)+1,plan.Max(c=>c.Z)-plan.Min(c=>c.Z)+1,over.Select(c=>c.Y+1).DefaultIfEmpty().Max(),Digs(b),
                    b.Parts.Values.Where(q=>!Grown(q.Role)).GroupBy(q=>q.Role).ToDictionary(g=>g.Key,g=>g.Count()),null);
            }
            return known.GetOrAdd((style.Name,p.Name),_=>Think());
        }
        // The reason that nobody there builds it, or null. Can: what somebody makes there, Handwork.Can for a community that has nothing but its land.
        // What the rooms are made of already rules out most of them, so few are ever put together.
        internal string Lacks(Pattern p,Style style,Predicate<string> can)
        {
            if (p.Land!=null) return $"it needs other ground, {p.Land}";
            if (!p.Suits(style)) return "it does not suit their style";
            if (Unmade(p.Drawn,can) is { Length: >0 } drawn) return $"nobody makes {string.Join(", ",drawn)}";
            var all=Of(p,style);
            return all.Wrong is { } wrong ? $"it cannot be put together, {wrong}" : Unmade(all.Parts.Keys,can) is { Length: >0 } more ? $"nobody makes {string.Join(", ",more)}" : all.Digs>0 ? $"{all.Digs} blocks have to be dug out" :
                all.Parts.Keys.All(Material.Spare) ? "there are only beds for plants in it, and nothing to build" : null;
        }

        // The building as somebody thinks of it, or null when nobody can draw it. What each room is for follows from what stands in it.
        internal Idea Draw(Pattern p,Style style,Look look=null)
        {
            Building b;
            try { b=Make(p,style,look); } catch (Misfit) { return null; }
            if (Digs(b)>0) return null;
            var uses=b.Modules.Select(m=>Use(p,m)).ToArray();
            Idea In(int at,(Cell,string)? way=null) => new(b,uses,Array.Empty<Put>(),at,0) {Way=way,Pattern=p.Name};
            // The door comes first that has a door leaf on level ground, then a gate or a path, and then any open side.
            var outside=b.Joins.Where(j=>j.B==-1 && j.From.Feet[0].Y==0).ToArray();
            if (outside.FirstOrDefault(j=>b.Parts.TryGetValue(j.From.Cells[0],out var leaf) && leaf.Role=="door") is { } door && b.Joins.First(j=>j.B<0)==door) return In(door.A);
            if ((door=outside.OrderByDescending(j=>b.Parts.TryGetValue(j.From.Cells[0],out var leaf) && leaf.Role=="door").FirstOrDefault())!=null) return In(door.A,(door.From.Feet[0],door.From.Side));
            bool Bare(Cell c) => !b.Taken.ContainsKey(c) && !b.Taken.ContainsKey(Dir.Step(c,"up"));
            foreach (var (m,i) in b.Modules.Select((m,i)=>(m,i)).Where(m=>!m.m.M.Closed))
            {
                double x=m.X+(m.M.Wide-1)/2.0, z=m.Z+(m.M.Deep-1)/2.0;
                foreach (var c in m.M.Rim.Select(g=>new Cell(g.X+m.X,0,g.Z+m.Z)).Where(Bare).OrderBy(c=>Math.Abs(c.X-x)+Math.Abs(c.Z-z)).ThenBy(c=>c.X).ThenBy(c=>c.Z))
                    foreach (string side in Dir.All.Where(s=>Enumerable.Range(1,2).All(n=>Dir.Step(c,s,n) is var far && Bare(far) && !b.Modules.Any(o=>o.Over(far.X,far.Z))))) return In(i,(c,side));
            }
            return null;
        }
        static Use Use(Pattern p,Placed at)
        {
            var m=at.M;
            string Work() => m.Trades.Contains(p.Recipe.Trade) ? p.Recipe.Trade : m.Trades[0];
            if (m.Connects!="") return new(m.Connects) {High=at.Y>0};
            string name=m.Holds.ContainsKey("bed") ? m.Holds.ContainsKey("firepit") ? "room" : "bedroom" : m.Category=="workshop" && m.Trades.Length>0 ? Work()+" workshop" : m.Room=="cellar" ? "cellar" : m.Category;
            return new(name,m.Holds.OrderBy(h=>h.Key,StringComparer.Ordinal).Select(h=>(h.Key,h.Value)).ToArray()) {High=at.Y>0};
        }
    }
}
