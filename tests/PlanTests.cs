using VillageSample;

// #163. Every plan can be built by one person on foot, whichever way it is turned.
static class PlanTests
{
    // A field with nothing on it. The ground is flat, or as high as the test says.
    sealed class Field
    {
        readonly Rehearsal work;
        internal int Steps => work.Walks;
        internal int[] Order => work.Order;
        internal Field(System.Func<int,int,int> ground=null,System.Predicate<Cell> free=null) => work=new(c=>c.Y<(ground?.Invoke(c.X,c.Z) ?? 0) ? new(false,1) : new(true,float.NaN),From,free);
        // Up to 6 cells around the plan, and through its doors and gates.
        internal static Ways From(System.Func<Cell,Fill> fill,IEnumerable<Piece> more,Cell start)
        {
            var ground=new Ground(fill);
            var open=more.Where(p=>p.Opens).ToDictionary(p=>p.At,p=>p.Side is "north" or "south");
            IEnumerable<Ways.Link> Links(Cell c)
            {
                foreach (var side in Ways.Sides(c).Where(s=>s.X is >-7 and <16 && s.Z is >-7 and <16))
                    if (ground.Step(c,ground.Feet(c),side.X-c.X,side.Z-c.Z) is { } next) yield return new(next);
                    else if (open.TryGetValue(side,out bool along) && along==(side.X==c.X)) yield return new(new(2*side.X-c.X,c.Y,2*side.Z-c.Z),2,side);
            }
            return new(start,Links,4000);
        }
        // Null, or what is left when nothing more can be put down.
        internal string Build(Plan plan,Cell? exit=null)
        {
            var gate=exit ?? new Cell(-3,0,-3);
            return work.Build(plan,gate,out int left) is { } stuck ? $"{left} pieces, such as {stuck}" : null;
        }
        internal bool Reach(Cell from,Cell to) => work.From(from).To(to)!=null;
    }

    const string signs="""{"#":"wall","D":"door south","b":"bed south","c":"chest west",">":"roof east","|":"ridge north"}""";
    static Plan Of(params string[] levels) => Plan.Read($$"""{"name":"test","signs":{{signs}},"levels":[{{string.Join(",",levels.Select(l=>
        "["+string.Join(",",l.Split('/').Select(r=>'"'+r.Replace("\"","\\\"")+'"'))+"]"))}}]}""");

    internal static void Run(Action<bool,string> check,string folder)
    {
        void Same<T>(T found,T wanted,string message) => check(Equals(found,wanted),Equals(found,wanted) ? message : $"{message}. Expected {wanted}, found {found}");
        void Wrong(string part,string message,params string[] levels)
        {
            try { Of(levels); check(false,message); }
            catch (FormatException ex) { check(ex.Message.Contains(part),$"{message}: {ex.Message}"); }
        }

        // Reading and turning
        var small=Of("#b./#\"c/.#.");
        Same(small.Pieces.Length,5,"every thing in a plan is one piece");
        Same(string.Join(" ",small.Pieces.Single(p=>p.Role=="bed").Takes().Select(c=>$"{c.X},{c.Z}")),"1,0 1,1","a bed takes the cell of its foot too");
        var turned=small.Turned(1);
        Same(turned.Pieces.Single(p=>p.Role=="bed"),new Piece(new(2,0,1),"bed","west"),"a plan turned to the right turns what is in it");
        Same(turned.Pieces.Single(p=>p.Role=="chest"),new Piece(new(1,0,2),"chest","north"),"the front of a chest turns too");
        Same(small.Moved(new(5,7,9)).Floor.Length,6,"the floor of a house is what the walls enclose");
        var moved=small.Moved(new(5,7,9));
        check(moved.Beside(5,9) && moved.Beside(4,8) && moved.Beside(5+moved.Wide,9+moved.Deep) && !moved.Beside(3,9) && !moved.Beside(5,7) && !moved.Beside(6+moved.Wide,9) && !moved.Beside(5,10+moved.Deep),
            "strollers keep off the ground of a new house and the one block around it");
        check(small.Moved(new(5,7,9)).Floor.All(c=>c.Y==7 && c.X is >=5 and <7 && c.Z is >=9 and <12),"a house that is moved takes its floor along");
        check(small.Turned(4).Pieces.ToHashSet().SetEquals(small.Pieces),"four turns give the same plan");
        Wrong("explain x","an unknown sign is refused","x");
        Wrong("two things","a bed needs a free cell for its foot","b/#");
        Wrong("outside","a bed cannot reach over the edge","b");
        Wrong("does not mark","the other half of a bed is marked","b/.");
        Wrong("different sizes","all levels have the same size","##","#");

        // What the builder takes along
        Dictionary<string,int> Chest(string goods) => goods.Split(' ',StringSplitOptions.RemoveEmptyEntries).Select(g=>g.Split(':')).ToDictionary(g=>g[0],g=>int.Parse(g[1]));
        string Goods(Load load) => string.Join(" ",load.Goods.OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>g.Key+":"+g.Value));
        Load Take(Plan plan,string chest,Dictionary<string,string> used=null) => Load.Of(plan.Pieces,used ?? new(),Chest(chest),code=>code.StartsWith("cobble") ? 4 : 64,plan.Style);
        var hut=Of("#D#",">\"|","|>|");
        var all=Take(hut,"cobblestone-granite:9 planks-oak-ud:3 door-solid-oak:1 slantedroofing-thatch-east-free:9 slantedroofingridge-thatch-ns-free:9");
        Same(Goods(all),"cobblestone-granite:2 door-solid-oak:1 slantedroofing-thatch-east-free:2 slantedroofingridge-thatch-ns-free:3","the builder takes what the whole hut needs");
        Same(all.Lacks.Count,0,"nothing is missing then");
        var poor=Take(hut,"cobblestone-granite:1 planks-oak-ud:1 slantedroofing-thatch-east-free:1 slantedroofingridge-slate-ns-free:9");
        Same(Goods(poor),"cobblestone-granite:1","nobody starts a level before the one below can be finished");
        Same(poor.Wanting(c=>c),"1 wall block (cobblestone-granite), 3 ridge blocks of the same material as the roof, 1 roof block (slantedroofing-thatch-east-free) and 1 solid door","the builder names all that is missing");
        Same(Goods(Take(Of("#"),"cobblestone-granite:1 planks-oak-ud:5",new() {["wall"]="cobblestone-granite"})),"cobblestone-granite:1","a wall goes on with what it is made of");
        Same(Goods(Take(Of(string.Join('/',Enumerable.Repeat("#####",8))),"cobblestone-granite:99")),"cobblestone-granite:24","nobody carries more than their pack holds");
        // #564. A camp begins with nothing that runs out before the end, but a bank takes any earth.
        Load Bank(int many,string chest) => Load.Of(Enumerable.Range(0,many).Select(n=>new Piece(new(n,0,0),"earth")).ToArray(),new Dictionary<string,string>(),Chest(chest),_=>64,null,0,_=>false);
        Same(Goods(Bank(25,"soil-low-none:1 soil-medium-none:24")),"soil-low-none:1 soil-medium-none:24","earth of two kinds is enough together");
        Same(Goods(Bank(25,"soil-low-none:3 soil-medium-none:20")),"soil-low-none:3 soil-medium-none:20","and what there is of it goes in when it is not enough");
        // #706. A piece of a wall that runs aslant. Loose stones lay in front of it, so the builder stopped one step before, where a trunk goes.
        var aslant=Plan.Read("""{"name":"wall","signs":{"#":"palisade"},"levels":[["#..",".#.","..#"],["#..",".#.","..#"]],"exit":[2,0,1],"from":[0,0],"way":"here"}""");
        VillageSample.Fill Meadow(Cell c) => c.Y<0 ? new(false,1) : new(true,float.NaN);
        var fence=new Construction(Meadow,(fill,more,from)=>Construction.Around(aslant,fill,more,from));
        var (front,trunk)=(new Cell(2,0,1),new Cell(1,0,1)); var way=fence.WayOut(aslant,trunk,front);
        Same(way,front,"whoever has stopped where a part of the wall goes gets back to the place in front of it");
        Same(fence.WayOut(aslant,new(2,0,0),front),new Cell(2,0,0),"whoever stands beside the wall gets back to where they stand");
        VillageSample.Fill Stony(Cell c) => c==front ? new(false,float.NaN) : Meadow(c);
        var aside=new Construction(Stony,(fill,more,from)=>Construction.Around(aslant,fill,more,from)).WayOut(aslant,trunk,front);
        check(aside!=front && aside!=trunk && Math.Abs(aside.X-front.X)+Math.Abs(aside.Z-front.Z)==1 && !aslant.Pieces.Any(p=>p.At==aside),$"with a stone there it is the free place next to it: {aside}");
        check(fence.Next(trunk,aslant.Pieces.Where(p=>p.At==trunk),trunk)==null && fence.Next(trunk,aslant.Pieces.Where(p=>p.At==trunk),way)!=null,"with that way out the last trunk can come, and with their own place as the way out it never could");
        var dark=Plan.Read("""{"name":"dark","signs":{"o":"window"},"levels":[["oo"]]}""");
        Same(Goods(Take(dark,"glass-plain:1 cobblestone-granite:3")),"cobblestone-granite:1 glass-plain:1","windows are made of glass as long as there is some");
        Same(Goods(Take(dark,"cobblestone-granite:3")),"cobblestone-granite:2","without glass a wall takes its place");
        // The first house of a camp stood still, because somebody had carried its glass away as something that it does not take.
        Same(Take(dark,"glass-plain:2 cobblestone-granite:3").Kinds.GetValueOrDefault("window"),"glass-plain","the builder says that the windows are of glass while there is some");
        Same(Take(dark,"glass-plain:2 cobblestone-granite:3").Used.ContainsKey("window"),false,"and settles nothing about it");
        Same(Take(dark,"cobblestone-granite:3").Kinds.GetValueOrDefault("window"),null,"without glass they say nothing about it");

