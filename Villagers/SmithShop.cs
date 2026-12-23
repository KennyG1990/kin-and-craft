using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #144. What a smith can see of a village, without any game types so it can be checked offline.
    // Busy says why it cannot be used right now, and is null when it can. Goods are what lies in the first slots
    // of a chest. Space means that it has a free slot, and Clear that nothing but finished hammers is in it.
    internal sealed record ShopPart(string Kind,Site At,string Busy=null,(string Code,int Count)[] Goods=null,bool Space=false,bool Clear=false);

    internal static class SmithShop
    {
        internal const int Reach=12;
        static readonly (string Place,string Kind,string Name)[] Parts={
            ("fire","firepit","firepit"),("mold","mold","ingot mold"),("forge","forge","forge")};
        static readonly (int X,int Z)[] Sides={(0,-1),(1,0),(0,1),(-1,0)};

        static int Away(Site a,Site b) => Math.Abs(a.X-b.X)+Math.Abs(a.Z-b.Z);
        static IEnumerable<Site> Around(Site p) => Sides.Select(s=>p with {X=p.X+s.X,Z=p.Z+s.Z});
        internal static bool Beside(Site a,Site b) => Away(a,b)==1;
        // On the same floor and close enough to belong to one workshop.
        internal static bool Near(Site a,Site anvil) => a.Dimension==anvil.Dimension && a.Y==anvil.Y && Away(a,anvil)<=Reach;
        static bool Holds(ShopPart p,params (string Code,int Count)[] goods) => p.Goods!=null && p.Goods.Length>=goods.Length &&
            goods.Select((g,i)=>p.Goods[i].Code=="game:"+g.Code && p.Goods[i].Count>=g.Count).All(x=>x);

        // The nearest anvil with everything else around it. Several villages, floors or smiths never mix.
        // Check looks at one complete workshop more closely and says what is wrong with it, or null.
        internal static (IReadOnlyDictionary<string,Site> Places,string Problem) Find(Site from,IEnumerable<ShopPart> seen,
            Func<Site,string> location,Func<IReadOnlyDictionary<string,Site>,string> check=null)
        {
            var parts=seen.ToArray();
            var problems=new List<string>();
            var anvils=parts.Where(p=>p.Kind=="anvil" && p.At.Dimension==from.Dimension)
                .OrderBy(p=>Away(p.At,from)+Math.Abs(p.At.Y-from.Y)).ThenBy(p=>p.At.X).ThenBy(p=>p.At.Z).ThenBy(p=>p.At.Y).ToArray();
            foreach (var anvil in anvils)
            {
                string where="anvil at "+location(anvil.At);
                var found=Complete(anvil,parts,anvils,where,out var problem);
                if (found!=null && check?.Invoke(found) is { } why) problem=$"The {where} cannot be used yet. {why}.";
                if (problem==null) return (found,null);
                problems.Add(problem);
            }
            // The two nearest are the ones the player most likely means.
            return (null,problems.Count==0 ? "This village has no anvil." : string.Join(" ",problems.Take(2)));
        }

        static IReadOnlyDictionary<string,Site> Complete(ShopPart anvil,ShopPart[] parts,ShopPart[] anvils,string where,out string problem)
        {
            problem=anvil.Busy==null ? null : $"The {where} is {anvil.Busy}.";
            if (problem!=null) return null;
            var near=parts.Where(p=>Near(p.At,anvil.At))
                .OrderBy(p=>Away(p.At,anvil.At)).ThenBy(p=>p.At.X).ThenBy(p=>p.At.Z).ToArray();
            var places=new Dictionary<string,Site> {["anvil"]=anvil.At};
            string Pick(string place,IEnumerable<ShopPart> fitting,string name,string wanted)
            {
                var all=fitting.ToArray();
                if (all.FirstOrDefault(p=>p.Busy==null) is { } one) { places[place]=one.At; return null; }
                return all.Length==0 ? $"The {where} has no {wanted} within {Reach} blocks on the same floor."
                    : $"The {name} near the {where} is {all[0].Busy}.";
            }
            foreach (var (place,kind,name) in Parts)
                if ((problem=Pick(place,near.Where(p=>p.Kind==kind),name,name))!=null) return null;
            // A chest is known by what is in it.
            var chests=near.Where(p=>p.Kind=="chest").ToArray();
            problem=Pick("yard",chests.Where(p=>Holds(p,("firewood",1),("charcoal",10),("nugget-nativecopper",20))),"supply chest",
                "chest with 1 firewood, 10 charcoal and 20 copper nuggets in its first slots");
            if (problem!=null) return null;
            problem=Pick("bench",chests.Where(p=>Holds(p,("hammer-copper",1),("stick",1))),"tool chest",
                "chest with a copper hammer and one stick in its first slots");
            if (problem!=null) return null;
            // An empty chest comes first, so a hammer does not end up among someone's supplies. A chest that
            // stands closer to another anvil belongs there.
            problem=Pick("store",chests.Where(p=>p.Space && p.At!=places["yard"] && p.At!=places["bench"] &&
                    !anvils.Any(a=>Near(p.At,a.At) && Away(p.At,a.At)<Away(p.At,anvil.At))).OrderBy(p=>!p.Clear),
                "store chest","third chest with a free slot");
            return problem==null ? places : null;
        }

        // The game's walker can climb onto the edge of a low anvil. So a smith who stands beside it, or is
        // about to, first steps to a clear cell one further away. No neighbour of theirs touches the anvil.
        internal static Site Aisle(Site beside,Site anvil,Func<Site,bool> floor) =>
            Around(beside).FirstOrDefault(c=>c!=anvil && floor(c));

        // Where to stand at a station: the face nearest to the anvil, so the work stays close together. One that
        // touches the anvil needs a way around it.
        internal static (Site Face,Site Aisle) Stand(Site station,Site anvil,Func<Site,bool> floor)
        {
            foreach (var face in Around(station).Where(c=>c!=anvil && floor(c)).OrderBy(c=>Away(c,anvil)))
            {
                if (!Beside(face,anvil)) return (face,null);
                if (Aisle(face,anvil,floor) is { } aisle) return (face,aisle);
            }
            return (null,null);
        }
    }
}
