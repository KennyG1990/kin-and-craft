using VillageSample;

// #144. A smith works at any workshop in the village, not at one spot on the test map.
static class SmithShopTests
{
    static string Id() => Guid.NewGuid().ToString("N");
    static readonly string[] Supplies={"game:firewood","game:charcoal","game:nugget-nativecopper"}, Tools={"game:hammer-copper","game:stick",null},
        Empty={null,null,null};
    // The workshop every earlier trial used, measured from its anvil.
    static readonly (string Place,string Kind,int X,int Z,string[] Goods)[] Oak={
        ("anvil","anvil",0,0,null),("forge","forge",-2,0,null),("mold","mold",-2,-1,null),("fire","firepit",-2,-2,null),
        ("yard","chest",-1,-8,Supplies),("bench","chest",1,0,Tools),("store","chest",2,-4,Empty)};
    static readonly Site OakAnvil=new(512049,4,512032,0);

    static ShopPart[] Shop(Site anvil,Func<int,int,(int X,int Z)> turn=null,params string[] without) =>
        Oak.Where(p=>!without.Contains(p.Place)).Select(p=>
        {
            var (x,z)=turn?.Invoke(p.X,p.Z) ?? (p.X,p.Z);
            return new ShopPart(p.Kind,anvil with {X=anvil.X+x,Z=anvil.Z+z},true,p.Goods,p.Goods!=null);
        }).ToArray();
    static (IReadOnlyDictionary<string,Site> Places,string Problem) Find(Site from,IEnumerable<ShopPart> parts) =>
        SmithShop.Find(from,parts,at=>$"{at.X}/{at.Z}");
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
        var face=SmithShop.Face(found["forge"],found["anvil"],Floor);
        check(face==new Site(512048,4,512032,0) && SmithShop.Aisle(face,found["anvil"],Floor)==new Site(512048,4,512031,0),"same way around the anvil");

        var turns=new (string Name,Func<int,int,(int,int)> Turn)[] {("moved",(x,z)=>(x,z)),("turned",(x,z)=>(-z,x)),("turned round",(x,z)=>(-x,-z)),("mirrored",(x,z)=>(-x,z))};
        foreach (var (name,turn) in turns)
        {
            var shop=Shop(new Site(-730,112,9004,0),turn);
            var at=Find(new Site(-700,112,9000,0),shop).Places;
            var solid=shop.Select(p=>p.At).ToHashSet();
            var stand=at==null ? null : SmithShop.Face(at["forge"],at["anvil"],c=>!solid.Contains(c));
            var aisle=stand==null ? null : SmithShop.Aisle(stand,at["anvil"],c=>!solid.Contains(c));
            check(Is(at,shop) && SmithShop.Beside(stand,at["anvil"]) && aisle!=null && SmithShop.Beside(aisle,stand) &&
                !SmithShop.Beside(aisle,at["anvil"]) && !solid.Contains(aisle),name+" workshop");
        }

        // Each missing part is named.
        foreach (var (place,says) in new[]{("anvil","has no anvil"),("forge","no forge"),("mold","no ingot mold"),("fire","no firepit"),
            ("yard","firewood, charcoal and copper"),("bench","copper hammer and one stick"),("store","third chest")})
        {
            var (none,problem)=Find(door,Shop(OakAnvil,null,place));
            check(none==null && problem.Contains(says) && (place=="anvil" || problem.Contains("512049/512032")),"without "+place+": "+problem);
        }
        check(Find(door,Array.Empty<ShopPart>()).Problem=="This village has no anvil.","an empty village");
        check(Find(door,oak.Select(p=>p.Kind=="chest" ? p with {Goods=Empty} : p)).Problem.Contains("firewood"),"unstocked chests are not guessed at");
        check(Find(door,oak.Select(p=>p with {Space=false})).Problem.Contains("third chest"),"a full store is refused");

        // The nearest complete one, wherever its parts are listed.
        var far=Shop(OakAnvil with {X=OakAnvil.X+40});
        check(Is(Find(door,far.Concat(oak)).Places,oak) && Is(Find(far[0].At,far.Concat(oak)).Places,far),"the nearest of two");
        check(Is(Find(door,far.Concat(Shop(OakAnvil,null,"forge"))).Places,far),"a complete one before a nearer unfinished one");
        check(Is(Find(door,far.Concat(oak.Select(p=>p.Kind=="anvil" ? p with {Free=false} : p))).Places,far),"another smith's anvil is left alone");
        check(Find(door,oak.Select(p=>p.Kind=="forge" ? p with {Free=false} : p)).Problem.Contains("forge near the anvil is in use"),"a forge in use is said to be in use");
        // Not from another floor, too far away or another dimension.
        foreach (var (name,move) in new (string,Func<Site,Site>)[]{("upstairs",s=>s with {Y=s.Y+4}),("far away",s=>s with {X=s.X-30}),("elsewhere",s=>s with {Dimension=1})})
            check(Find(door,oak.Select(p=>p.Kind=="forge" ? p with {At=move(p.At)} : p)).Problem?.Contains("no forge")==true,"a forge "+name+" is not used");
        // No clear cell beside the anvil.
        check(SmithShop.Aisle(face,found["anvil"],_=>false)==null && SmithShop.Face(found["forge"],found["anvil"],_=>false)==null,"a blocked aisle is noticed");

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