        // What is left over because the player helped does not become something else.
        string Of1(string pack,string kind,Dictionary<string,string> used) => Load.For(new(new(0,0,0),kind.Split('.')[0],"",kind.Contains('.') ? kind.Split('.')[1] : ""),Chest(pack),used);
        Same(Of1("stonebricks-granite:1","wall.gable",new() {["wall.base"]="stonebricks-granite"}),null,"a stone that is left over does not go into the gable");
        Same(Of1("stonebricks-granite:1","wall.base",new() {["wall.base"]="stonebricks-granite"}),"stonebricks-granite","but into the foot of the wall");
        Same(Of1("stonebricks-granite:1","step",new()),"stonebricks-granite","and they can stand on it");
        var lit=Take(Plan.Read("""{"name":"lit","signs":{"#":"wall","o":"window"},"levels":[["#o"]]}"""),"glass-plain:1 cobblestone-granite:3");
        Same(Of1("cobblestone-granite:1","window",lit.Used),null,"nobody closes a window while there is glass in the chest");
        Same(Of1("glass-quartz:1","window",lit.Used),"glass-quartz","any glass will do");
        Same(Of1("cobblestone-granite:1","window",Take(dark,"glass-plain:1 cobblestone-granite:3").Used),"cobblestone-granite","a window is closed when there is not enough");
        Same(Take(dark,"glass-plain:2",Take(dark,"cobblestone-granite:3").Used).Used.ContainsKey("pane"),false,"and no more once there is");

        // Furniture waits for the floor. Otherwise it can shut off a corner that has none yet.
        var parlour=Plan.Read("""{"name":"parlour","signs":{"t":"table","B":"bed south"},"levels":[["tB",".\""]],"ground":["==","=="]}""");
        Same(Goods(Take(parlour,"table-normal:1 bed-wood-head-north:1")),"","without a floor they bring no furniture");
        Same(Take(parlour,"table-normal:1").Goods.Count+" "+Take(parlour,"table-normal:1").Wanting(c=>c),"0 4 floor blocks of wood such as planks and 1 bed","but they ask for all of it at once");
        Same(Goods(Take(parlour,"table-normal:1 bed-wood-head-north:1 planks-oak-ud:9")),"bed-wood-head-north:1 planks-oak-ud:4 table-normal:1","with one they bring everything");
        string Next(System.Func<Piece,bool> can,System.Func<Piece,bool> lost) => string.Join(" ",Load.Usable(parlour.Pieces,can,lost).Select(p=>p.Role));
        Same(Next(p=>!p.Floor,p=>false),"","nothing goes onto bare earth");
        Same(Next(p=>!p.Floor || p.At.X==0,p=>false),"woodfloor woodfloor","also not where the floor is done");
        Same(Next(p=>!p.Floor || p.At.X==0,p=>p.At.X==1),"woodfloor woodfloor table bed","but nobody waits for a floor where somebody else built something");

