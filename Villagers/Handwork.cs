using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #302. What people can make by hand from logs and dry grass, with a saw and an axe. The numbers are those of the game, and
    // before anybody makes something the recipe of the game has to agree. The star is the kind of wood, the same on both sides.
    internal static class Handwork
    {
        internal const string Logs="log-placed-*-ud", Packed="packeddirt", Soil="soil-*-none", Grass="drygrass", Torch="torch-basic-extinct-up", FlintAxe="axe-flint", FlintKnife="knife-generic-flint", Cobble="cobblestone-*", Slab="cobblestoneslab-*-down-free", Rope="rope", Cob="cob-none", Turf="soil-medium-none"; // #689. Cob is earth and dry grass. For a roof of sod the game takes only this earth.
        internal static readonly string[] Reeds={"cattailtops","papyrustops"}; // What grows by the water, for rope.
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
            new("knifeblade-flint",1,null,("flint",1)) {Knaps=true}, new(FlintKnife,1,null,("knifeblade-flint",1),("stick",1)), // #205
            new("hay-normal-ud",1,null,(Grass,8)), new("bed-hay-head-north",1,null,("hay-normal-ud",3)),
            new("slantedroofing-thatch-east-free",4,null,("hay-normal-ud",2)), new("slantedroofingridge-thatch-ns-free",4,null,("hay-normal-ud",3)),
            new("slantedroofingcornerinner-thatch-east-free",4,null,("hay-normal-ud",3)), new("slantedroofingcornerouter-thatch-east-free",4,null,("hay-normal-ud",3)),
            new("slantedroofingtip-thatch-free",4,null,("hay-normal-ud",4)),
            // #689. Before the roofs of boards, because sod is no kind of wood.
            new(Cob,10,null,(Soil,4),(Grass,5)),
            new("slantedroofing-sod-east-free",4,null,(Grass,2),("plank-*",4),(Turf,1)), new("slantedroofingridge-sod-ns-free",4,null,(Grass,3),("plank-*",6),(Turf,1)),
            new("slantedroofingcornerinner-sod-east-free",4,null,(Grass,3),("plank-*",6),(Turf,1)), new("slantedroofingcornerouter-sod-east-free",4,null,(Grass,3),("plank-*",2),(Turf,1)),
            new("slantedroofingtip-sod-free",4,null,(Grass,4),("plank-*",4),(Turf,1)),
            new("slantedroofing-*-east-free",1,null,("plank-*",6)), new("slantedroofingridge-*-ns-free",1,null,("plank-*",6)),
            new("slantedroofingcornerinner-*-east-free",1,null,("plank-*",6)), new("slantedroofingcornerouter-*-east-free",1,null,("plank-*",6)),
            new("slantedroofingtip-*-free",1,null,("plank-*",8)),
            // #366. A pen for animals.
            new("roughhewnfence-*-ew-free",8,"axe",(Logs,2),("stick",2)), new("roughhewnfencegate-*-n-closed-free",2,"axe",(Logs,4),("stick",4)), new("trough-genericwood-large-head-north",1,null,("plank-*",5)),
            new("plankslab-*-down-free",1,null,("plank-*",2)), // #540. A ledge above the water.
            new(Packed,6,null,(Soil,6)), // #599. For a bank.
            new(Rope,1,null,(Reeds[0],6)), new(DrawGate.Bar,3,null,("plank-*",8),(Rope,1)), new(DrawGate.Winch,1,null,("plank-*",4),(Logs,1),(Rope,2)), // #627. A smith would take nails instead of the rope.
            new(Cobble,2,null,("stone-*",8),("clay-blue",1)), // #608. Any clay will do.
            new(Slab,2,null,("stone-*",3),("clay-blue",1)), new("ladder-wood-*-north",3,null,("plank-*",6),("stick",1)), // #875
            // #578. Farm folds, woven fences, dry stone walls, nests, small troughs and wooden stairs.
            new("wattle-sticks-ew-free",5,"knife",("stick",5)), new("wattlegate-sticks-n-closed-left-free",1,"knife",("stick",3)),
            new("drystonefence-*-ew-free",1,null,("stone-*",6)), new("henbox",1,null,("plank-*",5),(Grass,1)),
            new("trough-genericwood-small-ns",1,null,("plank-*",3)), new("plankstairs-*-up-north-free",1,null,("plank-*",3)),
            // #672. Firebricks and synthetic fire clay.
            new(Firebricks.RawBrick,1,null,(Firebricks.FireClay,Firebricks.ClayPerBrick)),
            new(Firebricks.FireClay,Firebricks.SynthClayOut,null,("clay-blue",Firebricks.SynthClayOut),(Firebricks.PowderFlint,1)),
            new(PondPlan.Stone,2,null,("stone-*",9)), new(PondPlan.Slots,1,null,("plank-*",3),("stick",4),(Rope,2)), new(Netting.Net,1,null,("stick",4),(Rope,1)) // #703
        };
        static readonly HashSet<string> drystones=new()
        {
            "andesite","chalk","chert","conglomerate","limestone","claystone","granite","sandstone","shale",
            "basalt","peridotite","phyllite","slate","bauxite","kimberlite","suevite","whitemarble","redmarble","greenmarble"
        };
        // Fire clay comes last, because an oven and a crucible take it. Of other rocks the game makes none.
        internal static readonly string[] Clays={"clay-blue","clay-red","clay-fire"};
        static readonly string[] RegularClays={"clay-blue","clay-red"};
        static readonly HashSet<string> rocks=new() {"andesite","chalk","chert","conglomerate","limestone","claystone","granite","sandstone","shale","basalt","peridotite","phyllite","slate","bauxite","suevite","whitemarble","greenmarble","redmarble","kimberlite"};
        // The rock of a block of cobblestone that somebody can make, or null.
        internal static string Rock(string code) => Star(code,Cobble) is { Length: >0 } rock && rocks.Contains(rock) ? rock : null;
        static string Clay(int count,IReadOnlyDictionary<string,int> have,Func<string,bool> lies) => Clays.OrderByDescending(c=>(have?.GetValueOrDefault(c) ?? 0)>=count).ThenByDescending(c=>lies?.Invoke(c)==true).First();
        static string RegularClay(int count,IReadOnlyDictionary<string,int> have,Func<string,bool> lies) => RegularClays.OrderByDescending(c=>(have?.GetValueOrDefault(c) ?? 0)>=count).ThenByDescending(c=>lies?.Invoke(c)==true).First();
        static string Reed(int count,IReadOnlyDictionary<string,int> have,Func<string,bool> lies) => Reeds.OrderByDescending(c=>(have?.GetValueOrDefault(c) ?? 0)>=count).ThenByDescending(c=>lies?.Invoke(c)==true).First();
        internal static IEnumerable<Work> All => all;

        // #425. What the files of the mods add to that, by the recipes of the game.
        static Craft[] learned=Array.Empty<Craft>();
        internal static void Learn(IEnumerable<Craft> crafts) => learned=crafts.ToArray();
        internal static IEnumerable<Craft> LearnedFor(string code) => learned.Where(c=>c.Makes==code);
        static bool Known(string code) => all.Any(w=>Star(code,w.Makes)!=null) || learned.Any(c=>c.Makes==code);
        internal static bool Takes(string makes,string part) => learned.Any(c=>c.Makes==makes && c.From.Any(p=>p.Any.Contains(part)));

        // What stands for the star, "" where the pattern has none, and null when it is something else.
        internal static string Star(string code,string pattern) => !Material.Like(code,pattern) ? null : pattern.IndexOf('*') is >=0 and var at ? code[at..(code.Length-(pattern.Length-at-1))] : "";
        // Have is what they could take for it, when there is a choice, and Lies says what the land around has.
        internal static Work Of(string code,string any="oak",IReadOnlyDictionary<string,int> have=null,Func<string,bool> lies=null)
        {
            foreach (var w in all.Where(w=>(w.Makes!=Cobble || Rock(code)!=null) && (w.Makes!=Rope || learned.All(c=>c.Makes!=Rope)))) // A maker of rope knows more ways to it.
                if (Star(code,w.Makes) is { } wood)
                {
                    if (w.Makes=="drystonefence-*-ew-free" && !drystones.Contains(wood) || w.Makes==Slab && !rocks.Contains(wood)) continue;
                    string of=wood=="" ? Lying(w,have,any,lies) : wood;
                    return w with {Makes=code,From=w.From.Select(f=>(w.Makes==Firebricks.RawBrick ? f.Code : w.Makes==Firebricks.FireClay && RegularClays.Contains(f.Code) ? RegularClay(f.Count,have,lies) : Clays.Contains(f.Code) ? Clay(f.Count,have,lies) : Reeds.Contains(f.Code) ? Reed(f.Count,have,lies) : f.Code.Replace("*",of),f.Count)).ToArray()};
                }
            return learned.Where(c=>c.Makes==code).Select(c=>c.With(have,any)).OrderBy(w=>Craft.Lacks(w,have))
                .ThenBy(w=>w.From.Count(f=>(have?.GetValueOrDefault(f.Code) ?? 0)<f.Count && lies?.Invoke(f.Code)!=true && !Known(f.Code))).ThenBy(w=>w.From.Count(f=>Find.For(f.Code)==null)).FirstOrDefault();
        }
        static readonly string[] Loams={"medium","low","verylow"};
        internal static bool Poor(string soil) => soil==null || Loams.Contains(soil);
        // How much packed dirt they get out of the soil that lies there.
        internal static int Loam(IReadOnlyDictionary<string,int> lies) => Loams.Sum(l=>lies.GetValueOrDefault(Soil.Replace("*",l))/6*6);
        // Only for a bank of earth, which has a ditch beside it. Nobody digs soil for anything else.
        internal static bool Bank(IReadOnlyDictionary<string,string[]> style) => style?.GetValueOrDefault("wall") is [Packed,..];
        // #689. Nobody makes a wall of earth where the house is meant to be of something else.
        internal static bool Suits(string code,IReadOnlyDictionary<string,string[]> style) => code==Packed ? Bank(style) : !OfEarth(code) || style?.Values.Any(b=>b.Any(c=>code==Cob ? c==Cob : c.Contains(Sod)))==true;
        internal static readonly string[] Soils=Loams.Select(l=>Soil.Replace("*",l)).ToArray();
        internal static bool OfEarth(string block) => block==Cob || block?.Contains(Sod)==true;
        const string Sod="-sod-"; internal const string Turfed="slantedroofing-sod-east-free";
        internal static bool Earth(string code) => Loams.Any(l=>code==Soil.Replace("*",l));
        // #603. Any wood does for firewood and for a trough. So they take what lies there.
        static string Lying(Work w,IReadOnlyDictionary<string,int> have,string any,Func<string,bool> lies)
        {
            if (w.Makes==Cob) return Loams.OrderByDescending(l=>(have?.GetValueOrDefault(Soil.Replace("*",l)) ?? 0)>=w.From[0].Count).ThenByDescending(l=>lies?.Invoke(Soil.Replace("*",l))==true).First();
            if (w.Makes==Packed) return have==null ? Loams[0] : Loams.OrderByDescending(l=>Math.Min(6,have.GetValueOrDefault(Soil.Replace("*",l)))).First(); // Good earth is too good for it, and the game does not take it.
            // #667. A winch takes boards and a log. They choose a wood of which both are there.
            bool Whole(string wood) => w.From.Where(f=>f.Code.Contains('*')).All(f=>have.GetValueOrDefault(f.Code.Replace("*",wood))>=f.Count);
            if (have==null || w.From.FirstOrDefault(f=>f.Code.Contains('*')) is not { Code: { } } part || Whole(any)) return any;
            if (have.Select(h=>(Wood:Star(h.Key,part.Code),h.Value)).Where(h=>!string.IsNullOrEmpty(h.Wood) && Whole(h.Wood)).OrderByDescending(h=>h.Value).ThenBy(h=>h.Wood,StringComparer.Ordinal).Select(h=>h.Wood).FirstOrDefault() is { } both) return both;
            if (have.GetValueOrDefault(part.Code.Replace("*",any))>=part.Count) return any;
            return have.Where(h=>h.Value>=part.Count).Select(h=>(Wood:Star(h.Key,part.Code),h.Value)).Where(h=>!string.IsNullOrEmpty(h.Wood)).OrderByDescending(h=>h.Value).ThenBy(h=>h.Wood,StringComparer.Ordinal).Select(h=>h.Wood).FirstOrDefault() ?? any;
        }
        // The same out of what somebody carries. Firewood does not say which wood it comes from, and neither does a trough.
        internal static Work With(string code,IEnumerable<string> carried) => With(code,carried.Distinct().ToDictionary(c=>c,_=>int.MaxValue/2));
        internal static Work With(string code,IReadOnlyDictionary<string,int> pack)
        {
            if (all.FirstOrDefault(w=>Star(code,w.Makes)!=null) is not { } known) return Of(code,have:pack); // Of several ways it is the one that they carry enough for.
            var carried=pack.Keys;
            var of=known.From.Select(f=>f.Code).Where(f=>f.Contains('*')).ToArray();
            if (code is Packed or Rope or Cob or Firebricks.RawBrick or Firebricks.FireClay || Rock(code)!=null) return Of(code,have:pack);
            return Of(code,carried.SelectMany(c=>of.Select(f=>Star(c,f))).FirstOrDefault(w=>!string.IsNullOrEmpty(w)) ?? "oak",of.Length>1 ? pack : null);
        }
        // The wood that something is made of, or null.
        internal static string Wood(string code) => Star(code,Logs) ?? all.Where(w=>w.Makes.Contains('*') && w.Makes!=Cobble && !code.Contains("-thatch-") && !code.Contains("-sod-") && w.From.Any(f=>f.Code.Contains("log-") || f.Code.Contains("plank-"))).Select(w=>Star(code,w.Makes)).FirstOrDefault(s=>s!=null);

        // The parts of a house that need nothing else.
        static readonly HashSet<string> parts=new() {"wall","window","glass","post","logs","floor","deck","boards","roof","ridge","valley","hip","tip","door","bed","firepit","woodfloor","stonefloor","fence","gate","manger","palisade","grate","ledge","hay","parapet","henbox","trough","flatroof","stairs",PondPlan.Wall,PondPlan.Gate,
            "parapet","coping","corbel","straw","trunk","hurdle","halfboard","halfstone","ladder"}; // #875
        internal static bool Can(string role) => parts.Contains(role.Split('.')[0]);

        // Of what somebody makes this part: what the builder uses already, or the first that the style asks for. Rock: what they make cobblestone of. Without it they make none.
        // Stone: the rock of the loose stones that lie there. (#889)
        internal static string For(string kind,IReadOnlyDictionary<string,string> made,IReadOnlyDictionary<string,string[]> style,string wood,bool thatch=true,string rock=null,Func<string,bool> can=null,bool keepGlass=false,string stone=null,bool anyDoor=false)
        {
            stone=stone!=null && rocks.Contains(stone) ? stone : rock ?? "granite";
            string role=kind.Split('.')[0];
            if (made?.GetValueOrDefault(kind) is { } known) return known;
            if (role is "grass") return Grass;
            if (role is "firewood") return role;
            // #941. The plan of the first cottage says nothing about its door. Without anyDoor nobody makes one there.
            if (anyDoor && role=="door" && style?.ContainsKey(kind)!=true && style?.ContainsKey(role)!=true && "door-solid-"+wood is var leaf && Of(leaf)!=null) return leaf;
            if (!keepGlass && role is "window" or "glass") role=kind="wall"; // Nobody makes glass there, so the wall is closed.
            string roof=role is "ridge" or "valley" or "hip" or "tip" ? made?.GetValueOrDefault("roof")?.Split('-')[1] : null;
            if (roof!=null) wood=roof; // Whatever else they build with.
            var liked=(style?.GetValueOrDefault(kind) ?? Array.Empty<string>()).Concat(style?.GetValueOrDefault(role) ?? Array.Empty<string>()).Concat(Material.Kinds(role));
            foreach (string like in liked.Where(l=>(thatch || roof=="thatch" || !l.Contains("-thatch-")) && can?.Invoke(l)!=false))
                if (Star(like,Cobble)!=null) { if (rock!=null) return Masonry.Block(rock); }
                else foreach (string sub in like.Contains('*') ? new[] {wood,stone,"normal"} : new[] {wood})
                    if (like.Replace("*",sub) is var code && !code.EndsWith('-') && (code==Logs.Replace("*",sub) || Of(code)!=null && Suits(code,style)) && (roof==null || code.Split('-')[1]==roof)) return code;
            if (role=="stonefloor") return For("woodfloor",made,style,wood,thatch,rock,can,keepGlass,stone); // Any floor is better than earth.
            return kind!=role ? For(role,made,style,wood,thatch,rock,can,keepGlass,stone) : null;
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
                if (within.Contains(code) || (code==Firebricks.FireClay && within.Count>0 && !within.Contains(Firebricks.RawBrick)) || Of(code,any,There(),lies) is not { } work || work.Tool!=null && tool?.Invoke(work)==false) { raw[code]=raw.GetValueOrDefault(code)+count; return; }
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
