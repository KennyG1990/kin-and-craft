using VillageSample;

// #144, #158. A villager works at any workplace in the village, and finds the goods in any slot.
static class TradePlacesTests
{
    static string Id() => Guid.NewGuid().ToString("N");
    static Stock[] Box(string goods,int slots=16) => goods.Split(' ',StringSplitOptions.RemoveEmptyEntries).Select(g=>g.Split(':'))
        .Select(g=>g[0]=="" ? default : new Stock("game:"+g[0],int.Parse(g[1]),g.Length>2 ? int.Parse(g[2]) : int.MaxValue,g.Length>3 ? g[3] : null))
        .Concat(Enumerable.Repeat(default(Stock),slots)).Take(slots).ToArray();
    static readonly Stock[] Supplies=Box("firewood:1 charcoal:10 nugget-nativecopper:20 firestarter:1:9 tongs:1:9 crucible-blue-fired:1"),
        Tools=Box("hammer-copper:1:99 stick:1"), Empty=Box(""), Axe=Box(":0 axe-felling-copper:1");
    // The workshop every earlier trial used, measured from its anvil.
    static readonly (string Place,string Kind,int X,int Z,Stock[] Goods)[] Oak={
        ("anvil","anvil",0,0,null),("forge","forge",-2,0,null),("mold","mold",-2,-1,null),("fire","firepit",-2,-2,null),
        ("yard","chest",-1,-8,Supplies),("bench","chest",1,0,Tools),("store","chest",2,-4,Empty)};
    static readonly Site OakAnvil=new(512049,4,512032,0);

    static Part[] Shop(Site anvil,Func<int,int,(int X,int Z)> turn=null,params string[] without) =>
        Oak.Where(p=>!without.Contains(p.Place)).Select(p=>
        {
            var (x,z)=turn?.Invoke(p.X,p.Z) ?? (p.X,p.Z);
            return new Part(p.Kind,anvil with {X=anvil.X+x,Z=anvil.Z+z},null,p.Goods);
        }).ToArray();
    static string Where(Site at) => $"{at.X}/{at.Z}";
    static (IReadOnlyDictionary<string,Site> Places,string Problem) Find(Site from,IEnumerable<Part> parts,
        Func<IReadOnlyDictionary<string,Site>,string> look=null)
    {
        var (found,problem)=TradePlaces.Find(from,Trade.All["smith"],parts,Where,null,look==null ? null : f=>look(f.Places));
        return (found?.Places,problem);
    }
    static Part[] Change(Part[] shop,string place,Func<Part,Part> with) =>
        shop.Select((p,i)=>Oak[i].Place==place ? with(p) : p).ToArray();
    static bool Is(IReadOnlyDictionary<string,Site> found,Part[] shop) => found!=null && found.Count==7 &&
        Oak.Select((p,i)=>found[p.Place]==shop[i].At).All(x=>x);

