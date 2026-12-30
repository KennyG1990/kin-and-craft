using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    // Where the goods of a camp lie: with their own kind, as long as there is a chest for it that has room.
    internal sealed partial class Membership
    {
        readonly Dictionary<AssetLocation,string> kinds=new();
        readonly Dictionary<(Site At,string Kind),double> misplaced=new(); // Since when something has been in the wrong chest.
        double tidied=double.MinValue;
        const double Stays=2, Pauses=.5; // Hours. What somebody has just brought together for their work stays, and they do not tidy up all day.

        internal string KindOf(CollectibleObject what)
        {
            if (what?.Code==null) return Sorting.Other;
            if (kinds.TryGetValue(what.Code,out string known)) return known;
            var rots=what.TransitionableProps?.FirstOrDefault(t=>t.Type==EnumTransitionType.Perish);
            return kinds[what.Code]=Sorting.Kind(what.Code.ToString(),new(what.NutritionProps!=null || rots!=null,rots?.FreshHours?.avg,what.Tool!=null,
                what is Vintagestory.GameContent.ItemWearable,(what as Block)?.BlockMaterial.ToString()));
        }
        // Also for a name that stands for several, such as every kind of soil.
        string KindOf(string code) => code.Contains('*') ? Sorting.Kind(code) : new AssetLocation(Codes.Full(code)) is var at && ((CollectibleObject)api.World.GetItem(at) ?? api.World.GetBlock(at)) is { } what ? KindOf(what) : Sorting.Kind(code);
        Shelving Shelved(Site at,IInventory chest,int coming=0) => Shelved(chest,coming) with {Set=Labels.GetValueOrDefault(at)};
        Shelving Shelved(IInventory chest,int coming=0) => new(chest.Where(s=>!s.Empty).GroupBy(s=>KindOf(s.Itemstack.Collectible)).ToDictionary(g=>g.Key,g=>g.Count()),Math.Max(0,chest.Count(s=>s.Empty)-coming));
        // Into one that they are about to take down nothing goes any more, as long as there is another one.
        internal int Fitting(Site at,ItemSlot goods,IPlayer self) => !Alone ? 0 : Suits(at,KindOf(goods.Itemstack?.Collectible),self)+(Piles.Contains(at) ? 3 : 0); // First those that everybody uses.
        int Suits(Site at,string kind,IPlayer self) => Read() is { } v && Unneeded(v).Contains(at) ? -1 : kind!=null && ChestAt(at,self) is { } chest ? Sorting.Suits(Shelved(at,chest),kind) : 0;

        // Somebody carries things to where others of their kind lie. One at a time. True when they began. Idle: they have nothing else to do.
        bool TidyUp(Register v,Resident who,string duty,IPlayer owner,Resident[] people,bool idle)
        {
            int pockets=who.FreePockets(duty);
            if (CreativeConstruction || pockets==0 || !idle && Hour<tidied+Pauses) return false;
            var worked=(v.Workplaces ?? Array.Empty<Workshop>()).SelectMany(w=>w.Places.Values).Append(Trunk).Concat(Unneeded(v)).ToHashSet();
            var all=Piles.Where(p=>!worked.Contains(p)).Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null).ToArray();
            var ours=all.Select(c=>c.At).ToHashSet();
            var orders=people.Select(r=>r.OpenOrder).Where(o=>o?.Places!=null).ToArray();
            if (all.Length<2 || orders.Any(o=>o.Places.TryGetValue("from",out var from) && ours.Contains(from) && ours.Contains(o.Places.GetValueOrDefault("store")))) return false;
            var shelves=all.Select(c=>Shelved(c.At,c.Chest,orders.Count(o=>o.Places.GetValueOrDefault("store")==c.At))).ToArray();
            var wrong=all.SelectMany((c,n)=>shelves[n].Kinds.Keys.Where(k=>k!=shelves[n].Leads).Select(k=>(c.At,k))).ToHashSet();
            foreach (var gone in misplaced.Keys.Where(k=>ours.Contains(k.At) && !wrong.Contains(k)).ToArray()) misplaced.Remove(gone);
            foreach (var one in wrong) misplaced.TryAdd(one,Hour);
            // What somebody takes out of there for their work stays for them, and so does what nobody can carry in a pack.
            ItemSlot[] Loose(int n,string kind)
            {
                var taken=orders.Where(o=>o.Carries!=null && o.Places.ContainsValue(all[n].At)).SelectMany(o=>o.Carries).Select(c=>c.Code).ToHashSet();
                return all[n].Chest.Where(s=>!s.Empty && s.Itemstack.Collectible.Tool==null && Resident.Plain(s) is { } code && !taken.Contains(Codes.Full(code)) && Resident.Stocked(s).Holds==null && KindOf(s.Itemstack.Collectible)==kind).ToArray();
            }
            if (Sorting.Tidy(shelves,(n,kind)=>misplaced.TryGetValue((all[n].At,kind),out double since) && Hour-since>=Stays && Loose(n,kind).Length>0) is not { } step) return false;
            var goods=Loose(step.From,step.Kind).GroupBy(Resident.Plain).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.Ordinal).SelectMany(g=>g).Take(Math.Min(pockets,shelves[step.To].Empty))
                .GroupBy(Resident.Plain).Select(g=>new Parcel(Codes.Full(g.Key),g.Sum(s=>s.StackSize),g.First().Itemstack.GetName().ToLowerInvariant())).ToArray();
            tidied=Hour;
            who.StartErrand(duty,owner,new(all[step.From].At,all[step.To].At,Shelf.Common,goods));
            return true;
        }
    }
}