        // What was not taken along is not settled yet.
        var early=Take(hut,"cobblestone-granite:1 slantedroofing-sod-east-free:1");
        Same(string.Join(" ",early.Used.Select(u=>u.Key+"="+u.Value)),"wall=cobblestone-granite","only what goes along is settled");
        check(Take(hut,"cobblestone-granite:1 slantedroofing-sod-east-free:1").Wanting(c=>c).Contains("slantedroofing-sod-east-free"),"the builder names what lies in the chest");
        Same(Take(hut,"slantedroofing-sod-east-free:1 slantedroofing-thatch-east-free:9 slantedroofingridge-thatch-ns-free:9 cobblestone-granite:9 door-solid-oak:1",early.Used).Used["roof"],
            "slantedroofing-thatch-east-free","a roof of which there is enough comes first");
        foreach (var (role,code,stands) in new[] {("wall","cobblestone-granite",true),("wall","planks-oak-ud",true),("wall","soil-medium-none",false),
            ("window","glass-plain",true),("window","cobblestone-granite",true),("door","door-solid-oak",true),("door","rock-granite",false),
            ("bed","bed-wood-head-north",true),("bed","planks-oak-ud",false),("roof","slantedroofing-thatch-east-snow",true),("roof","slantedroofingridge-thatch-ns-free",false),
            ("ridge","slantedroofingridge-thatch-ns-free",true),("chest","chest-east",true)})
            Same(Material.Stands(role,code),stands,$"{code} {(stands ? "does" : "does not")} stand for a {role}");
        // Whatever they put down counts as there, on every side. Otherwise they would look for it for ever.
        foreach (string role in Material.All)
            foreach (string kind in Material.Kinds(role).Select(k=>k.Replace("*","oak")+(k.EndsWith('-') ? "oak" : "")))
                foreach (string side in new[] {"north","east","south","west"})
                    if (!Material.Stands(role,Material.Placed(role,kind,side))) throw new Exception($"{role}: {Material.Placed(role,kind,side)} does not count as one");
        check(true,$"{Material.All.Count()} parts count as there when they were put down on any side");
        Same(Material.Plainly("crate",new[] {"type","lidState"}),true,"a crate is a crate, whatever wood it is of");
        Same(Material.Plainly("crate",new[] {"type","label"}),false,"a crate that somebody has labelled stays in the chest");
        Same(Material.Plainly("planks-oak-ud",new[] {"type"}),false,"and so do planks with something special about them");

        // What can come next
        var field=new Field();
        string Left(int count,int x,int y) => $"{count} pieces, such as {new Piece(new(x,y,0),"wall")}";
        Same(field.Build(Of(Enumerable.Repeat("#",40).ToArray()))?.Contains("pieces"),true,"nobody builds as high as they like");
        Same(new Field().Build(Of("...","...",".#.")),Left(1,1,2),"nothing floats");
        Same(new Field().Build(Of("###/#.#/###","###/#.#/###")),null,"someone who builds a wall around a place stays outside");
        var room=new Field();
        Same(room.Build(Of("#####/#b..#/#\"..#/##D##","#####/#...#/#...#/##\"##","#####/#####/#####/#####")),null,"a room is furnished before anyone leaves it");
        check(room.Reach(new(-3,0,-3),new(2,0,1)),"the door leads into the room");