    internal static async Task Run(Action<bool,string> check)
    {
        var door=new Site(512040,4,512020,0);
        var oak=Shop(OakAnvil);
        var found=Find(door,oak.Reverse()).Places;
        check(Is(found,oak) && found["yard"]==new Site(512048,4,512024,0) && found["store"]==new Site(512051,4,512028,0) &&
            found["fire"]==new Site(512047,4,512030,0) && found["bench"]==new Site(512050,4,512032,0),"the first workshop is found where it always was");

        // The two cells that were written into the code before.
        var walls=oak.Select(p=>p.At).ToHashSet();
        bool Floor(Site c) => !walls.Contains(c);
        var stand=SmithShop.Stand(found["forge"],found["anvil"],Floor);
        check(stand==(new Site(512048,4,512032,0),new Site(512048,4,512031,0)),"same way around the anvil");

        var turns=new (string Name,Func<int,int,(int,int)> Turn)[] {("moved",(x,z)=>(x,z)),("turned",(x,z)=>(-z,x)),("turned round",(x,z)=>(-x,-z)),("mirrored",(x,z)=>(-x,z))};
        foreach (var (name,turn) in turns)
        {
            var shop=Shop(new Site(-730,112,9004,0),turn);
            var at=Find(new Site(-700,112,9000,0),shop).Places;
            var solid=shop.Select(p=>p.At).ToHashSet();
            check(Is(at,shop),name+" workshop");
            var (face,aisle)=SmithShop.Stand(at["forge"],at["anvil"],c=>!solid.Contains(c));
            check(SmithShop.Beside(face,at["anvil"]) && aisle!=null && SmithShop.Beside(aisle,face) &&
                !SmithShop.Beside(aisle,at["anvil"]) && !solid.Contains(aisle),"a way around the anvil, "+name);
        }

        // Each missing part is named.
        foreach (var (place,says) in new[]{("anvil","has no anvil"),("forge","no forge"),("mold","no ingot mold"),("fire","no firepit"),
            ("yard","1 firewood, 10 charcoal, 20 copper nuggets, 1 firestarter, 1 pair of tongs and 1 crucible"),
            ("bench","1 copper hammer and 1 stick"),("store","no other chest with a free slot")})
        {
            var (none,problem)=Find(door,Shop(OakAnvil,null,place));
            check(none==null && problem.Contains(says) && (place=="anvil" || problem.Contains("512049/512032")),"without "+place+": "+problem);
        }
        check(Find(door,Array.Empty<Part>()).Problem=="This village has no anvil.","an empty village");
        check(Find(door,oak.Select(p=>p.Kind=="chest" ? p with {Goods=Empty} : p)).Problem.Contains("firewood"),"empty chests are not guessed at");
        check(Find(door,oak.Select(p=>p.Kind!="chest" ? p : p with {Goods=p.Goods.Select(g=>g.Code==null ? new Stock("game:dirt",1) : g).ToArray()})).Problem.Contains("no other chest with a free slot"),"a full store is refused");

        // The nearest complete one, wherever its parts are listed.
        var far=Shop(OakAnvil with {X=OakAnvil.X+40});
        check(Is(Find(door,far.Concat(oak)).Places,oak) && Is(Find(far[0].At,far.Concat(oak)).Places,far),"the nearest of two");
        check(Is(Find(door,far.Concat(Shop(OakAnvil,null,"forge"))).Places,far),"a complete one before a nearer unfinished one");
        check(Is(Find(door,far.Concat(Change(oak,"anvil",p=>p with {Busy="in use by another villager"}))).Places,far),"another smith's anvil is left alone");
        // Not from another floor, too far away or another dimension.
        foreach (var (name,move) in new (string,Func<Site,Site>)[]{("upstairs",s=>s with {Y=s.Y+4}),("far away",s=>s with {X=s.X-30}),("elsewhere",s=>s with {Dimension=1})})
            check(Find(door,oak.Select(p=>p.Kind=="forge" ? p with {At=move(p.At)} : p)).Problem?.Contains("no forge")==true,"a forge "+name+" is not used");
        check(Find(door with {Dimension=1},oak).Problem=="This village has no anvil." && Find(door,oak.Select(p=>p with {At=p.At with {Dimension=1}})).Places==null,"nor an anvil in another dimension");
        check(Is(Find(new Site(512049,9,512032,0),oak.Concat(Shop(OakAnvil with {X=OakAnvil.X+4,Y=9}))).Places,Shop(OakAnvil with {X=OakAnvil.X+4,Y=9})),"height counts when looking for the nearest");
        // A slope is one workplace. Two floors are not, also in a house with low rooms or with a station on a step.
        Part[] Up(int height,int roof) => oak.Select(p=>p.Kind=="chest" ? p with {At=p.At with {Y=p.At.Y+height}} : p.Kind=="anvil" ? p with {Roof=p.At.Y+roof} : p).ToArray();
        foreach (var (height,roof,fits) in new[]{(3,int.MaxValue-9,true),(-3,2,true),(3,3,true),(3,2,false),(2,1,false),(4,int.MaxValue-9,false),(-4,9,false)})
            check(Is(Find(door,Up(height,roof)).Places,Up(height,roof))==fits,$"chests {height} higher with a ceiling at {roof}: "+(fits ? "one workplace" : "another floor"));
        var cellar=oak.Select(p=>p.Kind=="chest" ? p with {At=p.At with {Y=p.At.Y-3},Roof=p.At.Y-1} : p).ToArray();
        check(Find(door,cellar).Problem.Contains("no chest"),"chests in the cellar belong to another floor");
        Site high=OakAnvil with {X=OakAnvil.X+12,Y=OakAnvil.Y+3};
        (Found,string Problem) Chose(int roof) => TradePlaces.Find(door,Trade.All["smith"],Up(0,roof).Append(new Part("chest",high,null,Supplies)),Where,new Chosen {["yard"]=high});
        check(Chose(3).Problem==null && Chose(2).Problem=="The supply chest you chose at 512061/512032 is on another floor than the anvil at 512049/512032.","twelve blocks away and three up, if no ceiling is between them");
        check(Is(Find(door,Up(3,2).Concat(Shop(OakAnvil with {X=OakAnvil.X+40}))).Places,far),"a whole workplace further away before one on two floors");
        // Exactly twelve blocks belongs to the workshop. One more does not.
        Site North(int z) => OakAnvil with {Z=OakAnvil.Z-z};
        check(Is(Find(door,Change(oak,"yard",p=>p with {At=North(12)})).Places,Change(oak,"yard",p=>p with {At=North(12)})) &&
            Find(door,Change(oak,"yard",p=>p with {At=North(13)})).Problem.Contains("within 12 blocks"),"a workshop reaches twelve blocks");

        // Whatever cannot be used now is passed over, and named when there is nothing else.
        foreach (var (place,name) in new[]{("forge","forge"),("mold","ingot mold"),("fire","firepit"),("yard","supply chest"),("bench","tool chest"),("store","store chest")})
        {
            var held=Change(oak,place,p=>p with {Busy="out of reach"});
            check(Find(door,held).Problem==$"The {name} near the anvil at 512049/512032 is out of reach.","says what is wrong with the "+name);
            var spare=held.First(p=>p.Busy!=null) with {Busy=null,At=OakAnvil with {X=OakAnvil.X+5,Z=OakAnvil.Z+5}};
            check(Find(door,held.Append(spare)).Places?[place]==spare.At,"uses the "+name+" further away instead");
        }
        check(Find(door,Change(oak,"anvil",p=>p with {Busy="not empty"})).Problem=="The anvil at 512049/512032 is not empty.","says what is wrong with the anvil");
        foreach (var (i,says) in new[]{(1,"10 charcoal"),(2,"20 copper nuggets")})
        {
            var little=Change(oak,"yard",p=>p with {Goods=Supplies.Select((g,n)=>n==i ? g with {Count=g.Count-1} : g).ToArray()});
            check(Find(door,little).Problem=="The anvil at 512049/512032 has no complete supply chest. The chest at 512048/512024 still needs "+says+".",
                "too little: "+says);
        }

        // The hammer goes into an empty chest, not among another trade's goods or into another workshop.
        var axes=new Part("chest",OakAnvil with {Z=OakAnvil.Z+1},null,Axe);
        check(Find(door,oak.Append(axes)).Places["store"]==new Site(512051,4,512028,0),"an empty chest before a nearer one that is used");
        var full=Change(oak,"store",p=>p with {Busy="open"});
        check(Find(door,full.Append(axes with {Goods=Box("flint:3:99")})).Places["store"]==axes.At,"a used one if there is no other");
        check(Find(door,full.Append(axes)).Places==null,"but not the one with the axe, which is for a wood cutter");
        var made=axes with {Goods=Box("hammer-copper:1:99")};
        check(Find(door,oak.Append(made)).Places["store"]==made.At,"hammers made earlier do not count as used");
        var next=new Part("anvil",new Site(512053,4,512028,0),"not empty");
        check(Find(door,oak.Append(next)).Problem.Contains("no other chest"),"a chest that stands closer to another anvil belongs there");
        check(Find(door,oak.Append(next with {At=next.At with {Y=7}})).Problem.Contains("no other chest"),"also when that anvil stands on a slope");
        check(Is(Find(door,oak.Append(next with {At=next.At with {Y=8}})).Places,oak),"but not to an anvil upstairs");

        // A closer look can refuse a workshop. Then the next one is tried, and both reasons are given.
        var asked=new List<Site>();
        string Look(IReadOnlyDictionary<string,Site> at) { asked.Add(at["anvil"]); return at["anvil"]==OakAnvil ? "Replace worn tongs" : null; }
        check(Is(Find(door,far.Concat(oak),Look).Places,far) && asked.SequenceEqual(new[]{OakAnvil,far[0].At}),"the next workshop when the nearest cannot be used");
        check(Find(door,oak.Concat(Change(far,"forge",p=>p with {Busy="still burning"})).Concat(Shop(OakAnvil with {X=OakAnvil.X+90},null,"mold")),Look).Problem==
            "The anvil at 512049/512032 cannot be used yet. Replace worn tongs. The forge near the anvil at 512089/512032 is still burning.","the two nearest are explained");

        WorkplaceUpdates(check, new Site(40, 70, -300, 0), found, oak, door);
        CopperBitsFirst(check, door);

        Every(check);
        Farmer(check);
        FirstGoods(check);
        Builder(check);

        // Where to stand at the forge.
        Site forge=found["forge"], anvil=found["anvil"], gap=new(512048,4,512032,0);
        var blocked=new[]{gap with {Z=gap.Z-1},gap with {Z=gap.Z+1}};
        var other=SmithShop.Stand(forge,anvil,c=>Floor(c) && !blocked.Contains(c));
        check(other.Face!=null && other.Face!=gap && SmithShop.Beside(other.Face,forge) && other.Aisle==null,"another side of the forge when there is no way around the anvil");
        check(SmithShop.Stand(forge,anvil,_=>false)==(null,null) && SmithShop.Aisle(gap,anvil,_=>false)==null,"no place to stand is noticed");

        // One smith finishes an order at each of three workshops. In the last one, the tools lie among the supplies.
        string ticket=Id();
        using var smith=await SpecialistTests.Hire("smith",ticket);
        var one=Shop(OakAnvil with {X=OakAnvil.X+70},null,"bench").Select(p=>p.Goods==Supplies ? p with {Goods=Supplies.Take(6).Concat(Tools).ToArray()} : p).ToArray();
        foreach (var shop in new[]{oak,Shop(new Site(511700,9,511800,0),(x,z)=>(-z,x)),one})
        {
            var places=Find(shop[0].At,shop).Places;
            var terms=smith.Survey.Grant.Terms;
            using var sim=new Society.Actions(terms.World,terms.Person,ticket) { Survey=smith.Survey with { Sites=
                smith.Survey.Sites.Select(s=>places.TryGetValue(s.Name,out var at) ? s with {Position=at} : s).ToArray() } };
            string stage="gather";
            int steps=0;
            while (stage!="done" && steps++<40)
            {
                var step=await sim.NextSmith(ticket,stage);
                if (await sim.Settle(step,true,4)!="completed") throw new Exception("Not completed");
                if (step.Offer.Verb!="walk") stage=stage=="deposit" ? "done" : Society.Actions.SmithOutput(stage);
            }
            check(stage=="done",$"order finished at {shop[0].At.X}, {shop[0].At.Z}");
            ticket=Id();
        }
    }

