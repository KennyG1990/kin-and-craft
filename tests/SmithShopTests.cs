using VillageSample;

// #144. A smith works at any workshop in the village, not at one spot on the test map.
static class SmithShopTests
{
    static string Id() => Guid.NewGuid().ToString("N");
    static readonly (string,int)[] Supplies={("game:firewood",1),("game:charcoal",10),("game:nugget-nativecopper",20)},
        Tools={("game:hammer-copper",1),("game:stick",1),(null,0)}, Empty={(null,0),(null,0),(null,0)}, Axe={(null,0),("game:axe-felling-copper",1),(null,0)};
    // The workshop every earlier trial used, measured from its anvil.
    static readonly (string Place,string Kind,int X,int Z,(string,int)[] Goods)[] Oak={
        ("anvil","anvil",0,0,null),("forge","forge",-2,0,null),("mold","mold",-2,-1,null),("fire","firepit",-2,-2,null),
        ("yard","chest",-1,-8,Supplies),("bench","chest",1,0,Tools),("store","chest",2,-4,Empty)};
    static readonly Site OakAnvil=new(512049,4,512032,0);

    static ShopPart[] Shop(Site anvil,Func<int,int,(int X,int Z)> turn=null,params string[] without) =>
        Oak.Where(p=>!without.Contains(p.Place)).Select(p=>
        {
            var (x,z)=turn?.Invoke(p.X,p.Z) ?? (p.X,p.Z);
            return new ShopPart(p.Kind,anvil with {X=anvil.X+x,Z=anvil.Z+z},null,p.Goods,p.Goods!=null,p.Goods==Empty);
        }).ToArray();
    static (IReadOnlyDictionary<string,Site> Places,string Problem) Find(Site from,IEnumerable<ShopPart> parts,
        Func<IReadOnlyDictionary<string,Site>,string> look=null) => SmithShop.Find(from,parts,at=>$"{at.X}/{at.Z}",look);
    static ShopPart[] Change(ShopPart[] shop,string place,Func<ShopPart,ShopPart> with) =>
        shop.Select((p,i)=>Oak[i].Place==place ? with(p) : p).ToArray();
    static bool Is(IReadOnlyDictionary<string,Site> found,ShopPart[] shop) => found!=null && found.Count==7 &&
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
            ("yard","10 charcoal and 20 copper nuggets"),("bench","copper hammer and one stick"),("store","third chest")})
        {
            var (none,problem)=Find(door,Shop(OakAnvil,null,place));
            check(none==null && problem.Contains(says) && (place=="anvil" || problem.Contains("512049/512032")),"without "+place+": "+problem);
        }
        check(Find(door,Array.Empty<ShopPart>()).Problem=="This village has no anvil.","an empty village");
        check(Find(door,oak.Select(p=>p.Kind=="chest" ? p with {Goods=Empty} : p)).Problem.Contains("firewood"),"unstocked chests are not guessed at");
        check(Find(door,oak.Select(p=>p with {Space=false})).Problem.Contains("third chest with a free slot"),"a full store is refused");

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
        foreach (var (i,count) in new[]{(0,0),(1,9),(2,19)})
            check(Find(door,Change(oak,"yard",p=>p with {Goods=Supplies.Select((g,n)=>n==i ? (g.Item1,count) : g).ToArray()})).Problem.Contains("no chest with 1 firewood"),"too little of "+Supplies[i].Item1);

        // The hammer goes into an empty chest, not among another trade's goods or into another workshop.
        var axes=new ShopPart("chest",OakAnvil with {Z=OakAnvil.Z+1},null,Axe,true);
        check(Find(door,oak.Append(axes)).Places["store"]==new Site(512051,4,512028,0),"an empty chest before a nearer one that is used");
        check(Find(door,Change(oak,"store",p=>p with {Busy="open"}).Append(axes)).Places["store"]==axes.At,"a used one if there is no other");
        var made=axes with {Goods=new[]{("game:hammer-copper",1),(null,0),(null,0)},Clear=true};
        check(Find(door,oak.Append(made)).Places["store"]==made.At,"hammers made earlier do not count as used");
        var next=new ShopPart("anvil",new Site(512053,4,512028,0),"not empty");
        check(Find(door,oak.Append(next)).Problem.Contains("third chest"),"a chest that stands closer to another anvil belongs there");
        check(Is(Find(door,oak.Append(next with {At=next.At with {Y=5}})).Places,oak),"but not to an anvil upstairs");

        // A closer look can refuse a workshop. Then the next one is tried, and both reasons are given.
        var asked=new List<Site>();
        string Look(IReadOnlyDictionary<string,Site> at) { asked.Add(at["anvil"]); return at["anvil"]==OakAnvil ? "Replace worn tongs" : null; }
        check(Is(Find(door,far.Concat(oak),Look).Places,far) && asked.SequenceEqual(new[]{OakAnvil,far[0].At}),"the next workshop when the nearest cannot be used");
        check(Find(door,oak.Concat(Change(far,"forge",p=>p with {Busy="still burning"})).Concat(Shop(OakAnvil with {X=OakAnvil.X+90},null,"mold")),Look).Problem==
            "The anvil at 512049/512032 cannot be used yet. Replace worn tongs. The forge near the anvil at 512089/512032 is still burning.","the two nearest are explained");

        // Where to stand at the forge.
        Site forge=found["forge"], anvil=found["anvil"], gap=new(512048,4,512032,0);
        var blocked=new[]{gap with {Z=gap.Z-1},gap with {Z=gap.Z+1}};
        var other=SmithShop.Stand(forge,anvil,c=>Floor(c) && !blocked.Contains(c));
        check(other.Face!=null && other.Face!=gap && SmithShop.Beside(other.Face,forge) && other.Aisle==null,"another side of the forge when there is no way around the anvil");
        check(SmithShop.Stand(forge,anvil,_=>false)==(null,null) && SmithShop.Aisle(gap,anvil,_=>false)==null,"no place to stand is noticed");

        // One smith finishes an order at each of two workshops.
        string first=Id(), second=Id();
        using var smith=await SpecialistTests.Hire("smith",first);
        var ticket=first;
        foreach (var shop in new[]{oak,Shop(new Site(511700,9,511800,0),(x,z)=>(-z,x))})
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
            ticket=second;
        }
    }
}