        // #225. Blocks to stand on
        var pole=Of(Enumerable.Repeat("#",9).ToArray());
        var climb=new Field();
        Same(climb.Build(pole),null,"with blocks to stand on they get higher than their arm reaches");
        var stood=climb.Order.Where(n=>n<0).GroupBy(n=>n).ToArray();
        check(stood.Length>0 && stood.All(g=>g.Count()%2==0),$"{stood.Length} blocks to stand on, and all come away again");
        check(stood.All(g=>Footholds.Number(pole,Footholds.Place(pole,g.Key))==g.Key) && !stood.Any(g=>pole.Pieces.Any(p=>p.At==Footholds.Place(pole,g.Key))),"they never stand where the house will be");
        var there=pole.Moved(new(7,3,-5));
        check(stood.All(g=>Footholds.Place(pole,g.Key) is var c && Footholds.Place(there,g.Key)==new Cell(c.X+7,c.Y+3,c.Z-5)),"and move with the plan");
        int first=Array.FindIndex(climb.Order,n=>n<0);
        var rest=climb.Order.Skip(first).Where(n=>n>=0).Select(n=>pole.Pieces[n]).ToArray();
        var due=Footholds.Due(climb.Order,pole,rest);
        check(due.Length>0 && due[0].Y==0 && Footholds.Due(climb.Order,pole,pole.Pieces).Length==0 && Footholds.Due(climb.Order,pole,Array.Empty<Piece>()).Length==0,
            $"{due.Length} blocks have to stand before the part that is too high, and none at the beginning and the end");
        int most=0,now=0; var up=new HashSet<int>();
        foreach (int n in climb.Order.Where(n=>n<0)) most=Math.Max(most,now+=up.Add(n) ? 1 : up.Remove(n) ? -1 : 0);
        Same(Footholds.With(climb.Order,pole,pole.Pieces,0).Count(p=>p.Role=="step"),most,"they bring as many as stand at the same time");
        // #344. The next wall is made of the stone that they stand on, and they have a log to stand on instead.
        const string stone="cobblestone-granite", log="debarkedlog-oak-ud";
        Piece[] nextWall={pole.Pieces.First(p=>p.Role=="wall")};
        var pack=new Dictionary<string,int> {[log]=1}; var made=new Dictionary<string,string> {["wall"]=stone};
        Same(Load.Swap(new[] {(new Cell(0,0,0),stone),(new Cell(1,0,0),log)},nextWall,pack,made,_=>true),new Cell(0,0,0),"they swap a block that they stand on");
        Same(Load.Swap(new[] {(new Cell(0,0,0),stone),(new Cell(0,1,0),log)},nextWall,pack,made,c=>c.Y==1),null,"but none that they cannot take away");
        var chest=new Dictionary<string,int> {[log]=1};
        Load Loaded(IReadOnlyDictionary<string,int> goods,int standing) => Load.Of(nextWall.Prepend(Footholds.Piece(new(5,0,5))).ToArray(),made,goods,_=>64,new Dictionary<string,string[]>());
        check(Load.OrSwap(chest,new[] {(new Cell(0,0,0),stone),(new Cell(0,1,0),log)},nextWall,Loaded,c=>c.Y==1).Lacks.ContainsKey("wall"),"then they ask for what is missing");
        // #829. A needed stone buried beneath a higher foothold can be recovered by peeling from the top down.
        var unreachWork=new Construction(c=>c.Y<0 ? new(false,1) : new(true,float.NaN),Field.From);
        check(unreachWork.Unbury(new Cell(0,0,0),new[] {new Cell(30,0,0)},new[] {new Cell(30,0,0)},new Cell(0,0,0))==null,"unreachable foothold returns null for Unbury");
        var topCell=new Cell(1,1,0); var targetCell=new Cell(5,0,0);
        // Gate targetCell behind topCell removal via ways lambda so Take(targetCell) fails until topCell is peeled.
        var gateSteps=new[] {topCell,targetCell};
        var gateWork=new Construction(c=>c.Y<0 || gateSteps.Contains(c) ? new(false,1) : new(true,float.NaN),
            (f,more,s)=>f(topCell).Free
                ? Field.From(f,more,s)
                : new(s,c=>c==s ? new[] {new Ways.Link(new Cell(0,0,0))} : Array.Empty<Ways.Link>(),10));
        var peelSeq=gateWork.Unbury(new Cell(0,0,0),gateSteps,new[] {targetCell},new Cell(0,0,0));
        check(peelSeq!=null && peelSeq.SequenceEqual(new[] {topCell,targetCell}),"Unbury peels higher footholds from the top down to expose a buried target");
        Load LoadedUnbury(IReadOnlyDictionary<string,int> goods,int standing) => Load.Of(nextWall.Append(Footholds.Piece(new(5,0,5))).ToArray(),made,goods,_=>64,new Dictionary<string,string[]>());
        var unburyLoad=Load.OrSwap(chest,new[] {(new Cell(0,0,0),stone),(new Cell(0,1,0),log)},nextWall,LoadedUnbury,c=>c.Y==1,
            targets=>targets.Contains(new Cell(0,0,0)) ? new[] {new Cell(0,1,0),new Cell(0,0,0)} : null);
        check(unburyLoad.Lacks.Count==0 && unburyLoad.Goods.Count==1 && unburyLoad.Goods.GetValueOrDefault(log)==1,"OrSwap with unbury returns a single spare foothold block");
        var tooManyTypes=new[] {(new Cell(0,0,0),stone),(new Cell(0,1,0),"a"),(new Cell(0,2,0),"b"),(new Cell(0,3,0),"c"),(new Cell(0,4,0),"d"),(new Cell(0,5,0),"e")};
        var overSlot=Load.OrSwap(chest,tooManyTypes,nextWall,LoadedUnbury,_=>false,
            targets=>targets.Contains(new Cell(0,0,0)) ? tooManyTypes.Select(t=>t.Item1).Reverse().ToArray() : null);
        check(overSlot.Lacks.ContainsKey("wall"),"OrSwap with unbury respects the 6-slot pack limit");
        var swapPath=Load.SwapPath(new[] {(new Cell(0,0,0),stone),(new Cell(0,1,0),log)},nextWall,pack,made,
            targets=>targets.Contains(new Cell(0,0,0)) ? new[] {new Cell(0,1,0),new Cell(0,0,0)} : null);
        check(swapPath!=null && swapPath.SequenceEqual(new[] {new Cell(0,1,0),new Cell(0,0,0)}),"SwapPath returns peel sequence when carrying spare");
        check(Load.SwapPath(new[] {(new Cell(0,0,0),stone),(new Cell(0,1,0),log)},nextWall,new Dictionary<string,int> {[stone]=1,[log]=1},made,
            _=>new[] {new Cell(0,1,0),new Cell(0,0,0)})==null,"SwapPath returns null when pack already carries needed block");
        check(Load.SwapPath(new[] {(new Cell(0,0,0),stone),(new Cell(0,1,0),log)},nextWall,new Dictionary<string,int>(),made,
            _=>new[] {new Cell(0,1,0),new Cell(0,0,0)})==null,"SwapPath returns null when pack lacks a valid spare");
        Same(Footholds.With(climb.Order,pole,rest,most).Count(p=>p.Role=="step"),0,"and none that stand already");
        Same(Footholds.With(null,pole,pole.Pieces,0).Count(),9,"a house without an order needs none");
        // #308. A camp brings exactly what the house takes, and some earth.
        Load Round(string chest) => Load.Of(Footholds.With(climb.Order,pole,pole.Pieces,0),new Dictionary<string,string>(),Chest(chest),_=>64);
        var exact=Round("daub-tan-normal:9 packeddirt:"+most);
        check(exact.Lacks.Count==0 && exact.Goods.GetValueOrDefault("daub-tan-normal")==9 && exact.Goods.GetValueOrDefault("packeddirt")==most,$"they stand on what the house does not need: {Goods(exact)}");
        string Under(string pack,int left=3) => Load.Stand(pole.Pieces[^left..],Chest(pack),exact.Used);
        Same(Under("daub-tan-normal:1 packeddirt:1"),"packeddirt","also at the site, where both are in their pack");
        Same(Under("daub-tan-normal:2"),"daub-tan-normal","and on a part of the wall when there is nothing else");
        Same(Round("daub-tan-normal:9").Lacks.Values.Sum(),most,"with nothing else they say how many blocks more it takes");
        var flowers=new Field(null,c=>c.X>1);
        check(flowers.Build(pole)==null && flowers.Order.Where(n=>n<0).Select(n=>Footholds.Place(pole,n)).All(c=>c.X>1),"they keep off the places where they may not put anything");
        check(new Field(null,_=>false).Build(pole)!=null,"and say so when there is no other place");
        string home=Guid.NewGuid().ToString("N"); var here=new Site(0,0,0,0);
        var kept=System.Text.Json.JsonSerializer.Deserialize<Building>(System.Text.Json.JsonSerializer.Serialize(new Building(home,"small-house",home,here,0,new()) {Order=climb.Order,Steps=new[] {stood[0].Key},Quit=true}));
        check(kept.Quit && kept.Steps.Single()==stood[0].Key && kept.Order.SequenceEqual(climb.Order),"a saved house knows what they put there to stand on");
        check(!System.Text.Json.JsonSerializer.Serialize(new Building(home,"small-house",home,here,0,new())).Contains("Quit"),"and nothing is saved where there is nothing");
        var glass=new Building(home,"glass",home,here,0,new()) {Things=new Piece[] {new(new(0,0,0),"bloomery"),new(new(0,1,0),"chimney")},Places=new(),From=here};
        Same(string.Join(" ",Building.Usable(new[] {glass},Estate.New(here))?.Single().Things.Select(t=>t.Role) ?? Array.Empty<string>()),"bloomery flue","the pipe of an old bloomery is still a pipe");

