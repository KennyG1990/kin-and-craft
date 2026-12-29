using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #425. A good is known by its mod and its name. What the game itself has is written without "game:" in this mod, because almost everything is from there.
    internal static class Codes
    {
        const string Game="game:";
        internal static string Full(string code) => string.IsNullOrEmpty(code) || code.Contains(':') ? code : Game+code;
        internal static string Short(string full) => full?.StartsWith(Game,StringComparison.Ordinal)==true ? full[Game.Length..] : full;
    }

    // #425. What one product takes, by one recipe of the game. Wear is what the recipe costs each of its tools.
    internal sealed record Craft(string Makes,int Count,string[] Tools,int Wear,params Craft.Part[] From)
    {
        // Each of the codes in Any will do, but what they take is all of one kind.
        internal sealed record Part(int Count,params string[] Any);

        // #607. Whether it is only what is left of one: a number on it is lower than on a new one, or a new one has no such number at all. New: one for each recipe. Marks: what is on each one that
        // somebody makes here, whatever the number is.
        internal static bool Rest(IReadOnlyDictionary<string,double> has,IReadOnlyCollection<IReadOnlyDictionary<string,double>> fresh,IReadOnlyCollection<string> marks) =>
            has.Count>0 && fresh.Count>0 && !fresh.Any(n=>has.All(h=>marks.Contains(h.Key) || n.TryGetValue(h.Key,out double least) && h.Value>=least));

        // The same with goods that lie there. Of several kinds it is one that is enough, and among those the one that there is most of.
        internal Handwork.Work With(IReadOnlyDictionary<string,int> have,string wood)
        {
            var left=new Dictionary<string,int>(have ?? new Dictionary<string,int>()); var from=new List<(string Code,int Count)>();
            foreach (var part in From.OrderBy(p=>p.Any.Length)) // Who has a choice comes last.
            {
                string code=part.Any.OrderByDescending(c=>left.GetValueOrDefault(c)>=part.Count).ThenByDescending(c=>left.GetValueOrDefault(c))
                    .ThenByDescending(c=>c.Split('-').Contains(wood)).ThenBy(c=>c,StringComparer.Ordinal).First();
                left[code]=left.GetValueOrDefault(code)-part.Count;
                int n=from.FindIndex(f=>f.Code==code);
                if (n<0) from.Add((code,part.Count)); else from[n]=(code,from[n].Count+part.Count);
            }
            return new(Makes,Count,Tools.Length==0 ? null : string.Join('+',Tools),from.ToArray()) {Wear=Wear};
        }
        internal static int Lacks(Handwork.Work work,IReadOnlyDictionary<string,int> have) => work.From.Count(f=>(have?.GetValueOrDefault(f.Code) ?? 0)<f.Count);
    }

    // #425. Every craft that people need for some products: also how to make the parts, as far as the crafting grid does that.
    internal static class Crafts
    {
        // A mod may give less for less, such as a short coil for one rope instead of three. The thing itself does not show that, so people
        // make it out of as much as any recipe takes.
        internal static Craft[] Whole(Craft[] ways)
        {
            string Sort(Craft c) => $"{c.Count} {string.Join('+',c.Tools.OrderBy(t=>t,StringComparer.Ordinal))} {string.Join(' ',c.From.Select(p=>string.Join('|',p.Any)).OrderBy(p=>p,StringComparer.Ordinal))}";
            int Of(Craft c,string part) => c.From.Where(p=>string.Join('|',p.Any)==part).Sum(p=>p.Count);
            bool More(Craft a,Craft b) => a.From.Sum(p=>p.Count)>b.From.Sum(p=>p.Count) && b.From.All(p=>string.Join('|',p.Any) is var part && Of(a,part)>=Of(b,part));
            return ways.Where(w=>!ways.Any(o=>Sort(o)==Sort(w) && More(o,w))).ToArray();
        }

        const int Deep=3, Kinds=3; // Parts of parts of parts. Where many kinds of a part will do, they take what is there.

        // Ways gives the crafts of one product, or why there is none. Nothing is made out of itself, not even in a roundabout way.
        internal static Craft[] Chain(IEnumerable<string> products,Func<string,(Craft[] Ways,string Why)> ways,Action<string,string> wrong)
        {
            var known=new Dictionary<string,Craft[]>(); var found=new Dictionary<string,(Craft[] Ways,string Why)>();
            (Craft[] Ways,string Why) Ways(string code) => found.TryGetValue(code,out var said) ? said : found[code]=ways(code);
            bool Leads(string from,string to,HashSet<string> seen) => from==to || seen.Add(from) && Parts(from).Any(p=>Leads(p,to,seen));
            IEnumerable<string> Parts(string code) => known.TryGetValue(code,out var all) ? all.SelectMany(c=>c.From).SelectMany(p=>p.Any) :
                Handwork.Of(code) is { } own ? own.From.Select(f=>f.Code) : Enumerable.Empty<string>();
            bool Take(string code,bool asked,out string why)
            {
                why=null;
                if (known.ContainsKey(code) || code!=Handwork.Rope && Handwork.Of(code)!=null) return false; // People know that already. For rope they learn the other ways too.
                (var all,why)=Ways(code);
                // Nobody takes a basket apart for its reeds. What a file asks for they make in any way.
                var fit=all.Where(c=>!c.From.SelectMany(p=>p.Any).Any(p=>Leads(p,code,new())) &&
                    (asked || !c.From.Where(p=>p.Any.Length<=Kinds).SelectMany(p=>p.Any).Any(p=>Ways(p).Ways.Any(w=>w.From.Any(f=>f.Any.Contains(code)))))).ToArray();
                if (fit.Length==0) { if (all.Length>0) why="every recipe for it needs the same thing again"; return false; }
                known[code]=Whole(fit); return true;
            }
            var next=new List<string>();
            foreach (string code in products.Distinct()) if (Take(code,true,out string why)) next.Add(code); else if (why!=null) wrong(code,why);
            for (int n=0;n<Deep && next.Count>0;n++)
                next=next.SelectMany(c=>known[c]).SelectMany(c=>c.From).Where(p=>p.Any.Length<=Kinds).SelectMany(p=>p.Any).Distinct().ToArray()
                    .Where(p=>Find.For(p)==null && Take(p,false,out _)).ToList(); // What grows in the land they fetch from there.
            return known.Values.SelectMany(c=>c).ToArray();
        }
    }

    // #607. Counts only fresh products matching a newly crafted stack, ignoring partially used items.
    internal static class StockMatch
    {
        internal static int CountFresh<T>(IEnumerable<T> items,Func<T,bool> sameKind,Func<T,bool> fresh,Func<T,int> count) =>
            items.Where(item=>sameKind(item) && fresh(item)).Sum(count);

        internal static bool SameAttributes(IReadOnlyDictionary<string,string> have,IReadOnlyDictionary<string,string> fresh)
        {
            int haveCount=have?.Count ?? 0, freshCount=fresh?.Count ?? 0;
            if (haveCount!=freshCount) return false;
            if (haveCount==0) return true;
            foreach (var (key,val) in have)
                if (!fresh.TryGetValue(key,out var expected) || expected!=val) return false;
            return true;
        }
    }
}
