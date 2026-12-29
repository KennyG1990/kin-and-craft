using VillageSample;

// #287. Builders make the ground level before they build. Nothing of the earth is made or lost.
static class GroundTests
{
    // A hut of three by three with a door to the south, and a floor of boards inside.
    static Plan Hut()
    {
        var pieces=new List<Piece>();
        for (int y=0;y<2;y++)
            for (int x=0;x<3;x++) for (int z=0;z<3;z++)
                if ((x,z)!=(1,1) && (x,z)!=(1,2)) pieces.Add(new(new(x,y,z),"wall"));
        pieces.Add(new(new(1,0,2),"door","south"));
        pieces.Add(new(new(1,-1,1),"woodfloor"));
        pieces.Add(new(new(1,-1,2),"woodfloor"));
        return Plan.Read(Plan.Draw("hut",pieces.ToArray(),from x in Enumerable.Range(0,3) from z in Enumerable.Range(0,3) select new Cell(x,0,z),new(1,0,2)));
    }

    internal static void Run(Action<bool,string> check)
    {
        var hut=Hut();
        var none=Array.Empty<(int,int)>();
        List<Plots.Plot> Find(System.Func<int,int,int?> land,bool digs=true,int deep=3) => Plots.Find(hut,(0,0),12,land,none,soft:digs ? (_,_)=>deep : null);

        // On level ground nobody touches the earth.
        check(Find((x,z)=>5).All(p=>p.Moved==0) && Find((x,z)=>5).SequenceEqual(Find((x,z)=>5,false)),"level ground stays as it is");
        // A field that is not level anywhere: every third row has a ridge.
        int? Ridges(int x,int z) => (x%3+3)%3==0 ? 6 : 5;
        check(Find(Ridges,false).Count==0 && Find(Ridges).Count>0,"a ridged field has room for a hut when somebody levels it");
        check(Find(Ridges,deep:0).Count==0 || Find(Ridges,deep:0).All(p=>Dig(p,Ridges)==0),"nobody digs in rock");
        check(Find((x,z)=>5+4*((x%3+3)%3==0 ? 1 : 0)).Count==0,"nobody takes away a ridge that is four blocks high");
        check(Find((x,z)=>5*x).Count==0,"nobody builds on a steep slope");
        // A level place a few steps away is better than work.
        check(Find((x,z)=>x is >-3 and <9 ? 5 : Ridges(x,z))[0].Moved==0,"a level place close by comes first");
        // Nobody lives on a cliff that the others cannot climb, as long as there is another place.
        int? Cliff(int x,int z) => x>-8 ? 9 : 5;
        check(Find(Cliff)[0].Corner.X>-8 && Plots.Find(hut,(0,0),24,Cliff,none,soft:(_,_)=>3,reached:c=>c.X<=-8)[0].Corner.X<-8,"the others can walk to the door");
        check(Plots.Find(hut,(0,0),12,(x,z)=>5,none,reached:_=>false).Count>0,"a place that nobody can walk to is better than none");
        // A lake beside it does not run in. They have to dig wherever they build, and closest to the middle would be the shore.
        int? Shore(int x,int z) => x>3 ? null : (z%3+3)%3==0 ? 6 : 5;
        var shore=Find(Shore);
        check(shore.Count>3 && shore.All(p=>Dig(p,Shore)>0),"there is something to dig at the lake");
        foreach (var p in shore)
            foreach (var c in Pieces(p,Shore).Where(c=>c.Digs))
                check(Ways.Sides(c.At).All(s=>Shore(s.X,s.Z)!=null),"no water runs into what they dig");
        check(Plots.Find(hut,(0,0),12,Ridges,none,soft:(_,_)=>new(3,false))[0].Moved==Find(Ridges)[0].Moved,"sand is dug away like earth");
        double Rough(bool fills) => Plots.Find(hut,(0,0),12,(x,z)=>5+(x*7+z*5&3)/2-(x*3+z*11&7)/6,none,soft:(_,_)=>new(3,fills))[0].Cost;
        check(Rough(false)>Rough(true),"but it fills no hollow");

        int Dig(Plots.Plot p,System.Func<int,int,int?> land) => Pieces(p,land).Count(c=>c.Digs);
        Piece[] Pieces(Plots.Plot p,System.Func<int,int,int?> land)
        {
            var there=hut.Turned(p.Turn).Moved(p.Corner);
            return there.Levelled(Plots.Ground(there,land)).Pieces.Where(q=>q.Ground).ToArray();
        }

        // Rough land, drawn at random: hills of up to two blocks. Everything that is found can be built, and is level then.
        int found=0, before=0, moved=0;
        for (int seed=0;seed<40;seed++)
        {
            var draw=new Random(seed); var bumps=Enumerable.Range(0,45).Select(_=>(X:draw.Next(-14,15),Z:draw.Next(-14,15),R:draw.Next(2,5),H:draw.Next(2)==0 ? 1 : -1)).ToArray();
            int? Land(int x,int z) => 20+Math.Clamp(bumps.Where(b=>(b.X-x)*(b.X-x)+(b.Z-z)*(b.Z-z)<=b.R*b.R).Sum(b=>b.H),-2,2);
            before+=Find(Land,false).Count>0 ? 1 : 0;
            if (Find(Land).FirstOrDefault() is not { Corner.Y: >0 } p) continue;
            found++; moved+=p.Moved;
            var there=hut.Turned(p.Turn).Moved(p.Corner);
            var ground=Plots.Ground(there,Land);
            var plan=there.Levelled(ground);
            check((ground?.Length ?? 0)==p.Moved,"they know beforehand how much earth it is");
            check(plan.Floor.SequenceEqual(there.Floor) && plan.Front.SequenceEqual(there.Front) && plan.Space.ToHashSet().SetEquals(there.Space) && plan.Pieces.Take(there.Pieces.Length).SequenceEqual(there.Pieces),"the hut itself stays the same");
            // They go through it in their head, as they do in the game.
            var earth=(from x in Enumerable.Range(-20,41) from z in Enumerable.Range(-20,41) from y in Enumerable.Range(10,Land(x,z).Value-10) select new Cell(x,y,z)).ToHashSet();
            var work=new Rehearsal(c=>c.Y<10 || earth.Contains(c) ? new(false,1) : new(true,float.NaN),(f,more,from)=>Walks(f,more,from,plan.Corner));
            check(work.Build(plan,plan.Front[1],out int left)==null,$"land {seed}: all of it can be done, {left} left");
            check(work.Order.Where(n=>n>=0).Order().SequenceEqual(Enumerable.Range(0,plan.Pieces.Length)),"every part once");
            var stages=work.Order.Where(n=>n>=0).Select(n=>plan.Pieces[n].Stage).ToArray();
            check(stages.SequenceEqual(stages.Order()),"first they dig, then they fill up, and then they build");
            foreach (var q in work.Order.Where(n=>n>=0).Select(n=>plan.Pieces[n]).Where(q=>q.Ground))
                if (q.Digs) check(!earth.Contains(q.At with {Y=q.At.Y+1}) && earth.Remove(q.At),"they dig from the top");
                else check(earth.Contains(q.At with {Y=q.At.Y-1}) && earth.Add(q.At),"what they fill in lies on something");
            int y0=plan.Corner.Y;
            check(plan.Floor.Concat(plan.Front).All(c=>!earth.Contains(c) && earth.Contains(c with {Y=y0-1})),"the ground under the hut is level and firm");
            // The numbers survive being saved.
            var house=new Building(Guid.NewGuid().ToString("N"),"home",Guid.NewGuid().ToString("N"),new(p.Corner.X,p.Corner.Y,p.Corner.Z,0),p.Turn,new()) {Order=work.Order,Ground=ground};
            house=System.Text.Json.JsonSerializer.Deserialize<Building>(System.Text.Json.JsonSerializer.Serialize(house));
            check(house.Ordered(there.Levelled(house.Ground)) && house.InOrder(there.Levelled(house.Ground)).SequenceEqual(work.Order.Where(n=>n>=0).Select(n=>plan.Pieces[n])),"the order is the same after a restart");
        }
        check(found>before+15,$"{found} of 40 rough lands have room now, and {before} before");
        Console.WriteLine($"     {found} of 40 rough lands have room for a hut instead of {before}, with {moved/Math.Max(1,found)} blocks of earth each");

        // What they take along: earth out of the chest, unless they are about to dig it out themselves.
        var needs=new[] {new Piece(new(0,1,0),"dig"),new Piece(new(1,-1,0),"earth"),new Piece(new(2,-1,0),"earth"),new Piece(new(0,0,0),"wall")};
        Load Take(params (string Code,int Count)[] chest) => Load.Of(needs,new Dictionary<string,string>(),chest.ToDictionary(c=>c.Code,c=>c.Count),_=>64);
        check(Take(("cobblestone-granite",1)) is { Goods.Count: 0 } dry && dry.Lacks.GetValueOrDefault("earth")==1,"they dig first, and say how much earth is missing after that");
        check(Take(("cobblestone-granite",1),("soil-medium-none",2)) is { Lacks.Count: 0 } full && full.Goods["soil-medium-none"]==2 && full.Goods["cobblestone-granite"]==1 && !full.Used.ContainsKey("earth"),"earth and walls come along together");
        check(Take(("cobblestone-granite",1),("packeddirt",2)) is { } packed && packed.Goods.GetValueOrDefault("packeddirt")<2 && packed.Lacks.Count==0,"what they dig out comes before packed dirt");
        check(Load.Of(needs,new Dictionary<string,string>(),new Dictionary<string,int> {["cobblestone-granite"]=1},_=>64,soil:0).Lacks.GetValueOrDefault("earth")==2,"sand that they dig out does not count as earth");
        check(Load.For(needs[1],new Dictionary<string,int> {["packeddirt"]=9,["soil-high-none"]=1},new Dictionary<string,string>())=="soil-high-none","loose earth goes in before packed dirt");
        check(Material.Fits("earth","soil-low-none") && Material.Fits("earth","packeddirt") && !Material.Fits("earth","soil-low-normal") && !Material.Fits("earth","sand-granite"),"sand would run away");
        check(Load.For(needs[1],new Dictionary<string,int> {["soil-high-none"]=1},new Dictionary<string,string>())=="soil-high-none" && Load.For(needs[0],new Dictionary<string,int>(),new Dictionary<string,string>())==null,"what they dug out goes where it is too low");
        // #853. They know what everything waits for. As long as they dig themselves nothing waits for earth.
        check(Load.Of(needs,new Dictionary<string,string>(),new Dictionary<string,int> {["cobblestone-granite"]=1},_=>64,soil:0).First=="earth" && Take(("cobblestone-granite",1)).First==null && Take(("soil-medium-none",2)).First=="wall" && Take(("cobblestone-granite",1),("soil-medium-none",2)).First==null,"they know which part everything waits for");
        check(Take().Wanting(c=>c).Contains("1 block of earth to level the ground such as soil"),"they say what they need");
    }

    static Ways Walks(System.Func<Cell,Fill> fill,IEnumerable<Piece> more,Cell start,Cell corner)
    {
        var ground=new Ground(fill);
        var open=more.Where(p=>p.Opens).ToDictionary(p=>p.At,p=>p.Side is "north" or "south");
        IEnumerable<Ways.Link> Links(Cell c)
        {
            foreach (var side in Ways.Sides(c).Where(s=>Math.Abs(s.X-corner.X)<10 && Math.Abs(s.Z-corner.Z)<10))
                if (ground.Step(c,ground.Feet(c),side.X-c.X,side.Z-c.Z) is { } next) yield return new(next);
                else if (open.TryGetValue(side,out bool along) && along==(side.X==c.X)) yield return new(new(2*side.X-c.X,c.Y,2*side.Z-c.Z),2,side);
        }
        return new(start,Links,4000);
    }
}