        // #199. A house that gets one more room: the wall between them is opened, and the rest of the old house stays.
        var cot=Plan.Read("""{"name":"hut","signs":{"#":"wall","d":"door north"},"levels":[["d##","#.#","###"],["\"..","...","..."]]}""");
        var wider=Plan.Read("""{"name":"hut","signs":{"#":"wall","d":"door north"},"levels":[["d####","#...#","#####"],["\"....",".....","....."]]}""");
        var over=wider.Over(cot,"new room"); var goes=over.Pieces.Where(p=>p.Goes).ToArray();
        Same(string.Join(" ",goes.Select(p=>$"{p.At.X},{p.At.Z} {p.Look}")),"2,1 wall","only the wall where the doorway comes has to go");
        check(goes.All(p=>p.Clears && !p.Floor && p.Stage==0) && over.Name=="new room" && over.Pieces.Length==wider.Pieces.Length+1,"and everything of the larger house is there");
        Same(cot.Over(cot).Pieces.Count(p=>p.Goes),0,"nothing goes of a house that stays the same");
        check(!over.Needs.ContainsKey("old") && !over.Space.Except(wider.Space).Any(),"what goes takes no material and no place");
        var upright=cot.Pieces.Where(p=>wider.Pieces.Any(w=>w.At==p.At && w.Role==p.Role)).ToArray();
        var ahead=over.Pieces.Except(upright).ToArray();
        Same(Load.Of(over.Pieces.Except(cot.Pieces),new Dictionary<string,string>(),new Dictionary<string,int>(),_=>64).Lacks.Select(l=>l.Value+" "+l.Key).Single(),"5 wall","only what comes new has to be in the chest");
        check(!Load.Bare(null,over,ahead.OrderBy(p=>p.Goes).ToArray(),Array.Empty<Cell>()) && Load.Bare(null,over,ahead.OrderBy(p=>!p.Goes).ToArray(),Array.Empty<Cell>()),"somebody with empty hands can only begin when the old wall goes first");
        var before=new Building(home,"home",home,here,0,new()) {Done=true};
        var grows=System.Text.Json.JsonSerializer.Deserialize<Building>(System.Text.Json.JsonSerializer.Serialize(before with {Done=false,Was=before}));
        check(grows.Was is {Done: true} && grows.Was.Id==home && !grows.Done && grows.Valid(Estate.New(here)),"a saved house knows what it was before");
        check(!(grows with {Was=grows}).Valid(Estate.New(here)) && !(grows with {Was=before with {Id=Guid.NewGuid().ToString("N")}}).Valid(Estate.New(here)),"it was only one house before, and the same one");

        // #445. A solo builder whose next new-room part is blocked must not open the old house early.
        var soloClosed=Together.Closed(ahead.OrderBy(p=>p.Goes).ToArray());
        check(soloClosed.Length>0 && soloClosed.All(p=>!p.Goes),"solo Load.Usable input stops before the first old-house piece");
        check(!Load.Usable(soloClosed,_=>true).Any(p=>p.Goes),"solo builder never picks an old-house piece while new-room pieces precede it");
        var oldCells=cot.Pieces.Where(p=>!p.Floor).SelectMany(p=>p.Takes().Select(c=>(c,Construction.Put(p)))).GroupBy(x=>x.c).ToDictionary(g=>g.Key,g=>g.First().Item2);
        Func<Cell,Fill> extGround=c=>oldCells.TryGetValue(c,out var f) ? f : c.Y<0 ? new(false,1) : new(true,float.NaN);
        var extStanding=over.Pieces.Where(p=>cot.Pieces.Any(c=>c.At==p.At && c.Role==p.Role)).ToArray();
        var newOnly=over.Pieces.Except(extStanding).Where(p=>!p.Goes && !over.Pieces.Any(g=>g.Goes && g.At==p.At)).ToArray();
        bool anyBlockedOrder=false, openedEarly=false;
        foreach (var blocked in newOnly)
            foreach (int wait in Rehearsal.Waits)
                if (Growth.Order(over,extStanding,over.Front[1],extGround,(_,f,more,from)=>Construction.Around(over,f,more,from),null,null,new[] {blocked},wait) is { } reordered)
                {
                    anyBlockedOrder=true;
                    int firstGoes=Array.FindIndex(reordered,n=>n>=0 && over.Pieces[n].Goes);
                    int lastNew=Array.FindLastIndex(reordered,n=>n>=0 && !over.Pieces[n].Goes && !extStanding.Contains(over.Pieces[n]) && !over.Pieces.Any(g=>g.Goes && g.At==over.Pieces[n].At));
                    if (firstGoes>=0 && firstGoes<lastNew) openedEarly=true;
                }
        check(!openedEarly && anyBlockedOrder,"reordering around a blocked new-room part never opens the old house before the new room is closed");

