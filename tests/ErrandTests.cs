using VillageSample;

// #187. Who brings what, from where, and how much of it.
static class ErrandTests
{
    static readonly Site Kiln=new(0,3,0,0), Yard=new(2,3,0,0), Near=new(10,3,0,0), Far=new(40,3,0,0);
    static Stock Lies(string code,int count,int most=64,int left=int.MaxValue) => new("game:"+code,count,left,null,most-count);
    static Stock[] Chest(params Stock[] goods) => goods.Concat(new Stock[Math.Max(0,16-goods.Length)]).ToArray();

    internal static void Run(Action<bool,string> check)
    {
        check(Parcel.None("logs") == "There are no logs" && Parcel.None("dry grass") == "There is no dry grass" && Parcel.None("hay bed") == "There is no hay bed", "they tell in good English what is gone");
        void Same<T>(T found,T wanted,string message) => check(Equals(found,wanted),Equals(found,wanted) ? message : $"{message}. Expected {wanted}, found {found}");
        var potter=Trade.All["potter"];
        var clay=new[] {Lies("clay-blue",10),Lies("drygrass",20),Lies("firestarter",1,1,30)};
        string Way(Trade trade,Stock[] own,Shelf[] stores,Func<Site,string,int> promised=null,int pockets=6,string place="supply",Func<string,int> others=null) =>
            Errand.Plan(trade,new Dictionary<string,Site> {[place]=Yard},new Dictionary<string,Stock[]> {[place]=own},stores,promised ?? ((_,_)=>0),pockets,others) is { } e ?
                $"{e.List} from {e.Owner} at {e.From.X} to {e.To.X}" : null;
        Shelf Wood(Site at,params Stock[] goods) => new(at,at==Near ? "Ivo" : "Ada",Chest(goods));

        Same(Way(potter,Chest(clay),new[] {Wood(Near,Lies("stick",50),Lies("firewood",40))}),"32 sticks and 16 firewood from Ivo at 10 to 2","enough for four orders");
        Same(Way(potter,Chest(clay),new[] {Wood(Near,Lies("stick",9),Lies("firewood",5))}),"9 sticks and 5 firewood from Ivo at 10 to 2","or as much as there is");
        Same(Way(potter,Chest(clay),new[] {Wood(Near,Lies("stick",7))}),null,"too little for one order is left where it is");
        Same(Way(potter,Chest(clay.Append(Lies("stick",5)).ToArray()),new[] {Wood(Near,Lies("stick",3))}),"3 sticks from Ivo at 10 to 2","with what they have it is enough");
        Same(Way(potter,Chest(clay.Append(Lies("stick",4)).Append(Lies("stick",4)).ToArray()),new[] {Wood(Near,Lies("stick",3))}),null,"two small stacks are not one");
        Same(Way(potter,Chest(clay),new[] {Wood(Near,Lies("stick",5)),Wood(Far,Lies("stick",6))}),"5 sticks from Ivo at 10 to 2","two stores together have enough");
        Same(Way(potter,Chest(clay),new[] {Wood(Near,Lies("stick",50)),Wood(Far,Lies("stick",50),Lies("firewood",50))}),"32 sticks and 16 firewood from Ada at 40 to 2","one way is better than two");
        Same(Way(potter,Chest(clay),new[] {Wood(Far,Lies("stick",50)),Wood(Near,Lies("stick",50))}),"32 sticks from Ivo at 10 to 2","otherwise the nearest");
        Same(Way(potter,Chest(clay.Concat(new[] {Lies("stick",8),Lies("firewood",4)}).ToArray()),new[] {Wood(Near,Lies("stick",50))}),null,"nobody walks for what they have");
        Same(Way(potter,Chest(clay),Array.Empty<Shelf>()),null,"no stores");
        Same(Way(potter,Chest(clay),new[] {Wood(Near,Lies("log-placed-oak-ud",64))}),null,"logs are no sticks");

        // Two people and one stack.
        var stack=new[] {Wood(Near,Lies("stick",40))};
        Same(Way(potter,Chest(clay),stack,(at,code)=>at==Near && code=="game:stick" ? 32 : 0),"8 sticks from Ivo at 10 to 2","what somebody else comes for is theirs");
        Same(Way(potter,Chest(clay),stack,(_,_)=>33),null,"then too little is left");
        Same(Way(potter,Chest(clay),new[] {Wood(Near,Lies("stick",40)),Wood(Far,Lies("stick",40))},(at,_)=>at==Near ? 40 : 0),"32 sticks from Ada at 40 to 2","so they go to the next store");

        // A neighbour lacks firewood for one order, too.
        int Next(string code) => code=="firewood" ? 4 : 0;
        Same(Way(potter,Chest(clay),new[] {Wood(Near,Lies("stick",40),Lies("firewood",16))},others:Next),"32 sticks and 12 firewood from Ivo at 10 to 2","they leave some for the neighbour");
        Same(Way(potter,Chest(clay),new[] {Wood(Near,Lies("firewood",40))},others:Next),"16 firewood from Ivo at 10 to 2","with plenty there is no need to");
        Same(Way(potter,Chest(clay),new[] {Wood(Near,Lies("firewood",6))},others:Next),"4 firewood from Ivo at 10 to 2","one order comes first");
        Same(Way(potter,Chest(clay),new[] {Wood(Near,Lies("firewood",4))},others:Next),"4 firewood from Ivo at 10 to 2","nobody waits for the other one");

        // Room.
        var full=clay.Concat(Enumerable.Repeat(Lies("stone",64),12)).ToArray();
        Same(Way(potter,full.Append(Lies("stick",6)).ToArray(),new[] {Wood(Near,Lies("stick",64),Lies("firewood",64))}),"32 sticks from Ivo at 10 to 2","a full chest still takes more of the same");
        Same(Way(potter,full.Append(Lies("stone",64)).ToArray(),new[] {Wood(Near,Lies("stick",64))}),null,"and nothing else");
        Same(Way(potter,Chest(clay),new[] {Wood(Near,Lies("stick",16,16),Lies("stick",16,16),Lies("firewood",40))},pockets:2),"32 sticks from Ivo at 10 to 2","they carry what fits in their pockets");
        Same(Way(potter,Chest(clay),new[] {Wood(Near,Lies("stick",50))},pockets:0),null,"and nothing with full ones");

        // Tools and bowls.
        var smith=Trade.All["smith"];
        var worn=Chest(Lies("hammer-copper",1,1,20),Lies("stick",9));
        Same(Way(smith,worn,new[] {Wood(Near,Lies("hammer-copper",1,1,500),Lies("hammer-copper",1,1,500))},place:"bench"),"1 copper hammer from Ivo at 10 to 2","one new hammer for a worn one");
        Same(Way(smith,worn,new[] {Wood(Near,Lies("hammer-copper",1,1,30))},place:"bench"),null,"another worn one is no help");
        var cook=Trade.All["cook"];
        var pantry=Chest(Lies("claypot-blue-fired",4),Lies("grain-spelt",30),Lies("firewood",30),Lies("firestarter",1,1,9));
        Same(Way(cook,pantry,new[] {Wood(Near,Lies("bowl-blue-fired",3))}),"3 empty fired bowls from Ivo at 10 to 2","bowls of the potter");
        var baker=Trade.All["baker"];
        check(!Errand.Missing(baker,new Dictionary<string,Stock[]> {["supply"]=Chest()}).Any(m=>m.What.Code=="woodbucket"),"nobody carries water around");
        Same(Errand.Missing(potter,new Dictionary<string,Stock[]>()).Length,0,"a chest that nobody knows needs nothing");
        Same(Way(Trade.All["builder"],Chest(),new[] {Wood(Near,Lies("log-placed-oak-ud",64))}),null,"a builder looks after their own materials");

        // More of it.
        var arborist=Trade.All["arborist"];
        IReadOnlyDictionary<string,Stock[]> Own(params Stock[] goods) => new Dictionary<string,Stock[]> {["supply"]=Chest(goods)};
        string Asked(Trade maker,Trade user,IReadOnlyDictionary<string,Stock[]> own,params Shelf[] stores) => string.Join(" ",Errand.Wanted(maker,user,own,stores));
        // #640. An axe of flint lies in a store, because the tool chest was full when somebody made it.
        string Axe(Stock[] own,params Stock[] goods) => Way(arborist,Chest(own),new[] {Wood(Near,goods)},place:"tools");
        Same(Axe(Array.Empty<Stock>(),Lies(Handwork.FlintAxe,1,0,60)),"1 flint axe from Ivo at 10 to 2","an axe of flint is an axe");
        Same(Axe(Array.Empty<Stock>(),Lies("axe-felling-copper",1,0,200)),"1 copper felling axe from Ivo at 10 to 2","and so is one of copper");
        Same(Axe(new[] {Lies(Handwork.FlintAxe,1,0,60)},Lies("axe-felling-copper",1,0,200)),null,"nobody needs two");
        Same(Axe(Array.Empty<Stock>(),Lies(Handwork.FlintAxe,1,0,1)),null,"one that is worn out stays there");
        // #622. Any flour will do, one kind at a time.
        Same(Way(baker,Chest(Lies("firewood",4),Lies("firestarter",1,1,30)),new[] {Wood(Near,Lies("flour-rye",3),Lies("flour-spelt",9))}),"4 flour from Ivo at 10 to 2","a baker fetches the flour that there is most of");
        Same(Way(baker,Chest(Lies("firewood",4),Lies("firestarter",1,1,30)),new[] {Wood(Near,Lies("flour-rye",3))}),"3 rye flour from Ivo at 10 to 2","also when it is another kind");
        Same(Asked(arborist,potter,Own(clay),Wood(Near,Lies("stick",2))),"stick firewood","the wood cutter is asked for sticks and firewood");
        Same(Asked(arborist,potter,Own(clay),stack),"firewood","but not for what lies in a store");
        Same(Asked(cook,potter,Own(clay)),"","nor is anybody who does not make them");
        Same(Asked(potter,cook,Own()),"bowl-blue-fired","the potter is asked for bowls");

        check(Errand.Feeds(arborist,baker) && Errand.Feeds(potter,cook) && Errand.Feeds(smith,smith) && !Errand.Feeds(baker,cook) && !Errand.Feeds(arborist,Trade.All["builder"]),
            "only some trades make things for others");

        // It only counts where it is needed. Firewood beside the anvil does not light the forge.
        var bench=new Dictionary<string,Stock[]> {["yard"]=Chest(Lies("nugget-nativecopper",20)),["bench"]=Chest(Lies("hammer-copper",1,1,500),Lies("stick",5))};
        var fuel=Errand.Missing(smith,bench).Where(m=>m.What.Code=="firewood").ToArray();
        check(fuel.Length==1 && Errand.Wanted(arborist,smith,bench,Array.Empty<Shelf>(),place=>place==fuel[0].Place).Contains("firewood") &&
            !Errand.Wanted(arborist,smith,bench,Array.Empty<Shelf>(),place=>place!=fuel[0].Place).Contains("firewood"),"a chest that is used for something else does not help");
        Stock Bucket(int litres) => new("game:woodbucket",1,litres,"waterportion",0);
        var dry=Lies("flour-spelt",9);
        check(!Errand.Alone(baker,Own(dry)) && !Errand.Alone(baker,Own(dry,Bucket(1))) && Errand.Alone(baker,Own(dry,Bucket(500))) && !Errand.Alone(baker,new Dictionary<string,Stock[]>()) &&
            Errand.Alone(potter,Own()),"nobody in the village brings water");

        // #202. Who moves into a room brings the bucket as well. Nobody takes one from a neighbour.
        Parcel[] Water(string whose,int litres)
        {
            var own=new Dictionary<string,Stock[]> {["supply"]=Chest(dry,Lies("firewood",32),Lies("stick",9),Lies("firestarter",1,1,500))};
            var places=new Dictionary<string,Site> {["supply"]=Yard,["store"]=Yard};
            return Errand.Plan(baker,places,own,new[] {new Shelf(Near,whose,new[] {Lies("woodbucket",1),Bucket(litres)})},(_,_)=>0,6)?.Goods;
        }
        check(Water(Shelf.Moved,500) is [{Code:"game:woodbucket",Count:1,Holds:"waterportion"}] && Water("Ivo",500)==null && Water(Shelf.Moved,50)==null,"their own bucket with enough water comes along");

        // Firewood has to go back into the chest where the logs were.
        Same(Errand.Splits(new[] {20},8,1,0,4,32),8,"eight logs fill one empty slot");
        Same(Errand.Splits(new[] {20},8,0,12,4,32),3,"or what fits on the firewood that is there");
        Same(Errand.Splits(new[] {20},8,0,3,4,32),0,"none when the store is full");
        Same(Errand.Splits(new[] {20,5},8,0,0,4,32),8,"five logs less make room, and they take three more");
        Same(Errand.Splits(new[] {20,5},4,0,0,4,32),0,"four of five make none");
        Same(Errand.Splits(new[] {2},2,0,0,4,32),2,"the last logs make room for themselves");

        // What they remember of it.
        var note=new OrderNote("potter",Guid.NewGuid().ToString("N"),"fetch",new() {["from"]=Near,["store"]=Yard},new())
            {Slots=Array.Empty<int>(),Carries=new[] {new Parcel("game:stick",32,"sticks")},Whose="Ivo"};
        var read=OrderNote.Load(note.Save());
        check(read?.Save()==note.Save() && read.Carries.Single()==note.Carries[0] && read.Whose=="Ivo","an errand survives a closed game");
        check(OrderNote.Load((note with {Places=new() {["store"]=Yard}}).Save())==null && OrderNote.Load((note with {Carries=Array.Empty<Parcel>()}).Save())==null,"a broken one does not");
        check(read.Home(2,"game:stick")==("from",-1) && read.Home(2,"game:clay-blue")==null,"the sticks go back to where they came from");
        Same(read.NextToPutAway(new[] {null,"game:stick",null,null,null,null}),1,"they put away what they carry");
        var split=new OrderNote("arborist",note.Ticket,"split",new() {["logs"]=Near,["tools"]=Yard,["store"]=Near},new())
            {Slots=Array.Empty<int>(),Carries=new[] {new Parcel("game:log-placed-oak-ud",8,"logs")}};
        check(OrderNote.Load(split.Save()) is { } again && again.Job.Procedure=="splitting" && again.Home(0,"game:log-placed-oak-ud")==("logs",-1) &&
            read.Job.Procedure=="fetching" && OrderNote.Load((split with {Places=note.Places}).Save()).Job.Procedure=="fetching","both kinds of side jobs are told apart");
        // #302.
        var cut=OrderNote.Load(new OrderNote("glass",note.Ticket,"gather",new() {["patch"]=Near,["store"]=Yard},new()) {Slots=Array.Empty<int>(),Carries=new[] {new Parcel("game:drygrass",12,"dry grass")}}.Save());
        var make=OrderNote.Load(new OrderNote("cook",note.Ticket,"make",new() {["goods"]=Yard,["tools"]=Near,["store"]=Yard},new())
            {Slots=Array.Empty<int>(),Carries=new[] {new Parcel("game:log-placed-oak-ud",4,"logs")},Makes="plank-oak"}.Save());
        check(cut?.Job.Procedure=="gathering" && cut.Home(0,"game:drygrass")==("store",-1) && cut.Makes==null && !cut.Furnishes,"grass that they cut goes into the chest");
        var dug=new OrderNote("cook",note.Ticket,"deposit",new() {["patch"]=Near,["tools"]=Near,["store"]=Yard},new()) {Slots=Array.Empty<int>(),Carries=Array.Empty<Parcel>()};
        check(OrderNote.Load(dug.Save()) is { Mines: true,Stage: "deposit" },"whoever comes home from a mine with nothing is on their way after a restart too");
        check(make?.Job.Procedure=="making" && make.Makes=="plank-oak" && make.Home(0,"game:log-placed-oak-ud")==("goods",-1) && !make.Gathers,"the logs for boards go back where they were");
        Same(Handwork.Of("plank-oak").From.Single(),("log-placed-oak-ud",1),"boards come from logs of the same tree");
        Same(Handwork.With("firewood",new[] {"log-placed-pine-ud"}).From.Single(),("log-placed-pine-ud",1),"firewood comes from the logs that they carry");
        // #318. What the land has, by the names of the game.
        string From(string block,string goods) => Find.Of(block,goods)?.Doing;
        Same(From("tallgrass-tall-free","drygrass"),"Cutting dry grass","tall grass");
        Same(From("tallgrass-eaten-free","drygrass"),null,"no grass where something has eaten it");
        Same(From("loosestones-granite-free","stone-granite"),"Picking up stones","loose stones");
        Same(From("looseflints-chert-free","flint"),"Picking up flint","flint");
        Same(From("loosestick-free","stick"),"Gathering sticks","sticks");
        Same(From("looseores-nativecopper-granite-free","nugget-nativecopper"),"Picking up ore","copper nuggets");
        Same(From("looseores-quartz-granite-free","ore-quartz"),"Picking up ore","quartz");
        Same(From("rawclay-blue-none","clay-blue"),"Digging clay","clay");
        Same(From("rock-granite","stone-granite"),null,"nobody breaks rock without a pickaxe");
        Same(From("loosestones-granite-free","gem-diamond"),null,"stones are no gems");
        foreach (string goods in new[] {"drygrass","stone-granite","flint","stick","nugget-nativecopper","ore-quartz","clay-fire"})
            check(Find.For(goods) is { } find && Find.Of(find.Blocks+"x",goods)==find,$"an order for {goods} still knows what it is about after a restart");
        check(Trade.All.Values.SelectMany(t=>t.Goods).Where(g=>g.Code is "nugget-nativecopper" or "clay-blue" or "ore-quartz" or "stick").All(g=>Find.For(g.Code)!=null),"what the trades need from the land has its name there");
        Same(Find.Name("nugget-nativecopper","Nugget (Native copper)"),"copper nuggets","how they call copper");
        Same(Find.Name("stone-granite","Granite stone"),"granite stones","how they call stones");
        Same(Find.Name("clay-blue","Blue clay"),"blue clay","how they call clay");
        check(Find.For("flint") is { } flint && flint.Worth(8,3) && Find.Of("looseboulders-granite","stone-granite") is { Gives: >3 } && !flint.Worth(7,50) && !flint.Worth(32,2),"nobody walks for a piece or two of what they only lay by");
        // #473. The chest of a house that lacks eight blocks for its roof.
        (string,int)[] crammed={("packeddirt",31),("bed-hay-head-north",1),("bed-hay-head-north",1),("soil-medium-none",64),("soil-medium-none",16),("door-solid-maple",1),("cobblestone-coral",2),("slantedroofingridge-thatch-ns-free",3)};
        var extra=Material.Surplus(crammed,new[] {("ridge",8,(string)null),(Footholds.Role,32,null)},c=>false);
        check(extra.Length==5 && extra.All(g=>g.Item1.StartsWith("bed-") || g.Item1.StartsWith("soil-") || g.Item1.StartsWith("door-")),"earth, beds and the door go out of a full chest when they stand already");
        check(Material.Surplus(crammed,new[] {("earth",70,(string)null),("bed",1,null)},c=>false).Count(g=>g.Code.StartsWith("bed-") || g.Code.StartsWith("soil-") || g.Code=="packeddirt")==2,"and stay as long as they are missing, as many as they need");
        check(Material.Surplus(new[] {("cobblestone-coral",64),("planks-maple-ud",10)},new[] {("wall",10,(string)null)},c=>c=="planks-maple-ud").Single().Code=="cobblestone-coral","what the builder takes next stays there");
        check(Material.Surplus(new[] {("packeddirt",64),("stonebricks-suevite",41),("daub-tan-normal",40),("debarkedlog-aged-ud",17)},new[] {("wall",38,"daub-tan-normal"),("wall.corner",17,"debarkedlog-aged-ud"),("wall.base",41,"stonebricks-suevite")},c=>false)
            .Single().Code=="packeddirt","each part of a wall keeps what was chosen for it, and only the earth goes");
        // #513. A roof of birch lacks its ridge. The chest of the house is full of grass, and the boards lie in another one.
        const string top="slantedroofingridge-birch-ns-free";
        check(Material.Surplus(crammed,new[] {("ridge",11,top)},c=>false).Any(g=>g.Code.Contains("ridge-thatch")),"no ridge of thatch waits for a roof of boards");
        check(Material.Surplus(crammed.Append((top,4)),new[] {("ridge",11,top)},c=>false).All(g=>g.Code!=top),"and one of boards does");
        (Dictionary<string,int> Raw,Dictionary<string,int> Fetch,Dictionary<string,int> Idle) Ridge(Dictionary<string,int> there,Dictionary<string,int> near)
        {
            var fetch=new Dictionary<string,int>(); var idle=new Dictionary<string,int>();
            return (Handwork.Plan(new[] {KeyValuePair.Create(top,11)},there,any:"birch",near:near,fetch:fetch,idle:idle).Raw,fetch,idle);
        }
        var rich=Ridge(new() {["drygrass"]=230,["hay-normal-ud"]=3,["plank-birch"]=6},new() {["plank-birch"]=240});
        check(rich.Raw.Count==0 && rich.Fetch.Single() is { Key: "plank-birch",Value: 60 },"boards from another chest are brought, and nobody cuts new ones");
        check(rich.Idle["drygrass"]==230 && rich.Idle["hay-normal-ud"]==3 && rich.Idle["plank-birch"]==0,"grass is of no use for such a roof, and the boards are");
        check(Ridge(new() {["log-placed-maple-ud"]=50},new()).Raw is var bare && bare.Single() is { Key: "log-placed-birch-ud",Value: 6 },"and no maple makes a ridge of birch");
        // The wood that lies there does for firewood, whatever they build with.
        var fire=new Dictionary<string,int>();
        check(Handwork.Plan(new[] {KeyValuePair.Create("firewood",4)},new Dictionary<string,int> {["log-placed-maple-ud"]=1},any:"birch") is { Raw.Count: 0,Now: { Work: { } splits } } && splits.From.Single().Code=="log-placed-maple-ud","any log does for firewood");
        check(Handwork.Plan(new[] {KeyValuePair.Create("firewood",4)},new Dictionary<string,int>(),any:"birch",near:new Dictionary<string,int> {["log-placed-maple-ud"]=18},fetch:fire).Raw.Count==0 && fire.Single() is { Key: "log-placed-maple-ud",Value: 1 },"and they bring the one that there is");
        check(Handwork.Plan(new[] {KeyValuePair.Create("planks-birch-ud",4)},new Dictionary<string,int> {["log-placed-maple-ud"]=9},any:"maple").Raw.ContainsKey("log-placed-birch-ud"),"but not for planks of birch");
        var roof=new Dictionary<string,string> {["roof"]="slantedroofing-birch-east-free"};
        Same(Handwork.For("ridge",roof,null,"oak"),top,"the ridge is of the wood of the roof");
        Same(Handwork.For("ridge",new Dictionary<string,string> {["roof"]="slantedroofing-thatch-east-free"},null,"oak"),"slantedroofingridge-thatch-ns-free","and of thatch on a roof of thatch");
        check(Find.For("nugget-nativecopper").Worth(1,1),"a single nugget is worth the walk, because it shows where the copper is");
        check(Find.Shallow(Enumerable.Repeat(true,9),Enumerable.Repeat(false,9)) && !Find.Shallow(new[] {true,false,true},new[] {false}) && !Find.Shallow(new[] {true},new[] {false,true}),"nobody digs under a higher edge or beside water");
        Same(new Parcel("game:stone-granite",12,"granite stones").ToString(),"12 granite stones","one s is enough");
        Same(new Parcel("game:fruit-blueberry",4,"blueberry").ToString()+", "+new Parcel("",1,"blueberry"),"4 blueberries, 1 blueberry","berries");
        Same(new Parcel("game:seeds-turnip",8,"turnip seeds").ToString(),"8 turnip seeds","seeds");
        Same(new Parcel("",10,"glass").ToString()+", "+new Parcel("",1,"glass"),"10 glass, 1 glass","glass");

        // #437. Together they bring at least what is needed, and nobody goes for a handful.
        foreach (var (needed,hands,share) in new[] {(250,1,128),(250,2,125),(250,4,63),(250,6,48),(400,4,100),(1000,3,128),(20,3,48)}) Same(Handwork.Share(needed,hands),share,$"the share of one of {hands} people of {needed} dry grass");
        Same(Handwork.With("trough-genericwood-large-head-north",new[] {"plank-birch"}).From.Single(),("plank-birch",5),"a trough can be of any wood");
        Same(Handwork.With("hay-normal-ud",new[] {"drygrass"}).From.Single(),("drygrass",8),"hay needs no wood");
        check(Handwork.With(Handwork.Torch,new[] {"drygrass","stick"}) is { Tool: null, Count: 1 } torch && torch.From.SequenceEqual(new[] {("drygrass",2),("stick",1)}),"a torch is dry grass around a stick, and takes no tool"); // #408
        check(Handwork.Of("glass-plain")==null && Handwork.Of("plank-")==null && Handwork.Wood("hay-normal-ud")==null && Handwork.Wood("slantedroofing-thatch-east-free")==null && Handwork.Wood("door-solid-pine")=="pine","not everything can be made");
        var (raw,first,little)=Handwork.Plan(new Dictionary<string,int> {["planks-oak-ud"]=4,["door-solid-oak"]=1},new Dictionary<string,int> {["log-placed-oak-ud"]=1});
        check(raw.Single() is {Key:"log-placed-oak-ud",Value:1} && first==null && little is {Times:1,Work.Makes:"plank-oak"},"four walls and a door take two logs. One is there, and nobody walks for that as long as there is something else to do");
        check(!new OrderNote("potter",note.Ticket,"gather",new(),new()).Save().Contains("\"Carries\":["),"an ordinary order has none");
        Same(new Parcel("",1,"stick").ToString()+", "+new Parcel("",2,"stick")+", "+new Parcel("",3,"spelt grain"),"1 stick, 2 sticks, 3 spelt grain","words");

        // #695. Plural vs singular item nouns in empty/insufficient store error messages and Usual-wait shortage matching.
        foreach (string plural in new[] { "logs", "oak logs", "sticks", "bricks", "granite stones", "oak planks", "copper nuggets", "spelt seeds", "reeds", "oak boards", "building materials", "flax fibers", "blueberries" })
        {
            var parcel = new Parcel("game:item", 4, plural);
            check(parcel.NoneLeft("my store") == $"There are no {plural} left in my store" &&
                parcel.NotEnough("my store") == $"There are not enough {plural} left in my store" &&
                Parcel.IsShortage(parcel.NoneLeft("my store")) &&
                Parcel.IsShortage(parcel.NotEnough("my store")),
                "#695 plural grammar and IsShortage for " + plural);
        }
        foreach (string singular in new[] { "dry grass", "firewood", "blue clay", "spelt grain", "flint", "plain glass", "spelt bread", "" })
        {
            var parcel = new Parcel("game:item", 4, singular);
            check(parcel.NoneLeft("my store") == $"There is no {singular} left in my store" &&
                parcel.NotEnough("my store") == $"There is not enough {singular} left in my store" &&
                Parcel.IsShortage(parcel.NoneLeft("my store")) &&
                Parcel.IsShortage(parcel.NotEnough("my store")),
                "#695 singular grammar and IsShortage for " + (singular == "" ? "empty" : singular));
        }
        check(new Parcel("game:item", 1, null).ToString() == "1 " && !Parcel.IsShortage(null) && !Parcel.IsShortage("") &&
            !Parcel.IsShortage("There are no oak logs missing") && !Parcel.IsShortage("Something else"),
            "#695 null Name safety and IsShortage rejects non-shortages");

        // #704. Glass panes stay protected in Load.Kinds without prematurely settling Load.Used, while still falling back to wall blocks when glass runs out.
        Piece[] windowPieces = {
            new(new(0, 0, 0), "wall"), new(new(1, 0, 0), "wall"),
            new(new(0, 1, 0), "window"), new(new(1, 1, 0), "window"), new(new(2, 1, 0), "window"), new(new(3, 1, 0), "window")
        };
        var withGlass = Load.Of(windowPieces, new Dictionary<string, string>(),
            new Dictionary<string, int> { ["cobblestone-granite"] = 6, ["glass-plain"] = 4, ["drygrass"] = 64 }, _ => 64);
        check(withGlass.Kinds.GetValueOrDefault("window") == "glass-plain" &&
            !withGlass.Used.ContainsKey("window") && !withGlass.Used.ContainsKey("glass") &&
            withGlass.Goods.GetValueOrDefault("glass-plain") == 4,
            "#704 protects window glass in Kinds without settling Used");
        var trunkStacks = new[] { ("glass-plain", 4), ("cobblestone-granite", 6), ("soil-medium-none", 64), ("cobblestone-granite", 64) };
        var evicted = Material.Surplus(trunkStacks, new[] {
            ("wall", 2, (string)null),
            ("window", 4, withGlass.Kinds.GetValueOrDefault("window")),
            (Footholds.Role, 32, (string)null)
        }, c => c == "glass-plain");
        check(evicted.All(e => e.Code != "glass-plain"),
            "#704 Material.Surplus retains protected window glass panes inside full trunk");

        var withoutGlass = Load.Of(windowPieces, new Dictionary<string, string>(),
            new Dictionary<string, int> { ["cobblestone-granite"] = 10 }, _ => 64);
        check(!withoutGlass.Kinds.ContainsKey("window") && !withoutGlass.Used.ContainsKey("window") &&
            withoutGlass.Used.GetValueOrDefault("pane") == "cobblestone-granite" &&
            withoutGlass.Goods.GetValueOrDefault("cobblestone-granite") == 6,
            "#704 without glass, windows still fall back to wall blocks cleanly");

        var partialGlass = Load.Of(windowPieces, new Dictionary<string, string>(),
            new Dictionary<string, int> { ["cobblestone-granite"] = 10, ["glass-plain"] = 2 }, _ => 64);
        check(partialGlass.Kinds.GetValueOrDefault("window") == "glass-plain" &&
            !partialGlass.Used.ContainsKey("window") &&
            partialGlass.Goods.GetValueOrDefault("glass-plain") == 2 &&
            partialGlass.Goods.GetValueOrDefault("cobblestone-granite") == 4,
            "#704 partial glass takes available panes and closes remaining windows with wall blocks");

        // #683. Glass uncountable plural, null Name Count!=1 safety, and Shelf.Furnace -> "the old furnace".
        Same(new Parcel("game:glass-plain", 10, "glass").ToString(), "10 glass", "#683 does not append extra s to glass");
        Same(new Parcel("game:glass-quartz", 10, "clear quartz glass").ToString(), "10 clear quartz glass", "#683 keeps suffixed glass uncounted");
        Same(Parcel.Many("glass"), "glass", "#683 Parcel.Many itself keeps glass uncounted");
        check(new Parcel("game:glass-plain", 2, null).ToString() == "2 ", "#683/#695 null Name safe when Count != 1");
        Same(Shelf.ShopName(Shelf.Furnace, "Astrid"), "the old furnace", "#683 Shelf.Furnace formats as the old furnace");
        Same(Shelf.ShopName("Bera", "Astrid"), "Bera's store", "#683 named coworker chest unchanged");
        Same(Shelf.ShopName("Astrid", "Astrid"), "my store", "#683 own store unchanged");

        // #671. Smith and glassmaker do not fetch charcoal without copper/quartz or from each other's chests.
        var glassPlaces = new Dictionary<string, Site> { ["supply"] = new(10, 3, 10, 0), ["bloomery"] = new(12, 3, 10, 0), ["store"] = new(14, 3, 10, 0) };
        var glassOwn = new Dictionary<string, Stock[]> {
            ["supply"] = new[] {
                new Stock("game:firestarter", 1, 5),
                new Stock("game:pickaxe-copper", 1, 50),
                new Stock("game:burnedbrick-fire", 12, int.MaxValue, null, 52),
                default,
                default
            }
        };
        var smithPlace = new Site(20, 3, 10, 0);
        var commonStore = new Site(24, 3, 10, 0);
        var charcoalShelves = new[] {
            new Shelf(smithPlace, "Bera", new[] { new Stock("game:charcoal", 10) }),
            new Shelf(commonStore, Shelf.Common, new[] { new Stock("game:charcoal", 10) })
        };
        check(Errand.Plan(Trade.All["glass"], glassPlaces, glassOwn, charcoalShelves, (_, _) => 0, 6) == null,
            "#671 glassmaker skips fetching charcoal when quartz is missing everywhere");
        var filteredShelves = Errand.Without(charcoalShelves, new HashSet<Site> { smithPlace }, "game:charcoal").ToArray();
        glassOwn["supply"][3] = new Stock("game:ore-quartz", 4);
        var fetchedCharcoal = Errand.Plan(Trade.All["glass"], glassPlaces, glassOwn, filteredShelves, (_, _) => 0, 6);
        check(fetchedCharcoal != null && fetchedCharcoal.From == commonStore && fetchedCharcoal.Goods[0].Code == "game:charcoal",
            "#671 With quartz present, glassmaker skips smith chest and fetches charcoal from shared store");

        var smithPlaces = new Dictionary<string, Site> { ["yard"] = new(30, 3, 10, 0), ["anvil"] = new(32, 3, 10, 0), ["bench"] = new(34, 3, 10, 0), ["store"] = new(36, 3, 10, 0) };
        var smithOwn = new Dictionary<string, Stock[]> {
            ["yard"] = new[] { new Stock("game:firewood", 1), new Stock("game:firestarter", 1, 5), new Stock("game:tongs", 1, 5), new Stock("game:crucible-blue-fired", 1), default, default },
            ["bench"] = new[] { new Stock("game:hammer-copper", 1, 50), new Stock("game:stick", 1) },
            ["store"] = new[] { default(Stock) }
        };
        check(Errand.Plan(Trade.All["smith"], smithPlaces, smithOwn, charcoalShelves, (_, _) => 0, 6) == null,
            "#671 smith skips fetching charcoal when copper is missing everywhere");

        var smithShelves = new[] {
            new Shelf(glassPlaces["supply"], "Astrid", new[] { new Stock("game:charcoal", 10) }),
            new Shelf(commonStore, Shelf.Common, new[] { new Stock("game:charcoal", 10) })
        };
        var filteredSmithShelves = Errand.Without(smithShelves, new HashSet<Site> { glassPlaces["supply"] }, "game:charcoal").ToArray();
        smithOwn["yard"][4] = new Stock("game:nugget-nativecopper", 20);
        var fetchedSmithCharcoal = Errand.Plan(Trade.All["smith"], smithPlaces, smithOwn, filteredSmithShelves, (_, _) => 0, 6);
        check(fetchedSmithCharcoal != null && fetchedSmithCharcoal.From == commonStore && fetchedSmithCharcoal.Goods[0].Code == "game:charcoal",
            "#671 With copper present, smith skips glassmaker chest and fetches charcoal from shared store");
    }

