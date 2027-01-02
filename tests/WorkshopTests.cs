using System.Text.Json;
using VillageSample;

// #159. A villager works at their own workplace, like they sleep in their own bed.
static class WorkshopTests
{
    static string Id() => Guid.NewGuid().ToString("N");
    static Stock[] Box(params (string Code,int Count)[] goods) =>
        goods.Select(g=>new Stock("game:"+g.Code,g.Count)).Concat(Enumerable.Repeat(default(Stock),16)).Take(16).ToArray();
    static string Where(Site at) => $"{at.X}/{at.Z}";

    // Everything that one order of a trade needs, in a row beside its main place.
    static Part[] Row(Trade trade,Site main) => trade.Stations.Select(s=>s.Kind).Prepend(trade.Kind).Select(kind=>new Part(kind,main))
        .Concat(trade.Goods.GroupBy(g=>g.Place).Select(g=>new Part("chest",main,null,g.Select(x=>
            new Stock("game:"+x.Code,Math.Max(1,x.Count),x.Holds==null ? int.MaxValue : 100,x.Holds)).Concat(Enumerable.Repeat(default(Stock),16)).Take(16).ToArray())))
        .Append(new Part("chest",main,null,Box())).Select((p,i)=>p with {At=main with {X=main.X+i}}).ToArray();
    static Part[] Without(Part[] row,string code) => row.Select(p=>p.Goods==null ? p :
        p with {Goods=p.Goods.Select(s=>s.Code=="game:"+code ? default : s).ToArray()}).ToArray();
    // The village as this villager sees it, when others already have their places.
    static Part[] Seen(IEnumerable<Part> parts,Trade trade,Dictionary<Site,Workshop.Holder> others) => parts.Select(p=>others.TryGetValue(p.At,out var who) ?
        p with {Busy=(p.Kind==trade.Kind ? "the workplace of " : "part of the workplace of ")+who.Name,Barred=true,Theirs=who.Waits} : p).ToArray();