        // #561. Builder knows rammed earth, clay bricks, brick courses and plaster as walls when a style asks for them.
        foreach (string wallCode in new[] {"rammed-light-plain","claybricks-uneven-four-running-red","brickcourse-four-running-blue","plaster-plain"})
        {
            check(Material.Fits("wall",wallCode),$"{wallCode} fits a wall");
            Same(Material.Lying("wall",wallCode),wallCode,$"{wallCode} lies in a chest under its own name");
            check(Material.Stands("wall",wallCode),$"{wallCode} stands as a wall");
        }
        var rammedPlan=Plan.Read("""{"name":"rammed","signs":{"#":"wall"},"style":{"wall":["rammed-light-plain","mudbrick-light"]},"levels":[["##"]]}""");
        Same(Goods(Take(rammedPlan,"cobblestone-granite:10 rammed-light-plain:2 mudbrick-light:4")),"rammed-light-plain:2","rammed-earth style picks rammed earth over fallbacks");
        var brickPlan=Plan.Read("""{"name":"brick","signs":{"#":"wall"},"style":{"wall":["claybricks-uneven-four-running-red","brickcourse-four-running-blue","stonebricks-granite"]},"levels":[["##"]]}""");
        Same(Goods(Take(brickPlan,"stonebricks-granite:10 claybricks-uneven-four-running-red:2 brickcourse-four-running-blue:2")),"claybricks-uneven-four-running-red:2","brick style picks clay bricks over stone bricks");
        var plasterPlan=Plan.Read("""{"name":"plaster","signs":{"#":"wall"},"style":{"wall":["plaster-plain","planks-oak-ud"]},"levels":[["##"]]}""");
        Same(Goods(Take(plasterPlan,"planks-oak-ud:10 plaster-plain:2")),"plaster-plain:2","plaster style picks plaster over planks");
        var cobblePlan=Plan.Read("""{"name":"cobble","signs":{"#":"wall"},"style":{"wall":["cobblestone-granite"]},"levels":[["##"]]}""");
        Same(Goods(Take(cobblePlan,"cobblestone-granite:4 rammed-light-plain:9 claybricks-uneven-four-running-red:9 plaster-plain:9")),"cobblestone-granite:2","other styles keep their own wall materials even when new wall types lie in the chest");

        // #238. What the style of a house asks for
        var styled=Plan.Read("""{"name":"styled","signs":{"a":"wall.base","#":"wall"},"style":{"wall.base":["cobblestone-"],"wall":["planks-*-ud"]},"levels":[["aa"],["##"]]}""");
        Same(Goods(Take(styled,"cobblestone-granite:3 planks-oak-ud:9")),"cobblestone-granite:2 planks-oak-ud:2","the foot of a wall is made of what the style asks for");
        Same(Goods(Take(styled,"cobblestone-granite:9 planks-oak-ud:1")),"cobblestone-granite:4","what there is not enough of is not begun");
        Same(Goods(Take(styled,"planks-oak-ud:9")),"planks-oak-ud:4","without it the foot is made of the same as the wall");
        Same(styled.Turned(1).Pieces.Count(p=>p.Kind=="wall.base"),2,"a plan that is turned keeps what its parts look like");
        foreach (var (role,block,lies) in new[] {("stairs","plankstairs-oak-up-{side}-free","plankstairs-oak-up-north-free"),("roof","slantedroofing-thatch-{side}-free","slantedroofing-thatch-east-free"),
            ("fence","roughhewnfence-oak-{n}-free","roughhewnfence-oak-ew-free"),("gate","woodenfencegate-oak-n-closed-left-free","woodenfencegate-oak-n-closed-left-free"),("wall","cobblestone-granite","cobblestone-granite"),("bed","cobblestone-granite",null)})
            Same(Material.Lying(role,block),lies,$"{block} lies in a chest as {lies??"nothing for a "+role}");

        // #242. Gates in a fence
        foreach (var (block,side,stands) in new[] {("woodenfencegate-oak-n-closed-left-free","east","woodenfencegate-oak-w-closed-left-free"),("roughhewnfencegate-oak-n-closed-free","west","roughhewnfencegate-oak-w-closed-free"),
            ("wattlegate-sticks-n-closed-left-free","south","wattlegate-sticks-n-closed-left-free"),("bamboogate-brown-n-closed-free","east","bamboogate-brown-w-closed-free")})
        {
            check(Material.Fits("gate",block) && !Material.Fits("fence",block),$"{block} is a gate and no fence");
            Same(Material.Placed("gate",block,side),stands,$"{block} is put down across the way to the {side}");
            check(Material.Stands("gate",stands) && Material.Stands("gate",stands.Replace("closed","opened")),$"{stands} counts as a gate, open or not");
        }
        // A bed in a yard that is fenced all around. Nobody can put it there once the fence stands, and there is no way in but the gate.
        var yard=Plan.Read("""{"name":"yard","signs":{"f":"fence","G":"gate south","B":"bed north"},"levels":[["fffff","f.\".f","f.B.f","f...f","ffGff"]]}""");
        for (int turn=0;turn<4;turn++)
        {
            var lawn=new Field(); var fenced=yard.Turned(turn);
            string undone=lawn.Build(fenced);
            check(undone==null,undone==null ? $"a fenced yard turned {turn} times can be built" : $"a fenced yard turned {turn} times leaves {undone}");
            var gate=fenced.Pieces.First(p=>p.Role=="gate");
            check(Ways.Sides(fenced.Pieces.First(p=>p.Role=="bed").At).Any(c=>lawn.Reach(new(-3,0,-3),c)),$"and one gets to its bed, through the gate to the {gate.Side}");
        }