    // The same rules for every trade: a main place, its stations, and its chests a few steps apart.
    static Part[] Place(Trade trade,Site main,Func<Good,Stock> goods=null)
    {
        var parts=new List<Part> {new(trade.Kind,main)};
        foreach (var (_,kind,_) in trade.Stations) parts.Add(new(kind,main with {X=main.X-parts.Count-1}));
        foreach (var box in trade.Goods.GroupBy(g=>g.Place))
            parts.Add(new("chest",main with {X=main.X+parts.Count,Z=main.Z+2},null,
                box.Select(goods ?? (g=>g.Count<=0 ? default : new("game:"+g.Code,g.Count,g.Uses+1,g.Holds))).Concat(Empty).ToArray()));
        parts.Add(new("chest",main with {Z=main.Z+6},null,Empty));
        return parts.ToArray();
    }

    // #163. A building site is a place that the player chose, and one chest is enough.
    static void Builder(Action<bool,string> check)
    {
        var trade=Trade.All["builder"];
        Site home=new(40,70,-300,0), site=new(60,70,-280,0), near=site with {X=site.X+5}, far=site with {X=site.X-20};
        Part Chest(Site at,string goods) => new("chest",at,null,Box(goods));
        (Found Found,string Problem) Look(Chosen chosen,params Part[] parts) => TradePlaces.Find(home,trade,parts.Append(new Part("site",site)),Where,chosen);
        Chosen At(string supply=null)
        {
            var chosen=new Chosen {["site"]=site};
            if (supply!=null) chosen["supply"]=supply=="near" ? near : far;
            return chosen;
        }
        var found=Look(At(),Chest(near,"stick:5 firewood:9"),Chest(far,"dirt:3 cobblestone-granite:2")).Found;
        check(found.Places["supply"]==far && found.Places["store"]==far && found.Places.Count==3,"a builder takes the chest with something to build with, and puts the rest back there");
        check(Look(At("far"),Chest(near,"planks-oak-ud:9"),Chest(far,"door-solid-oak:1")).Found.Places["supply"]==far,"a builder uses the chest that the player chose");
        check(Look(At("far"),Chest(near,"planks-oak-ud:9"),Chest(far,"stick:1")).Problem is { } why && why.Contains("building materials"),"a chosen chest without materials: "+Look(At("far"),Chest(far,"stick:1")).Problem);
        check(Look(At(),Chest(near,"planks-oak-hor:9 bed-wood-feet-north:1")).Problem?.Contains("building materials")==true,"nothing to build with: "+Look(At()).Problem);
        check(TradePlaces.Find(home,trade.With(0,""),new[] {new Part("site",site),Chest(far,"")},Where,At("far")).Found?.Places["supply"]==far,"an empty chest is still theirs, so they can say what the house needs");
        Site corner=new(site.X-88,site.Y+44,site.Z+88,0);
        check(Look(new Chosen {["site"]=site,["supply"]=corner},Chest(corner,"door-solid-oak:1")).Found?.Places["supply"]==corner && Look(At(),Chest(corner,"door-solid-oak:1")).Found?.Places["supply"]==corner,"the house can stand at one end of the village and the chest at the other (#305)");
        check(Look(At(),Chest(near,"door-solid-oak:1"),Chest(corner,"door-solid-oak:1")).Found.Places["supply"]==near,"the nearest chest comes first all the same");
        check(trade.Keeps.Select(k=>k.Place).SequenceEqual(new[]{"supply"}),"a builder keeps the chest and not the site");
        // #943. The first baker of a village, whose chest stands nearer to the middle than any other.
        Site oven=new(100,70,100,0), by=oven with {X=103,Z=97}; bool For(string goods,Site at,string kind="oven") => TradePlaces.Meant(at,Box(goods),new[] {(kind,oven)});
        const string dough="woodbucket:1 flour-spelt:8 firewood:16 firestarter:1";
        check(For(dough,by) && !For(dough,by,"firepit") && !For(dough,oven with {X=107}) && !For(dough,by with {Y=80}) && !For("",by) && !For("flour-spelt:8 firewood:16",by) && !For("flint:32 stick:64 stone-sandstone:128",by) &&
            !TradePlaces.Meant(by,Box(dough),Array.Empty<(string,Site)>()),"a chest with the goods for the oven right beside it is meant for a baker, and no other one");
        check(Society.Actions.JobOf("builder",Id()).Operations.Select(o=>o.site).Append("store").All(found.Places.ContainsKey),"builder knows every place of the order");
    }