    internal static void Run(Action<bool,string> check)
    {
        void Reject(Action attempt,string message)
        {
            try { attempt(); }
            catch (InvalidOperationException) { check(true,message); return; }
            throw new Exception("Allowed: "+message);
        }
        var centre=new Site(0,4,0,0);
        var village=Register.Found(Id(),"owner","Oak",centre);
        string bera=Id(), dag=Id(), otto=Id();
        check(village.Home(bera)==null && !JsonSerializer.Serialize(village).Contains("Workplaces"),"a village without workplaces is saved as before");
        Register Reopen(Register v) => Register.Decode(JsonSerializer.SerializeToUtf8Bytes(v),v.World);

        foreach (var (duty,trade) in Trade.All.Where(t=>t.Value.Stores))
        {
            bool station=trade.Kind!="tree";
            Site first=new(2,4,2,0), second=new(2,4,20,0), door=new(0,4,0,0);
            var one=Row(trade,first);
            var two=Row(trade,second);
            var parts=one.Concat(two).ToArray();
            (Dictionary<string,Site> Places,Found Found,string Problem) Hire(IEnumerable<Part> seen,Chosen chosen=null)
            {
                chosen??=new();
                var (places,problem)=TradePlaces.Home(door,trade,seen,Where,chosen);
                return (places,TradePlaces.Find(door,trade,seen,Where,chosen).Found,problem);
            }

            // Two of the same trade, two workplaces.
            var mine=Hire(parts);
            var v=village.Settle(Workshop.Of(bera,"Bera",duty,mine.Places));
            check(mine.Problem==null && v.Home(bera).Places.Count==trade.Keeps.Count() && v.Home(bera).Sign().At==
                (station ? first : mine.Places["tools"]) && !v.Home(bera).Places.ContainsKey("tree"),duty+" gets the nearest workplace with its chests");
            var hers=Workshop.Others(new[] {v},dag);
            var other=Hire(Seen(parts,trade,hers));
            v=v.Settle(Workshop.Of(dag,"Dag",duty,other.Places));
            check(!other.Places.Values.Intersect(mine.Places.Values).Any() && (!station || other.Places[trade.Place]==second),duty+" two never share a workplace");
            check(Workshop.Others(new[] {v},bera).Count==other.Places.Count && Workshop.Others(new[] {v},otto).Count==other.Places.Count+mine.Places.Count,
                duty+" knows what belongs to someone else");

            // The second order goes to the same place, wherever they stand. Nothing else will do.
            var saved=Reopen(v);
            check(saved.Home(bera).Same(v.Home(bera)) && saved.Home(dag).Same(v.Home(dag)),duty+" keeps the workplace in the save");
            var own=new Chosen("Bera",saved.Home(bera));
            var theirs=Seen(parts,trade,Workshop.Others(new[] {saved},bera));
            var again=TradePlaces.Find(second,trade,theirs,Where,own);
            check(again.Problem==null && trade.Keeps.All(k=>again.Found.Places[k.Place]==mine.Places[k.Place]),duty+" goes back to their own workplace from next to the other");
            string lost=trade.Goods.First(g=>g.Count>0).Code;
            var spare=Row(trade,new(2,4,8,0));
            var poor=TradePlaces.Find(door,trade,Seen(Without(one,lost).Concat(two).Concat(spare).ToArray(),trade,Workshop.Others(new[] {saved},bera)),Where,own);
            check(poor.Found==null && poor.Problem.Contains($"The chest at {Where(mine.Places[trade.Supply])} still needs"),
                duty+" says what their own chest lacks while other workplaces are complete: "+poor.Problem);
            if (station)
            {
                var gone=TradePlaces.Find(door,trade,theirs.Where(p=>p.At!=first).Concat(spare),Where,own);
                check(gone.Problem==$"Bera's {trade.Name} at {Where(first)} is gone or out of reach.",duty+" waits when the station is gone: "+gone.Problem);
            }
            var shut=TradePlaces.Find(door,trade,theirs.Where(p=>p.At!=mine.Places["store"]).Concat(spare),Where,own);
            check(shut.Problem==$"Bera's store chest at {Where(mine.Places["store"])} is gone or out of reach.",duty+" says that their store is gone: "+shut.Problem);

            // A third one finds nothing, until one of them leaves.
            var none=Hire(Seen(parts,trade,Workshop.Others(new[] {v},otto)));
            check(none.Places==null && (!station || none.Problem==$"The {trade.Name} at {Where(first)} is the workplace of Bera. The {trade.Name} at {Where(second)} is the workplace of Dag."),
                duty+" is not given a workplace that someone has: "+none.Problem);
            var left=v.Vacate(bera);
            check(left.Home(bera)==null && left.Home(dag)!=null && Hire(Seen(parts,trade,Workshop.Others(new[] {left},otto))).Places.OrderBy(p=>p.Key)
                .SequenceEqual(mine.Places.OrderBy(p=>p.Key)),duty+" gets the workplace of someone who left");
            check(left.Vacate(bera)==left && left.Vacate(dag).Workplaces==null,duty+" nobody leaves twice");
            if (station) Reject(()=>v.Settle(Workshop.Of(otto,"Otto",duty,mine.Places)),duty+" one station, one owner");

            // Two villages whose borders overlap.
            var ash=Register.Found(village.World,"friend","Ash",new Site(0,4,30,0)).Settle(Workshop.Of(dag,"Dag",duty,mine.Places));
            var between=Hire(Seen(parts,trade,Workshop.Others(new[] {village,ash},bera)));
            check(!between.Places.Values.Intersect(mine.Places.Values).Any(),duty+" leaves what the other village gave away");

            if (!station) continue;
            // Someone can be hired before the chests are filled. The station is theirs from then on.
            var bare=parts.Select(p=>p.Goods==null ? p : p with {Goods=Box()}).ToArray();
            var early=Hire(bare);
            var beside=trade.Keeps.Count(k=>k.Kind!="chest"); // The station, and the smaller ones that belong to it.
            check(early.Places.Count==beside && early.Places[trade.Place]==first && early.Problem!=null &&
                early.Places.All(p=>one.Any(o=>o.At==p.Value && o.Goods==null)),duty+" is hired before the chests are filled");
            var full2=village.Settle(Workshop.Of(bera,"Bera",duty,mine.Places)).Settle(Workshop.Of(dag,"Dag",duty,other.Places));
            var far=Row(trade,new(2,4,38,0));
            var third=Hire(Seen(parts.Concat(Without(far,lost)).ToArray(),trade,Workshop.Others(new[] {full2},otto)));
            check(third.Places[trade.Place]==far[0].At && third.Problem.Contains($"The chest at {Where(far[1+trade.Stations.Length].At)} still needs") &&
                !third.Problem.Contains("workplace of"),duty+" says what the new workplace lacks, not who has the others: "+third.Problem);
            var ask=TradePlaces.Find(door,trade,Seen(parts.Concat(Without(far,lost)).ToArray(),trade,Workshop.Others(new[] {full2},otto)),Where);
            check(ask.Problem.StartsWith($"The {trade.Name} at {Where(far[0].At)}"),duty+" speaks first of the workplace that they could have: "+ask.Problem);
            check(Hire(Without(one,lost).Concat(two).ToArray()).Places[trade.Place]==second,duty+" prefers a complete workplace at first");
            check(Hire(bare.Select(p=>p.At==first ? p with {Busy="still burning"} : p)).Places[trade.Place]==first &&
                Hire(bare.Select(p=>p.At==first ? p with {Busy="locked",Barred=true} : p)).Places[trade.Place]==second,duty+" can wait for a fire, not for a lock");
            check(Hire(parts.Where(p=>p.Kind!=trade.Kind)).Places==null,duty+" has no workplace without a station");

            // The player moves them. The old chests stay behind, the picked ones come along.
            var moved=new Chosen("Bera",saved.Home(bera));
            moved.Pick(trade,trade.Place,spare[0].At);
            check(moved.Count==1 && !moved.Owns(trade.Place),duty+" does not take the old chests along");
            var there=TradePlaces.Find(door,trade,theirs.Concat(spare),Where,moved).Found;
            check(there!=null && !there.Places.Values.Intersect(mine.Places.Values).Any(),duty+" works at the new place");
            var stays=new Chosen("Bera",saved.Home(bera));
            stays.Pick(trade,trade.Place,first);
            check(stays.Count==mine.Places.Count,duty+" keeps the chests when the player picks the same station again");
            var restocked=new Chosen("Bera",saved.Home(bera));
            var fresh=spare[1+trade.Stations.Length] with {At=first with {Z=first.Z+1}};
            restocked.Pick(trade,trade.Supply,fresh.At);
            check(restocked.Owns(trade.Place) && !restocked.Owns(trade.Supply) &&
                TradePlaces.Find(door,trade,theirs.Append(fresh),Where,restocked).Found?.Places[trade.Supply]==fresh.At,duty+" takes another supply chest that the player picked");
            // Supplies and tools that were in one chest are looked for together again.
            if (trade.Goods.Select(g=>g.Place).Distinct().Count()>1)
            {
                var places=new Dictionary<string,Site>(mine.Places) {["bench"]=mine.Places["yard"]};
                var single=new Chosen("Bera",Workshop.Of(bera,"Bera",duty,places));
                single.Pick(trade,"yard",fresh.At);
                check(!single.ContainsKey("bench") && single.Owns("store") && single.Owns("forge"),duty+" does not look for the tools in the old chest");
            }
            // A chest or a small station that was taken away is replaced, but only beside their own station.
            foreach (var (place,kind,name) in trade.Keeps.Where(k=>k.Place!=trade.Place))
            {
                var old=one.Single(p=>p.At==mine.Places[place]);
                var instead=old with {At=first with {Z=first.Z+2}};
                var smaller=theirs.Where(p=>p!=old).Concat(spare).ToArray();
                var search=new Chosen("Bera",saved.Home(bera));
                search.Release(trade,(k,at)=>k==kind && at==old.At);
                check(search.Count==mine.Places.Count-1 && !search.ContainsKey(place),duty+" knows that the "+name+" is gone");
                var replaced=TradePlaces.Find(door,trade,smaller.Where(p=>Math.Abs(p.At.Z-first.Z)<3).Append(instead),Where,search);
                check(replaced.Found?.Places[place]==instead.At && replaced.Found.Places[trade.Place]==first,duty+" uses the new "+name+": "+replaced.Problem);
                check(TradePlaces.Find(second,trade,theirs.Where(p=>p!=old && !p.Barred),Where,search).Found==null,duty+" stays when there is no new "+name);
            }
            var kept2=new Chosen("Bera",saved.Home(bera));
            kept2.Release(trade,(_,at)=>at==first);
            check(kept2.Count==mine.Places.Count,duty+" never looks for another station");
            var taken=new Chosen("Bera",saved.Home(bera));
            taken.Pick(trade,trade.Place,second);
            var refused=Hire(theirs,taken);
            check(refused.Places==null && refused.Problem==$"The {trade.Name} at {Where(second)} is the workplace of Dag.",duty+" is not moved to someone else's place");
            var half=Hire(bare,new Chosen {[trade.Place]=second,[trade.Supply]=two[1+trade.Stations.Length].At,["store"]=one[^1].At});
            check(half.Places.Count==beside+1 && half.Places[trade.Supply]==two[1+trade.Stations.Length].At,duty+" keeps the picked chests that are close enough");
            var both=Hire(bare,new Chosen {[trade.Place]=second,[trade.Supply]=two[^1].At,["store"]=two[^1].At});
            check(both.Places.Count==beside+1 && !both.Places.ContainsKey("store"),duty+" never has one chest for both");
        }

        // The village of one trade does not hide the chests of another.
        var cook=Trade.All["cook"];
        var kitchen=Row(cook,new(2,4,2,0));
        var v2=village.Settle(Workshop.Of(bera,"Bera","cook",TradePlaces.Find(centre,cook,kitchen,Where).Found.Places));
        var baker=Trade.All["baker"];
        var oven=Row(baker,new(2,4,4,0));
        var seen2=Seen(kitchen.Concat(oven[..^1]).ToArray(),baker,Workshop.Others(new[] {v2},otto));
        var full=TradePlaces.Find(centre,baker,seen2,Where);
        check(full.Problem==$"The store chest near the clay oven at {Where(oven[0].At)} is part of the workplace of Bera.","says whose chest it is: "+full.Problem);
        var empty=TradePlaces.Find(centre,baker,Seen(kitchen.Concat(oven.Where((p,i)=>i!=1)).ToArray(),baker,Workshop.Others(new[] {v2},otto)),Where);
        check(empty.Problem.Contains("has no chest with flour"),"does not ask to fill someone else's chest: "+empty.Problem);
        var shared=v2.Settle(Workshop.Of(otto,"Otto","baker",new Dictionary<string,Site> {["oven"]=oven[0].At,["supply"]=oven[1].At,["store"]=kitchen[^1].At}));
        check(Reopen(shared).Workplaces.Length==2,"the player may let two villagers share a chest");
        Reject(()=>v2.Settle(Workshop.Of(otto,"Otto","smith",new Dictionary<string,Site> {["anvil"]=new(9,4,9,0),["fire"]=kitchen[0].At})),"a firepit has one owner, whatever the trade");

        // Someone new has a station with empty chests. Nobody helps themselves to what stands around it.
        var smith=Trade.All["smith"];
        var smithy=Row(smith,new(2,4,2,0)).Select(p=>p.Goods==null ? p : p with {Goods=Box()}).ToArray();
        var v3=village.Settle(Workshop.Of(bera,"Bera","smith",TradePlaces.Home(centre,smith,smithy,Where,new()).Places));
        check(v3.Home(bera).Places.Count==4,"a new smith gets the forge, the mold and the firepit with the anvil");
        var pots=Row(cook,new(2,4,8,0));
        var next=Seen(smithy.Concat(pots).ToArray(),cook,Workshop.Others(new[] {v3},otto));
        var settled=TradePlaces.Home(centre,cook,next,Where,new());
        check(settled.Problem==null && !settled.Places.Values.Intersect(smithy.Select(p=>p.At)).Any(),"a cook leaves the firepit and the empty chests of a new smith alone");
        var noStore=TradePlaces.Find(centre,cook,next.Where(p=>p.At!=pots[^1].At),Where);
        check(noStore.Found==null && noStore.Problem.Contains("stands closer to another workplace."),"says why an empty chest will not do: "+noStore.Problem);
        check(TradePlaces.Find(centre,cook,next.Where(p=>p.At!=pots[^1].At),Where,new Chosen {["store"]=smithy[^1].At}).Found?.Places["store"]==smithy[^1].At,
            "the player may still pick it");

        // #187. A chest with more than half of the goods is meant for them, so somebody can bring the rest there.
        var sparse=Without(Without(Row(Trade.All["potter"],new(2,4,8,0)),"stick"),"firewood");
        var begun=TradePlaces.Home(centre,Trade.All["potter"],sparse,Where,new());
        check(begun.Problem?.Contains("still needs 8 sticks and 4 firewood")==true && begun.Places["supply"]==sparse.Single(p=>p.Goods?.Any(s=>s.Code=="game:clay-blue")==true).At &&
            !begun.Places.ContainsKey("store"),"a potter knows the chest where only sticks and firewood are missing: "+begun.Problem);
        var bare2=Without(Without(sparse,"drygrass"),"firestarter");
        check(!TradePlaces.Home(centre,Trade.All["potter"],bare2,Where,new()).Places.ContainsKey("supply"),"a chest with nothing but clay may belong to anybody");
        var claimed=Seen(sparse,Trade.All["potter"],new() {[begun.Places["supply"]]=new("Otto","chest",false)});
        check(!TradePlaces.Home(centre,Trade.All["potter"],claimed,Where,new()).Places.ContainsKey("supply"),"nor do they take the chest of somebody else");

        // More becomes known later. What the player chose stays, also while it cannot be used.
        var knows=Workshop.Of(bera,"Bera","potter",new Dictionary<string,Site> {["kiln"]=new(2,4,8,0),["store"]=new(9,4,9,0)});
        var grown=knows.Grown(new Dictionary<string,Site> {["kiln"]=new(5,4,5,0),["supply"]=new(3,4,8,0)});
        check(grown.Places.Count==3 && grown.Places["kiln"]==new Site(2,4,8,0) && grown.Places["store"]==new Site(9,4,9,0) && grown.Places["supply"]==new Site(3,4,8,0) &&
            knows.Places.Count==2,"a new chest is added and nothing else changes");
        check(knows.Grown(new Dictionary<string,Site> {["supply"]=new(9,4,9,0)}).Same(knows) && knows.Grown(new Dictionary<string,Site>()).Same(knows),"their store is not their supply chest, too");

        // A wood cutter keeps their things in the village, far from the trees. A cook nearby changes nothing.
        var cutter=Trade.All["arborist"];
        var woods=Row(cutter,new(30,4,0,0));
        Part tools=woods[1] with {At=new(5,4,2,0)}, logs=woods[2] with {At=new(4,4,0,0)};
        var stove=new Part("firepit",new(12,4,0,0),"part of the workplace of Bera",Barred:true,Theirs:true);
        var camp=TradePlaces.Home(centre,cutter,new[] {woods[0],tools,logs,stove},Where,new());
        check(camp.Problem==null && camp.Places["store"]==logs.At && camp.Places["tools"]==tools.At,"a wood cutter finds a store although a cook works nearby: "+camp.Problem);
        var close=TradePlaces.Home(centre,cutter,new[] {woods[0],tools,logs,stove with {At=logs.At with {Z=1}}},Where,new());
        check(close.Problem?.Contains("stands closer to another workplace")==true,"but does not take the chest beside the firepit: "+close.Problem);
        // #902. What a player keeps in their own house is not for the logs, unless the player says so.
        var theirsOwn=logs with {Goods=Box(("game:gear-rusty",9),("game:log-placed-oak-ud",32)),Room=7};
        (Dictionary<string,Site> Places,string Problem) Logs(Part chest,Part tool=null,Chosen said=null) => TradePlaces.Home(centre,cutter,new[] {woods[0],tool ?? tools,chest},Where,said ?? new());
        check(Logs(theirsOwn with {Room=0}).Places["store"]==logs.At,"between other things in the open there is room for logs");
        check(Logs(theirsOwn).Problem?.Contains("is in a house and may be yours")==true,"but not between the things in a house: "+Logs(theirsOwn).Problem);
        check(Logs(logs with {Room=7}).Problem==null && Logs(logs with {Room=7,Slept=true}).Problem!=null,"an empty chest in a shed will do, and one beside a bed will not");
        check(Logs(theirsOwn,tools with {Room=7}).Problem==null,"whoever has their tools in that room may use the other chest there as well");
        check(Logs(logs,tools with {Room=7,Slept=true}).Problem!=null && Logs(logs,tools with {Room=7,Slept=true},new Chosen {["tools"]=tools.At}).Problem==null,"nobody takes tools out of the bedroom of a player, unless the player says so");
        check(Logs(theirsOwn,said:new Chosen {["store"]=theirsOwn.At}).Problem==null,"and what the player picks counts");
        check(TradePlaces.Home(centre,cutter,new[] {woods[0],tools,logs with {At=new(5,4,16,0)},stove with {At=new(5,4,29,0)}},Where,new()).Problem==null,
            "a chest that is far from every station belongs to nobody");

        // On a real map everything stands close together. The empty chest of the wood cutter is closer to a glassmaker,
        // and the next best one holds the tools of a smith who has not come yet.
        var panes=Trade.All["glass"];
        var glassworks=Row(panes,new(8,4,1,0));
        Part axes=woods[1] with {At=new(1,4,0,0)}, empty3=woods[2] with {At=new(8,4,0,0)};
        var bench=new Part("chest",new(-1,4,0,0),null,Box(("hammer-copper",1),("stick",5)));
        Part[] Crowded(Workshop glassmaker) => Seen(glassworks.Append(woods[0]).Append(axes).Append(empty3).Append(bench).ToArray(),cutter,
            Workshop.Others(new[] {village.Settle(glassmaker)},otto));
        var whole=Workshop.Of(bera,"Bera","glass",TradePlaces.Home(centre,panes,glassworks,Where,new()).Places);
        var lumber=TradePlaces.Home(centre,cutter,Crowded(whole),Where,new());
        check(lumber.Problem==null && lumber.Places["store"]==empty3.At,"a wood cutter takes the spare chest beside a glassmaker who has all of theirs: "+lumber.Problem);
        var bareGlass=TradePlaces.Home(centre,cutter,Crowded(Workshop.Of(bera,"Bera","glass",new Dictionary<string,Site> {["bloomery"]=glassworks[0].At})),Where,new());
        check(bareGlass.Problem?.Contains("no other chest")==true && bareGlass.Places?.ContainsKey("store")!=true,
            "but not while the glassmaker has none, and never the tools of a smith: "+bareGlass.Problem);
        var broken=TradePlaces.Home(centre,cutter,Seen(glassworks.Append(woods[0]).Append(axes).Append(empty3).Append(bench).ToArray(),cutter,
            Workshop.Others(new[] {village.Settle(whole)},otto,at=>at==whole.Places["store"])),Where,new());
        check(broken.Problem!=null && broken.Places?.ContainsKey("store")!=true,"nor when a chest of theirs is gone, because they need another one: "+broken.Problem);
        // The only spare chest stands closer to the anvil of a smith who has everything.
        var forger=Trade.All["smith"];
        Part[] first1=Row(forger,new(0,4,0,0)), second1=Row(forger,new(12,4,0,0))[..^1];
        var midway=new Part("chest",new(5,4,1,0),null,Box());
        var hers1=Workshop.Of(bera,"Bera","smith",TradePlaces.Home(centre,forger,first1,Where,new()).Places);
        var dags=TradePlaces.Home(new(12,4,2,0),forger,Seen(first1.Concat(second1).Append(midway).ToArray(),forger,Workshop.Others(new[] {village.Settle(hers1)},dag)),Where,new());
        check(dags.Problem==null && dags.Places["store"]==midway.At,"a second smith takes a spare chest that stands closer to the first: "+dags.Problem);
        var alone=new[] {woods[0],axes,bench};
        check(TradePlaces.Home(centre,cutter,alone,Where,new()).Problem?.Contains("things for another trade")==true,"says why a chest full of tools will not do");
        check(TradePlaces.Home(centre,cutter,alone,Where,new Chosen {["store"]=bench.At}).Places["store"]==bench.At,"the player may still pick it for them");
        check(TradePlaces.Home(centre,cutter,new[] {woods[0],axes,bench with {Goods=Box(("stick",5),("firewood",3),("flint",2))}},Where,new()).Problem==null,
            "a chest with this and that is still good enough");

        // The firepit of the kitchen may be meant for a cook.
        Part[] Kitchen(int away) => smithy.Where(p=>p.Kind!="firepit").Append(new Part("firepit",new(2,4,2-away,0))).ToArray();
        check(!TradePlaces.Home(centre,smith,Kitchen(7),Where,new()).Places.ContainsKey("fire") &&
            TradePlaces.Home(centre,smith,Kitchen(6),Where,new()).Places.ContainsKey("fire"),"a new smith does not claim a firepit that is far from the anvil");

        // The other way round, the cook was there first. The smith gets everything else.
        var fire=smithy.Single(p=>p.Kind=="firepit").At;
        var v4=village.Settle(Workshop.Of(otto,"Otto","cook",new Dictionary<string,Site> {["firepit"]=fire}));
        var late=TradePlaces.Home(centre,smith,Seen(smithy,smith,Workshop.Others(new[] {v4},bera)),Where,new());
        check(late.Places.Count==3 && !late.Places.ContainsKey("fire") && v4.Settle(Workshop.Of(bera,"Bera","smith",late.Places)).Workplaces.Length==2 &&
            late.Problem.Contains("part of the workplace of Otto"),"a smith does not get the firepit of the cook: "+late.Problem);

        check(v2.Home(bera).Chests().SequenceEqual(new[] {("supply chest",v2.Home(bera).Places["supply"]),("store chest",v2.Home(bera).Places["store"])}) &&
            Workshop.Of(bera,"Bera","arborist",camp.Places).Chests().Single()==("store chest",logs.At) && !v3.Home(bera).Chests().Any(),"the list names each chest once");

        // What the owner is told about.
        var was=v2.Home(bera);
        check(!was.Moved(was).Any() && (was with {Places=new(was.Places) {["store"]=centre}}).Moved(was).SequenceEqual(new[] {("store chest",centre)}) &&
            !was.Moved(was with {Places=new() {["firepit"]=was.Places["firepit"]}}).Any(),"another chest is told, a first one is not");

        // Every change is noticed, and only a change.
        var known=v2.Home(bera);
        check(known.Same(known with {Places=new(known.Places)}) && !known.Same(known with {Places=new(known.Places) {["store"]=centre}}) &&
            !known.Same(known with {Name="Dag"}) && !known.Same(known with {Duty="baker"}) &&
            !(known with {Places=new() {["firepit"]=known.Places["firepit"]}}).Same(known),"a new chest, name or trade is a change");

        // A changed trade replaces the workplace. One that makes no sense is forgotten, and the village still opens.
        var retrained=v2.Settle(Workshop.Of(bera,"Bera","baker",new Dictionary<string,Site> {["oven"]=oven[0].At}));
        check(retrained.Workplaces.Length==1 && retrained.Home(bera).Duty=="baker","one villager, one workplace");
        var good=v2.Home(bera);
        Workshop With(string place,Site at) => good with {Places=new(good.Places) {[place]=at}};
        foreach (var (bad,why) in new (Workshop,string)[] {(null,"nothing"),(good with {Person="x"},"no person"),(good with {Duty="king"},"an unknown trade"),
            (good with {Places=new()},"no places"),(good with {Places=null},"no list"),(good with {Name=" "},"no name"),(With("tower",centre),"an unknown place"),
            (With("firepit",null),"an empty place"),(With("firepit",new(400,4,0,0)),"a place outside the village"),(With("store",good.Places["supply"]),"one chest for both"),
            (good with {Places=new() {["store"]=good.Places["store"]}},"no station")})
        {
            var opened=Reopen(village with {Workplaces=new[] {bad,Workshop.Of(otto,"Otto","baker",new Dictionary<string,Site> {["oven"]=oven[0].At})}});
            check(opened.Home(bera)==null && opened.Home(otto)!=null,"a saved workplace with "+why+" is forgotten");
            if (bad!=null) Reject(()=>village.Settle(bad),"nobody gets a workplace with "+why);
        }
        check(Reopen(village with {Workplaces=new[] {good,good with {Person=dag},good with {Name="Bera again"}}}).Workplaces.Single().Same(good),
            "of two saved claims the first counts");
    }
}
