using VillageSample;

// #320. A mine that everybody can walk down and up in.
static class MineTests
{
    // Rock below the ground, with ore, water and holes in it.
    sealed class Land
    {
        readonly Func<int,int,int> top; // Where somebody stands on the ground.
        internal readonly HashSet<Cell> Ore=new(), Wet=new(), Dug=new(), Firm=new(), Lamps=new();
        Ground ground; // It remembers what it has seen, so there is a new one for every moment.
        internal Land(Func<int,int,int> top) { this.top=top; }
        internal int? Level(int x,int z) => top(x,z);
        internal Vein There(Cell c) => Dug.Contains(c) || c.Y>=top(c.X,c.Z) ? Vein.Open : Firm.Contains(c) ? Vein.Firm : Ore.Contains(c) ? Vein.Ore : Vein.Rock;
        bool May(Cell c) => !Enumerable.Range(-1,3).SelectMany(x=>Enumerable.Range(-1,3).SelectMany(y=>Enumerable.Range(-1,3).Where(z=>Math.Abs(x)+Math.Abs(y)+Math.Abs(z)<=1).Select(z=>new Cell(c.X+x,c.Y+y,c.Z+z)))).Any(Wet.Contains);
        internal Shaft.Cut? Next(Shaft way,out string end) => way.Next(There,May,c=>There(c)!=Vein.Open,out end);
        IEnumerable<Ways.Link> Links(Cell c)
        {
            foreach (var side in Ways.Sides(c)) if (ground.Step(c,ground.Feet(c),side.X-c.X,side.Z-c.Z) is { } next) yield return new(next);
        }
        internal bool Walks(Cell a,Cell b)
        {
            ground=new(c=>Lamps.Contains(c) ? new(false,float.NaN,true) : There(c)==Vein.Open ? new(true,float.NaN) : new(false,1));
            return new Ways(a,Links,12000).To(b)!=null && new Ways(b,Links,12000).To(a)!=null;
        }
        // Dig all of it, and look at every moment whether they can get there and home again.
        internal (int Rock,int Ore,string End) Work(Shaft way,Action<bool,string> check)
        {
            int rock=0, ore=0; bool walks=true, reach=true, holds=true;
            while (Next(way,out string end) is var cut)
            {
                if (cut is not { } go) { check(walks,"they can walk down and up again at every moment"); check(reach,"and reach what they dig"); check(holds,"and no step hangs in the air"); return (rock,ore,end); }
                walks&=Walks(way.At(0),way.At(go.From));
                var stand=way.At(go.From);
                reach&=Math.Abs(go.What.X-stand.X)+Math.Abs(go.What.Z-stand.Z)<=2*Shaft.Arm && !Enumerable.Range(0,go.From+1).Any(n=>way.At(n) with {Y=way.At(n).Y-1}==go.What);
                if (There(go.What)==Vein.Ore) ore++; else rock++;
                Dug.Add(go.What);
                // #353. A block with nothing around it breaks.
                holds&=Enumerable.Range(0,way.Places+1).Select(n=>way.At(n) with {Y=way.At(n).Y-1}).All(s=>There(s)==Vein.Open || new[] {s with {X=s.X+1},s with {X=s.X-1},s with {Z=s.Z+1},s with {Z=s.Z-1},s with {Y=s.Y-1},s with {Y=s.Y+1}}.Any(c=>There(c)!=Vein.Open));
                if (go.From>0 && Shaft.Lit(go.From-1)) Lamps.Add(way.Lamp(go.From-1)); // They hang up a torch behind them.
                if (rock+ore>2000) break;
            }
            check(false,"a mine ends some day");
            return default;
        }
    }

