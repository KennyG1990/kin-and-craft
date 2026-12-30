using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    // #913. A chest is known by what is in it, and nobody fetches goods without a chest to put them into. So somebody with a kiln and an empty chest beside it
    // never began, although all that they need lay in the village. Now the empty one is theirs as soon as they can bring something into it.
    internal sealed partial class Membership
    {
        const int NextLook=60000;
        readonly Dictionary<string,long> beginning=new();

        // True when they have a chest for their goods since now. With the next look they fetch the first ones.
        bool FirstGoods(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (Alone) return false; // In a camp all chests are for everybody, and they furnish their workshops themselves.
            if (!Trade.All.TryGetValue(duty,out var trade) || !trade.Stores || trade.Kind is "tree" or "site" || trade.Goods.All(g=>home?.Places.ContainsKey(g.Place)==true)) return false;
            string id=who.Read("identity"); long now=api.World.ElapsedMilliseconds;
            if (now<beginning.GetValueOrDefault(id)) return false;
            beginning[id]=now+NextLook;
            if (who.Beside(duty,owner,v.Centre,new Chosen(who.GetName(),home)) is not { } places) return false;
            var begun=Workshop.Of(id,who.GetName(),duty,places);
            if (ErrandFor(v,who,duty,begun,owner)==null) return false;
            if (Settle(who,duty,begun.Places) is { } news) Say(owner,news);
            return true;
        }
    }

    public partial class Resident
    {
        // Their station with the empty chests beside it, or null.
        internal IReadOnlyDictionary<string,Site> Beside(string duty,IPlayer owner,Site centre,Chosen chosen)
        {
            var trade=Needs(duty);
            var parts=Parts(trade,owner,centre,chosen.Values.ToArray());
            return TradePlaces.Begin(trade,parts,TradePlaces.Home(Spot(Pos.AsBlockPos),trade,parts,Named(parts,chosen),chosen).Places);
        }
    }
}
