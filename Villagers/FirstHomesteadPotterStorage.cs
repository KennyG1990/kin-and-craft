using System;
using System.Linq;
namespace VillageSample
{
    // #859. Read-only planning before a potter takes anything. A successful
    // match does not reserve a block, authorize a trade or change a village.
    internal sealed class FirstHomesteadPotterStorage
    {
        internal sealed record Layout(Site Home, Site Ore, Site Kiln, Site Bench, Site Supply, Site Outlet);
        // The server must supply each station from a fresh ownership, approach
        // and use check. The handle is the actual inventory, not a site label.
        internal sealed record View(Part Part, bool Accessible, object Handle=null);
        readonly FirstHomesteadMolds product;
        readonly int recipe;
        readonly Layout layout;
        readonly object input,output,home,ore;
        readonly Stock[] before,after;
        readonly int[] indices;
        FirstHomesteadPotterStorage(FirstHomesteadPottery order,Layout sites,View[] views,int[] slots)
        {
            product=order.Product;
            recipe=order.RecipeId;
            layout=sites;
            var supply=views[2]; var store=views[3];
            home=views[4].Handle;
            ore=views[5].Handle;
            input=supply.Handle;
            output=store.Handle;
            before=supply.Part.Goods.ToArray();
            after=store.Part.Goods.ToArray();
            indices=slots.ToArray();
        }

        internal static View[] Inspect(FirstHomesteadPottery order,
            Layout sites, params View[] seen)
        {
            if (order?.Product?.Ingredient() is not { } clay || order.RecipeId<0 ||
                sites==null || order.Work is not {FreeInputs:false,Stores:true,Free:1,Kind:"pit",Place:"kiln"} t ||
                t.Goods is not {Length:5} || t.Makes is not [var result] ||
                "game:"+result!=order.Product.Fired || t.Stations is not [{Place:"bench",Kind:"floor"}]) return null;
            var baseTrade=Trade.All["potter"];
            if(t.Goods[0]!=new Good("supply",clay[5..],order.Product.Clay,clay=="game:clay-red"?"red clay":"blue clay") ||
                !t.Goods.Skip(1).SequenceEqual(baseTrade.Goods.Skip(1)) ||
                t.Reach!=baseTrade.Reach || t.Climb!=baseTrade.Climb) return null;
            var points=new[]{sites.Kiln,sites.Bench,sites.Supply,sites.Outlet,sites.Home,sites.Ore};
            if(points.Distinct().Count()!=6 || points.Any(c=>c is not {Dimension:0}) ||
                seen is not {Length:6} || seen.Any(v=>v?.Part?.At==null || !v.Accessible ||
                    v.Part.Busy!=null || v.Part.Barred || v.Part.Theirs || v.Part.Order!=null) ||
                points.Any(c=>seen.Count(v=>v.Part.At==c)!=1)) return null;
            var views=points.Select(c=>seen.Single(v=>v.Part.At==c)).ToArray();
            if(views[0].Part.Kind!="pit" || views[1].Part.Kind!="floor" ||
                views.Take(2).Any(v=>v.Part.Goods!=null || v.Handle!=null) ||
                views.Skip(2).Any(v=>v.Part.Kind!="chest" || v.Handle==null || v.Part.Goods is not {Length:8}) ||
                views.Skip(2).Select(v=>v.Part.Goods).Distinct().Count()!=4 ||
                views.Skip(2).Select(v=>v.Handle).Distinct(System.Collections.Generic.ReferenceEqualityComparer.Instance).Count()!=4)
                return null;
            var outlet=views[3].Part.Goods;
            if(!outlet.Any(s=>s==default) || outlet.Any(s=>s!=default &&
                (s.Code!=order.Product.Fired || s.Count<=0 || s.Holds!=null || s.Room<0)))return null;
            return views;
        }

        internal static FirstHomesteadPotterStorage Match(FirstHomesteadPottery order,
            Layout sites, params View[] seen)
        {
            if (Inspect(order,sites,seen) is not { } views) return null;
            var t=order.Work;
            var supply=views[2].Part.Goods;
            var choice=new Chosen {["kiln"]=sites.Kiln,["bench"]=sites.Bench,["supply"]=sites.Supply,["store"]=sites.Outlet};
            var (found,problem)=TradePlaces.Find(sites.Bench,t,views.Take(4).Select(v=>v.Part),_=>"site",choice);
            if(problem!=null || found?.Slots is not {Length:5} slots ||
                found.Places.Count!=4 || !choice.All(p=>found.Places.TryGetValue(p.Key,out var site) && p.Value==site) ||
                slots.Distinct().Count()!=5 || slots.Any(i=>i<0 || i>=8 || supply[i].Room<0) ||
                supply[slots[4]].Count!=1 || supply[slots[4]].Left==int.MaxValue ||
                supply.Where((s,i)=>!slots.Contains(i)).Any(s=>s!=default)) return null;
            return new(order,sites,views,slots);
        }

        // No work may be started from a cached inventory snapshot.
        internal bool Still(FirstHomesteadPottery order,Layout sites,params View[] seen) =>
            sites==layout && order?.Product==product && order.RecipeId==recipe &&
            Match(order,sites,seen) is { } now && ReferenceEquals(input,now.input) &&
            ReferenceEquals(output,now.output) && ReferenceEquals(home,now.home) && ReferenceEquals(ore,now.ore) &&
            before.SequenceEqual(now.before) &&
            after.SequenceEqual(now.after) && indices.SequenceEqual(now.indices);
    }
}
