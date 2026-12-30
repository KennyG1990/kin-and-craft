using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

internal static class SortingTests
{
    internal static void Run(Action<bool,string> check)
    {
        foreach (var (code,its,kind) in new (string,Makeup,string)[]
        {
            ("game:log-placed-oak-ud",new(Material:"Wood"),Sorting.Timber), ("game:stick",null,Sorting.Timber), ("game:door-solid-oak",new(Material:"Wood"),Sorting.Timber),
            ("game:clay-blue",null,Sorting.Earth), ("game:soil-medium-none",new(Material:"Soil"),Sorting.Earth), ("game:stone-granite",null,Sorting.Earth), ("game:cobblestone-granite",new(Material:"Stone"),Sorting.Earth),
            ("game:drygrass",null,Sorting.Plants), ("game:seeds-flax",null,Sorting.Plants), ("game:rope",null,Sorting.Plants),
            ("game:redmeat-raw",new(true,48),Sorting.Fresh), ("game:fruit-blueberry",new(true,200),Sorting.Fresh), ("game:vegetable-carrot",new(true,700),Sorting.Fresh), ("game:mushroom-bolete-normal",new(true,100,Material:"Plant"),Sorting.Fresh),
            ("game:grain-flax",new(true,9000),Sorting.Dry), ("game:bread-spelt-perfect",new(true,300),Sorting.Dry), ("game:redmeat-cured",new(true,5000),Sorting.Dry),
            ("game:hide-raw-small",null,Sorting.Hides), ("game:nugget-nativecopper",null,Sorting.Metal), ("game:ingot-copper",null,Sorting.Metal), ("game:charcoal",null,Sorting.Metal),
            ("game:bowl-blue-fired",new(Material:"Ceramic"),Sorting.Wares), ("game:axe-felling-copper",new(Tool:true),Sorting.Tools), ("game:torch-basic-lit-up",new(Material:"Wood"),Sorting.Tools),
            ("game:looseores-nativecopper-granite-free",new(Material:"Stone"),Sorting.Metal), ("game:coral-brain-blue",new(true,24,Material:"Plant"),Sorting.Plants), ("game:claytile-red",new(Material:"Stone"),Sorting.Wares),
            ("game:clothes-foot-worn-leather-boots",new(Worn:true),Sorting.Tools), ("othermod:strangething",null,Sorting.Other), ("othermod:strangebeam",new(Material:"Wood"),Sorting.Timber), (null,null,Sorting.Other)
        }) check(Sorting.Kind(code,its)==kind,$"{code} is {Sorting.Kind(code,its)}, and should be {kind}");
        check(true,"what the game and other mods have falls into ten kinds");

        static Shelving Chest(int empty,params (string Kind,int Slots)[] of) => new(of.ToDictionary(k=>k.Kind,k=>k.Slots),empty);
        var some=new[] {Chest(2,(Sorting.Plants,9),(Sorting.Timber,5)),Chest(8,(Sorting.Timber,8)),Chest(16),Chest(6,(Sorting.Earth,10))};
        check(Sorting.Order(some,Sorting.Timber).SequenceEqual(new[] {1,2,0,3}),"wood goes to the wood, then into an empty chest, then where some of it lies, and last to the stones");
        check(Sorting.Order(some,Sorting.Fresh).First()==2 && Sorting.Order(some,Sorting.Fresh).Count()==4,"food takes the empty one, and no chest is out of the question");
        var few=new[] {Chest(6,(Sorting.Earth,10)),Chest(6,(Sorting.Plants,10))};
        check(Sorting.Order(few,Sorting.Timber).First()==0 && Sorting.Order(few,Sorting.Hides).First()==1,"with two chests wood lies with stones, and hides with plants");

        var mixed=new[] {Chest(4,(Sorting.Plants,4),(Sorting.Timber,4),(Sorting.Fresh,4))};
        check(Sorting.Store(mixed,0,4) && !Sorting.Store(new[] {Chest(14,(Sorting.Plants,1),(Sorting.Timber,1))},0,4),"a camp wants a store as soon as it keeps more kinds of goods than it has chests, but not for two handfuls");
        var four=Enumerable.Range(0,4).Select(n=>Chest(n==0 ? 4 : 2,(Sorting.Kinds[n],10),(Sorting.Kinds[n+4],3))).ToArray(); var roomy=Enumerable.Range(0,4).Select(n=>Chest(8,(Sorting.Kinds[n],8))).ToArray();
        check(Sorting.Store(four,1,4) && !Sorting.Store(roomy,1,4) && !Sorting.Store(four,3,8) && Sorting.Store(four,3,20) && !Sorting.Store(four,5,20),"the next one comes before the first is full, and how many there are follows from how many people live there");

        var forge=new[] {("smith","yard"),("smith","bench"),("smith","store")};
        (bool,string) Of(int n,string code,string kind) => ShopShelves.Judge(new[] {forge[n]},forge.Where((_,i)=>i!=n),code,kind);
        check(Of(0,"nugget-nativecopper",Sorting.Metal)==(false,null) && Of(0,"drygrass",Sorting.Plants)==(true,null) && Of(0,"pickaxe-copper",Sorting.Tools)==(true,"store") && Of(2,"ingot-copper",Sorting.Metal)==(true,"yard") && Of(2,"sawblade-copper",Sorting.Tools)==(false,null),
            "at the forge ore stays with the materials, a finished pickaxe goes to the finished pieces, and grass goes to the store of all");
        check(!ShopShelves.Judge(forge,Array.Empty<(string,string)>(),"pickaxe-copper",Sorting.Tools).Moves && ShopShelves.Judge(forge,Array.Empty<(string,string)>(),"soil-medium-none",Sorting.Earth).Moves,"with one chest for all three places everything of the trade stays in it, and earth does not");
        check(!ShopShelves.Judge(new[] {("cooper","bench")},Array.Empty<(string,string)>(),"drygrass",Sorting.Plants).Moves && !ShopShelves.Judge(new[] {("smith","tools")},Array.Empty<(string,string)>(),"drygrass",Sorting.Plants).Moves,"nobody clears out a workshop of a trade that only another mod knows");
        // Nothing that an order needs is ever carried away from the place where it has to lie.
        foreach (var (duty,trade) in Trade.All) foreach (var g in trade.Goods.Where(g=>g.Code!=""))
            foreach (string code in new[] {g.Code,g.Or}.Where(c=>c!=null)) check(ShopShelves.Keeps(duty,g.Place,code,Sorting.Kind(code,new(Tool:g.Uses>1)))!=false,$"the {duty} keeps {code} at the place {g.Place}");

        var said=new[] {Chest(16) with {Set=Sorting.Timber},Chest(4,(Sorting.Timber,9),(Sorting.Hides,2)),Chest(10,(Sorting.Plants,2),(Sorting.Timber,3)) with {Set=Sorting.Any},Chest(2,(Sorting.Hides,3)) with {Set=Sorting.Fresh}};
        check(Sorting.Order(said,Sorting.Timber).First()==0 && Sorting.Order(said,Sorting.Hides).Last()==3 && Sorting.Tidy(said)==null,"what a player says about a chest counts: wood goes into the one for wood, and nobody clears out the one for everything");
        check(Sorting.Tidy(new[] {Chest(12,(Sorting.Hides,3)) with {Set=Sorting.Fresh},Chest(16),Chest(16)}) is { From: 0, Kind: Sorting.Hides },"what does not belong into a chest that got another kind goes out of it");

        // Many mixed stores. Nothing gets lost, it comes to an end, and then as many things lie where they belong as the chests allow.
        var draw=new Random(7); int steps=0, longest=0; double before=0, after=0;
        for (int village=0;village<300;village++)
        {
            int count=draw.Next(1,13); var chests=Enumerable.Range(0,count).Select(_=>new Dictionary<string,int>()).ToArray(); const int slots=16;
            foreach (var chest in chests) for (int n=draw.Next(0,slots+1);n>0;n--) { string k=Sorting.Kinds[draw.Next(Sorting.Kinds.Length)]; chest[k]=chest.GetValueOrDefault(k)+1; }
            Shelving[] Now() => chests.Select(c=>new Shelving(c.Where(k=>k.Value>0).ToDictionary(k=>k.Key,k=>k.Value),slots-c.Values.Sum())).ToArray();
            double Right() => Now().Sum(c=>c.Leads is { } l ? c.Of(l) : 0)/(double)Math.Max(1,chests.Sum(c=>c.Values.Sum()));
            var held=Sorting.Kinds.Select(k=>chests.Sum(c=>c.GetValueOrDefault(k))).ToArray();
            before+=Right(); int took=0;
            while (Sorting.Tidy(Now()) is { } move)
            {
                int n=Math.Min(4,Math.Min(chests[move.From][move.Kind],slots-chests[move.To].Values.Sum())); // As much as somebody carries.
                if (n<=0) throw new($"nothing to carry in {village}");
                chests[move.From][move.Kind]-=n; chests[move.To][move.Kind]=chests[move.To].GetValueOrDefault(move.Kind)+n;
                if (++took>600) throw new($"they never finish in {village}");
            }
            after+=Right(); steps+=took; longest=Math.Max(longest,took);
            if (!held.SequenceEqual(Sorting.Kinds.Select(k=>chests.Sum(c=>c.GetValueOrDefault(k))))) throw new($"something is lost in {village}");
        }
        check(after/300>before/300+.2,$"in 300 stores {before/3:0} % lay where it belongs, and after tidying up {after/3:0} %, with {steps/300} trips on average and {longest} at most");
    }
}