    // #908. A farmer without a field yet. The seeds lie in a chest that all of them share, which is not among the parts.
    static void Farmer(Action<bool,string> check)
    {
        var trade=Trade.All["farmer"];
        Site home=new(40,70,-300,0), beds=new(44,70,-296,0), near=beds with {X=beds.X+3}, next=beds with {X=beds.X+6}, far=beds with {X=beds.X+trade.Reach+1};
        Part Chest(Site at,string goods,int slots=16) => new("chest",at,null,Box(goods,slots));
        (Dictionary<string,Site> Places,string Problem) Look(params Part[] chests) => TradePlaces.Shared(home,trade,chests.Append(new Part("farmland",beds)),Where,new());
        bool Takes((Dictionary<string,Site> Places,string Problem) l,Site at) => l.Problem==null && l.Places?.Count==2 && l.Places["field"]==beds && l.Places["supply"]==at;
        check(Takes(Look(Chest(near,"stick:5"),Chest(next,"")),near),"a farmer takes the nearest chest when the seeds lie in a shared one: "+Look(Chest(near,"stick:5"),Chest(next,"")).Problem);
        check(Takes(Look(Chest(near,""),Chest(next,"seeds-turnip:8")),next),"a chest with seeds beside the field still comes first");
        check(Takes(Look(Chest(near,"stick:5",TradePlaces.Harvest),Chest(next,"")),next),"a chest without room for the harvest is not taken");
        check(Takes(Look(Chest(near,"") with {Busy="the workplace of Bram",Barred=true},Chest(next,"")),next),"nor one that belongs to somebody");
        check(Takes(Look(Chest(near,"") with {Slept=true,Room=7},Chest(next,"")),next),"nor one in a bedroom");
        var open=Look(Chest(near,"seeds-turnip:8") with {Busy="open"},Chest(next,""));
        check(open.Places?.GetValueOrDefault("supply")==near,"they wait for their own chest while somebody looks into it");
        var none=Look(Chest(far,""));
        check(none.Places?.ContainsKey("supply")==false && none.Problem?.StartsWith("We have seeds, but no chest with room")==true && Trade.AtCamp("farmer",none.Problem)==none.Problem,"without a chest near the field they say so: "+none.Problem);
        check(TradePlaces.Shared(home,trade,new[] {Chest(near,"")},Where,new()) is {Places: null,Problem: "This village has no field with dug beds."},"without a field nothing else matters");
    }

    // #913. A station with empty chests beside it. The goods lie somewhere else in the village.
    static void FirstGoods(Action<bool,string> check)
    {
        Site home=new(40,70,-300,0), main=new(44,70,-296,0);
        Site Next(int n) => main with {X=main.X+1+n};
        Part Chest(int n,string goods="",int slots=16) => new("chest",Next(n),null,Box(goods,slots));
        Dictionary<string,Site> Look(string duty,params Part[] chests)
        {
            var trade=Trade.All[duty];
            var parts=chests.Append(new Part(trade.Kind,main)).ToArray();
            return TradePlaces.Begin(home,trade,parts,Where,new());
        }
        foreach (string duty in new[] {"potter","cook","baker","glass"})
        {
            var found=Look(duty,Chest(1),Chest(2),Chest(3));
            check(found?.Count==2 && found[Trade.All[duty].Place]==main && found["supply"]==Next(1),duty+" takes the nearest empty chest for the goods");
            check(Look(duty,Chest(1,"dirt:3"),Chest(2),Chest(3))?["supply"]==Next(2),duty+" leaves a chest with something else in it alone");
            check(Look(duty,Chest(1))==null,duty+" does not begin when no chest is left for what they make");
            check(Look(duty,Chest(1),Chest(2,"dirt:3"))?["supply"]==Next(1),duty+" can put what they make into a chest with room");
            check(Look(duty,Chest(1) with {Slept=true,Room=7},Chest(2),Chest(3))?["supply"]==Next(2),duty+" leaves the chest in a bedroom alone");
            check(Look(duty,Chest(1) with {Barred=true,Busy="part of the workplace of Bram"},Chest(2),Chest(3))?["supply"]==Next(2),duty+" leaves the chest of somebody else alone");
            check(Look(duty,Chest(Trade.Around+1),Chest(2))==null,duty+" takes none that stands far away");
            var shop=Place(Trade.All[duty],main);
            Site closer=new(home.X-1,main.Y,home.Z,0);
            check(TradePlaces.Begin(home,Trade.All[duty],new[] {new Part(Trade.All[duty].Kind,closer),new Part(Trade.All[duty].Kind,main),Chest(11),Chest(10)},Where,new()) is { } other && other[Trade.All[duty].Place]==main && other["supply"]==Next(10),duty+" goes to the station that has the chests");
            check(TradePlaces.Begin(home,Trade.All[duty],shop,Where,new())==null,duty+" with all goods needs nothing of this");
        }
        var smithy=Look("smith",Chest(1),Chest(2),Chest(3));
        check(smithy?["yard"]==Next(1) && smithy["bench"]==Next(2) && Look("smith",Chest(1),Chest(2))==null,"a smith needs a chest for the metal, one for the tools and one with room");
        check(TradePlaces.Begin(home,Trade.All["cook"],new[] {Chest(1),Chest(2)},Where,new())==null,"without a station there is nothing to begin");
    }

