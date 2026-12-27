using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #302. What people can make by hand from logs and dry grass, with a saw and an axe. The numbers are those of the game, and
    // before anybody makes something the recipe of the game has to agree. The star is the kind of wood, the same on both sides.
    internal static class Handwork
    {
        internal const string Logs="log-placed-*-ud", Grass="drygrass", Torch="torch-basic-extinct-up", FlintAxe="axe-flint";
        internal sealed record Work(string Makes,int Count,string Tool,params (string Code,int Count)[] From)
        {
            public bool Knaps {get;init;} // A stone struck with another one, and not on the grid.
            public int Wear {get;init;}=1; // What each of the tools loses.
            internal string[] Tools => Tool?.Split('+') ?? Array.Empty<string>(); // #425. A recipe can take a hammer and a chisel.
        }
        static readonly Work[] all=
        {
            new("plank-*",12,"saw",(Logs,1)), new("firewood",4,"axe",(Logs,1)),
            new("planks-*-ud",1,null,("plank-*",4)), new("door-solid-*",1,null,("plank-*",6)),
            new("firestarter",1,null,(Grass,1),("stick",2)), new(Torch,1,null,(Grass,2),("stick",1)), // #408
            new("spearhead-flint",1,null,("flint",1)) {Knaps=true}, new("spear-generic-flint",1,null,("spearhead-flint",1),("stick",1)), // #203
            new("hoehead-flint",1,null,("flint",1)) {Knaps=true}, new("hoe-flint",1,null,("hoehead-flint",1),("stick",1)), // #486
            new("axehead-flint",1,null,("flint",1)) {Knaps=true}, new(FlintAxe,1,null,("axehead-flint",1),("stick",1)), // #640
            new("hay-normal-ud",1,null,(Grass,8)), new("bed-hay-head-north",1,null,("hay-normal-ud",3)),
            new("slantedroofing-thatch-east-free",4,null,("hay-normal-ud",2)), new("slantedroofingridge-thatch-ns-free",4,null,("hay-normal-ud",3)),
            new("slantedroofingcornerinner-thatch-east-free",4,null,("hay-normal-ud",3)), new("slantedroofingcornerouter-thatch-east-free",4,null,("hay-normal-ud",3)),
            new("slantedroofingtip-thatch-free",4,null,("hay-normal-ud",4)),
            new("slantedroofing-*-east-free",1,null,("plank-*",6)), new("slantedroofingridge-*-ns-free",1,null,("plank-*",6)),
            new("slantedroofingcornerinner-*-east-free",1,null,("plank-*",6)), new("slantedroofingcornerouter-*-east-free",1,null,("plank-*",6)),
            new("slantedroofingtip-*-free",1,null,("plank-*",8)),
            // #366. A pen for animals.
            new("roughhewnfence-*-ew-free",8,"axe",(Logs,2),("stick",2)), new("roughhewnfencegate-*-n-closed-free",2,"axe",(Logs,4),("stick",4)), new("trough-genericwood-large-head-north",1,null,("plank-*",5))
        };
        internal static IEnumerable<Work> All => all;

        // #425. What the files of the mods add to that, by the recipes of the game.
        static Craft[] learned=Array.Empty<Craft>();
        internal static void Learn(IEnumerable<Craft> crafts) => learned=crafts.ToArray();
        static bool Known(string code) => all.Any(w=>Star(code,w.Makes)!=null) || learned.Any(c=>c.Makes==code);
        internal static bool Takes(string makes,string part) => learned.Any(c=>c.Makes==makes && c.From.Any(p=>p.Any.Contains(part)));

        // What stands for the star, "" where the pattern has none, and null when it is something else.
        internal static string Star(string code,string pattern) => !Material.Like(code,pattern) ? null : pattern.IndexOf('*') is >=0 and var at ? code[at..(code.Length-(pattern.Length-at-1))] : "";
        // Have is what they could take for it, when there is a choice, and Lies says what the land around has.
        internal static Work Of(string code,string any="oak",IReadOnlyDictionary<string,int> have=null,Func<string,bool> lies=null)
        {
            foreach (var w in all)
                if (Star(code,w.Makes) is { } wood) { string of=wood=="" ? Lying(w,have,any) : wood; return w with {Makes=code,From=w.From.Select(f=>(f.Code.Replace("*",of),f.Count)).ToArray()}; }
            return learned.Where(c=>c.Makes==code).Select(c=>c.With(have,any)).OrderBy(w=>Craft.Lacks(w,have))
                .ThenBy(w=>w.From.Count(f=>(have?.GetValueOrDefault(f.Code) ?? 0)<f.Count && lies?.Invoke(f.Code)!=true && !Known(f.Code))).ThenBy(w=>w.From.Count(f=>Find.For(f.Code)==null)).FirstOrDefault();
        }
        // #603. Any wood does for firewood and for a trough. So they take what lies there.
        static string Lying(Work w,IReadOnlyDictionary<string,int> have,string any)
        {
            if (have==null || w.From.FirstOrDefault(f=>f.Code.Contains('*')) is not { Code: { } } part || have.GetValueOrDefault(part.Code.Replace("*",any))>=part.Count) return any;
            return have.Where(h=>h.Value>=part.Count).Select(h=>(Wood:Star(h.Key,part.Code),h.Value)).Where(h=>!string.IsNullOrEmpty(h.Wood)).OrderByDescending(h=>h.Value).ThenBy(h=>h.Wood,StringComparer.Ordinal).Select(h=>h.Wood).FirstOrDefault() ?? any;
        }
        // The same out of what somebody carries. Firewood does not say which wood it comes from, and neither does a trough.
        internal static Work With(string code,IEnumerable<string> carried) => With(code,carried.Distinct().ToDictionary(c=>c,_=>int.MaxValue/2));
        internal static Work With(string code,IReadOnlyDictionary<string,int> pack)
        {
            if (all.FirstOrDefault(w=>Star(code,w.Makes)!=null) is not { } known) return Of(code,have:pack); // Of several ways it is the one that they carry enough for.
            var carried=pack.Keys;
            var of=known.From.Select(f=>f.Code).Where(f=>f.Contains('*')).ToArray();
            return Of(code,carried.SelectMany(c=>of.Select(f=>Star(c,f))).FirstOrDefault(w=>!string.IsNullOrEmpty(w)) ?? "oak");
        }
        // The wood that something is made of, or null.
        internal static string Wood(string code) => Star(code,Logs) ?? all.Where(w=>w.Makes.Contains('*') && !code.Contains("-thatch-")).Select(w=>Star(code,w.Makes)).FirstOrDefault(s=>s!=null);

        // The parts of a house that need nothing else.
        static readonly HashSet<string> parts=new() {"wall","window","glass","post","logs","floor","deck","boards","roof","ridge","valley","hip","tip","door","bed","firepit","woodfloor","stonefloor","fence","gate","manger","palisade"};
        internal static bool Can(string role) => parts.Contains(role.Split('.')[0]);

        // Of what somebody makes this part: what the builder uses already, or the first that the style asks for.
        internal static string For(string kind,IReadOnlyDictionary<string,string> made,IReadOnlyDictionary<string,string[]> style,string wood,bool thatch=true)
        {
            string role=kind.Split('.')[0];
            if (made?.GetValueOrDefault(kind) is { } known) return known;
            if (role is "grass") return Grass;
            if (role is "firewood") return role;
            if (role is "window" or "glass") role=kind="wall"; // Nobody makes glass there, so the wall is closed.
            string roof=role is "ridge" or "valley" or "hip" or "tip" ? made?.GetValueOrDefault("roof")?.Split('-')[1] : null;
            if (roof!=null) wood=roof; // Whatever else they build with.
            var liked=(style?.GetValueOrDefault(kind) ?? Array.Empty<string>()).Concat(style?.GetValueOrDefault(role) ?? Array.Empty<string>()).Concat(Material.Kinds(role));
            foreach (string like in liked.Where(l=>thatch || roof=="thatch" || !l.Contains("-thatch-")))
                if (like.Replace("*",wood) is var code && !code.EndsWith('-') && (code==Logs.Replace("*",wood) || Of(code)!=null) && (roof==null || code.Split('-')[1]==roof)) return code;
            if (role=="stonefloor") return For("woodfloor",made,style,wood,thatch); // Any floor is better than earth.
            return kind!=role ? For(role,made,style,wood,thatch) : null;
        }

        // #437. How much dry grass one of so many people goes for. Nobody walks far for a handful, or carries more than two stacks.
        internal const int Sheaf=128, Handful=48;
        internal static int Share(int needed,int hands) => Math.Clamp((needed+hands-1)/Math.Max(1,hands),Handful,Sheaf);

        internal sealed record Step(Work Work,int Times); // Times: how often it can be made with what is there.
        const int Worth=4; // Nobody walks to the chest for less, as long as there is something else to do.

        // What is still missing from the land for all of this, what somebody can make right now, and what is not worth it yet.
        // Near is what lies in other chests. Nobody makes such a thing once more, and Fetch then says what they have to bring.
        // Idle is what nothing of all this takes.
        internal static (Dictionary<string,int> Raw,Step Now,Step Little) Plan(IEnumerable<KeyValuePair<string,int>> codes,IReadOnlyDictionary<string,int> have,Func<Work,bool> tool=null,string any="oak",Func<string,bool> lies=null,
            IReadOnlyDictionary<string,int> near=null,Dictionary<string,int> fetch=null,Dictionary<string,int> idle=null)
        {
            var left=new Dictionary<string,int>(have); var spare=new Dictionary<string,int>(); var raw=new Dictionary<string,int>(); Step now=null, little=null;
            var other=near==null ? null : new Dictionary<string,int>(near); var within=new HashSet<string>();
            IReadOnlyDictionary<string,int> There()
            {
                if (other==null) return left;
                var all=new Dictionary<string,int>(left);
                foreach (var (code,count) in other) all[code]=all.GetValueOrDefault(code)+count;
                return all;
            }
            void Need(string code,int count)
            {
                int there=Math.Min(left.GetValueOrDefault(code),count);
                left[code]=left.GetValueOrDefault(code)-there;
                count-=there;
                int more=Math.Min(spare.GetValueOrDefault(code),count); // Left over from what they will have made by then.
                spare[code]=spare.GetValueOrDefault(code)-more;
                if ((count-=more)==0) return;
                if (other?.GetValueOrDefault(code) is >0 and var lie)
                {
                    int come=Math.Min(lie,count);
                    other[code]=lie-come; fetch[code]=fetch.GetValueOrDefault(code)+come;
                    if ((count-=come)==0) return;
                }
                // What is made out of itself in a roundabout way is made by nobody.
                if (within.Contains(code) || Of(code,any,There(),lies) is not { } work || work.Tool!=null && tool?.Invoke(work)==false) { raw[code]=raw.GetValueOrDefault(code)+count; return; }
                int times=(count+work.Count-1)/work.Count, ready=work.From.Min(f=>left.GetValueOrDefault(f.Code)/f.Count);
                if (ready>=Math.Min(times,Worth)) now??=new(work,Math.Min(times,ready)); else if (ready>0) little??=new(work,ready);
                spare[code]+=times*work.Count-count;
                within.Add(code);
                foreach (var (from,each) in work.From) Need(from,times*each);
                within.Remove(code);
            }
            foreach (var (code,count) in codes) Need(code,count);
            if (idle!=null) foreach (var (code,count) in left) idle[code]=count;
            return (raw,now,little);
        }
    }
}
