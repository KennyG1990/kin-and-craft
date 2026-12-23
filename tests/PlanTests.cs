using VillageSample;

// #163. Every plan can be built by one person on foot, whichever way it is turned.
static class PlanTests
{
    // A field with nothing on it. The ground is flat, or as high as the test says.
    sealed class Field
    {
        readonly Rehearsal work;
        internal int Steps => work.Walks;
        internal Field(System.Func<int,int,int> ground=null) => work=new(c=>c.Y<(ground?.Invoke(c.X,c.Z) ?? 0) ? new(false,1) : new(true,float.NaN),From);
        // Up to 6 cells around the plan, and through its doors.
        static Ways From(System.Func<Cell,Fill> fill,IEnumerable<Piece> more,Cell start)
        {
            var ground=new Ground(fill);
            var open=more.Where(p=>p.Role=="door").ToDictionary(p=>p.At,p=>p.Side is "north" or "south");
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
        Load Take(Plan plan,string chest,Dictionary<string,string> used=null) => Load.Of(plan.Pieces,used ?? new(),Chest(chest),code=>code.StartsWith("cobble") ? 4 : 64);
        var hut=Of("#D#",">\"|","|>|");
        var all=Take(hut,"cobblestone-granite:9 planks-oak-ud:3 door-solid-oak:1 slantedroofing-thatch-east-free:9 slantedroofingridge-thatch-ns-free:9");
        Same(Goods(all),"cobblestone-granite:2 door-solid-oak:1 slantedroofing-thatch-east-free:2 slantedroofingridge-thatch-ns-free:3","the builder takes what the whole hut needs");
        Same(all.Lacks.Count,0,"nothing is missing then");
        var poor=Take(hut,"cobblestone-granite:1 planks-oak-ud:1 slantedroofing-thatch-east-free:1 slantedroofingridge-slate-ns-free:9");
        Same(Goods(poor),"cobblestone-granite:1","nobody starts a level before the one below can be finished");
        Same(poor.Wanting(c=>c),"1 wall block (cobblestone-granite), 3 ridge blocks of the same material as the roof, 1 roof block (slantedroofing-thatch-east-free) and 1 solid door","the builder names all that is missing");
        Same(Goods(Take(Of("#"),"cobblestone-granite:1 planks-oak-ud:5",new() {["wall"]="cobblestone-granite"})),"cobblestone-granite:1","a wall goes on with what it is made of");
        Same(Goods(Take(Of(string.Join('/',Enumerable.Repeat("#####",8))),"cobblestone-granite:99")),"cobblestone-granite:24","nobody carries more than their pack holds");
        var dark=Plan.Read("""{"name":"dark","signs":{"o":"window"},"levels":[["oo"]]}""");
        Same(Goods(Take(dark,"glass-plain:1 cobblestone-granite:3")),"cobblestone-granite:1 glass-plain:1","windows are made of glass as long as there is some");
        Same(Goods(Take(dark,"cobblestone-granite:3")),"cobblestone-granite:2","without glass a wall takes its place");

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

        // What can come next
        var field=new Field();
        string Left(int count,int x,int y) => $"{count} pieces, such as {new Piece(new(x,y,0),"wall")}";
        Same(field.Build(Of("#","#","#","#","#","#","#","#","#")),Left(2,0,7),"nobody reaches higher than their arm");
        Same(new Field().Build(Of("...","...",".#.")),Left(1,1,2),"nothing floats");
        Same(new Field().Build(Of("###/#.#/###","###/#.#/###")),null,"someone who builds a wall around a place stays outside");
        var room=new Field();
        Same(room.Build(Of("#####/#b..#/#\"..#/##D##","#####/#...#/#...#/##\"##","#####/#####/#####/#####")),null,"a room is furnished before anyone leaves it");
        check(room.Reach(new(-3,0,-3),new(2,0,1)),"the door leads into the room");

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
            foreach (var (what,ground) in new (string,System.Func<int,int>)[] {("a drop",_=>-2),("a bank",_=>2),("a ditch",away=>away==1 ? -2 : 0)})
                check(On(ground) is { } left,$"{plan.Name} cannot stand right at {what}: {On(ground)}");
        }
    }
}