    static void Every(Action<bool,string> check)
    {
        const string lacks="The house still needs 64 wall blocks. Put it into the chest at 1, 2, 3"; // #892
        check(Trade.Gathers(lacks)=="The house still needs 64 wall blocks. We gather it ourselves, and what you put into the chest at 1, 2, 3 helps","they say that they gather for their own house: "+Trade.Gathers(lacks));
        const string cottage="The woodland cottage still needs 1 solid door and 4 firewood. Put it into the chest at 1, 2, 3.";
        check(Trade.Gathers(cottage,Trade.Awaits(false,false))=="The woodland cottage still needs 1 solid door and 4 firewood. We gather it ourselves as soon as a wood cutter and a saw are here, and what you put into the chest at 1, 2, 3 helps","nobody promises a door that they cannot make: "+Trade.Gathers(cottage,Trade.Awaits(false,false)));
        check(Trade.Gathers(cottage,Trade.Awaits(true,false)).Contains("ourselves as soon as a saw is here,") && Trade.Gathers(cottage,Trade.Awaits(false,true)).Contains("ourselves as soon as a wood cutter is here,") && Trade.Gathers(cottage,Trade.Awaits(true,true)).Contains("ourselves, and"),"they name only what is missing");
        check(Trade.Gathers(lacks,Trade.Awaits(false,false))==Trade.Gathers(lacks),"walls of cob wait for nobody");
        check(Trade.Gathers("The ground is too steep")=="The ground is too steep","anything else about a house stays as it is");
        Site home=new(40,70,-300,0), main=new(44,70,-296,0);
        foreach (var (duty,trade) in Trade.All.Where(t=>t.Value.Stores))
        {
            var other=main with {X=main.X+trade.Reach+12};
            (Found Found,string Problem) Look(IEnumerable<Part> parts,Chosen chosen=null,Trade with=null) =>
                TradePlaces.Find(home,with ?? trade,parts,Where,chosen);
            var shop=Place(trade,main);
            var stores=shop[^1];
            var found=Look(shop).Found;
            check(found!=null && found.Places[trade.Place]==main && found.Places["store"]==stores.At && found.Slots.Length==trade.Goods.Length,duty+" finds a workplace");
            // Society Sim gets a place for every step of the order.
            check(Society.Actions.JobOf(duty,Id()).Operations.Select(o=>o.site).Append("store").All(found.Places.ContainsKey),duty+" knows every place of the order");

            // Any slot will do, also behind other things, and each slot is the right one.
            int first=shop.Length-1-trade.Goods.Select(g=>g.Place).Distinct().Count();
            var mixed=shop.Select((p,i)=>i<first || i==shop.Length-1 ? p :
                p with {Goods=new Stock[]{new("game:dirt",64),default}.Concat(p.Goods.Where(g=>g.Code!=null).Reverse()).Concat(Empty).ToArray()}).ToArray();
            var at=Look(mixed).Found;
            check(at!=null && trade.Goods.Select((g,i)=>
            {
                var slot=mixed.Single(p=>p.At==at.Places[g.Place]).Goods[at.Slots[i]];
                return g.Count==0 ? slot.Code==null : slot.Code=="game:"+g.Code && slot.Count>=g.Count && slot.Holds==g.Holds;
            }).All(x=>x) && at.Slots.Distinct().Count()>=trade.Goods.GroupBy(g=>g.Place).Max(g=>g.Count()),duty+" finds the goods in any slot");

            foreach (var gone in trade.Goods.Where(g=>g.Count>0))
            {
                Stock All(Good g) => g.Count<=0 ? default : new("game:"+g.Code,g.Count,g.Uses+1,g.Holds);
                string what=gone.Fits!=null ? gone.Name : $"{gone.Count} {gone.Name}"; // Any kind of flour will do.
                string still=$"still needs {what}.";
                bool alone=trade.Goods.Count(g=>g.Place==gone.Place && g.Count>0)==1;
                var problem=Look(Place(trade,main,g=>g==gone ? default : All(g))).Problem;
                check(problem.Contains(alone ? $"has no chest with {what}" : still) && problem.Contains(Where(main)),$"{duty} without {gone.Code}: {problem}");
                string plain=Trade.AtCamp(duty,problem); // #444
                check(duty is "cook" or "baker" or "potter" or "smith" or "glass" or "farmer" ? plain==$"I still need {what} for my trade, so I help where I can." : plain==problem,$"{duty} in a camp without {gone.Code}: {plain}");
                if (gone.Uses>0)
                {
                    problem=Look(Place(trade,main,g=>g==gone ? All(g) with {Left=gone.Uses} : All(g))).Problem;
                    check(problem.Contains(gone.Holds!=null ? gone.Name : "a less worn "+gone.Name),$"{duty} with a worn {gone.Code}: {problem}");
                }
                check(Look(Place(trade,main,g=>g==gone ? All(g) with {Holds="saltwaterportion"} : All(g))).Found==null,$"{duty} does not use {gone.Code} with something else in it");
                if (gone.Count>1) check(Look(Place(trade,main,g=>g==gone ? All(g) with {Count=gone.Count-1} : All(g))).Found==null,$"{duty} with too little {gone.Code}");
            }

            // Two workplaces, and one that cannot be used.
            var far=Place(trade,other);
            check(Look(far.Concat(shop)).Found.Places[trade.Place]==main,duty+" takes the nearest of two");
            for (int i=0;i<shop.Length;i++)
            {
                var busy=shop.Select((p,n)=>n==i ? p with {Busy="locked"} : p).ToArray();
                check(Look(busy).Problem.EndsWith("is locked.") && Look(far.Concat(busy)).Found.Places.Values.All(p=>far.Any(f=>f.At==p)),duty+" passes over a locked "+shop[i].Kind);
                if (i==0) continue;
                Part[] Moved(int climb)=>shop.Select((p,n)=>n==i ? p with {At=p.At with {Y=p.At.Y+climb}} : p).ToArray();
                foreach (int climb in new[] {trade.Climb,-trade.Climb})
                {
                    // It is not further away than the reach in all.
                    if (Math.Abs(shop[i].At.X-main.X)+Math.Abs(shop[i].At.Z-main.Z)+trade.Climb<=trade.Reach)
                        check(Look(Moved(climb)).Found!=null,$"{duty} uses the {shop[i].Kind} {climb} up");
                    check(Look(Moved(climb+Math.Sign(climb))).Found==null,$"{duty} does not go further up or down to the {shop[i].Kind}");
                }
            }
            check(Look(shop.Select(p=>p==stores ? p with {Goods=Empty.Skip(17-trade.Free).ToArray()} : p)).Problem.Contains("no other chest"),duty+" needs room in the store");
            check(Look(shop.Select(p=>p==stores ? p with {Goods=Empty.Take(trade.Free).ToArray()} : p)).Found!=null,duty+" needs no more room than that");
            var usable=stores with {At=stores.At with {Z=stores.At.Z-3},Goods=Box("dirt:1")};
            check(Look(shop.Append(usable)).Found.Places["store"]==stores.At && Look(shop.Append(usable with {Goods=Box(trade.Makes[0]+"x:1")})).Found.Places["store"]==usable.At,
                duty+" keeps the store apart from other goods");
            check(Look(Array.Empty<Part>()).Problem==$"This village has no {trade.Name}.",duty+" without any workplace");

            // The player's own choice is used and nothing else, even when it is further away.
            var names=new[]{trade.Place,trade.Supply,"store"};
            var ends=new[]{far[0].At,far[first].At,far[^1].At};
            Chosen Chosen(params int[] which)
            {
                var chosen=new Chosen();
                foreach (int i in which) chosen[names[i]]=ends[i];
                return chosen;
            }
            check(Look(shop.Concat(far),Chosen(0)).Found.Places[trade.Place]==ends[0],duty+" works where the player points");
            // Two more chests one step further from this workplace.
            Part Next(Part p) => p with {At=p.At with {Z=p.At.Z+1}};
            Part goods=Next(shop[first]), stock=Next(stores);
            var picked=Look(shop.Append(goods).Append(stock),new Chosen {[trade.Supply]=goods.At,["store"]=stock.At}).Found;
            check(picked!=null && picked.Places[trade.Place]==main && picked.Places[trade.Supply]==goods.At && picked.Places["store"]==stock.At,duty+" uses the selected chests");
            check(Look(shop.Concat(far),Chosen(1,2)).Found.Places[trade.Place]==ends[0],duty+" works where the selected chests are");
            check(Look(shop.Append(far[first]),new Chosen {[trade.Supply]=far[first].At}).Problem.Contains($"you chose at {Where(far[first].At)} is not within"),duty+" says that a selected chest is too far away");
            check(Look(shop.Concat(far.Where(p=>p.At!=ends[2])),Chosen(2)).Problem.Contains($"The store chest you chose at {Where(ends[2])} is gone"),duty+" says that a selected chest is gone");
            check(Look(shop,Chosen(0)).Problem==$"The {trade.Name} you chose at {Where(ends[0])} is gone or out of reach.",duty+" says that the chosen place is gone");
            check(Look(shop.Append(Next(stores)),new Chosen {[trade.Supply]=stock.At}).Problem.Contains($"The chest at {Where(stock.At)} still needs"),duty+" says what a selected chest lacks");
        }

        // Bricks need room for all twelve that may come back.
        var glass=Trade.All["glass"];
        Part[] Bricks(params Stock[] slots) => Place(glass,main).Select(p=>p.Goods==null || p.Goods[0].Code==null ? p :
            p with {Goods=p.Goods.Where(g=>g.Code!=null && g.Code!="game:burnedbrick-fire").Concat(slots).ToArray()}).ToArray();
        Stock Pile(int count) => new("game:burnedbrick-fire",count,Room:64-count);
        // #419. What a smith keeps between two orders, and what they gathered.
        check(Trade.Stays("smith",3,"game:firestarter") && Trade.Stays("smith",4,"game:tongs") && Trade.Stays("smith",5,"game:crucible-blue-fired"),"a smith keeps their tools");
        check(!Trade.Stays("smith",0,"game:stick") && !Trade.Stays("smith",3,"game:stick") && !Trade.Stays("smith",0,"game:tongs") && !Trade.Stays("smith",4,"game:drygrass") && !Trade.Stays("potter",3,"game:tongs"),"sticks go into the chest, also those of a smith");
        check(TradePlaces.Find(home,glass,Bricks(Pile(52),default),Where).Found.Slots[4]==4,"bricks fit on the stack");
        check(TradePlaces.Find(home,glass,Bricks(Pile(53),default),Where).Found.Slots[4]==5,"bricks go to a free slot when the stack is nearly full");
        check(TradePlaces.Find(home,glass,Bricks(Pile(53)),Where).Problem.Contains("still needs room for 12 firebricks"),"no room for all bricks");

        // A bigger tree needs a better axe and more room.
        var arborist=Trade.All["arborist"];
        var wood=Place(arborist,main);
        Part Axes(params int[] left) => wood[1] with {Goods=left.Select(l=>new Stock("game:axe-felling-copper",1,l)).Concat(Empty).ToArray()};
        (Found Found,string Problem) Big(int logs,Part tools,params Part[] stores) =>
            TradePlaces.Find(home,arborist,new[] {wood[0] with {Order=arborist.Fell(logs)},tools}.Concat(stores),Where);
        Part Shelf(int free,int z) => wood[2] with {At=main with {Z=main.Z+z},Goods=Empty.Take(free).ToArray()};
        check(Big(5,Axes(5,99),wood[2]).Found.Slots[0]==1,"a good axe behind a worn one");
        check(Big(5,Axes(5),wood[2]).Problem.Contains("still needs a less worn copper felling axe"),"an axe that lasts for the whole tree");
        check(Big(16,Axes(99),Shelf(3,3),Shelf(4,6)).Found.Places["store"].Z==main.Z+3 &&
            Big(17,Axes(99),Shelf(3,3),Shelf(4,6)).Found.Places["store"].Z==main.Z+6,"a store with room for the whole tree");

        // #871. The only axe lies with the wood. It is borrowed there, but not where somebody has chosen a tool chest.
        Part shared=wood[2] with {Goods=wood[1].Goods.Where(g=>g.Code!=null).Concat(Empty).ToArray()}, bare=wood[1] with {Goods=Empty};
        Found InStore(Chosen chosen) => TradePlaces.Find(home,arborist,new[] {wood[0],bare,shared},Where,chosen).Found;
        var lent=InStore(new Chosen {["store"]=shared.At});
        check(lent!=null && lent.Places["tools"]==shared.At && lent.Places["store"]==shared.At && lent.Slots[0]==0,"a wood cutter takes the axe out of their own store");
        check(InStore(new Chosen {["store"]=shared.At,["tools"]=bare.At})==null,"and not when a player has chosen another tool chest");
        check(TradePlaces.Find(home,arborist,new[] {wood[0],wood[1],shared},Where,new Chosen {["store"]=shared.At}).Found.Places["tools"]==wood[1].At,"the tool chest comes first");

        // Goods must lie in one stack.
        var clay=Place(Trade.All["potter"],main);
        var split=clay.Select(p=>p.Goods==null || p.Goods[0].Code==null ? p :
            p with {Goods=p.Goods.Select(g=>g.Code=="game:stick" ? g with {Count=4} : g).Take(5).Append(new Stock("game:stick",4)).ToArray()}).ToArray();
        check(TradePlaces.Find(home,Trade.All["potter"],split,Where).Problem.Contains("still needs 8 sticks in one stack"),"says that one stack is needed");

        // What is wrong with the store that the player chose.
        var kitchen=Place(Trade.All["cook"],main);
        Site supplies=kitchen[1].At, shelf=kitchen[2].At;
        (Found Found,string Problem) Store(Site at,IEnumerable<Part> parts,bool both=false) => TradePlaces.Find(home,Trade.All["cook"],parts,Where,
            both ? new Chosen {["store"]=at,["supply"]=at} : new Chosen {["store"]=at});
        check(Store(shelf,kitchen.Select(p=>p.At==shelf ? p with {Goods=Empty.Take(1).ToArray()} : p).Append(kitchen[2] with {At=shelf with {Z=shelf.Z-1}})).Problem==
            $"The store chest you chose at {Where(shelf)} needs 2 free slots.","says that the chosen store is full");
        check(Store(supplies,kitchen,true).Problem==$"The store chest you chose at {Where(supplies)} is also the supply chest. Choose another one.","one chest cannot be both");
        check(Store(supplies,kitchen).Problem==$"The firepit at {Where(main)} has no other supply chest than the store chest you chose at {Where(supplies)}.",
            "says that the only supplies are in the chosen store");
        var away=kitchen[2] with {At=shelf with {X=shelf.X+20}};
        check(Store(away.At,kitchen.Append(away)).Problem==
            $"The store chest you chose at {Where(away.At)} is not within 12 blocks and 3 up or down of the firepit at {Where(main)}.","says that a chosen chest is too far away");
        var twin=kitchen[1] with {At=supplies with {Z=supplies.Z+1}};
        var kept=Store(supplies,kitchen.Append(twin)).Found;
        check(kept.Places["store"]==supplies && kept.Places["supply"]==twin.At,"supplies come from another chest than the chosen store");
        var forge=Shop(OakAnvil);
        var closer=new Part("anvil",forge[6].At with {X=forge[6].At.X+1});
        (Found Found,string Problem) At(Chosen chosen) => TradePlaces.Find(OakAnvil,Trade.All["smith"],forge.Append(closer),Where,chosen);
        check(At(new() {["anvil"]=OakAnvil}).Problem.Contains("no other chest") && At(new() {["anvil"]=OakAnvil,["store"]=forge[6].At}).Found.Places["store"]==forge[6].At,
            "a chosen store may stand near another anvil");

        // A locked chest in front of the one that is used. The slots are those of the chest that is used.
        var cook=Trade.All["cook"];
        var behind=new Part("chest",kitchen[1].At with {Z=kitchen[1].At.Z+1},null,Box("",3).Concat(kitchen[1].Goods).ToArray());
        var second=TradePlaces.Find(home,cook,kitchen.Select((p,i)=>i==1 ? p with {Busy="locked"} : p).Append(behind),Where).Found;
        check(second.Places["supply"]==behind.At && second.Slots.SequenceEqual(new[]{3,4,5,6,7}),"the slots of the chest that is used");

        // A smith who carries the tools needs no others. The slot numbers stay in the order of the trade.
        var smith=Trade.All["smith"].With(-1,"firestarter","tongs","crucible-blue-fired");
        var carried=TradePlaces.Find(home,smith,Place(smith,main),Where).Found;
        check(carried.Slots.SequenceEqual(new[]{0,1,2,-1,-1,-1,0,1}),"a smith brings their own tools");
        var both=Shop(OakAnvil,null,"yard","bench").Append(new Part("chest",OakAnvil with {X=OakAnvil.X+1},null,Supplies.Take(6).Concat(Tools).ToArray()));
        var one=TradePlaces.Find(home,Trade.All["smith"],both,Where).Found;
        check(one.Places["yard"]==one.Places["bench"] && one.Slots.SequenceEqual(new[]{0,1,2,3,4,5,6,7}),"supplies and tools can share a chest");

        // The glassmaker keeps room for the bricks of the bloomery, or needs twelve to build it again.
        Part[] Kiln(Trade t,string bricks) => Place(t,main).Select(p=>p.Goods==null || p.Goods[0].Code==null ? p :
            p with {Goods=p.Goods.Where(g=>g.Code!=null && g.Code!="game:burnedbrick-fire").Concat(Box(bricks,1)).ToArray()}).ToArray();
        check(TradePlaces.Find(home,glass,Kiln(glass,"burnedbrick-fire:3"),Where).Found.Slots[4]==4,"bricks go to the other bricks");
        check(TradePlaces.Find(home,glass,Kiln(glass,"dirt:3"),Where).Problem.Contains("still needs room for 12 firebricks"),"and need room");
        var rebuild=glass.With(12,"burnedbrick-fire") with {Kind="spent",Name="place of the last bloomery"};
        check(TradePlaces.Find(home,rebuild,Kiln(rebuild,"burnedbrick-fire:12"),Where).Found.Slots[4]==4 &&
            TradePlaces.Find(home,rebuild,Kiln(rebuild,"burnedbrick-fire:11"),Where).Problem.Contains("still needs 12 firebricks"),"twelve bricks for a new bloomery");
        check(TradePlaces.Find(home,rebuild,Bricks(Pile(64)).Select(p=>p.Kind=="bloomery" ? p with {Kind="spent"} : p),Where).Found!=null,"a full stack of bricks for a new bloomery");

        // Work on the floor goes where there is most space, even if that is further away.
        var potter=Trade.All["potter"];
        var pots=Place(potter,main);
        var tight=new Part("floor",main with {Z=main.Z-1},null,null,2);
        check(TradePlaces.Find(home,potter,pots.Append(tight),Where).Found.Places["bench"]==pots[1].At,"an open floor before a tight corner");
        check(TradePlaces.Find(home,potter,pots.Where(p=>p.Kind!="floor").Append(tight),Where).Found.Places["bench"]==tight.At,"a tight corner if there is nothing else");
    }

