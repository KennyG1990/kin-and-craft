using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // Somebody carries out of a workshop what nobody can use in it, or into the right chest of it. One at a time. True when they began.
        bool ClearShop(Register v,Resident who,string duty,IPlayer owner,Resident[] people)
        {
            int pockets=who.FreePockets(duty);
            if (CreativeConstruction || pockets==0 || Hour<cleared+Pauses/2) return false;
            var shops=(v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>v.Active(w.Person,Hour)!=null).ToArray(); var shared=Piles.Append(Trunk).ToHashSet();
            foreach (var chest in shops.SelectMany(w=>w.Places.Select(p=>(p.Value,w.Duty,Place:p.Key))).GroupBy(p=>p.Value,p=>(p.Duty,p.Place)))
            {
                var at=chest.Key; var uses=chest.ToArray();
                if (shared.Contains(at) || ChestAt(at,owner) is not { } box || people.Any(r=>r.OpenOrder?.Places?.ContainsValue(at)==true)) continue;
                var others=shops.Where(w=>w.Places.ContainsValue(at)).SelectMany(w=>w.Places.Where(p=>p.Value!=at && !shared.Contains(p.Value)).Select(p=>(w.Duty,p.Key,At:p.Value))).ToArray();
                var wrong=box.Where(s=>!s.Empty && Resident.Plain(s)!=null && Resident.Stocked(s).Holds==null).Select(s=>(Slot:s,Kind:KindOf(s.Itemstack.Collectible)))
                    .Select(s=>(s.Slot,s.Kind,Says:ShopShelves.Judge(uses,others.Select(o=>(o.Duty,o.Key)),Resident.Plain(s.Slot),s.Kind))).Where(s=>s.Says.Moves).ToArray();
                // What somebody has only just brought may be for something that they are about to make.
                foreach (var key in misplaced.Keys.Where(k=>k.At==at && wrong.All(w=>"shop "+Resident.Plain(w.Slot)!=k.Kind)).ToArray()) misplaced.Remove(key);
                foreach (var w in wrong) misplaced.TryAdd((at,"shop "+Resident.Plain(w.Slot)),Hour);
                var due=wrong.Where(w=>Hour-misplaced[(at,"shop "+Resident.Plain(w.Slot))]>=Stays).ToArray();
                foreach (var load in due.GroupBy(w=>(w.Kind,w.Says.To)).OrderByDescending(g=>g.Count()))
                {
                    var own=load.Key.To==null ? null : others.Where(o=>o.Key==load.Key.To).Select(o=>o.At).FirstOrDefault(p=>ChestAt(p,owner)?.Any(s=>s.Empty)==true);
                    var to=own!=null ? (At:own,Room:ChestAt(own,owner).Count(s=>s.Empty)) : Aside(v,owner,at,false,load.Key.Kind);
                    if (to is not { } there || there.At==at) continue;
                    var goods=load.Take(Math.Min(pockets,there.Room)).GroupBy(w=>Resident.Plain(w.Slot)).Select(g=>new Parcel(Codes.Full(g.Key),g.Sum(w=>w.Slot.StackSize),g.First().Slot.Itemstack.GetName().ToLowerInvariant())).ToArray();
                    who.StartErrand(duty,owner,new(at,there.At,shops.First(w=>w.Places.ContainsValue(at)) is var of && of.Person==who.Read("identity") ? null : of.Name,goods));
                    cleared=Hour;
                    return true;
                }
            }
            return false;
        }
    }
}
