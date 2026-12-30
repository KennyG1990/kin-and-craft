using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // What the game says about a thing, as far as it matters for where it is kept. Fresh: hours until it begins to spoil, or nothing when it never does.
    internal sealed record Makeup(bool Eaten=false,double? Fresh=null,bool Tool=false,bool Worn=false,string Material=null);
    // What lies in a chest: how many slots of each kind, and how many are empty.
    // Set: what a player says that it is for.
    internal sealed record Shelving(IReadOnlyDictionary<string,int> Kinds,int Empty,string Set=null)
    {
        internal string Leads => Set!=null && Set!=Sorting.Any ? Set : Kinds.Count==0 ? null : Kinds.OrderByDescending(k=>k.Value).ThenBy(k=>Array.IndexOf(Sorting.Kinds,k.Key)).First().Key;
        internal int Of(string kind) => Kinds.GetValueOrDefault(kind);
    }

    // Every kind of goods has a chest of its own, as far as there are enough of them. It is an order for putting away and for tidying up, and never a reason to wait: when the right chest is full any
    // other one will do.
    internal static class Sorting
    {
        internal const string Timber="timber", Earth="earth", Plants="plants", Fresh="fresh", Dry="dry", Hides="hides", Metal="metal", Wares="wares", Tools="tools", Other="other", Any="any";
        internal static readonly string[] Kinds={Timber,Earth,Plants,Fresh,Dry,Hides,Metal,Wares,Tools,Other};
        internal static bool Known(string kind) => kind==Any || Kinds.Contains(kind);
        // Those that share a chest sooner than others while there are only a few.
        static readonly string[][] families={new[] {Timber,Earth,Metal},new[] {Fresh,Dry},new[] {Plants,Hides,Wares,Tools,Other}};
        internal static bool Kin(string a,string b) => a!=null && b!=null && families.Any(f=>f.Contains(a) && f.Contains(b));
        internal const double Soon=30*24; // What spoils within a month is fresh food.

        // By the first word of its name, when the data of the game would lead somewhere else.
        static readonly Dictionary<string,string> words=new[]
        {
            (Timber,"log stick firewood plank board woodbeam supportbeam debarkedlog roughhewnfence roughhewnfencegate woodenfence woodenfencegate ladder bamboostakes"),
            (Earth,"soil clay rawclay cob daub sand gravel stonebrick tile stone rock flint cobblestone packeddirt peat peatbrick mortar quicklime slakedlime lime brick rawbrick burnedbrick refractorybrick saltpeter salt"),
            (Plants,"drygrass cattailtops papyrustops catttailtops oakbark plantdebris reeds seeds treeseed flaxfibers flaxtwine rope coil cloth linen thatch hay compost flower sapling herbbundle basket reedchest resin coral coralchunk"),
            (Dry,"grain flour dough bread legume honeycomb pemmican spice"),
            (Hides,"hide leather bone antler tusk feather fat fat-rendered beeswax candle glueportion sinew horn"),
            (Metal,"ore looseores nugget crushed crystalizedore ingot metalbit metalplate metalscale metalchain metallamellae metalnailsandstrips rod coal charcoal coke gear slag powder ironbloom blistersteel strip solderbar metalchain gem largegear"),
            (Wares,"bowl crock jug claypot cookingpot storagevessel crucible toolmold ingotmold flowerpot planter shingle glass glassslab quartz lantern wateringcan claybrick claytile clayplanter waxseal"),
            (Tools,"torch arrow bullets armor shield clothes bandage poultice toolhead axehead knifeblade shovelhead hoehead spearhead pickaxehead hammerhead sawblade chiselblade scythehead arrowhead firestarter bag backpack quiver net fishtrap hoovedwearables")
        }.SelectMany(k=>k.Item2.Split(' ').Select(w=>(w,k.Item1))).GroupBy(w=>w.w).ToDictionary(g=>g.Key,g=>g.First().Item2);

        internal static string Kind(string code,Makeup its=null)
        {
            its??=new(); string plain=code==null ? "" : code[(code.IndexOf(':')+1)..];
            if (its.Tool || its.Worn) return Tools;
            string first=plain.Split('-')[0];
            if (words.TryGetValue(first,out string kind)) return kind;
            if (its.Eaten) return its.Fresh is { } hours && hours<Soon ? Fresh : Dry;
            return its.Material?.ToLowerInvariant() switch
            {
                "wood" => Timber, "soil" or "stone" or "sand" or "gravel" or "brick" or "mantle" => Earth, "plant" or "leaves" or "cloth" => Plants,
                "ore" or "metal" => Metal, "ceramic" or "glass" => Wares, _ => Other
            };
        }

        // How well a chest suits a kind. The larger the better, and none is wrong.
        internal static int Suits(Shelving chest,string kind) => chest.Set==Any ? 2 : chest.Set!=null && chest.Set!=kind ? -1 : chest.Leads is not { } leads ? 3 : leads==kind ? 4 : chest.Of(kind)>0 ? 2 : Kin(leads,kind) ? 1 : 0;
        // In which order somebody tries the chests. First: they come before all others, such as one that is a store for this kind because a player has said so.
        internal static IEnumerable<int> Order(IReadOnlyList<Shelving> chests,string kind) =>
            Enumerable.Range(0,chests.Count).OrderByDescending(n=>Suits(chests[n],kind)).ThenByDescending(n=>chests[n].Empty>0).ThenBy(n=>n);

        // Whether they want another store. The first one as soon as they keep more kinds of goods than they have chests, and each further one before the others are full.
        internal const int Few=3, Each=4; // Stores of a small community, and people for each one of a large one.
        internal static bool Store(IReadOnlyList<Shelving> chests,int stores,int people)
        {
            if (chests.Count==0 || stores>=Math.Max(Few,people/Each)) return false;
            int full=chests.Sum(c=>c.Kinds.Values.Sum()), empty=chests.Sum(c=>c.Empty);
            return stores==0 && full>empty/2 && chests.SelectMany(c=>c.Kinds.Keys).Distinct().Count()>chests.Count || empty<(full+empty)/5;
        }

        // So far away that nobody should go there twice for the same chest.
        internal const int Distant=24;
        internal static bool Far(Site a,Site b) => Math.Abs(a.X-b.X)+Math.Abs(a.Z-b.Z)>Distant;

        // What somebody carries over who has nothing else to do: one kind out of a chest where something else leads, into the one where it belongs, or into an empty one. Null when all is in order.
        // Every such step makes the mixed chests less mixed, so there is an end to it. One chest stays empty for whatever comes.
        // May: whether anything of this kind can leave that chest now.
        internal static (int From,int To,string Kind)? Tidy(IReadOnlyList<Shelving> chests,System.Func<int,string,bool> may=null)
        {
            (int From,int To,string Kind)? best=null; int most=0;
            int spare=chests.Count(c=>c.Leads==null);
            for (int from=0;from<chests.Count;from++) if (chests[from].Set!=Any)
                foreach (var (kind,slots) in chests[from].Kinds)
                {
                    if (kind==chests[from].Leads || slots<=most || may?.Invoke(from,kind)==false) continue;
                    var to=Enumerable.Range(0,chests.Count).Where(n=>n!=from && chests[n].Empty>0 && chests[n].Set!=Any && (chests[n].Leads==kind || chests[n].Leads==null && spare>1))
                        .OrderByDescending(n=>Suits(chests[n],kind)).ThenByDescending(n=>chests[n].Empty).Select(n=>(int?)n).FirstOrDefault();
                    if (to is { } there) (best,most)=((from,there,kind),slots);
                }
            return best;
        }
    }
}