    internal static void Run(Action<bool,string> check)
    {
        bool All(int x,int z) => true;
        var flat=new Land((x,z)=>100);
        for (int x=-4;x<=4;x++) for (int z=-4;z<=4;z++) if (x*x+z*z<=16) flat.Ore.Add(new(x,95,z)); // A disc of ore, as the game makes them.
        int under=flat.Ore.Count;
        var way=Shaft.Find((0,0),4,9,8,flat.Level,flat.Level,All);
        check(way.Mouth.Y==100 && Math.Abs(way.Mouth.X)+Math.Abs(way.Mouth.Z)==4 && way.At(4)==new Cell(0,96,0),"the stairway goes under the ore that lay on the ground");
        var (rock,ore,end)=flat.Work(way,check);
        check(end=="worked out" && ore>under*2/3 && rock is >30 and <70,$"they bring out most of the ore: {ore} of {under}, and {rock} blocks of rock");
        check(flat.Dug.All(c=>c.Y<100) && way.Room(9).All(c=>flat.There(c)==Vein.Open),"and nothing that was not in the ground");

        // Slopes: into the hill, and not out of it on the other side.
        var hill=new Land((x,z)=>100+Math.Max(0,x/2));
        var into=Shaft.Find((0,0),0,6,16,hill.Level,hill.Level,All);
        check(into!=null && into.Dx>=0,"not down the hill"); 
        check(hill.Work(into,check).End=="worked out","and a hill is no trouble");
        check(Shaft.Find((0,0),0,6,16,(x,z)=>100-Math.Max(Math.Abs(x),Math.Abs(z)),(x,z)=>100-Math.Max(Math.Abs(x),Math.Abs(z)),All)==null,"nobody digs on a hilltop, where they would come out again");
        check(Shaft.Find((0,0),4,9,8,flat.Level,flat.Level,(x,z)=>x!=2 && x!=-2 && z!=2 && z!=-2)==null,"nobody digs under a house");
        check(Shaft.Find((0,0),4,9,8,(x,z)=>x>1 ? null : 100,(x,z)=>x>1 ? null : 100,(x,z)=>true) is { } dry && dry.Ground.All(c=>c.X<=1),"or towards the water");
        // Trees everywhere but on a clearing of four by four.
        check(Shaft.Find((3,3),4,9,8,(x,z)=>x is >=-2 and <=2 && z is >=0 and <=5 ? 100 : null,(x,z)=>100,(x,z)=>true) is { Dx: 1 } wood && wood.Mouth.X is >=-1 and <=0,"in a wood they go in where it is open, and then on below the trees");

        // #353. Ore on all sides of the stairway, and a cave below that.
        foreach (int low in new[] {97,96,95,94,93})
        {
            var rich=new Land((x,z)=>100); for (int x=-9;x<=9;x++) for (int z=-9;z<=9;z++) { for (int y=low;y<100;y++) rich.Ore.Add(new(x,y,z)); rich.Dug.Add(new(x,low-1,z)); }
            check(rich.Work(way,check).Ore>20,"they dig ore above a cave, "+(100-low)+" deep");
        }

        // What they meet below.
        var lake=new Land((x,z)=>100); lake.Wet.Add(way.At(6));
        check(lake.Work(way,check) is { End: "no way on" } && !lake.Dug.Contains(way.At(6) with {Y=way.At(6).Y+1}),"they stop before the water comes in");
        var cave=new Land((x,z)=>100); cave.Dug.Add(way.At(7) with {Y=way.At(7).Y-1});
        check(cave.Work(way,check) is { End: "a cave" } && !cave.Dug.Contains(way.At(7)),"and where the ground ends");
        var hard=new Land((x,z)=>100); hard.Firm.Add(way.At(5));
        check(hard.Work(way,check).End=="no way on","and where their pickaxe is no use");
        // Gravel above the ore on one side. Nobody goes in below it, and a little beside it there is a way.
        var loose=new Land((x,z)=>100); for (int x=-9;x<=0;x++) for (int z=-9;z<=9;z++) loose.Firm.Add(new(x,98,z));
        bool Clear(Cell c) => loose.There(c)!=Vein.Firm;
        check(Shaft.Find((0,0),4,9,8,loose.Level,loose.Level,All,Clear) is { } round && Enumerable.Range(1,9).All(n=>round.Room(n).All(Clear)) && Math.Abs(round.At(4).X)<=2 && Math.Abs(round.At(4).Z)<=2,"they go in beside the gravel");
        // #352. A cave in the way, and they see to it that they do not come out in it.
        var hollow=new Land((x,z)=>100); for (int x=-9;x<=0;x++) for (int z=-9;z<=9;z++) for (int y=94;y<=96;y++) hollow.Dug.Add(new(x,y,z));
        bool Floor(Cell c) => hollow.There(c)!=Vein.Open;
        check(Shaft.Find((0,0),4,9,8,hollow.Level,hollow.Level,All) is { } falls && hollow.Next(falls with {Long=0},out string open)!=null && !Enumerable.Range(1,9).All(n=>Floor(falls.At(n) with {Y=falls.At(n).Y-1})),"without looking they would come out in a cave");
        check(Shaft.Find((0,0),4,9,8,hollow.Level,hollow.Level,All,null,Floor) is { } past && Enumerable.Range(1,9).All(n=>Floor(past.At(n) with {Y=past.At(n).Y-1})) && Math.Abs(past.At(4).X)<=6 && Math.Abs(past.At(4).Z)<=6,"they go down beside the cave");
        // Then they come at the same ore from another side, but not for ever.
        Pit Pit(Shaft m,string end,int down) => new(new(m.Mouth.X,m.Mouth.Y,m.Mouth.Z,0),m.Dx,m.Dz,m.Deep,m.Long,new(0,100,0,0),end,down);
        var pits=new Pits(new Site[] {new(0,100,0,0)},new[] {Pit(way,"no way on",4)});
        check(pits.Untried.Any() && Shaft.Find((0,0),4,9,8,hard.Level,hard.Level,(x,z)=>pits.Free(x,z,pits.Ore[0])) is { } other && (other.Dx,other.Dz)!=(way.Dx,way.Dz) && hard.Work(other,(_,_)=>{}) is { End: "worked out", Ore: 0 },"they come from another side");
        check(!(pits with {All=new[] {Pit(way,null,0)}}).Untried.Any() && !(pits with {All=new[] {Pit(way,Shaft.Done,17)}}).Untried.Any() &&
            !(pits with {All=Enumerable.Repeat(pits.All[0],Pits.Tries).ToArray()}).Untried.Any() && !pits.Free(way.Mouth.X,way.Mouth.Z),"but not while they dig there, not when it is worked out, and not for ever");
        check(Enumerable.Range(0,17).Where(Shaft.Lit).SequenceEqual(new[] {4,9,14}),"a torch every five steps");
        check(Enumerable.Range(1,16).All(n=>!way.Room(n).Contains(way.Front(n)) && way.Front(n-1)==way.At(n) with {Y=way.At(n-1).Y}),"they stand in front of what they dig");

        // The order.
        var note=OrderNote.Load(new OrderNote("potter",Guid.NewGuid().ToString("N"),"dig",new() {["tools"]=new(1,3,0,0),["patch"]=new(9,3,0,0),["store"]=new(2,3,0,0)},new())
            {Slots=Array.Empty<int>(),Carries=new[] {new Parcel("game:stone",36,"stones"),new Parcel("game:pickaxe-copper",1,"copper pickaxe")}}.Save());
        check(note is { Mines: true, Aside: true } && note.Job.Procedure=="mining" && note.Home(0,"game:pickaxe-copper")==("tools",-1) && note.Home(1,"game:stone-granite")==("store",-1),"after a break the pickaxe goes back to the tools and the stones into the store");
        check(!new OrderNote("potter",note.Ticket,"gather",new() {["patch"]=new(9,3,0,0),["store"]=new(2,3,0,0)},new()) {Carries=note.Carries}.Mines,"whoever picks something up needs no pickaxe");
    }
}