    // Splitting logs, with a pause in the middle.
    internal static async Task Split(Action<bool,string> check)
    {
        string order=Guid.NewGuid().ToString("N");
        using var sim=await SpecialistTests.Hire("arborist",order);
        var terms=sim.Survey.Grant.Terms;
        var store=new Site(7,4,1,0);
        var view=sim.Survey with {Sites=new[] {new WorkSite("logs",store,1,true,false),new WorkSite("tools",new Site(4,4,1,0),3,true,false),
            new WorkSite("store",store,1,true,true),sim.Survey.Sites.Single(s=>s.Name=="bed")}};
        var job=Society.Actions.SplitJob(order);
        string stage=job.First;
        var seen=new List<string>();
        for (int part=0;part<2;part++)
        {
            using var work=new Society.Actions(terms.World,terms.Person,"arborist-"+order) {Survey=view};
            while (true)
            {
                var s=await work.NextOf(job,stage);
                if (part==0 && s.Offer.Verb=="split") break; // The game is closed while they split.
                check(await work.Settle(s,true,4)=="completed",s.Offer.Verb+" at "+s.Target);
                seen.Add(s.Offer.Verb+"/"+s.Target);
                if (s.Offer.Verb=="deposit") break;
                if (s.Offer.Verb!="walk") stage=Society.Actions.OutputOf(job,stage);
            }
            if (part==0) check(await Society.ResidentClock.Reconcile(terms.World,terms.Person,job,stage,false,new Site(5,4,1,0))==Reconciled.Open,"the logs are still whole");
        }
        check(string.Join(" ",seen) is var way && way.StartsWith("walk/logs take_logs/logs walk/tools ") && way.EndsWith("split/tools walk/store deposit/store"),way);

        // The store was called something else while they split. The next timber goes there all the same, also when that
        // seems to be the shorter way.
        for (int round=0;round<2;round++)
        {
            string timber=Guid.NewGuid().ToString("N");
            var next=Society.Actions.JobOf("arborist",timber);
            using var work=new Society.Actions(terms.World,terms.Person,"arborist-"+timber) {Survey=view with {Sites=new[] {new WorkSite("tools",new Site(4,4,1,0),1,true,false),
                new WorkSite("tree",new Site(4,4,9,0),1,true,false),new WorkSite("store",store,40,true,true),sim.Survey.Sites.Single(s=>s.Name=="bed")}}};
            stage=next.First;
            seen.Clear();
            while (true)
            {
                var s=await work.NextOf(next,stage);
                if (await work.Settle(s,true,4)!="completed") throw new Exception("Not felled.");
                seen.Add(s.Offer.Verb+"/"+s.Target);
                if (s.Offer.Verb=="deposit") break;
                if (s.Offer.Verb!="walk") stage=Society.Actions.OutputOf(next,stage);
            }
            check(seen[^2..].SequenceEqual(new[] {"walk/store","deposit/store"}),"timber after splitting: "+string.Join(" ",seen));
        }
    }