    // #181. Changing one chest at the same station keeps the other chests and small stations in place.
    static void WorkplaceUpdates(Action<bool,string> check, Site home, IReadOnlyDictionary<string,Site> smithFound, Part[] oak, Site door)
    {
        Site main = new(44, 70, -296, 0);
        var cookTrade = Trade.All["cook"];
        var kitchen = Place(cookTrade, main);
        var kitchenFound = TradePlaces.Find(home, cookTrade, kitchen, Where).Found.Places;
        var cookHome = Workshop.Of(Id(), "Pia", "cook", kitchenFound);
        var closerEmpty = new Part("chest", main with { Z = main.Z + 1 }, null, Empty);
        var newSupply = kitchen[1] with { At = main with { X = main.X + 4, Z = main.Z + 2 } };
        var worldWithAlt = kitchen.Concat(new[] { closerEmpty, newSupply }).ToArray();
        var pickedSupply = new Chosen { ["firepit"] = main, ["supply"] = newSupply.At };
        var chosen1 = Chosen.ForWorkplace("Pia", "cook", cookTrade, cookHome, pickedSupply, (_, _) => false);
        var (u1, p1) = TradePlaces.UpdateWorkplace(home, cookTrade, worldWithAlt, Where, chosen1, false);
        var after1 = Workshop.Of(cookHome.Person, "Pia", "cook", u1);
        check(p1 == null && u1["supply"] == newSupply.At && u1["store"] == kitchenFound["store"] &&
            after1.Moved(cookHome).Select(m => m.Name).SequenceEqual(new[] { "supply chest" }),
            "changing the cook's supply chest keeps the old store even with a closer empty chest");

        // Smith: changing the yard chest keeps anvil, forge, mold, firepit, bench chest, and store chest.
        var smithTrade = Trade.All["smith"];
        var smithHome = Workshop.Of(Id(), "Bera", "smith", smithFound);
        var newYard = oak[4] with { At = OakAnvil with { X = OakAnvil.X + 4, Z = OakAnvil.Z - 2 } };
        var smithCloserEmpty = new Part("chest", OakAnvil with { X = OakAnvil.X + 1, Z = OakAnvil.Z - 1 }, null, Empty);
        var smithPicked = new Chosen { ["anvil"] = OakAnvil, ["yard"] = newYard.At };
        var smithChosen = Chosen.ForWorkplace("Bera", "smith", smithTrade, smithHome, smithPicked, (_, _) => false);
        var (u2, p2) = TradePlaces.UpdateWorkplace(door, smithTrade, oak.Concat(new[] { smithCloserEmpty, newYard }), Where, smithChosen, false);
        var after2 = Workshop.Of(smithHome.Person, "Bera", "smith", u2);
        check(p2 == null && u2["yard"] == newYard.At && u2["bench"] == smithFound["bench"] && u2["store"] == smithFound["store"] &&
            u2["fire"] == smithFound["fire"] && u2["mold"] == smithFound["mold"] && u2["forge"] == smithFound["forge"] &&
            after2.Moved(smithHome).Select(m => m.Name).SequenceEqual(new[] { "supply chest" }),
            "changing a smith's supply chest keeps the tool chest, store chest, and small stations");

        // Choosing a different main firepit chooses everything around the new station anew.
        var otherMain = main with { X = main.X + 20 };
        var otherKitchen = Place(cookTrade, otherMain);
        var pickedOther = new Chosen { ["firepit"] = otherMain, ["supply"] = otherKitchen[1].At };
        var chosen3 = Chosen.ForWorkplace("Pia", "cook", cookTrade, cookHome, pickedOther, (_, _) => false);
        var (u3, p3) = TradePlaces.UpdateWorkplace(home, cookTrade, kitchen.Concat(otherKitchen), Where, chosen3, false);
        check(p3 == null && u3["firepit"] == otherMain && u3["supply"] == otherKitchen[1].At && u3["store"] == otherKitchen[2].At,
            "choosing another station picks everything around it anew");

        // An old store chest that is full (< Free empty slots) or gone is replaced and reported in Moved.
        var oneFreeSlot = Enumerable.Repeat(new Stock("game:dirt", 64), 15).Prepend(default).ToArray();
        var fullOldStore = worldWithAlt.Select(p => p.At == kitchenFound["store"] ? p with { Goods = oneFreeSlot } : p).ToArray();
        var chosenFull = Chosen.ForWorkplace("Pia", "cook", cookTrade, cookHome, pickedSupply, (_, _) => false);
        var (u4, p4) = TradePlaces.UpdateWorkplace(home, cookTrade, fullOldStore, Where, chosenFull, false);
        var after4 = Workshop.Of(cookHome.Person, "Pia", "cook", u4);
        check(p4 == null && u4["supply"] == newSupply.At && u4["store"] == closerEmpty.At &&
            after4.Moved(cookHome).Select(m => m.Name).SequenceEqual(new[] { "supply chest", "store chest" }),
            "a full old store chest is replaced and named in Moved");

        var goneOldStore = worldWithAlt.Where(p => p.At != kitchenFound["store"]).ToArray();
        var chosenGone = Chosen.ForWorkplace("Pia", "cook", cookTrade, cookHome, pickedSupply, (_, site) => site == kitchenFound["store"]);
        var (u5, p5) = TradePlaces.UpdateWorkplace(home, cookTrade, goneOldStore, Where, chosenGone, false);
        var after5 = Workshop.Of(cookHome.Person, "Pia", "cook", u5);
        check(p5 == null && u5["supply"] == newSupply.At && u5["store"] == closerEmpty.At &&
            after5.Moved(cookHome).Select(m => m.Name).SequenceEqual(new[] { "supply chest", "store chest" }),
            "a gone old store chest is replaced and named in Moved");

        // Selecting an incomplete supply chest keeps the healthy old store chest.
        var incompleteWorld = worldWithAlt.Select(p => p.At == newSupply.At ? p with { Goods = Box("firewood:3") } : p).ToArray();
        var (u6, p6) = TradePlaces.UpdateWorkplace(home, cookTrade, incompleteWorld, Where, chosen1, false);
        check(p6 != null && u6["supply"] == newSupply.At && u6["store"] == kitchenFound["store"],
            "an incomplete supply chest still keeps the healthy old store chest");
    }

