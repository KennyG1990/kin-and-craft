using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample.Library;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #326. A camp builds a place for a trade that lives from the land. That is a potter with clay, for now. They put up an
    // open shelter with a pit in it, and two chests that they brought along.
    internal sealed partial class Membership
    {
        const string Kiln="kiln", Clay="clay-blue";

        // What they want a shelter for, or null.
        Use Craft(Register v,Grant[] members,IPlayer self)
        {
            if (v.Buildings?.Any(b=>b.Plan==Kiln && !b.Quit)==true || !members.Any(g=>g.Terms.Duty=="potter" && g.Current(Hour))) return null;
            bool clay=Stores(v,self).Any(s=>s.Goods.Any(g=>g.Code=="game:"+Clay && g.Count>0)) || Look(v).High.ContainsKey(Clay); // The builder may have dug it out under a house.
            return clay ? new(Kiln,("pit",1),("chest",2)) : null;
        }

        // The chests take nails, and nobody there makes nails.
        void Bring(Use craft)
        {
            if (Read() is not { } v || Villages.Of(api) is not { } all || all.CampOf(v.Id) is not { } camp) return;
            var packs=new Dictionary<string,int>(camp.Packs ?? new());
            packs["chest-east"]=packs.GetValueOrDefault("chest-east")+craft.Of("chest");
            all.Keep(camp with {Packs=packs});
        }

        // The potter works in the shelter from the day it stands, wherever they worked before. True when they moved in.
        bool Occupy(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (duty!="potter" || v.Buildings?.LastOrDefault(b=>b.Plan==Kiln && b.Done && !b.Quit) is not { } shelter) return false;
            var plan=Standing(shelter);
            if (plan.Pits.Length==0) return false;
            Site At(Cell c) => new(c.X,c.Y,c.Z,shelter.At.Dimension);
            var pit=At(plan.Pits[0] with {Y=plan.Pits[0].Y+1}); // Its flame cell.
            if (home?.Places.GetValueOrDefault("kiln")==pit || v.Workplaces?.Any(w=>w.Person!=who.Read("identity") && w.Places.ContainsValue(pit) && v.Active(w.Person,Hour)!=null)==true) return false;
            var chests=plan.Pieces.Where(p=>p.Role=="chest").Select(p=>At(p.At)).Where(c=>ChestAt(c,owner)!=null).ToArray();
            if (chests.Length<2) return false;
            var places=who.Settle(duty,owner,v.Centre,new Chosen(who.GetName()).With(new Dictionary<string,Site> {["kiln"]=pit,["supply"]=chests[0],["store"]=chests[1]})).Places;
            if (places?.GetValueOrDefault("kiln")!=pit) return false;
            if (Settle(who,duty,places) is { } news) Say(owner,news);
            return true;
        }
    }
}
