using VillageSample;
namespace VillageSample
{
    // Offline regression using the real cottage drawing, load calculation and recipes.
    internal sealed partial class Membership
    {
        static void CheckCosts()
        {
            // #789. Forest floor is a source of low soil in VS 1.22.8.
            // Unlike grass, gathering this drop must use all the digging rules.
            const string low="soil-low-none";
            var soilOrder=Find.For(low);
            if (soilOrder is not { Digs:true, Least:12 } || !Handwork.Earth(low))
                throw new Exception("original earth order");
            for (int n=0;n<8;n++)
            {
                string block=$"forestfloor-{n}";
                if (Find.Of(block,low)!= (soilOrder with { Blocks="forestfloor-" }) ||
                    Find.Of(block,"drygrass")!=null || Find.Of(block,"stone-granite")!=null)
                    throw new Exception("forest floor drops or digging policy");
            }
            if (Find.Of("forestflooring-0",low)!=null || Find.Of("gravel-low",low)!=null ||
                Find.Of("soil-low-normal",low)!=soilOrder ||
                Find.Shallow(new[]{true,true},new[]{false,true}) ||
                Find.Shallow(new[]{true,false},new[]{false,false}))
                throw new Exception("invalid source or unsafe excavation");
            Console.WriteLine("PASS forest floor variants, unrelated drops and digging guards");
            foreach(int people in new[]{1,2})
            {
                var plan=Plan.Read(Cottage(people));
                var grass=Handwork.Grass;
                var soil=Handwork.Turf;
                int checks=0;
                void Check(bool ok,string name)
                {
                    if (!ok) throw new Exception(name);
                    checks++;
                }
                // #820. A bed is usable beside its head. Walk from the doorway
                // through the furnished room at floor level in each rotation.
                for (int turn=0;turn<4;turn++)
                {
                    var room=plan.Turned(turn).Moved(new(18,119,23));
                    var beds=room.Pieces.Where(p=>p.Role=="bed").ToArray();
                    var filled=room.Pieces.Where(p=>p.Role!="door").SelectMany(p=>p.Takes()).ToHashSet();
                    var entry=room.Pieces.Single(p=>p.Role=="door").At;
                    var steps=new HashSet<Cell>{entry};
                    var todo=new Queue<Cell>(steps);
                    while (todo.TryDequeue(out var tile))
                        foreach (var c in Ways.Sides(tile))
                            if (Math.Abs(c.X-entry.X)<=4 && Math.Abs(c.Z-entry.Z)<=4 &&
                                !filled.Contains(c) && !filled.Contains(c with {Y=c.Y+1}) &&
                                steps.Add(c)) todo.Enqueue(c);
                    // A legacy save keeps the old heads and its exact bed footprint.
                    var oldParts=plan.Pieces.Select(p=>p.Role=="bed" ?
                        p with {At=new(p.At.X,0,1),Side="south"} : p).ToArray();
                    var oldPlan=Plan.Read(Plan.Draw(plan.Name,oldParts,plan.Floor,
                        oldParts.Single(p=>p.Role=="door").At)).Turned(turn).Moved(room.Corner);
                    foreach (var cottage in new[] {oldPlan,room})
                    {
                        var journal=new MapBook();
                        Check(OnlyCottage(journal,cottage),"no room yet");
                        var shape825=new RoomShape { High=4 };
                        for(int dx=1;dx<=3;dx++) for(int dz=1;dz<=3;dz++)
                            shape825.Floor.Add(new(cottage.Corner.X+dx,cottage.Corner.Y,cottage.Corner.Z+dz));
                        var known825=new KnownRoom();
                        known825.Take(shape825);
                        var hut825=new KnownBuilding { Shape=new BuildingShape(), Rooms={known825} };
                        hut825.Shape.Rooms.Add(shape825);
                        journal.Buildings.Add(hut825);
                        Check(OnlyCottage(journal,cottage),"the cottage recognises its own room");
                        var reloaded=MapBook.Read(journal.Save());
                        var real=new BuildingShape { Rooms={new RoomShape { High=4, Floor=new(shape825.Floor) }} };
                        reloaded.Update(new[]{real},(_,_)=>Array.Empty<string>(),10);
                        Check(OnlyCottage(reloaded,cottage),"room identity after map reload and scan");
                        var reserve825=new KnownRoom { Keep=true };
                        reserve825.Take(new RoomShape { High=3, Floor=new() { cottage.Corner } });
                        reloaded.Buildings.Add(new KnownBuilding { Rooms={reserve825} });
                        var away825=MapBook.Read(reloaded.Save());
                        Check(away825.Kept(cottage.Corner),"remembered exclusion before rescan");
                        known825.Keep=true;
                        Check(!OnlyCottage(journal,cottage),"hands off a protected room");
                        known825.Keep=false;
                        hut825.Name="My house";
                        Check(!OnlyCottage(journal,cottage),"player naming wins");
                        hut825.Name=null;
                        hut825.Rooms.Add(new KnownRoom { Shape=new RoomShape() });
                        Check(!OnlyCottage(journal,cottage),"preserve other rooms");
                        hut825.Rooms.RemoveAt(1);
                        shape825.Floor.Remove(shape825.Floor.First());
                        shape825.Floor.Add(cottage.Corner);
                        Check(!OnlyCottage(journal,cottage),"moved room of the same size");
                        var heart=cottage.Pieces.Single(p=>p.Role=="firepit").At;
                        var stove=new Site(heart.X,heart.Y,heart.Z,0);
                        var kitchen=new Workshop("chef","chef","cook",new() {["firepit"]=stove});
                        Check(StarterKitchen(null,"chef",cottage,_=>false),"no kitchen");
                        Check(StarterKitchen(kitchen,"chef",cottage,p=>p==stove),"cold cottage hearth only");
                        Check(!StarterKitchen(kitchen,"chef",cottage,_=>false),"lit, loaded or locked");
                        Check(!StarterKitchen(kitchen,"other",cottage,_=>true),"not my station");
                        kitchen.Places["supply"]=stove;
                        Check(!StarterKitchen(kitchen,"chef",cottage,_=>true),"assigned chest");
                        kitchen.Places.Remove("supply");
                        kitchen.Places["firepit"]=stove with {X=heart.X+1};
                        Check(!StarterKitchen(kitchen,"chef",cottage,_=>true),"neighbouring fire");
                    }
                    var before=oldPlan.Pieces.Where(p=>p.Role=="bed").ToArray();
                    Check(before.SelectMany(p=>p.Takes()).ToHashSet().SetEquals(beds.SelectMany(p=>p.Takes())),
                        "new cottage must keep the old footprint");
                    string Actual(Plan drawing,Cell c)
                    {
                        var part=drawing.Pieces.SingleOrDefault(p=>p.Takes().Contains(c));
                        return part?.Role switch {
                            "wall"=>"game:cob-verysparse", "firepit"=>"game:firepit-cold",
                            "bed"=>"game:bed-hay-"+(part.At==c ? "head-" : "feet-")+part.Side,
                            _=>"game:air"
                        };
                    }
                    foreach (var b in before)
                    {
                        var pillow=b.At;
                        string Old(Cell c)=>Actual(oldPlan,c);
                        Check(EnclosedPillow(oldPlan,pillow,Old,_=>false),"recognize sealed legacy layout");
                        var altered=oldPlan.With(new[] { new Piece(entry with {Y=entry.Y+4},"wall") });
                        Check(!EnclosedPillow(altered,pillow,Old,_=>false),"same name and corner in a changed house");
                        Check(!EnclosedPillow(oldPlan,pillow,c=>c==pillow ? null : Old(c),_=>false),"head unavailable");
                        Check(!EnclosedPillow(oldPlan,pillow,c=>c==pillow ? "game:bed-wood-head-"+b.Side : Old(c),_=>false),
                            "different bed is protected");
                        foreach (var side in Ways.Sides(pillow))
                        {
                            Check(!EnclosedPillow(oldPlan,pillow,Old,c=>c==side),"standing room is protected");
                            foreach (string other in new string[]{null,"game:air","game:chest-east","game:firepit-lit"})
                                Check(!EnclosedPillow(oldPlan,pillow,c=>c==side ? other : Old(c),_=>false),
                                    "an inaccessible, removed or altered neighbour must refuse the exception");
                        }
                    }
                    foreach (var b in beds)
                        Check(!EnclosedPillow(room,b.At,c=>Actual(room,c),_=>false),"a path failure is insufficient");
                    Check(beds.Length==people && beds.All(b=>Ways.Sides(b.At).Any(steps.Contains)),
                        $"no reachable pillow with {people} beds, turn {turn}");
                }
                (KeyValuePair<string,int>[] Fetch,Handwork.Step Make) Next(params (string,int)[] contents)
                {
                    var have=contents.ToDictionary(p=>p.Item1,p=>p.Item2);
                    var load=Load.Of(plan.Pieces,new Dictionary<string,string>(),have,_=>64,plan.Style);
                    return CottageWork(load,plan,have,w=>w.Tools.Length==0,s=>s==soil);
                }
                Check(Next().Fetch[0].Key==grass,"start with grass");
                Check(Next((grass,4)).Fetch[0].Key==grass,"too little to make cob");
                var back=Next((grass,25));
                Check(back.Make==null && back.Fetch[0].Key==soil && back.Fetch[0].Value==16,"gather for walls");
                var stock=new Dictionary<string,int> { [grass]=27 };
                var load27=Load.Of(plan.Pieces,new Dictionary<string,string>(),stock,_=>64,plan.Style);
                var atHome=CottageWork(load27,plan,stock,w=>w.Tools.Length==0,s=>s==low);
                Check(atHome.Fetch[0].Key==low && atHome.Fetch[0].Value==16,"exposed low soil for walls");
                Check(Next((grass,27),(low,4)).Make is {Work.Makes:Handwork.Cob,Times:1},"cob from forest soil");
                // The sloping site needs four blocks under the cottage.
                var slope=Enumerable.Range(0,4).Select(x=>new Piece(new Cell(x,-1,0),"earth"))
                    .Concat(plan.Pieces).ToArray();
                foreach (int soilCount in new[]{4,7,9})
                {
                    var bin=new Dictionary<string,int> { [grass]=27, [low]=soilCount };
                    var load=Load.Of(slope,new Dictionary<string,string>(),bin,_=>64,plan.Style,soil:5);
                    Check(load.Goods.GetValueOrDefault(low)==4 && ReserveFoundation(load,bin)
                        && bin[low]==soilCount-4,"hold back foundation earth");
                    var next=CottageWork(load,plan,bin,w=>w.Tools.Length==0,s=>s==low);
                    Check(soilCount==9 ? next.Make is {Work.Makes:Handwork.Cob,Times:1}
                        : next.Make?.Work.Makes!=Handwork.Cob,"do not spend reserved earth");
                    bin[low]=3;
                    Check(!ReserveFoundation(load,bin) && bin[low]==3,"reject stale load");
                    bin[low]=soilCount;
                    bin[Handwork.Cob]=10;
                    Check(!ReserveFoundation(load,bin) && bin[low]==soilCount,"yield to building");
                }
                Check(back.Fetch.Any(p=>p.Key=="plank-oak" && p.Value==6),"account for a solid door");
                Check(Next((grass,25),(soil,4)).Make is { Work.Makes:Handwork.Cob, Times:1 },"first batch");
                Check(Next((grass,25),(soil,16)).Make is { Work.Makes:Handwork.Cob, Times:4 },"all walls");
                Check(Next(("plank-oak",3),("plank-pine",3)).Make==null,"never mix planks");
                Check(Next(("plank-oak",3),("plank-pine",6)).Make?.Work.Makes=="door-solid-pine","match actual wood");
                Check(Next(("plank-pine",5)).Make==null,"never give the last plank");
                Check(Next(("log-placed-oak-ud",1)).Make==null,"no sawing without a saw");
                Check(Next((grass,32)).Make?.Work.Makes=="hay-normal-ud","use the surplus for the roof");
                // #792. The first hearth provides a reason to make a tool.
                (KeyValuePair<string,int>[] Fetch,Handwork.Step Make) Hearth(
                    Dictionary<string,int> bin,bool due=false,bool axe=false,string absent=null,bool cobWalls=true)
                {
                    var used=new Dictionary<string,string>();
                    if (cobWalls) used["wall"]=Handwork.Cob; // The builder has placed its first walls.
                    var load=Load.Of(plan.Pieces,used,bin,_=>64,plan.Style);
                    return CottageWork(load,plan,bin,w=>w.Tools.Length==0 || axe && w.Tool=="axe",
                        s=>s!=absent && (s is "flint" or "stick" || s==soil),()=>due);
                }
                Check(Hearth(new()).Fetch.SequenceEqual(new Dictionary<string,int>{{"flint",1},{"stick",1}}),
                    "gather only one set of axe parts");
                Check(Hearth(new(){{"flint",1}}).Fetch.Single().Key=="stick","keep the flint until a handle is ready");
                Check(Hearth(new(){{"stick",1}}).Fetch.Single().Key=="flint","reuse handle");
                Check(Hearth(new(){{"axehead-flint",1}}).Fetch.Single().Key=="stick","reuse axe head");
                var both=new Dictionary<string,int>{{"flint",1},{"stick",1}};
                Check(Hearth(both).Make is {Work.Makes:"axehead-flint",Work.Knaps:true,Times:1},"knap one head");
                Check(Hearth(new(){{"axehead-flint",1},{"stick",1}}).Make is {Work.Makes:Handwork.FlintAxe,Times:1},
                    "haft a real head");
                Check(Hearth(both,due:true).Make==null,"another worker has an axe or an order");
                Check(Hearth(both,axe:true).Make==null,"no duplicate for any usable axe");
                Check(Hearth(new(both){{"firewood",4}}).Make==null,"supplied hearth needs no axe");
                Check(Hearth(new(){{"flint",1}},absent:"stick").Fetch.First().Key==grass,"unreachable handle");
                Check(Hearth(new(){{"stick",1}},absent:"flint").Fetch.First().Key==grass,"unreachable flint");
                var split=Hearth(new(){{"log-placed-oak-ud",1}},axe:true);
                Check(split.Make is {Work.Makes:"firewood",Times:1},
                    $"split the log after assembly, got {split.Make} and {string.Join(",",split.Fetch)}");
                Check(Hearth(new(){{"log-placed-oak-ud",1}},axe:true,cobWalls:false).Make==null,
                    "keep a log already needed for timber walls");
                const string hay="hay-normal-ud";
                (KeyValuePair<string,int>[] Fetch,Handwork.Step Make) Camp(int loose,int bales,bool waiting=true)
                {
                    var bin=new Dictionary<string,int> { [grass]=loose,[hay]=bales,[Handwork.FlintAxe]=1 };
                    var load=Load.Of(plan.Pieces,new Dictionary<string,string>{{"wall",Handwork.Cob}},bin,_=>64,plan.Style);
                    return CottageWork(load,plan,bin,w=>w.Tool=="axe",s=>s==grass || s==soil,needCot:waiting);
                }
                Check(Camp(14,1).Fetch.Single().Equals(new KeyValuePair<string,int>(grass,2)),"only two grass still needed");
                Check(Camp(16,1).Make is {Work.Makes:hay,Times:2},"make two more bales");
                Check(Camp(0,3).Make is {Work.Makes:FirstCot,Times:1},"make one hay bed");
                Check(Camp(0,3,false).Make?.Work.Makes!=FirstCot,"without a visitor keep the roof priority");
                Cell chest=new(0,0,0),home=new(-2,0,-1);
                Check(CampBed(chest,home,_=>false,_=>true)==null,"no permission or no safe ground");
                Check(CampBed(chest,home,_=>true,_=>false)==null,"no access to the head");
                Check(CampBed(chest,home,c=>c.X==-2 && c.Z is -1 or 0,_=>true)==null,"starter bed protected");
                Check(CampBed(chest,home,c=>c.X==1 && c.Z is 1 or 2,c=>c.X==2) is { Role:"bed",Side:"south" },
                    "two clear supported cells and an approach");
                // #813. Only one current guest while the solid door waits for boards.
                var doorway=plan.Pieces.Where(p=>p.Role=="door").ToArray();
                // #825. One cook trip in a real seven-occupied-slot starter basket.
                var pantry=new Stock[]{
                    new("game:cob-none",2),new("game:slantedroofingridge-thatch-ns-free",3),new("game:stick",2),
                    new("game:axe-flint",1),new("game:stone-granite",1),new("game:log-placed-pine-ud",8),
                    new("game:firewood",4),default
                };
                // #848. Simulate the actual eight-slot store while the cook is out and after the return.
                var professions848=new[]{"builder","arborist","cook","guard"};
                bool Needs848(string[] jobs=null,bool busy=false,bool away=false,bool may=true,int room=1,string used="",
                    bool hung=false,bool notices=false,bool visitor=false,bool conflict=false) =>
                    NeedsRecruitment(jobs??professions848,busy,away,may,room,used,hung,notices,visitor,conflict);
                Check(Needs848() && Needs848(professions848.Append("potter").ToArray()) &&
                    !Needs848(professions848.Concat(new[]{"potter","smith"}).ToArray()) &&
                    !Needs848(professions848[..3]),"board serves missing trades only");
                Check(!Needs848(busy:true) && !Needs848(away:true) && !Needs848(may:false) && !Needs848(room:0) &&
                    !Needs848(used:"placing") && !Needs848(hung:true) && !Needs848(notices:true) &&
                    !Needs848(visitor:true) && !Needs848(conflict:true),"no board competition");
                var morning848=(Stock[])pantry.Clone();
                morning848[7]=new("game:mushroom-kingbolete-normal",1);
                HiringPlan TestBoard(Stock[] items,bool tool=true,int stack=32)=>BoardSupplies(doorway,items,tool,stack);
                foreach(var pantry848 in new[]{morning848,pantry,pantry.Reverse().ToArray()})
                {
                    var route848=TestBoard(pantry848);
                    Check(route848?.Split is {Times:1,Work:{Tool:"axe",Count:4,From:[("log-placed-pine-ud",1)]}} &&
                        pantry848[route848.Sticks].Code=="game:stick" && pantry848[route848.Wood].Count==4,
                        "one split, even with supper stored");
                    var ready848=(Stock[])pantry848.Clone();
                    ready848[route848.Wood]=new("game:firewood",8);
                    var at848=Array.FindIndex(ready848,s=>s.Code=="game:log-placed-pine-ud");
                    ready848[at848]=new("game:log-placed-pine-ud",7);
                    Check(TestBoard(ready848,false) is {Split:null} && ready848[route848.Sticks].Count==2 &&
                        ready848.Where((s,i)=>i!=route848.Wood && i!=at848).SequenceEqual(
                            pantry848.Where((s,i)=>i!=route848.Wood && i!=at848)),
                        "ready for six firewood and both sticks");
                    Check(TestBoard(pantry848,false)==null && TestBoard(pantry848,true,7)==null,
                        "no spare tool or storage");
                }
                Stock[] ChangeBoard(int slot,Stock part)
                {
                    var copy=(Stock[])pantry.Clone();
                    copy[slot]=part;
                    return copy;
                }
                Check(TestBoard(ChangeBoard(7,new("game:stick",2)))==null &&
                    TestBoard(ChangeBoard(7,new("game:firewood",2)))==null &&
                    TestBoard(ChangeBoard(7,new("kinandcraft:hiringboard-east",1)))==null &&
                    TestBoard(ChangeBoard(5,new("game:log-placed-pine-ud",1)))==null &&
                    TestBoard(ChangeBoard(2,new("game:stick",1)))==null &&
                    TestBoard(ChangeBoard(6,new("game:firewood",4,Room:3)))==null &&
                    TestBoard(ChangeBoard(7,new("game:plank-oak",6)))==null &&
                    TestBoard(ChangeBoard(7,new("game:saw-copper",1)))==null &&
                    TestBoard(ChangeBoard(7,new("game:door-solid-oak",1)))==null &&
                    TestBoard(pantry[..7])==null && BoardSupplies(plan.Pieces,pantry,true,32)==null,
                    "reject duplicate slots, no wood, finished supplies or earlier construction");
                var box848=new Cell(0,7,0);
                var location848=new Cell(-2,7,-1);
                var foothold848=new Cell(-2,7,0);
                Check(BoardSite(box848,c=>c==location848,c=>c==foothold848,
                    (a,b,c)=>a==location848 && b==new Cell(-2,8,-1) && c==foothold848)==location848,
                    "preserve a way to the hiring board");
                Check(BoardSite(box848,c=>false,c=>true,(a,b,c)=>true)==null &&
                    BoardSite(box848,c=>c==location848,c=>false,(a,b,c)=>true)==null &&
                    BoardSite(box848,c=>c==location848,c=>true,(a,b,c)=>false)==null &&
                    BoardSite(box848,c=>c==box848,c=>true,(a,b,c)=>true)==null &&
                    BoardSite(box848,c=>c==new Cell(4,7,0),c=>true,(a,b,c)=>true)==null,
                    "never place at a basket, out of range, without a stand or across an approach");
                int Help(float hunger=225,int target=4,bool already=false,bool ongoing=false,string previous="",
                    string dispute="",Stock[] basket=null,Piece[] missing=null) =>
                    FirstHelp(hunger,target,already,ongoing,previous,dispute,missing??doorway,basket??pantry);
                Check(Help()==4 && Help(300,1)==1 && Help(0,999)==4,"bounded founder delivery");
                foreach(var h in new[]{-1f,300.1f,1500f,float.NaN,float.PositiveInfinity,float.NegativeInfinity})
                    Check(Help(h)==0,"no current hunger observation");
                Check(Help(target:0)==0 && Help(target:-1)==0 && Help(already:true)==0,"disabled or fed");
                Check(Help(ongoing:true)==0 && Help(previous:"begun")==0 && Help(previous:null)==0 &&
                    Help(dispute:"uncertain")==0 && Help(dispute:null)==0,"no duplicate activity");
                Check(Help(missing:plan.Pieces)==0 && Help(missing:Array.Empty<Piece>())==0,"door only");
                var blocked=pantry.ToArray();
                blocked[7]=new("game:stone-flint",1);
                Check(Help(basket:blocked)==0 && Help(basket:pantry.Take(7).ToArray())==0,"basket full or resized");
                blocked[6]=default;
                blocked[7]=new(Codes.Full(FirstCot),1);
                Check(Help(basket:blocked)==0,"spare cot has priority");
                var centre825=new Site(100,122,200,0);
                var missingPlot=Estate.New(centre825,p=>p==Estate.Plot(99,250));
                Check(FoodBasket("c","c 99 98 250 0",Estate.New(centre825))==new Site(99,98,250,0),
                    "a valid owned plot can now extend past the former fixed radius");
                Check(FoodBasket("c","c 99 121 201 0",Estate.New(centre825))==new Site(99,121,201,0),"bound first basket");
                foreach(var mark in new[]{null,"","b 99 121 201 0","c 99 121 201 1","c 99 121 201 0 extra",
                    "c 99 121 0201 0","c -2147483648 121 201 0","c 99 -2147483648 201 0",
                    "c 99 121 -2147483648 0","c 99 98 250 0","c 99 147 200 0"})
                    Check(FoodBasket("c",mark,missingPlot)==null,"reject foreign or damaged basket");
                const string goodCap="mushroom-lobster-normal";
                bool Simple(string code=goodCap,float sat=80,float hp=0,float drunk=0,float odd=0) =>
                    SimpleFood(code,new Vintagestory.API.Common.FoodNutritionProperties{
                        Satiety=sat,Health=hp,Intoxication=drunk,Psychedelic=odd
                    });
                Check(Simple() && Simple("mushroom-almondmushroom-normal"),"ordinary mushroom");
                foreach(string item in new[]{null,"","mushroom--normal","mushroom-lobster-harvested",
                    "grain-spelt","fruit-blueberry","stone-granite","ore-nativecopper","game:"+goodCap})
                    Check(!Simple(item),"no crop or mixed or harvested goods");
                Check(!SimpleFood(goodCap,null) && !Simple(sat:0) && !Simple(sat:float.NaN) &&
                    !Simple(hp:-1) && !Simple(hp:float.NaN) && !Simple(drunk:.1f) && !Simple(odd:.1f),
                    "no harmful, intoxicating or psychedelic foods");

                const string prior825="ba98347a20ef47b7a318ffa2c74ef85b";
                var trip825=PantryTicket(prior825,false);
                var again825=PantryTicket(prior825,true);
                Check(PantryOrder(trip825) && PantryOrder(again825) && trip825!=again825 &&
                    !IsCopper(trip825) && !PantryOrder(CopperTicket(prior825)),"separate food and sample jobs");
                foreach(string bad in new[]{null,"",prior825,trip825[1..],trip825+" ",trip825.Replace("f0825a","f0825d"),
                    "f0825a"+prior825[6..]})
                    Check(!PantryOrder(bad),"ordinary and damaged tickets are not pantry orders");
                bool Again825(string first,string state=" empty",string result="deposit completed",string receipt="") =>
                    EmptyReturn(first,first,first+state,"done",result,receipt);
                Check(Again825(trip825) && !Again825(again825) && !Again825(prior825),"one retry only after empty trip");
                Check(!Again825(trip825," carrying") && !Again825(trip825," gathering") && !Again825(trip825," ready") &&
                    !Again825(trip825,result:"order returned") && !Again825(trip825,receipt:trip825) &&
                    !EmptyReturn(trip825,again825,trip825+" empty","done","deposit completed",""),"ambiguous trip cannot retry");
                bool Fed835(string ticket,string stage=" carrying",string job="done",string result="deposit completed",
                    bool home=true,bool clear=true) =>
                    PantryServed(ticket,ticket,ticket+stage,job,result,ticket,home,clear);
                Check(Fed835(trip825) && Fed835(again825),"reconciled initial and later deposits");
                Check(!Fed835(prior825) && !Fed835(trip825.ToUpperInvariant()) && !Fed835("") &&
                    !Fed835(trip825,home:false) && !Fed835(trip825,clear:false),"same pantry and empty pack");
                Check(!Fed835(trip825," empty") && !Fed835(trip825," gathering") && !Fed835(trip825," ready") &&
                    !Fed835(trip825,job:"cook") && !Fed835(trip825,result:"gather completed"),"delivery not settled");
                foreach(var wrong in new[]{"",null,again825,prior825})
                    Check(!PantryServed(trip825,wrong,trip825+" carrying","done","deposit completed",trip825,true,true) &&
                        !PantryServed(wrong,trip825,trip825+" carrying","done","deposit completed",trip825,true,true) &&
                        !PantryServed(trip825,trip825,trip825+" carrying","done","deposit completed",wrong,true,true),
                        "basket, cook and deposit receipt must match");
                Check(Help(already:true)==0 && Help(ongoing:true)==0 && Help(dispute:trip825)==0 &&
                    Help(hunger:310)==0 && Help(basket:pantry[..7])==0,"existing protections stay in effect");
                var load825=new Stock[6];
                const string dish825="game:"+goodCap;
                Check(PantryContents(load825,dish825,0),"empty upon dispatch");
                foreach(int units in new[]{1,2,3,4})
                {
                    load825[5]=new(dish825,units);
                    var stored=pantry.ToArray();
                    stored[7]=load825[5];
                    Check(PantryContents(load825,dish825,units) && FreshDelivery(pantry,stored,dish825,units),"pack and store agree");
                    Check(!FreshDelivery(pantry,pantry,dish825,units) && !FreshDelivery(pantry,stored,dish825,units+1) &&
                        !FreshDelivery(stored,stored,dish825,units),"no false receipt");
                    stored[4]=default;
                    Check(!FreshDelivery(pantry,stored,dish825,units),"must leave the builder's stock intact");
                    load825[0]=new("game:stone-granite",1);
                    Check(!PantryContents(load825,dish825,units+1),"no mixed goods");
                    load825[0]=default;
                }
                load825[5]=new(dish825,5);
                Check(!PantryContents(load825,dish825,5) && !PantryContents(load825,dish825,4) &&
                    !PantryContents(Array.Empty<Stock>(),dish825,0),"real six slots and one through four");

                Check(SameBin(centre825,"100 122 200 0",false,true,false) &&
                    SameBin(centre825,"100 122 200 0",false,false,true),"return after builder departure");
                Check(!SameBin(centre825,"100 122 200 0",false,false,false) &&
                    !SameBin(centre825,"100 122 200 0",true,true,true) &&
                    !SameBin(centre825,"100 122 201 0",false,true,true),"never start unlinked or divert a return");
                int Returning825(string suffix,bool lost=false) =>
                    ReturningFood(trip825,trip825+suffix,lost,load825,dish825,2);
                load825[5]=default;
                Check(Returning825(" empty")==0 && Returning825(" empty",true)==0,"lost flag survives restore by persisted proof");
                Check(Returning825(" ready")==-1 && Returning825(" gathering")==-1 &&
                    Returning825(" carrying")==-1,"empty pockets alone prove nothing");
                load825[5]=new(dish825,2);
                Check(Returning825(" carrying")==2 && Returning825(" carrying",true)==-1 &&
                    Returning825(" empty")==-1 && Returning825(" empty",true)==-1,"physical load contradicts missing trip");


                var saved813=Enumerable.Repeat(default(Stock),8).ToArray();
                saved813[0]=new("game:log-placed-pine-ud",8);
                string ordinary819=Guid.NewGuid().ToString("N");
                string sample819=CopperTicket(ordinary819);
                Check(IsCopper(sample819) && !IsCopper(ordinary819) &&
                    IsCopper(sample819.ToUpperInvariant()) && !IsCopper(null) && !IsCopper("c0819"),"tagged order id");
                Check(CanStartSample("","","","","","") &&
                    CanStartSample(sample819,sample819,"done","deposit completed","",sample819),"new or confirmed");
                foreach (var state819 in new[]{
                    (sample819,"","done","deposit completed","",sample819),
                    (sample819,sample819,"blocked","deposit completed","",sample819),
                    (sample819,sample819,"done","deposit declined","",sample819),
                    (sample819,sample819,"done","deposit completed","pending",sample819),
                    (sample819,sample819,"done","deposit completed","",ordinary819),
                    ("",sample819,"done","deposit completed","",sample819),
                    (ordinary819,ordinary819,"done","deposit completed","",ordinary819)})
                    Check(!CanStartSample(state819.Item1,state819.Item2,state819.Item3,state819.Item4,
                        state819.Item5,state819.Item6),"no retry on an uncertain receipt");
                var pending819=new OrderNote("builder",sample819,"gather",new(){
                    ["patch"]=new(21,123,30,0),["store"]=new(54,127,28,0)},new()){
                        Carries=new[]{new Parcel("game:nugget-nativecopper",1,"copper nuggets")}};
                foreach (var reload819 in new[]{pending819,pending819 with {Stage="deposit"},
                    pending819 with {Stage="deposit",Done=true}})
                {
                    var reloaded819=OrderNote.Load(reload819.Save());
                    Check(reloaded819?.Ticket==sample819 && reloaded819.Gathers &&
                        NeedsSampleReview(reloaded819.Ticket,"",null),"no silent recovery on reload");
                }
                Check(!NeedsSampleReview(ordinary819,sample819,null) &&
                    NeedsSampleReview(ordinary819,ordinary819,null) &&
                    NeedsSampleReview(ordinary819,null,ordinary819),"only specific jobs intercepted");
                Stock Nuggets819(int n)=>new("game:nugget-nativecopper",n,Room:128-n);
                var bare819=new Stock[8];
                var merged819=new Stock[8];
                merged819[3]=Nuggets819(3);
                var extra819=merged819.ToArray();
                extra819[4]=Nuggets819(2);
                Check(SampleAdded(bare819,merged819,3) && SampleAdded(merged819,extra819,2),"new stacks");
                extra819[4]=default;
                extra819[3]=Nuggets819(4);
                Check(SampleAdded(merged819,extra819,1) && !SampleAdded(merged819,extra819,2) &&
                    !SampleAdded(extra819,merged819,1) && !SampleAdded(bare819,extra819,4) &&
                    !SampleAdded(bare819,bare819,0),"exact deposit count");
                foreach (var change819 in new[]{Nuggets819(5) with {Room=10},Nuggets819(5) with {Holds="water"},
                    Nuggets819(5) with {Left=1},new Stock("game:stick",5),Nuggets819(1),default})
                {
                    extra819[3]=change819;
                    Check(!SampleAdded(merged819,extra819,2),"no substitution during delivery");
                }
                extra819[3]=Nuggets819(2);
                extra819[5]=Nuggets819(2);
                Check(!SampleAdded(merged819,extra819,1),"cannot hide a missing nugget with a different stack");
                var pouch819=new Stock[6];
                pouch819[0]=Nuggets819(2);
                Check(ExactSamplePack(pouch819,2) && !ExactSamplePack(pouch819,1),"pack before deposit");
                pouch819[1]=new("game:stick",1);
                Check(!ExactSamplePack(pouch819,2),"no other loose objects");
                var buyer819=Guid.NewGuid().ToString("N");
                var grant819=Guid.NewGuid().ToString("N");
                var base819=new Site(49,127,25,0);
                var end819=pending819 with {Stage="deposit",Done=true};
                var claim819=new FirstHomesteadSampleEvidence(sample819,buyer819,grant819,"world","house",
                    base819,end819.Places["store"],end819.Places["patch"],9,"stored",3,new Stock[6],merged819,bare819);
                bool Closed819(FirstHomesteadSampleEvidence e,string world="world",bool gone=true,
                    Stock[] carried=null,Stock[] found=null,string job=null,string who=null,string hired=null) =>
                    e!=null && e.Complete(job??sample819,who??buyer819,hired??grant819,world,"house",base819,
                    end819.Places["store"],end819.Places["patch"],gone,carried??new Stock[6],found??merged819);
                var witness819=FirstHomesteadSampleEvidence.Load(claim819.Save());
                Check(Closed819(witness819),"actual stock change survives serialization");
                Check(!Closed819(FirstHomesteadSampleEvidence.Load("bad")) && !Closed819(FirstHomesteadSampleEvidence.Load("{}")),
                    "malformed evidence cannot verify a trip");
                foreach (var broken819 in new[]{claim819 with {Phase="depositing"},claim819 with {WorldId="a"},
                    claim819 with {House="elsewhere"},claim819 with {Amount=2},claim819 with {Before=null},
                    claim819 with {Before=merged819},claim819 with {Pack=pouch819},claim819 with {Lead=base819},
                    claim819 with {Bin=base819},claim819 with {BlockId=0}})
                    Check(!Closed819(broken819),"changed or pending observations cannot be acknowledged");
                Check(!Closed819(claim819,gone:false) && !Closed819(claim819,found:extra819) &&
                    !Closed819(claim819,carried:pouch819) && !Closed819(claim819,job:ordinary819) &&
                    !Closed819(claim819,who:ordinary819) && !Closed819(claim819,hired:ordinary819),"different trip");
                var exact819=end819 with {Carries=new[]{new Parcel("game:nugget-nativecopper",3,"copper nuggets")}};
                Check(witness819.Settled(exact819,Reconciled.Delivered,true),"matching delivered order");
                Check(!witness819.Settled(exact819,Reconciled.Open,true) &&
                    !witness819.Settled(exact819,Reconciled.Delivered,false) &&
                    !witness819.Settled(end819,Reconciled.Delivered,true) &&
                    !witness819.Settled(exact819 with {Done=false},Reconciled.Delivered,true),"unconfirmed");
                string status819=System.Text.Json.JsonSerializer.Serialize(new {
                    status="delivered",siteId="basket",order=new {orderId=sample819,actorId="worker",
                    subjectId="ticket/"+sample819,procedureId="gathering",authority="agreement",
                    source="server",destination="basket",final="deposit",condition="gather",quantity=1,version=2}});
                bool Confirmed819(string reply)
                {
                    using var parsed=System.Text.Json.JsonDocument.Parse(reply);
                    return FirstHomesteadSampleEvidence.Confirmed(parsed.RootElement,sample819,"worker","basket");
                }
                Check(Confirmed819(status819),"Society delivery reply");
                foreach(var invalid819 in new[]{"{}", "null",status819.Replace("delivered","returned"),
                    status819.Replace("delivered","pending"),status819.Replace("basket","shelf"),
                    status819.Replace("worker","stranger"),status819.Replace(sample819,ordinary819),
                    status819.Replace("gathering","mining"),status819.Replace("ticket/","other/"),
                    status819.Replace("server","client"),status819.Replace("agreement","unknown")})
                    Check(!Confirmed819(invalid819),"not this completed copper order");
                var untouched819=claim819 with {Amount=0,Phase="prepared",Before=null};
                bool Clear819(FirstHomesteadSampleEvidence witness,OrderNote note,bool still=true,Stock[] pack=null) =>
                    witness.Untouched(note,sample819,buyer819,grant819,"world","house",base819,
                        pending819.Places["store"],pack??new Stock[6],merged819,still);
                Check(Clear819(untouched819,pending819),"safe to cancel before pickup");
                Check(!Clear819(untouched819,end819) && !Clear819(untouched819,pending819,false) &&
                    !Clear819(untouched819,pending819,true,pouch819) &&
                    !Clear819(untouched819,pending819 with {Ticket=ordinary819}) &&
                    !Clear819(untouched819 with {Basket=bare819},pending819),"no changed or loaded cancellation");
                foreach (var phase819 in new[]{"rolling","taking","carried","depositing","stored",""})
                    Check(!Clear819(untouched819 with {Phase=phase819},pending819),"never cancel a potentially mutated pickup");
                var work819=new {orderId=sample819,subjectId="ticket/"+sample819,procedureId="gathering",
                    operation="gather",input="gather",output="deposit",source="server",quantity=1};
                var action819=System.Text.Json.JsonSerializer.Serialize(new{token="pending",purpose="operate",destination="patch",work=work819});
                bool Ours819(string data)
                {
                    using var parsed=System.Text.Json.JsonDocument.Parse(data);
                    return FirstHomesteadSampleEvidence.OwnStep(parsed.RootElement,"pending",sample819,"patch");
                }
                string walk819=System.Text.Json.JsonSerializer.Serialize(new {token="pending",purpose="seek",destination="patch"});
                Check(Ours819(action819) && Ours819(walk819),"only the identified patch trip");
                foreach (var wrong819 in new[]{"null","{}",action819.Replace(sample819,ordinary819),action819.Replace("ticket/","unrelated/"),
                    action819.Replace("operate","act"),action819.Replace("gather","mill"),action819.Replace("pending","second"),
                    action819.Replace("patch","other"),action819.Replace("server","external"),walk819.Replace("patch","bed"),
                    walk819.Replace("seek","act"),walk819.Replace("seek","explore")})
                    Check(!Ours819(wrong819),"no change to sleep, another task or an unrelated actor");
                bool Ready819(long tick,bool waiting,string purpose="seek")
                {
                    var view=System.Text.Json.JsonSerializer.Serialize(new{waiting, step=new{token="pending",
                        purpose,destination="patch",dueTick=101L}});
                    using var parsed=System.Text.Json.JsonDocument.Parse(view);
                    return FirstHomesteadSampleEvidence.Ready(parsed.RootElement,"pending",sample819,"patch",tick);
                }
                Check(Ready819(101,true) && Ready819(105,true),"authorized reply is already due");
                Check(!Ready819(100,true) && !Ready819(102,false) && !Ready819(102,true,"act"),
                    "a cancellation cannot advance the shared clock or interrupt a rest");
                var centre819=new Site(100,120,430,0);
                const string oreTag="cottage 100 120 433 0";
                Site Read819(string input)=>SampleStore("cottage",input,centre819,Estate.New(centre819));
                Check(Read819(oreTag)==new Site(100,120,433,0),"second store read back");
                foreach (var bad in new[]{null,"","placing "+oreTag,oreTag+" ","cottage 100 120 433 1",
                    "other 100 120 433 0","cottage 1100 120 433 0","cottage 100 120 430 0","cottage 100 120 0433 0","cottage -2147483548 120 433 0"})
                    Check(Read819(bad)==null,"reject wrong or unconfirmed store");
                var samples819=new Stock[8];
                Check(RoomForSamples(samples819,6,false),"empty ore basket");
                Check(!RoomForSamples(samples819,5,false) && !RoomForSamples(samples819,6,true) &&
                    !RoomForSamples(new Stock[7],6,false),"reserve the entire trip");
                samples819[0]=new("game:nugget-nativecopper",39);
                samples819[1]=new("game:stick",1);
                Check(RoomForSamples(samples819,6,false),"stick and partial charge");
                samples819[0]=new("game:nugget-nativecopper",40);
                Check(!RoomForSamples(samples819,6,false),"both charges met");
                samples819[0]=new("game:nugget-nativecopper",2);
                samples819[1]=new("game:nugget-nativecopper",38);
                Check(!RoomForSamples(samples819,6,false),"split charges met");
                samples819[1]=new("game:stone-granite",1);
                samples819[2]=new("game:stick",1);
                Check(!RoomForSamples(samples819,6,false),"do not overbook even a mixed trip");
                samples819[2]=default;
                foreach (var bad in new[]{new Stock("game:firewood",1),new Stock("game:stick",1,Holds:"game:water"),
                    new Stock("other:nugget-nativecopper",3),new Stock("game:stick",-1)})
                {
                    samples819[0]=bad;
                    Check(!RoomForSamples(samples819,6,false),"reserved or unrelated goods");
                }
                const string loose819="game:looseores-nativecopper-granite-free";
                Check(SampleVisible(loose819,SurfaceMetal,114,113,true) &&
                    SampleVisible(loose819,SurfaceMetal,115,115,true),"real exposed copper geometry");
                foreach (var bad in new[]{null,"game:ore-bountiful-nativecopper-granite","game:looseores-nativecopper-granite-snow",
                    "game:looseores-nativegold-granite-free","else:looseores-nativecopper-granite-free"})
                    Check(!SampleVisible(bad,SurfaceMetal,114,113,true),"reject other materials and covered ore");
                Check(!SampleVisible(loose819,"nugget-nativegold",114,113,true) &&
                    !SampleVisible(loose819,SurfaceMetal,114,115,true) &&
                    !SampleVisible(loose819,SurfaceMetal,114,90,true) &&
                    !SampleVisible(loose819,SurfaceMetal,114,113,false),"do not reveal veins, falsely promise copper or dig");
                var picked819=Read819(oreTag);
                var neighbour819=picked819 with {X=picked819.X-1};
                Check(SameSample(picked819,picked819,loose819,SurfaceMetal,119,true,true,true,false),
                    "same exposed target after the walk");
                Check(!SameSample(picked819,neighbour819,loose819,SurfaceMetal,119,true,true,true,false) &&
                    !SameSample(picked819,picked819,"game:air",null,119,true,true,true,false) &&
                    !SameSample(picked819,picked819,loose819,SurfaceMetal,119,true,true,true,true) &&
                    !SameSample(picked819,picked819,loose819,SurfaceMetal,119,true,true,false,false) &&
                    !SameSample(picked819,picked819,loose819,SurfaceMetal,119,true,false,true,false),
                    "no other loose object, onward search, reserved tile, hidden or denied target");
                Check(SampleBusy(picked819,false,new[]{centre819,picked819}) &&
                    SampleBusy(picked819,true,null) && !SampleBusy(picked819,false,new[]{centre819}),
                    "exclude concurrent gatherings even when their stores are omitted by Uses");
                var store819=new object();
                var pack819=new Stock[6];
                pack819[0]=new("game:nugget-nativecopper",3);
                var empty819=new Stock[8];
                string ticket819=Guid.NewGuid().ToString("N");
                var orders819=new SampleOrders();
                var worker819=new object();
                var carrier819=new object();
                bool Witness(int rolled=3,int debited=3,bool gone=true,string item="game:nugget-nativecopper",
                    Stock[] before=null,object bag=null)=>orders819.Pickup(ticket819,picked819,centre819,worker819,
                        bag??carrier819,store819,item,rolled,debited,gone,before??new Stock[6],pack819);
                Check(!Witness(1,1) && !Witness(3,2) && !Witness(4,4) && !Witness(0,0) &&
                    !Witness(gone:false) && !Witness(item:"game:nugget-nativegold") && !Witness(before:pack819) &&
                    !Witness(bag:store819),"require exact physical collection into a distinct empty pack");
                Check(Witness() && !Witness(),"one pickup receipt per live ticket");
                bool Move819(string job=null,Site at=null,Site bin=null,object live=null,Stock[] actual=null,bool busy=false,
                    object worker=null,object bag=null,SampleOrders orders=null)=>
                    (orders??orders819).BeginDeposit(job??ticket819,at??picked819,bin??centre819,worker??worker819,
                        bag??carrier819,live??store819,actual??empty819,busy,pack819);
                Check(!Move819(Guid.NewGuid().ToString("N")) && !Move819(at:neighbour819) && !Move819(bin:neighbour819) &&
                    !Move819(live:new object()) && !Move819(busy:true) &&
                    !Move819(actual:Enumerable.Repeat(pack819[0],8).ToArray()),
                    "reject another order, source, destination, occupied or replaced storage");
                Check(!Move819(worker:new object()) && !Move819(bag:new object()) && !Move819(orders:new SampleOrders()),
                    "different worker, replaced pack or missing witness after reopening");
                pack819[1]=new("game:stick",1);
                Check(!Move819(),"mixed pack requires reconciliation");
                pack819[1]=default;
                pack819[0]=new("game:nugget-nativecopper",2);
                Check(!Move819(),"a different valid quantity does not match the actual pickup");
                pack819[0]=new("game:nugget-nativecopper",3);
                Check(Move819() && !Move819() && !Witness(),"no repeat deposit or reissued spent ticket");
                Check(DoorWaiting(doorway,saved813),"visitor while the log awaits a saw");
                // #821. An explicit material contribution leaves the original store alone.
                Check(Resident.CanDiscussReeds("owner",false,null),"offer arriving before conversation");
                Check(Resident.CanDiscussReeds("owner",true,"owner"),"offer arriving after conversation");
                Check(!Resident.CanDiscussReeds("owner",true,"guest") &&
                    !Resident.CanDiscussReeds("owner",true,"Owner"),"another person has the floor");
                Check(!Resident.CanDiscussReeds("owner",true,null) &&
                    !Resident.CanDiscussReeds(null,true,null) &&
                    !Resident.CanDiscussReeds(" ",false,null),"unknown conversation or founder");
                var first821=new Site(100,120,430,0);
                const string basket821="cottage 100 120 430 0";
                bool Extra(int amount=24,string tag=basket821,string placard="",bool founder=true,
                    bool idle=true,int stores=1,Piece[] left=null)=>OreContribution("cottage",first821,tag,placard,
                        amount,founder,idle,stores,left??doorway,saved813);
                Check(Extra() && Extra(27),"24 reeds and matching order");
                Check(!Extra(23) && !Extra(0) && !Extra(-1),"short contribution");
                Check(!Extra(tag:"") && !Extra(tag:"other 100 120 430 0") &&
                    !Extra(tag:basket821+" 1") && !Extra(tag:"cottage 100 120 430 1"),"unmatched original chest");
                Check(!Extra(placard:"placing cottage 102 120 430 0") && !Extra(placard:"cottage 102 120 430 0"),
                    "no retries after debit or placement");
                Check(!Extra(founder:false) && !Extra(idle:false) && !Extra(stores:2) && !Extra(stores:0),
                    "helpers, busy workers and other storage");
                Check(!Extra(left:plan.Pieces) && !Extra(left:Array.Empty<Piece>()),"only for the last door");
                var here821=new Cell(1,1,1);
                Check(!OrePlace(here821,_=>true,_=>false,(_,_,_)=>true),"protected route");
                Check(!OrePlace(here821,c=>c!=here821,_=>true,(_,_,_)=>true),"occupied");
                Check(!OrePlace(here821,c=>c.X>=1,_=>true,(_,_,s)=>s.X<1),"route to wrong side");
                Check(OrePlace(here821,c=>c.X>=1,_=>true,(h,f,s)=>s.X==2 && h==f && h==here821),"one good side");

                Check(!DoorWaiting(plan.Pieces,saved813) && !DoorWaiting(Array.Empty<Piece>(),saved813),
                    "finish house and do not reopen jobs");
                Check(!DoorWaiting(doorway.Append(new Piece(new(2,0,1),"firepit")).ToArray(),saved813),
                    "finish the hearth first");
                saved813[1]=new("game:plank-pine",3);
                saved813[2]=new("game:plank-oak",3);
                Check(DoorWaiting(doorway,saved813),"unmatched planks");
                saved813[2]=new("game:plank-pine",3);
                Check(!DoorWaiting(doorway,saved813),"use six matching boards first");
                saved813[2]=new("game:saw-copper",1,4);
                Check(!DoorWaiting(doorway,saved813),"use the saw first");
                saved813[2]=new("game:door-solid-oak",1);
                Check(!DoorWaiting(doorway,saved813),"already a door");
                saved813[2]=default;
                saved813[0]=default;
                Check(!DoorWaiting(doorway,saved813),"need timber");
                string cook813=new('1',32),first813=new('2',32);
                var newcomer=new Guest(cook813,"Cook","cook",1);
                string ticket813="house "+first813+" 50 120 20 0";
                string Ask813(Guest g,string note="",bool hired=false)=>
                    WaitingForCot(new[]{g},2,24,note,"house",p=>p==first813 && hired);
                Check(Ask813(newcomer)==cook813 && Ask813(newcomer,ticket813,true)==cook813,"current visitor");
                Check(Ask813(newcomer,ticket813)==null && Ask813(newcomer,"placing",true)==null,"prior bed not confirmed");
                Check(Ask813(newcomer,ticket813.Replace(first813,cook813),true)==null,"no duplicate");
                Check(Ask813(newcomer,ticket813.Replace(first813,""),true)==null,"malformed previous ticket");
                Check(Ask813(newcomer,"placing "+ticket813,true)==null,"uncertain partial placement");
                Check(WaitingForCot(new[]{newcomer},double.NaN,24,"","house",_=>true)==null,"invalid clock");
                Check(Ask813(newcomer,"other "+first813+" 50 120 20 0",true)==null,"other cottage");
                Check(Ask813(newcomer with {Sent=true})==null && Ask813(newcomer with {Noticed=true})==null,
                    "declined or noticed");
                foreach(var duty852 in new[]{"potter","smith"})
                {
                    var who852=newcomer with {Noticed=true,Duty=duty852,Since=1};
                    var sign852=new Site(12,109,23,0);
                    const string marker852="house 12 109 23 0";
                    var advert852=new Posting(Guid.NewGuid().ToString("N"),duty852,"",Array.Empty<string>(),
                        Array.Empty<string>(),1,2,who852.Person);
                    string Invited852(Posting notice=null,Guest guest=null,string mark=marker852,
                        string training=null,string evidence=null,bool stalk=true,Posting[] posts=null) =>
                        BoardApplicant(new[]{guest??who852},posts??new[]{notice??advert852},"house",mark,sign852,
                            training??duty852,evidence??duty852,stalk);
                    var application852=Invited852();
                    Check(application852==who852.Person &&
                        WaitingForCot(new[]{who852},2,24,"","house",_=>false,application852)==who852.Person,
                        "the person who answered can wait for a first bed");
                    Check(Invited852(posts:Array.Empty<Posting>())==null &&
                        Invited852(posts:new[]{advert852,advert852})==null &&
                        Invited852(advert852 with {Count=2})==null &&
                        Invited852(advert852 with {Applicant=first813})==null &&
                        Invited852(advert852 with {Duty="cook"})==null &&
                        Invited852(advert852 with {Ready=1})==null &&
                        Invited852(advert852 with {Ready=double.NaN})==null &&
                        Invited852(advert852 with {Id=""})==null,"no ambiguous applicant");
                    Check(Invited852(guest:who852 with {Sent=true})==null &&
                        Invited852(guest:who852 with {Noticed=false})==null &&
                        Invited852(training:"cook")==null && Invited852(evidence:"")==null &&
                        Invited852(stalk:false)==null && Invited852(mark:"placing "+marker852)==null &&
                        Invited852(mark:"another 12 109 23 0")==null &&
                        Invited852(mark:"house 13 109 23 0")==null,"no stale board");
                    Check(WaitingForCot(new[]{who852},74,24,"","house",_=>true,application852)==null &&
                        WaitingForCot(new[]{who852},2,24,"","house",_=>true,first813)==null &&
                        WaitingForCot(new[]{who852},2,24,ticket813,"house",_=>false,application852)==null &&
                        WaitingForCot(new[]{who852,newcomer},2,24,"","house",_=>true,application852)==null,
                        "board guest must still pass all ordinary checks");
                }
                Check(Ask813(newcomer with {Since=3})==null && Ask813(newcomer with {Since=-71})==null,"not here or leaving");
                Check(WaitingForCot(new[]{newcomer,newcomer},2,24,"","house",_=>true)==null,"ambiguous");
                Check(CampBed(chest,home,_=>true,_=>true,(_,_,_)=>false)==null,"cannot cut routes");
                Check(CampBed(chest,home,_=>true,c=>c.X>0,(_,_,c)=>c.X<=0)==null,
                    "clear and reachable must describe the same side");
                Check(CampBed(chest,home,_=>true,c=>c.X>0,(_,_,c)=>c.X>0)!=null,
                    "one side is both clear and reachable");
                var logs813=new Dictionary<string,int> {["log-placed-pine-ud"]=8};
                var demand813=Load.Of(doorway,new Dictionary<string,string>(),logs813,_=>64,plan.Style);
                var find813=CottageWork(demand813,plan,logs813,_=>false,_=>false,needCot:true);
                Check(find813.Fetch is [{Key:Handwork.Grass,Value:24}],"search under cover for the 24 dry grass");
                Check(CotOfferBusy(20,30,true,true,false) && CotOfferBusy(20,30,true,false,true),"decision or standing offer");
                Check(!CotOfferBusy(30,30,true,false,true) && !CotOfferBusy(20,30,true,false,false) &&
                    !CotOfferBusy(20,30,false,false,true),"expired, rejected and stale offers");
                var preferred813=CampBed(chest,home,_=>true,_=>true);
                var alternate813=CampBed(chest,home,_=>true,_=>true,clear:piece=>
                    !piece.Takes().Intersect(preferred813.Takes()).Any());
                Check(alternate813!=null && !alternate813.Takes().Intersect(preferred813.Takes()).Any(),
                    "try a different pair if the nearest is occupied");
                Check(CampBed(chest,home,_=>true,_=>true,clear:_=>false)==null,"no unoccupied pair");
                var sparse=new int[21,21];
                var centre=new Site(120,100,140,3);
                Site Stand(params Site[] busy) => ThinStand(sparse,centre,centre,busy,_=>true);
                Check(Stand()==null,"empty survey");
                sparse[10,10]=100;
                Check(Stand()==centre,"one tuft can finish the order");
                sparse[11,10]=101;
                Check(Stand()==centre,"nearest pair on a slope");
                Check(Stand(centre)==null,"leave another gatherer space");
                Check(ThinStand(sparse,centre,centre,Array.Empty<Site>(),s=>s!=centre)==
                    centre with { X=121,Y=101 },"skip inaccessible first tuft");
                Check(ThinStand(sparse,centre,centre,Array.Empty<Site>(),_=>false)==null,"no safe route or permission");
                sparse[11,11]=100;
                sparse[10,11]=100;
                Check(Stand()==null,"regular stands still belong to the ordinary search");
                // #811. The rain surface may be the tree, not the grass below it.
                var grove=new int[21,21];
                grove[10,10]=100;
                var origin=centre with { Dimension=0 };
                int reads=0,visits=0;
                (int Ground,int Rain)? Heights(int x,int z)
                {
                    visits++;
                    if (x==120 && z==140) throw new Exception("already mapped");
                    if (x==118) return null; // no loaded terrain
                    if (x==119) return (99,100); // already visible
                    if (x==121) return (108,123); // too high
                    if (x==122) return (90,102);  // too low
                    if (x==123) return (107,117);
                    if (x==124) return (91,105);
                    return (99,116);
                }
                bool Tuft(int x,int y,int z)
                {
                    reads++;
                    if (x is >=118 and <=122 && x!=120) throw new Exception("excluded column");
                    return x!=125 && z==140; // cut or changed terrain
                }
                var floor=UnderTrees(grove,origin,Heights,Tuft);
                Check(visits==440 && reads<visits,"single bounded walk with loaded heights");
                Check(grove[0,10]==0 && floor[0,10]==100 && floor[10,10]==100,"keep source survey intact");
                Check(floor[13,10]==108 && floor[14,10]==92,"both edges of vertical reach");
                Check(floor[15,10]==0 && floor[8,10]==0 && floor[12,10]==0,"unloaded, stale and high");
                Check(UnderTrees(grove,centre,(_,_)=>throw new Exception("other dimension"),Tuft)==grove,
                    "no terrain heights in another dimension");
                var occupied=new[]{origin};
                Check(ThinStand(sparse,centre,centre,Array.Empty<Site>(),_=>true,true)==centre,
                    "new hidden cluster can be dense");
                Check(ThinStand(sparse,origin,origin,occupied,_=>true,true)==null,"leave busy ground alone");
                Check(ThinStand(sparse,origin,origin,Array.Empty<Site>(),_=>false,true)==null,
                    "permission and path still required");
                Check(ThinStand(floor,origin,origin,Array.Empty<Site>(),s=>s.X==123,true) is {Y:108,X:123},
                    "only approved site available");
                var starter=new Stock[8];
                starter[0]=new("game:drygrass",7);
                starter[1]=new("game:soil-low-none",2);
                starter[2]=new("game:axe-flint",1,60);
                starter[3]=new("game:stone-granite",1);
                Check(FirstLog(starter),"woodcutter can borrow the first axe");
                const string tree="0/4/5/6 7/8/9 game:log-grown-pine-ud 9 60";
                bool Again(string order="one",string job="done",string outcome="order returned",
                    string pending="",string note="one "+tree,string proposal=tree)
                    => Resident.ReturnedFirstTree("one",order,job,outcome,pending,note,proposal);
                Check(Again(),"same tree and axe after acknowledged return");
                Check(!Again(order:"other") && !Again(job:"blocked") && !Again(pending:"move"),"busy order");
                Check(!Again(outcome:"deposit completed") && !Again(outcome:"walk completed"),"no duplicate delivery");
                Check(!Again(note:"") && !Again(note:"earlier "+tree),"no legacy or second attempt");
                Check(!Again(proposal:tree.Replace("60","59")) && !Again(proposal:tree.Replace("9 60","8 60")) &&
                    !Again(proposal:tree.Replace("7/","3/")) && !Again(proposal:tree.Replace("pine","oak")) &&
                    !Again(proposal:tree.Replace("4/","3/")),"changed axe, wood, site, species or chest");
                Check(!FirstLog(starter[..4]),"use only the starter basket");
                starter[2]=new("game:axe-flint",1,Trade.Worn);
                Check(!FirstLog(starter),"hold a worn axe back");
                starter[2]=new("game:axe-flint",1,60);
                starter[4]=new("game:log-placed-oak-ud",1);
                Check(!FirstLog(starter),"use timber in stock before cutting");
                starter[4]=new("game:firewood",4);
                Check(!FirstLog(starter),"hearth fuel already gathered");
                starter[4]=new("game:stick",2);
                starter[5]=new("game:flint",1);
                Check(!FirstLog(starter),"leave enough space for a real tree");
                // #801. Every slot occupied after the real first tree and hay.
                Stock[] full={
                    new("game:drygrass",11,Room:53),new("game:soil-low-none",2,Room:62),
                    new("game:stick",2,Room:62),new("game:axe-flint",1,50,Room:0),
                    new("game:stone-granite",1,Room:63),new("game:log-placed-pine-ud",8,Room:8),
                    new("game:firewood",4,Room:28),new("game:hay-normal-ud",1,Room:63)
                };
                // #809. Full basket after the first two bales became roof pieces.
                var thatch=full.ToArray();
                thatch[0]=new("game:drygrass",10,Room:54);
                thatch[7]=new("game:slantedroofing-thatch-east-free",4,Room:60);
                var bin809=thatch.ToDictionary(s=>Codes.Short(s.Code),s=>s.Count);
                var ground809=plan.Pieces.Where(p=>p.Role!="wall").Concat(plan.Pieces.Where(p=>p.Role=="wall").Take(18));
                var left809=Load.Of(ground809,new Dictionary<string,string>{{"wall",Handwork.Cob}},bin809,_=>64,plan.Style);
                var next809=CottageWork(left809,plan,bin809,w=>w.Tool=="axe",s=>s==low || s==grass,needsHearth:true);
                var doneHearth=CottageWork(left809,plan,bin809,w=>w.Tool=="axe",s=>s==low || s==grass);
                Check(doneHearth.Fetch.Single(p=>p.Key==grass).Value==112+24*people,"completed firepit does not take more grass");
                var mixed=new Dictionary<string,int>(bin809) { [low]=8 };
                var cobNext=CottageWork(left809,plan,mixed,w=>w.Tool=="axe",s=>s==low || s==grass,needsHearth:true);
                Check(cobNext.Make is {Work.Makes:Handwork.Cob,Times:2},"loose grass must not delay the cob");
                var cost809=next809.Fetch.ToDictionary(p=>p.Key,p=>p.Value);
                Check(cost809[low]==6 && cost809["plank-pine"]==6,"six more soil and six matching boards");
                Check(cost809[grass]==113+24*people,$"thatch counted twice, remaining grass {cost809[grass]}");
                // FirstSupplies skips the optional hay job when the full basket
                // has no place for it. Earth must fit on the existing stack.
                Check((next809.Make==null || next809.Make.Work.Makes==hay && !BasketCraft(thatch,next809.Make,64)) &&
                    next809.Fetch[0].Key==low && BasketTrip(thatch,low,6,64)==6,"fetch soil before processing roof grass");
                var bin801=full.ToDictionary(s=>Codes.Short(s.Code),s=>s.Count);
                var missing801=plan.Pieces.Where(p=>p.Role!="wall").Concat(plan.Pieces.Where(p=>p.Role=="wall").Take(18));
                var left801=Load.Of(missing801,new Dictionary<string,string>{{"wall",Handwork.Cob}},bin801,_=>64,plan.Style);
                var next801=CottageWork(left801,plan,bin801,w=>w.Tool=="axe",s=>s==low || s==grass);
                Check(next801.Fetch.First().Key==low && next801.Fetch.First().Value==6,"fetch six soil for eighteen walls");
                Check(BasketTrip(full,low,6,64)==6 && BasketTrip(full,grass,99,64)==53,"stack only what fits");
                Check(BasketTrip(full,soil,6,64)==0 && BasketTrip(full,"stick",2,64)==0,"no mixed grades or incidental loose drops");
                // A first load can exceed one free slot. Use actual stack
                // size and count existing compatible, unreserved space once.
                var one=full.ToArray();
                one[0]=default;
                Check(BasketTrip(one,grass,128,64)==64,"one empty slot for two stacks");
                Check(BasketTrip(one,grass,128,16)==16,"respect changed stack limit");
                Check(BasketTrip(one,low,128,64)==126,"room plus one empty");
                Check(BasketTrip(one,soil,128,64)==64,"separate soil grades");
                Check(BasketTrip(one,grass,128,0)==0,"unknown stack size");
                one[1]=new("game:drygrass",1,Holds:"busy",Room:63);
                Check(BasketTrip(one,grass,128,64)==64,"reserved matching stack");
                one[1]=default;
                Check(BasketTrip(one,grass,128,64)==128,"two free slots");
                one[1]=new("game:drygrass",57);
                Check(BasketTrip(one,grass,128,64)==71,"unbounded reported room");
                Check(BasketTrip(one,"stick",2,64)==2,"loose find still requires free slot");
                var work801=Handwork.Of(Handwork.Cob,"oak",bin801,s=>s==low);
                Check(!BasketCraft(full,new(work801,2),64),"missing soil cannot free a slot");
                full[1]=new("game:soil-low-none",8,Room:56);
                Check(!BasketCraft(full,new(work801,1),64),"a partial batch leaves no room");
                Check(BasketCraft(full,new(work801,2),64),"the empty soil slot takes twenty cob");
                Check(!BasketCraft(full,new(work801,2),16),"one freed slot cannot hold two stacks");
                Check(BasketCraft(full,new(Handwork.Of(hay),1),64),"more hay fits on the existing block");
                full[7]=new("game:hay-normal-ud",64,Room:0);
                Check(!BasketCraft(full,new(Handwork.Of(hay),1),64),"full hay stack");
                full[1]=new("game:soil-low-none",64,Room:0);
                Check(BasketTrip(full,low,2,64)==0 && BasketTrip(full[..6],grass,1,64)==0,"no room, no trip");
                // The cottage after the gables went up. The next roof batch
                // needs a place to put its hay before it can make four tiles.
                var gable=new Stock[] {
                    new("game:cob-none",2,Room:62),new("game:drygrass",3,Room:61),
                    new("game:stick",2,Room:62),new("game:axe-flint",1,50,Room:0),
                    new("game:stone-granite",1,Room:63),new("game:log-placed-pine-ud",8,Room:8),
                    new("game:firewood",4,Room:28),default
                };
                var remaining=plan.Pieces.Where(p=>p.Role=="roof").Take(4)
                    .Concat(plan.Pieces.Where(p=>p.Role=="ridge"))
                    .Concat(plan.Pieces.Where(p=>p.Role is "bed" or "firepit" or "door")).ToArray();
                var used=new Dictionary<string,string>{{"wall",Handwork.Cob},{"roof","slantedroofing-thatch-east-free"}};
                (KeyValuePair<string,int>[] Fetch, Handwork.Step Make) RoofStock(Stock[] items)
                {
                    var bins=items.Where(s=>s.Code!=null).GroupBy(s=>Codes.Short(s.Code))
                        .ToDictionary(g=>g.Key,g=>g.Sum(s=>s.Count));
                    var required=Load.Of(remaining,used,bins,_=>64,plan.Style);
                    return CottageWork(required,plan,bins,w=>w.Tool=="axe",c=>c==grass,needsHearth:true,open:remaining);
                }
                var fetchRoof=RoofStock(gable).Fetch.Single(g=>g.Key==grass).Value;
                int limitRoof=BasketTrip(gable,grass,Math.Min(128,fetchRoof),64);
                var stuck=new List<int>();
                for(int returned=1;returned<=limitRoof;returned++)
                {
                    var afterTrip=gable.ToArray();
                    int together=returned+3;
                    afterTrip[1]=new("game:drygrass",Math.Min(together,64),Room:Math.Max(0,64-together));
                    if(together>64) afterTrip[7]=new("game:drygrass",together-64,Room:128-together);
                    var afterPlan=RoofStock(afterTrip);
                    if (afterPlan.Make is { } hayStep && !BasketCraft(afterTrip,hayStep,64)) stuck.Add(returned);
                }
                Console.WriteLine($"Gable: need {fetchRoof} grass, order {limitRoof}, blocked hay on {stuck.Count} returns [{stuck.FirstOrDefault()}..{stuck.LastOrDefault()}]");
                Check(stuck.Count==0 && limitRoof>0,"harvest must leave working room for hay");
                Check(fetchRoof==13,"three grass on hand toward two bales");
                var edge818=gable.ToArray();
                edge818[1]=new("game:drygrass",64,Room:0);
                var nextHay=new Handwork.Step(Handwork.Of(hay),2);
                Check(BasketCraft(edge818,nextHay,64),"61 returned leaves the working slot");
                edge818[7]=new("game:drygrass",1,Room:63);
                Check(!BasketCraft(edge818,nextHay,64),"62 returned occupies both stacks");
                edge818[7]=new("game:hay-normal-ud",1,Room:63);
                Check(BasketCraft(edge818,nextHay,64),"an open bale stack also accepts the hay");

                // Exercise every partial grass return for each complete recipe.
                // Run the normal load and recipe planners at every handoff.
                var phase818=remaining.ToList();
                var bin818=gable.Where(r=>r.Code!=null).ToDictionary(r=>Codes.Short(r.Code),r=>r.Count);
                int returned818=0,spent818=0,made818=0;
                const string tile818="slantedroofing-thatch-east-free",ridge818="slantedroofingridge-thatch-ns-free";
                void Credit818(string good,int n)
                {
                    bin818[good]=bin818.GetValueOrDefault(good)+n;
                    Check(bin818[good]>=0 && bin818[good]<=64,"invalid stock "+good);
                    if (bin818[good]==0) bin818.Remove(good);
                    Check(bin818.Count<=8,"ninth slot");
                }
                Stock[] Slots818() => bin818.Select(p=>new Stock(Codes.Full(p.Key),p.Value,Room:64-p.Value))
                    .Concat(Enumerable.Repeat(default(Stock),8-bin818.Count)).ToArray();
                for(int round=0;round<40;round++)
                {
                    var left818=Load.Of(phase818,used,bin818,_=>64,plan.Style);
                    if (left818.Goods.Count>0)
                    {
                        foreach(var (good,n) in left818.Goods)
                        {
                            Credit818(good,-n);
                            var role=good switch {tile818=>"roof",ridge818=>"ridge",FirstCot=>"bed",Handwork.Grass=>"firepit","firewood"=>null,_=>throw new Exception(good)};
                            if (role==null)
                            {
                                // All four pieces travel with the builder. They come back
                                // after the cold pit is placed. Only the grass stays.
                                Check(good=="firewood" && n==4 && left818.Goods.GetValueOrDefault(grass)==1,
                                    "the complete hearth load");
                                Credit818(good,n);
                                continue;
                            }
                            if (role=="firepit") spent818+=n;
                            for(int i=0;i<n;i++) phase818.Remove(phase818.First(p=>p.Role==role));
                        }
                        used=left818.Used;
                        continue;
                    }
                    if (phase818.All(p=>p.Role=="door")) break;
                    var work818=CottageWork(left818,plan,bin818,w=>w.Tool=="axe",c=>c==grass,
                        needsHearth:phase818.Any(p=>p.Role=="firepit"),open:phase818.ToArray());
                    if (work818.Make is { } job818)
                    {
                        Check(BasketCraft(Slots818(),job818,64),"cannot store "+job818.Work.Makes);
                        foreach(var (good,n) in job818.Work.From)
                        {
                            Credit818(good,-n*job818.Times);
                            if(good==grass) spent818+=n*job818.Times;
                        }
                        Credit818(job818.Work.Makes,job818.Work.Count*job818.Times);
                        made818++;
                        continue;
                    }
                    int need818=work818.Fetch.Single(g=>g.Key==grass).Value;
                    Check(need818 is 13 or 24 or 1,"one recipe per order");
                    Check(BasketTrip(Slots818(),grass,need818,64)==need818,"insufficient working space");
                    // Return one at a time. An early hearth delivery may use one
                    // loose grass as soon as the frame stands.
                    int delivered818=0;
                    for (int k=1;k<=need818;k++)
                    {
                        Credit818(grass,1);
                        delivered818++;
                        var partial818=Load.Of(phase818,used,bin818,_=>64,plan.Style);
                        if (partial818.Goods.Count!=0) break;
                        var resume818=CottageWork(partial818,plan,bin818,w=>w.Tool=="axe",c=>c==grass,
                            needsHearth:phase818.Any(p=>p.Role=="firepit"),open:phase818.ToArray());
                        if (k<need818)
                            Check(resume818.Make==null && resume818.Fetch.Single(g=>g.Key==grass).Value==need818-k,"stranded partial bale");
                        else Check(resume818.Make?.Work.Makes==hay,"complete batch should become hay");
                    }
                    returned818+=delivered818;
                }
                Check(phase818.Count==1 && phase818.Single().Role=="door" && made818>0,"through to solid door");
                Check(bin818.GetValueOrDefault(ridge818)==3 && !bin818.ContainsKey(grass) &&
                    !bin818.ContainsKey(hay) && bin818.GetValueOrDefault("firewood")==4,
                    "three spare ridges, all four firewood and no spare grass");
                Check(3+returned818==spent818 && spent818==16+48+24*people+1,"all grass and hearth accounted for");
                // Seven stacks remain after the hearth. A single extra tuft
                // means that three bales no longer release the eighth slot.
                var finalBed818=Slots818();
                Check(finalBed818.Count(s=>s.Code==null)==1,"one spare slot before the last bed");
                int last818=Array.FindIndex(finalBed818,s=>s.Code==null);
                var bales818=new Handwork.Step(Handwork.Of(hay),3);
                foreach(int stored in new[]{8,16,22,23,24,25,26,64})
                {
                    finalBed818[last818]=new("game:drygrass",stored,Room:64-stored);
                    Check(BasketCraft(finalBed818,bales818,64)==(stored==24),
                        "only the complete matching stack can free the eighth slot");
                }
                // #802. The viable center need not fall on a multiple of three.
                int[,] bank=new int[77,77];
                var edge=new Site(centre.X+27,centre.Y,centre.Z,centre.Dimension);
                void SoilAt(int offset,int pieces)
                {
                    Array.Clear(bank);
                    for (int i=-2;i<=2 && pieces>0;i++) for(int j=-2;j<=2 && pieces>0;j++)
                    {
                        bank[38+offset+i,38+j]=centre.Y;
                        pieces--;
                    }
                }
                Site Dig(Site[] busy=null,bool permitted=true) => BetweenSamples(bank,centre,centre,busy??Array.Empty<Site>(),
                    soilOrder.Least,at=>permitted && at==edge);
                SoilAt(27,25);
                Check(Dig()==edge,"a safe reachable center missed by soil sampling");
                Check(Dig(permitted:false)==null,"never dig protected, shunned, wet or inaccessible ground");
                Check(Dig(new[]{edge with {X=edge.X+2}})==null,"another gatherer at the site");
                SoilAt(27,11);
                Check(Dig()==null,"never reduce the dense soil minimum");
                SoilAt(8,25);
                Check(BetweenSamples(bank,centre,centre,Array.Empty<Site>(),soilOrder.Least,_=>true)==null,"stay outside town");
                SoilAt(27,25);
                Check(BetweenSamples(bank,centre,centre,Array.Empty<Site>(),soilOrder.Least,
                    p=>(p.X-centre.X+38)%3==0 && (p.Z-centre.Z+38)%3==0)==null,"leave sampled ground to normal search");
                Console.WriteLine($"PASS {checks} cottage checks, {people} bed(s)");
            }
        }
    }
}