        // The plans of the mod
        foreach (var file in Directory.GetFiles(folder,"*.json"))
        {
            var plan=Plan.Read(File.ReadAllText(file));
            for (int turn=0;turn<4;turn++)
            {
                var site=new Field();
                string left=site.Build(plan.Turned(turn));
                check(left==null,left==null ? $"{plan.Name} turned {turn} times can be built. {site.Steps} walks" : $"{plan.Name} turned {turn} times leaves {left}");
                foreach (var bed in plan.Turned(turn).Pieces.Where(p=>p.Role=="bed"))
                    check(Ways.Sides(bed.At).Any(c=>site.Reach(new(-3,0,-3),c)),$"{plan.Name} turned {turn} times has a bed that someone can get into");
                Same(plan.Turned(turn).Front.Intersect(plan.Turned(turn).Floor).Count(),0,$"{plan.Name} turned {turn} times has its door towards free ground");
            }
            // Real ground. The house itself always stands on a level place.
            var door=plan.Front[1];
            int wall=plan.Floor.Min(c=>c.X);
            string On(System.Func<int,int> beside) => new Field((x,_)=>x<wall ? beside(wall-x) : 0).Build(plan,door);
            Same(On(_=>-1),null,$"{plan.Name} can stand beside a step");
            Same(On(away=>away>1 ? -9 : 0),null,$"{plan.Name} can stand near a cliff with one cell to walk on");
            // With blocks to stand on nothing beside the wall is any trouble.
            foreach (var (what,ground) in new (string,System.Func<int,int>)[] {("a drop",_=>-2),("a cliff",_=>-20),("a ditch",away=>away==1 ? -2 : 0),("a bank",_=>2)})
                Same(On(ground),null,$"{plan.Name} can stand right at {what}");
        }

        // #560. Builders see through water and put parts into it (e.g. iron fence bars across a 2-deep brook) without walking in water.
        {
            check(Material.Fits("fence","ironfence-base-ew"),"iron fence fits the fence role");
            Same(Material.Placed("fence","ironfence-base-ew","north"),"ironfence-base-empty","iron fence places as empty variant");
            Same(Material.Lying("fence","ironfence-base-empty"),"ironfence-base-ew","iron fence lies in a chest as ew variant");
            var grate=Plan.Read("""{"name":"brook grate","signs":{"f":"fence"},"levels":[[".fffffffff."],[".fffffffff."],["..........."]],"ground":["..........."],"exit":[0,2,0],"way":"west"}""");
            Fill Brook(Cell c)
            {
                if (c.X is >=1 and <=9 && c.Y is 0 or 1 && c.Z is >=-3 and <=3) return new(false,float.NaN,false,true); // 9-wide, 2-deep brook.
                if (c.X is >=0 and <=10 && c.Y==2 && c.Z==-1) return new(false,1); // Plank bridge right above the water.
                if (c.Y<0) return new(false,1); // Solid bed everywhere.
                if (c.X is <1 or >9 && c.Y is 0 or 1) return new(false,1); // Dry banks up to walking surface y=2.
                return new(true,float.NaN);
            }
            check(float.IsNaN(new Ground(Brook).Feet(new Cell(5,0,0))),"villagers cannot walk or stand in brook water");
            var floating=new Construction(Brook,(_,_,from)=>Construction.Around(grate,Brook,Array.Empty<Piece>(),from));
            check(!floating.Ready(new[] {new Piece(new(5,1,0),"fence")}).Any(),"water alone does not support a floating bar");
            var waterWork=new Rehearsal(Brook,(fill,more,from)=>Construction.Around(grate,fill,more,from));
            var stuck=waterWork.Build(grate,grate.Front[1],out int left);
            check(stuck==null && left==0,$"all 18 bars across a 9-wide 2-deep brook can be built from the planks above (stuck={stuck}, left={left})");
        }

