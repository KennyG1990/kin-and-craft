using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #144. What a smith can see of a village, without any game types so it can be checked offline.
    // Goods are the contents of the first slots of a chest. Free says whether it can be used right now.
    internal sealed record ShopPart(string Kind,Site At,bool Free,string[] Goods=null,bool Space=false);

    internal static class SmithShop
    {
        internal const int Reach=12;
        static readonly (string Kind,string Place,string Name)[] Parts={
            ("firepit","fire","firepit"),("mold","mold","ingot mold"),("forge","forge","forge")};
        static readonly (int X,int Z)[] Sides={(0,-1),(1,0),(0,1),(-1,0)};

        static int Away(Site a,Site b) => Math.Abs(a.X-b.X)+Math.Abs(a.Z-b.Z);
        internal static bool Beside(Site a,Site b) => Away(a,b)==1;
        static bool Holds(ShopPart p,params string[] codes) => p.Goods!=null && p.Goods.Length>=codes.Length &&
            codes.Select((c,i)=>p.Goods[i]=="game:"+c).All(x=>x);

        // The nearest anvil with everything else around it. Several villages, floors or smiths never mix.
        internal static (IReadOnlyDictionary<string,Site> Places,string Problem) Find(Site from,IEnumerable<ShopPart> seen,
            Func<Site,string> location)
        {
            var parts=seen.ToArray();
            string problem=null;
            var anvils=parts.Where(p=>p.Kind=="anvil" && p.At.Dimension==from.Dimension)
                .OrderBy(p=>Away(p.At,from)+Math.Abs(p.At.Y-from.Y)).ThenBy(p=>p.At.X).ThenBy(p=>p.At.Z).ThenBy(p=>p.At.Y);
            foreach (var anvil in anvils)
            {
                var found=Around(anvil,parts,"The anvil at "+location(anvil.At),out var missing);
                if (found!=null) return (found,null);
                // Speak about the one the player most likely means.
                problem??=missing;
            }
            return (null,problem ?? "This village has no anvil.");
        }

        static IReadOnlyDictionary<string,Site> Around(ShopPart anvil,ShopPart[] parts,string where,out string problem)
        {
            problem=anvil.Free ? null : where+" is in use or closed to you.";
            if (problem!=null) return null;
            var near=parts.Where(p=>p.At.Dimension==anvil.At.Dimension && p.At.Y==anvil.At.Y && Away(p.At,anvil.At)<=Reach)
                .OrderBy(p=>Away(p.At,anvil.At)).ThenBy(p=>p.At.X).ThenBy(p=>p.At.Z).ToArray();
            var places=new Dictionary<string,Site> {["anvil"]=anvil.At};
            string Lacks(string what) => $"{where} has no {what} within {Reach} blocks on the same floor.";
            foreach (var (kind,place,name) in Parts)
            {
                var all=near.Where(p=>p.Kind==kind).ToArray();
                var one=all.FirstOrDefault(p=>p.Free);
                if (one==null)
                {
                    problem=all.Length==0 ? Lacks(name) : $"The {name} near the anvil is in use or closed to you.";
                    return null;
                }
                places[place]=one.At;
            }
            // A chest is known by what is in it.
            var chests=near.Where(p=>p.Kind=="chest" && p.Free).ToArray();
            var yard=chests.FirstOrDefault(p=>Holds(p,"firewood","charcoal","nugget-nativecopper"));
            if (yard==null) { problem=Lacks("chest with firewood, charcoal and copper nuggets in its first slots"); return null; }
            var bench=chests.FirstOrDefault(p=>Holds(p,"hammer-copper","stick"));
            if (bench==null) { problem=Lacks("chest with a copper hammer and one stick in its first slots"); return null; }
            var store=chests.FirstOrDefault(p=>p!=yard && p!=bench && p.Space);
            if (store==null) { problem=Lacks("third chest with a free slot"); return null; }
            places["yard"]=yard.At;
            places["bench"]=bench.At;
            places["store"]=store.At;
            return places;
        }

        // The game's walker can climb onto the edge of a low anvil. So a smith who stands beside it, or is
        // about to, first steps to a clear cell one further away. No neighbour of theirs touches the anvil.
        internal static Site Aisle(Site beside,Site anvil,Func<Site,bool> floor) =>
            Sides.Select(s=>beside with {X=beside.X+s.X,Z=beside.Z+s.Z})
                .FirstOrDefault(c=>c!=anvil && floor(c));

        // Where to stand at a station: the free face nearest to the anvil, so the work stays close together.
        internal static Site Face(Site station,Site anvil,Func<Site,bool> floor) =>
            Sides.Select(s=>station with {X=station.X+s.X,Z=station.Z+s.Z}).Where(c=>c!=anvil && floor(c))
                .OrderBy(c=>Away(c,anvil)).FirstOrDefault();
    }
}