    // The same in Society Sim: an errand between two orders, one that is interrupted, and one that comes to nothing.
    internal static async Task Simulated(Action<bool,string> check)
    {
        void Same<T>(T found,T wanted,string message) => check(Equals(found,wanted),Equals(found,wanted) ? message : $"{message}. Expected {wanted}, found {found}");
        static string Id() => Guid.NewGuid().ToString("N");
        string order=Id();
        using var sim=await SpecialistTests.Hire("baker",order);
        var terms=sim.Survey.Grant.Terms;
        var bed=sim.Survey.Sites.Single(s=>s.Name=="bed");
        int energy=82;
        var here=new Site(1,4,1,0);
        // Their supply chest is where the errand ends.
        WorkSurvey View(int from) => sim.Survey with {Sites=new[] {new WorkSite("from",new Site(from,4,30,0),24,true,false),
            new WorkSite("store",sim.Survey.Sites.First(s=>s.Name=="supply").Position,1,true,true),bed}};
        async Task<string> Errand(string id,int from,string stage="fetch",string until=null)
        {
            using var work=new Society.Actions(terms.World,terms.Person,"baker-"+id) {Survey=View(from)};
            var seen=new List<string>();
            while (true)
            {
                var s=await work.NextOf(Society.Actions.FetchJob("baker",id),stage);
                if (s.Offer.Verb==until) return string.Join(" ",seen);
                check(await work.Settle(s,true,4)=="completed",s.Offer.Verb+" at "+s.Target);
                energy=work.ConfirmedEnergy ?? energy;
                seen.Add(s.Offer.Verb+"/"+s.Target);
                if (s.Offer.Verb=="deposit") return string.Join(" ",seen);
                if (s.Offer.Verb!="walk") stage="deposit";
            }
        }
        async Task Bake(string id)
        {
            string stage="gather";
            using var work=new Society.Actions(terms.World,terms.Person,"baker-"+id) {Survey=sim.Survey};
            while (true)
            {
                var s=await work.NextBaker(id,stage);
                if (await work.Settle(s,true,4)!="completed") throw new Exception("Not baked.");
                energy=work.ConfirmedEnergy ?? energy;
                if (s.Offer.Verb=="deposit") return;
                if (s.Offer.Verb!="walk") stage=Society.Actions.BakerOutput(stage);
            }
        }

        Same(await Errand(Id(),40),"walk/from fetch/from walk/store deposit/store","they walk there, take it, walk back and put it away");
        int cost=82-energy;
        check(cost is >0 and <=4,$"that takes {cost} energy");
        await Bake(order);
        check(true,"then they bake");
        for (int i=0;i<12;i++) await Errand(Id(),41+i%4);
        check(true,"twelve more from four stores");

        // Closed on the way back, with everything in the pack.
        string late=Id();
        var job=Society.Actions.FetchJob("baker",late);
        Same(await Errand(late,40,until:"deposit"),"walk/from fetch/from walk/store","interrupted with their hands full");
        Same(await Society.ResidentClock.Reconcile(terms.World,terms.Person,job,"deposit",false,here),Reconciled.Open,"the errand goes on");
        check((await Errand(late,40,"deposit")).EndsWith("deposit/store"),"and is finished");
        Same(await Society.ResidentClock.Reconcile(terms.World,terms.Person,job,"deposit",true,here),Reconciled.Delivered,"once");

        // Somebody else was faster.
        string vain=Id();
        await Errand(vain,40,until:"fetch");
        job=Society.Actions.FetchJob("baker",vain);
        Same(await Society.ResidentClock.Reconcile(terms.World,terms.Person,job,"fetch",false,here),Reconciled.Open,"they stand before an empty chest");
        check(await Society.ResidentClock.Return(terms.World,terms.Person,job),"and give up");
        await Errand(Id(),41);
        check(true,"the next errand is no problem");
    }
}