        string rootDir=Path.GetDirectoryName(folder.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar))!;
        string livePlans=Path.GetFullPath(Path.Combine(rootDir,"..","..","..","..","tests","live","Site","assets","kinandcraft","config","villagerplans"));

        // #578. Farm fold materials and live test plans (grand-hall & farm-fold) build across all 4 rotations.
        {
            check(Material.Fits("fence","wattle-sticks-ew-free"),"wattle fence fits fence");
            Same(Material.Placed("fence","wattle-sticks-ew-free","north"),"wattle-sticks-empty-free","wattle fence places as empty");
            Same(Material.Lying("fence","wattle-sticks-empty-free"),"wattle-sticks-ew-free","wattle fence lies as ew");
            check(Material.Fits("flatroof","hay-normal-ud") && Material.Placed("flatroof","hay-normal-ud","north")=="hay-normal-ns","hay fits flatroof");
            check(Material.Fits("flatroof","soil-medium-none") && Material.Placed("flatroof","soil-medium-none","north")=="soil-medium-none","soil fits flatroof");
            check(Material.Fits("parapet","drystonefence-granite-ew-free") && Material.Placed("parapet","drystonefence-granite-ew-free","north")=="drystonefence-granite-empty-free","drystone fence fits parapet");
            check(Material.Fits("henbox","henbox") && Material.Fits("trough","trough-genericwood-small-ns") && Material.Fits("stairs","plankstairs-oak-up-north-free"),"henbox, small trough, and plank stairs fit");
            check(Directory.Exists(livePlans),"live test plans directory found");
            foreach (string name in new[] {"grand-hall.json","farm-fold.json","aslant-wall.json"})
            {
                string path=Path.Combine(livePlans,name);
                check(File.Exists(path),$"live test plan {name} found");
                var lp=Plan.Read(File.ReadAllText(path));
                for (int turn=0;turn<4;turn++)
                {
                    var rotated=lp.Turned(turn);
                    if (name=="farm-fold.json")
                    {
                        var trough=rotated.Pieces.Single(p=>p.Role=="trough");
                        Same(Material.Placed("trough","trough-genericwood-small-ns",trough.Side),turn%2==0 ? "trough-genericwood-small-ns" : "trough-genericwood-small-we",$"farm-fold trough turns on turn {turn}");
                    }
                    var site=new Field();
                    string left=site.Build(rotated);
                    check(left==null,left==null ? $"{lp.Name} turned {turn} times can be built" : $"{lp.Name} turned {turn} times leaves {left}");
                }
            }
        }

        // #706. A builder stopped on the cell of the next wall log relocates their return exit to the nearest clear cell to the front, even with a boulder on the front cell.
        {
            var angledWall=Plan.Read(File.ReadAllText(Path.Combine(livePlans,"aslant-wall.json"))).Moved(new(10,0,10));
            Ways WallWays(Func<Cell,Fill> fill,IEnumerable<Piece> more,Cell start) => Construction.Around(angledWall,fill,more,start);

            string SimulateWall(bool relocate,bool boulderFront,Cell startCell)
            {
                var placed=new HashSet<Cell>();
                Fill Terrain(Cell c)
                {
                    if (placed.Contains(c)) return new(false,1);
                    if (boulderFront && c==angledWall.Front[1]) return new(false,float.NaN);
                    return c.Y<angledWall.Corner.Y ? new(false,1) : new(true,float.NaN);
                }
                var missing=angledWall.Pieces.ToList();
                var work=new Construction(Terrain,WallWays);
                var exit=relocate ? work.Exit(startCell,angledWall.Front[1],missing) : startCell;
                var me=startCell;
                while (missing.Count>0)
                {
                    if (work.Next(me,missing,exit) is not { } move) break;
                    me=move.From;
                    foreach (var t in move.What.Takes()) placed.Add(t);
                    missing.Remove(move.What);
                }
                return missing.Count==0 && new Construction(Terrain,WallWays) is var fin && WallWays(Terrain,Array.Empty<Piece>(),me).To(exit)!=null ? null : $"left {missing.Count} at exit {exit}";
            }

            var stopInLog=new Cell(angledWall.Corner.X,0,angledWall.Corner.Z); // Log column (0,0) directly beside Front[1] = (1,0).
            check(SimulateWall(false,true,stopInLog)!=null,"#706 baseline with exit on log cell gets stuck on aslant wall");
            check(SimulateWall(true,false,stopInLog)==null,"#706 relocated exit completes aslant wall when front is clear");
            check(SimulateWall(true,true,stopInLog)==null,"#706 relocated exit completes aslant wall when loose boulder blocks front cell");

            // #876. Somebody else digs a pit where the builder began. From then on no part may come, until they return to another place.
            var pit=new Cell(6,0,6); bool dug=false;
            var beside=new Construction(c=>dug && c.X==pit.X && c.Z==pit.Z && c.Y>=-4 ? new(true,float.NaN) : c.Y<angledWall.Corner.Y ? new(false,1) : new(true,float.NaN),WallWays);
            var stands=new Cell(8,0,8);
            check(beside.Returns(stands,pit) && beside.Next(stands,angledWall.Pieces,pit)!=null,"#876 on whole ground they get back to where they began, and the next part can come");
            dug=true;
            check(!beside.Returns(stands,pit) && beside.Next(stands,angledWall.Pieces,pit)==null,"#876 with a pit there they do not get back, and no part can come");
            var instead=beside.Exit(stands,angledWall.Front[1],angledWall.Pieces);
            check(instead!=pit && beside.Returns(stands,instead) && beside.Next(stands,angledWall.Pieces,instead)!=null,$"#876 from another place they go on (instead={instead})");

            var boulderWork=new Construction(c=>c==angledWall.Front[1] ? new(false,float.NaN) : c.Y<angledWall.Corner.Y ? new(false,1) : new(true,float.NaN),WallWays);
            var picked=boulderWork.Exit(stopInLog,angledWall.Front[1],angledWall.Pieces);
            check(picked!=stopInLog && picked!=angledWall.Front[1] && Math.Abs(picked.X-angledWall.Front[1].X)+Math.Abs(picked.Z-angledWall.Front[1].Z)==1,
                $"#706 picks distance-1 clear neighbor around boulder at front (picked={picked}, front={angledWall.Front[1]})");

            // Upper-log clearance check (headroom at me.Y + 1) and dig clearance check (footing at me.Y - 1).
            var upperOnly=new[] {new Piece(stopInLog with {Y=1},"palisade")};
            var pickedUpper=boulderWork.Exit(stopInLog,angledWall.Front[1],upperOnly);
            check(pickedUpper!=stopInLog && pickedUpper!=angledWall.Front[1],$"#706 relocates exit when upper missing piece occupies head cell ({pickedUpper})");

            var digUnder=new[] {new Piece(stopInLog with {Y=-1},"dig")};
            var pickedDig=boulderWork.Exit(stopInLog,angledWall.Front[1],digUnder);
            check(pickedDig!=stopInLog && pickedDig!=angledWall.Front[1],$"#706 relocates exit when missing dig removes standing block ({pickedDig})");

            // Floor-in-dip clearance (missing p.Floor fills me) and walkable-Goes clearance (razing slab/lowroof at me over air).
            var floorAtMe=new[] {new Piece(stopInLog,"woodfloor")};
            var pickedFloor=boulderWork.Exit(stopInLog,angledWall.Front[1],floorAtMe);
            check(pickedFloor!=stopInLog && pickedFloor!=angledWall.Front[1],$"#706 relocates exit when missing floor fills stopping cell ({pickedFloor})");

            var flatFloorWork=new Construction(c=>c.Y<angledWall.Corner.Y ? new(false,1) : new(true,float.NaN),WallWays);
            var normalFloor=new[] {new Piece(stopInLog with {Y=-1},"woodfloor")};
            Same(flatFloorWork.Exit(stopInLog,angledWall.Front[1],normalFloor),stopInLog,"#706 keeps flat-ground stopping cell unchanged when floor goes beneath feet");

            var slabPos=new Cell(angledWall.Corner.X+1,0,angledWall.Corner.Z-1);
            var slabWork=new Construction(c=>c==slabPos ? new(false,.5f) : c.X==slabPos.X && c.Z==slabPos.Z && c.Y<0 ? new(true,float.NaN) : c.Y<angledWall.Corner.Y ? new(false,1) : new(true,float.NaN),WallWays);
            var razeSlab=new[] {new Piece(slabPos,Growth.Role,"","lowroof")};
            var pickedSlab=slabWork.Exit(slabPos,angledWall.Front[1],razeSlab);
            check(pickedSlab!=slabPos && Math.Abs(pickedSlab.X-angledWall.Front[1].X)+Math.Abs(pickedSlab.Z-angledWall.Front[1].Z)<=1,
                $"#706 relocates exit off walkable razed slab over pit ({pickedSlab})");

            // Control: standing on an already clear cell returns me unchanged without relocation.
            var clearSpot=new Cell(angledWall.Corner.X+2,0,angledWall.Corner.Z);
            Same(boulderWork.Exit(clearSpot,angledWall.Front[1],angledWall.Pieces),clearSpot,"#706 keeps clear standing cell unchanged");
        }
    }
}
