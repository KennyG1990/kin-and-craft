using System;
using System.Linq;
using Layout = VillageSample.FirstHomesteadPotterStorage.Layout;
using StoreView = VillageSample.FirstHomesteadPotterStorage.View;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // #870. A shortage is not a supply order. Only propose one step for
        // one server-bound product, then re-observe before doing anything.
        internal sealed class KilnKit
        {
            readonly FirstHomesteadMolds product;
            readonly int recipe;
            readonly Layout layout;
            readonly object[] handles;
            readonly Stock[] stock, outlet;

            internal enum Task { Supply, MakeStarter, Ready }
            internal Task Next { get; }
            internal string Code { get; }
            internal int Count { get; }

            KilnKit(FirstHomesteadPottery order,Layout sites,StoreView[] views,Task step,string code,int count)
            {
                product=order.Product;
                recipe=order.RecipeId;
                layout=sites;
                handles=views.Skip(2).Select(v=>v.Handle).ToArray();
                stock=views[2].Part.Goods.ToArray();
                outlet=views[3].Part.Goods.ToArray();
                Next=step;
                Code=code;
                Count=count;
            }

            internal bool Still(FirstHomesteadPottery order,Layout sites,params StoreView[] seen) =>
                sites==layout && order?.Product==product && order.RecipeId==recipe &&
                Plan(order,sites,seen) is { } now && now.Next==Next && now.Code==Code &&
                now.Count==Count && handles.Zip(now.handles).All(p=>ReferenceEquals(p.First,p.Second)) &&
                stock.SequenceEqual(now.stock) && outlet.SequenceEqual(now.outlet);

            internal static KilnKit Plan(FirstHomesteadPottery order,Layout sites,params StoreView[] seen)
            {
                var v=FirstHomesteadPotterStorage.Inspect(order,sites,seen);
                if (v==null) return null;
                var t=order.Work;
                var regular=Trade.All["potter"];
                if ((t with { Goods=regular.Goods, Makes=regular.Makes })!=regular ||
                    v.Skip(1).Take(3).Any(q=>!TradePlaces.Near(t,q.Part.At,sites.Kiln) ||
                        (q.Part.At.Y<sites.Kiln.Y ? q.Part.Roof<sites.Kiln.Y : v[0].Part.Roof<q.Part.At.Y)))
                    return null;
                var slots=v[2].Part.Goods;
                var used=slots.Where(s=>s!=default).ToArray();
                string clay=order.Product.Ingredient();
                if (used.Any(s=>s.Count<1 || s.Room<0 || s.Holds!=null ||
                    (s.Code!=clay && s.Code is not ("game:firestarter" or "game:stick" or
                        "game:drygrass" or "game:firewood"))) ||
                    used.Select(s=>s.Code).Distinct().Count()!=used.Length) return null;
                Stock Got(string code)=>used.FirstOrDefault(s=>s.Code==code);
                var spark=Got("game:firestarter");
                if (spark!=default && (spark.Count!=1 || spark.Left is <=1 or int.MaxValue)) return null;
                var starter=Handwork.Of("firestarter");
                if (starter is not {Makes:"firestarter",Count:1,Tool:null,Knaps:false,
                        From:[("drygrass",1),("stick",2)]}) return null;
                var wants=t.Goods.Take(4).Select(g=>(Code:Codes.Full(g.Code),
                    Count:g.Count+(spark==default ? starter.From.Where(p=>p.Code==g.Code).Sum(p=>p.Count) : 0)))
                    .ToArray();
                foreach (var need in wants)
                {
                    var has=Got(need.Code);
                    if (has.Count>need.Count || has.Count>0 && has.Room<need.Count-has.Count) return null;
                }
                KilnKit Step(Task step,string code,int count)=>new(order,sites,v,step,code,count);
                foreach (var need in wants)
                {
                    int missing=need.Count-Got(need.Code).Count;
                    if (missing>0)
                        return slots.Contains(default) ? Step(Task.Supply,need.Code,missing) : null;
                }
                if (spark==default)
                    return BasketCraft(slots,new(starter,1),1) ? Step(Task.MakeStarter,"game:firestarter",1) : null;
                return FirstHomesteadPotterStorage.Match(order,sites,seen)!=null ?
                    Step(Task.Ready,order.Product.Raw,1) : null;
            }

            // Separate diagnostic for a builder willing to deliver the whole batch.
            // The axe never travels. Make uses Home for goods and tools and only
            // deposits the four split pieces in Supply. The caller must verify the
            // actual job, authority, owner, available pockets and all three routes.
            internal sealed record Builder(string Worker,string Job,Layout Stations,bool Permitted);
            internal sealed class Fuel
            {
                readonly Builder owner;
                readonly KilnKit kit;
                readonly Stock[] home,ore;
                readonly int log,axe;
                // The supported 1.22.8 stack size. Recheck against the actual
                // installed asset in the offline contract. Reject other sizes.
                const int FirewoodStack=32;
                const string Pine="game:log-placed-pine-ud", Axe="game:axe-flint";

                Fuel(Builder builder,KilnKit needed,StoreView[] views,int wood,int tool)
                {
                    owner=builder;
                    kit=needed;
                    home=views[4].Part.Goods.ToArray();
                    ore=views[5].Part.Goods.ToArray();
                    log=wood;
                    axe=tool;
                }
                internal static Fuel Offer(Builder builder,FirstHomesteadPottery order,Layout sites,
                    params StoreView[] seen)
                {
                    if (builder is not {Permitted:true} || builder.Stations!=sites ||
                        string.IsNullOrWhiteSpace(builder.Worker) || string.IsNullOrWhiteSpace(builder.Job) ||
                        Plan(order,sites,seen) is not {Next:Task.Supply,Code:"game:firewood",Count:4} kit)
                        return null;
                    var views=FirstHomesteadPotterStorage.Inspect(order,sites,seen);
                    if(views==null)return null;
                    var box=views[4].Part.Goods;
                    var logs=Array.FindIndex(box,s=>s.Code==Pine);
                    var tool=Array.FindIndex(box,s=>s.Code==Axe);
                    if (logs<0 || tool<0 || box.Count(s=>s.Code==Pine)!=1 ||
                        box.Count(s=>s.Code?.StartsWith("game:axe-",StringComparison.Ordinal)==true)!=1 ||
                        box[logs] is not {Count:>=7,Left:int.MaxValue,Holds:null,Room:>=0 and <int.MaxValue} ||
                        box[tool] is not {Count:1,Left:>1 and <int.MaxValue,Holds:null,Room:0} ||
                        Handwork.Of("firewood",any:"pine") is not {Makes:"firewood",Count:4,Tool:"axe",
                            Wear:1,Knaps:false,From:[("log-placed-pine-ud",1)]}) return null;
                    return new(builder,kit,views,logs,tool);
                }

                internal bool Still(Builder builder,FirstHomesteadPottery order,Layout sites,params StoreView[] seen) =>
                    owner==builder && kit.Still(order,sites,seen) &&
                    Offer(builder,order,sites,seen) is { } now && home.SequenceEqual(now.home) && ore.SequenceEqual(now.ore);

                // A stock change alone cannot establish who worked. Keep this
                // distinct from a Society completion receipt or a live dispatch.
                internal bool MatchesDeposit(Builder builder,FirstHomesteadPottery order,Layout sites,
                    params StoreView[] seen)
                {
                    if (owner!=builder || sites!=kit.layout || order?.Product!=kit.product ||
                        order.RecipeId!=kit.recipe || Plan(order,sites,seen) is not { } now ||
                        !now.outlet.SequenceEqual(kit.outlet) ||
                        !now.handles.Zip(kit.handles).All(p=>ReferenceEquals(p.First,p.Second))) return false;
                    var views=FirstHomesteadPotterStorage.Inspect(order,sites,seen);
                    if (views==null || !ore.SequenceEqual(views[5].Part.Goods))return false;
                    var expected=home.ToArray();
                    expected[axe]=home[axe] with { Left=home[axe].Left-1 };
                    expected[log]=home[log] with { Count=home[log].Count-1, Room=home[log].Room+1 };
                    if (!expected.SequenceEqual(views[4].Part.Goods))return false;
                    int changed=0;
                    for (int i=0;i<kit.stock.Length;i++)
                    {
                        if(kit.stock[i]==now.stock[i])continue;
                        if(kit.stock[i]!=default || now.stock[i] is not { Code:"game:firewood",Count:4,
                            Holds:null,Left:int.MaxValue } || now.stock[i].Room!=FirewoodStack-4)return false;
                        changed++;
                    }
                    return changed==1;
                }
            }
        }
    }
}