    // #303. Smelting prefers a full stack of copper bits over nuggets, while non-PreferOr trades keep their primary item first.
    static void CopperBitsFirst(Action<bool,string> check, Site door)
    {
        Stock[] WithSlot(Stock[] src, int index, Stock value)
        {
            var copy = src.ToArray();
            copy[index] = value;
            return copy;
        }
        Part[] YardWith(Stock[] goods) => Shop(OakAnvil).Select(p => p.Kind == "chest" && p.Goods == Supplies ? p with { Goods = goods } : p).ToArray();
        (Found Found, string Problem) LookSmith(Part[] parts) => TradePlaces.Find(door, Trade.All["smith"], parts, Where);

        var nuggetsAndBits = WithSlot(WithSlot(Supplies, 2, new Stock("game:nugget-nativecopper", 64)), 15, new Stock("game:metalbit-copper", 20));
        var r1 = LookSmith(YardWith(nuggetsAndBits));
        check(r1.Found != null && r1.Found.Slots[2] == 15, "smith prefers 20 copper bits in slot 15 over 64 nuggets in slot 2");

        var tooFewBits = WithSlot(Supplies, 15, new Stock("game:metalbit-copper", 19));
        var r2 = LookSmith(YardWith(tooFewBits));
        check(r2.Found != null && r2.Found.Slots[2] == 2, "smith falls back to nuggets when only 19 copper bits are present");

        var onlyBits = WithSlot(Supplies, 2, new Stock("game:metalbit-copper", 20));
        var r3 = LookSmith(YardWith(onlyBits));
        check(r3.Found != null && r3.Found.Slots[2] == 2, "smith smelts 20 copper bits when no nuggets exist");

        var splitBits = WithSlot(WithSlot(Supplies, 2, new Stock("game:metalbit-copper", 10)), 15, new Stock("game:metalbit-copper", 10));
        var r4 = LookSmith(YardWith(splitBits));
        check(r4.Found == null && r4.Problem.Contains("in one stack"), "smith rejects split stacks of 10 + 10 copper bits: " + r4.Problem);

        Site tree = new(512042, 4, 512022, 0);
        var arborTools = Box("axe-felling-copper:1:50 axe-felling-flint:1:50");
        var arborParts = new[] { new Part("tree", tree), new Part("chest", tree with { X = tree.X + 2 }, null, arborTools), new Part("chest", tree with { Z = tree.Z + 4 }, null, Empty) };
        var r5 = TradePlaces.Find(door, Trade.All["arborist"], arborParts, Where);
        check(r5.Found != null && r5.Found.Slots[0] == 0, "arborist keeps preferring copper felling axe over flint axe");
    }
}
