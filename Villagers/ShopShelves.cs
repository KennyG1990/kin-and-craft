using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // What lies in which chest of a workshop: materials in one, the tools and parts that they work with in another, and what is finished in the third. What the trade has no use for lies in the store of the community.
    internal static class ShopShelves
    {
        sealed record Rule(string Duty,string Place,string[] Kinds,string Words);
        static readonly Rule[] rules=
        {
            new("smith","yard",new[] {Sorting.Metal},"firewood charcoal coke coal crucible ingotmold toolmold tongs firestarter"),
            new("smith","bench",Array.Empty<string>(),"hammer chisel stick tongs axehead knifeblade shovelhead hoehead spearhead pickaxehead hammerhead sawblade chiselblade scythehead arrowhead bladehead"),
            new("smith","store",new[] {Sorting.Tools},"metalnailsandstrips metalplate metalchain metalscale metallamellae rod"),
            new("potter","supply",Array.Empty<string>(),"clay rawclay drygrass stick firewood firestarter peatbrick charcoal"),
            new("potter","store",new[] {Sorting.Wares},"rawbrick burnedbrick refractorybrick"),
            new("glass","supply",Array.Empty<string>(),"ore quartz charcoal coke coal firestarter pickaxe burnedbrick refractorybrick powder lime sand"),
            new("glass","store",new[] {Sorting.Wares},"glass"),
            new("baker","supply",new[] {Sorting.Dry},"woodbucket firewood firestarter seeds"),
            new("baker","store",new[] {Sorting.Dry},""),
            new("cook","supply",new[] {Sorting.Fresh,Sorting.Dry,Sorting.Wares},"firewood firestarter stick woodbucket"),
            new("cook","store",new[] {Sorting.Fresh,Sorting.Dry,Sorting.Wares},""),
            new("breeder","supply",new[] {Sorting.Plants,Sorting.Dry,Sorting.Fresh},""),
            new("farmer","supply",new[] {Sorting.Plants,Sorting.Dry,Sorting.Fresh},"hoe"),
            new("butcher","bench",new[] {Sorting.Fresh,Sorting.Hides},"knife cleaver")
        };

        // Whether it belongs into the chest at this place. Null when nobody knows, such as for a trade out of a file of another mod or for a chest of tools.
        internal static bool? Keeps(string duty,string place,string code,string kind)
        {
            if (rules.FirstOrDefault(r=>r.Duty==duty && r.Place==place) is not { } rule || code==null) return null;
            string first=Codes.Short(code).Split('-')[0];
            return rule.Kinds.Contains(kind) || rule.Words.Split(' ').Contains(first);
        }

        // Where it should lie, when it lies at one of these places and does not belong there. Moves: false when it is all right where it is, or when nobody can tell. To: another place of this workshop,
        // or null when nobody in it has a use for this. At: all places that this chest is for, because with few chests they share one.
        internal static (bool Moves,string To) Judge(IReadOnlyCollection<(string Duty,string Place)> at,IEnumerable<(string Duty,string Place)> others,string code,string kind)
        {
            if (at.Count==0 || at.Any(p=>Keeps(p.Duty,p.Place,code,kind)!=false)) return (false,null);
            return (true,others.Where(p=>Keeps(p.Duty,p.Place,code,kind)==true).Select(p=>p.Place).FirstOrDefault());
        }
    }
}
