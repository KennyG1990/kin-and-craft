using VillageSample;

// #277. Where people begin a village by themselves, how a camp is laid out, and who lives there.
static class WildsTests
{
    internal static void Run(Action<bool,string> check)
    {
        // Every world looks somewhere else, all around the place where players begin.
        foreach (int seed in new[] {1,-7,1234567,int.MinValue})
        {
            var spots=Enumerable.Range(0,Wilds.Most).Select(n=>Wilds.Spot(seed,n)).ToArray();
            check(spots.All(p=>Math.Sqrt((double)p.X*p.X+(double)p.Z*p.Z) is >=Wilds.Near-1 and <=1100),"not at the door of the players, and not at the end of the world");
            check(spots.Take(12).Select(p=>(p.X>0,p.Z>0)).Distinct().Count()==4,"in every direction");
            check(Wilds.Spot(seed,3)==Wilds.Spot(seed,3) && Wilds.Spot(seed,0)!=Wilds.Spot(seed+1,0),"the same world always looks at the same places");
        }

        // A meadow with a brook in the west and a wood in the east.
        Look Meadow(int x,int z) => x is <-30 and >-36 ? new(null,Water:true) : x>30 && (x*7+z*13)%5==0 ? new(100,Tree:true) : new(100);
        check(Wilds.Chops(1,0,0) && Wilds.Chops(0,-2,-1) && Wilds.Chops(-1,1,0) && !Wilds.Chops(0,-3,1) && !Wilds.Chops(0,2,1) && !Wilds.Chops(1,0,1) && !Wilds.Chops(0,-1,0),"a tree on a slope is felled from a little lower or higher, but not from under it");
        check(Wilds.Middle(Meadow,0,0,0) is { Y: 100 } found && Math.Abs(found.X)<=12 && Math.Abs(found.Z)<=12,"people live on a meadow by a brook");
        check(Wilds.Middle((x,z)=>new(null,Water:true),0,0,59)==null,"nobody lives on a lake");
        check(Wilds.Middle((x,z)=>Meadow(x,z) is var l && l.Ground!=null ? l with {Ground=100+x+z} : l,0,0,59)==null,"nobody lives on a steep slope");
        check(Wilds.Middle((x,z)=>x is >-20 and <0 && z is >-20 and <0 ? new(null,Built:true) : Meadow(x,z),0,0,0)==null,"nobody moves in where somebody has built");
        check(Wilds.Middle((x,z)=>x==3 && z==3 ? new(null,Built:true) : Meadow(x,z),0,0,0)!=null,"a ruin is no reason to go on");
        Look Dry(int x,int z) => Meadow(x,z) is { Water: true } ? new(100) : Meadow(x,z);
        check(Wilds.Middle(Dry,0,0,0)==null && Wilds.Middle(Dry,0,0,30)!=null,"without water only when there is nothing better");
        check(new[] {0,30,50,Wilds.Most-1}.All(n=>Wilds.Middle((x,z)=>x<-40 ? new(null,Water:true) : new(100),0,0,n,_=>5,out string none)==null && none=="no trees"),"nobody lives where no tree grows, however long they look");
        // #409. A wood at the edge of what they looked at is too far away when the only level ground lies on the other side.
        Look Beyond(int x,int z) => x>42 && (x*7+z*13)%5==0 ? new(100,Tree:true) : new(x<0 && x>-24 && Math.Abs(z)<30 ? 100 : 100+3*Math.Abs(x%2));
        check(Wilds.Middle(Beyond,0,0,50,_=>5,out string away)==null && away=="no trees" && Wilds.Middle((x,z)=>Beyond(-x,z) is var l && l.Tree ? l : Beyond(x,z),0,0,50,_=>5,out _) is { X: <0 },"trees count when they grow around the camp itself");
        check(Wilds.Middle(Meadow,0,0,0,at=>at.Y==100 ? 0 : 5,out string why)==null && why=="no room for a house","nobody lives where no house can stand");
        int? Bumps(int x,int z) => 100+((x+z)%2==0 ? 1 : 0);
        check(Wilds.Room((x,z)=>100,(x,z)=>3,(0,100,0))==5 && Wilds.Room(Bumps,(x,z)=>3,(0,100,0))==0,"a house needs room, and more than they can level is too much");
        check(Wilds.Room((x,z)=>x is >15 and <35 && z is >-12 and <12 ? 100+(x%9==0 ? 1 : 0) : x*x+z*z<100 ? 100 : null,(x,z)=>3,(0,100,0))>0,"a small field near the fire is enough for one");
        check(Wilds.Room((x,z)=>x*x+z*z<150 ? 100 : null,(x,z)=>3,(0,100,0))==0,"nobody builds on the fire and the beds");
        // #321.
        int? Ledge(int x,int z) => x*x+z*z<100 || x is >15 and <35 && z is >-12 and <12 ? 100 : null;
        int ledge=Wilds.Room(Ledge,(x,z)=>3,(0,100,0));
        check(ledge is >0 and <5 && Wilds.Middle(Meadow,0,0,0,_=>ledge,out why)==null && why==$"room for only {ledge} of 5 houses" && Wilds.Middle(Meadow,0,0,Wilds.Most-1,_=>1,out _)!=null,"a ledge for one or two houses is no place for a village, as long as there may be a better one");
        check(Wilds.Houses(0)==5 && Wilds.Houses(Wilds.Most/2)==4 && Wilds.Houses(Wilds.Most-1)==1,"where the land is steep everywhere they make do with less in the end");
        // Two halves, and only one of them is level.
        check(Wilds.Middle((x,z)=>Meadow(x,z) is { Ground: not null } l && x<0 ? l with {Ground=100-2*x} : Meadow(x,z),0,0,30) is { X: >=0 },"the camp stands on the level side");

        // The camp itself.
        foreach (int people in new[] {1,2,5,6})
        {
            var fire=new Cell(10,50,20);
            check(Wilds.Lay((x,z)=>50,fire,people,2) is { } plan,"there is room on a meadow");
            plan=Wilds.Lay((x,z)=>50,fire,people,2).Value;
            var feet=plan.Heads.Zip(plan.Feet,(h,f)=>f switch {"north"=>h with {Z=h.Z-1},"south"=>h with {Z=h.Z+1},"east"=>h with {X=h.X+1},_=>h with {X=h.X-1}}).ToArray();
            var all=plan.Heads.Concat(feet).Concat(plan.Chests).Append(fire).ToArray();
            check(plan.Heads.Length==people && plan.Chests.Length==2 && all.Distinct().Count()==2*people+3 && all.All(c=>c.Y==50),"a place for everything");
            double Far(Cell c) => Math.Sqrt(Math.Pow(c.X-fire.X,2)+Math.Pow(c.Z-fire.Z,2));
            check(all.All(c=>Far(c)<=10) && plan.Heads.Zip(feet).All(b=>Far(b.Second)<Far(b.First)+.8),"around the fire");
            // Nobody has to climb over anything.
            for (int n=0;n<people;n++)
                for (int m=0;m<people;m++)
                    if (n!=m) check(new[] {plan.Heads[n],feet[n]}.All(a=>new[] {plan.Heads[m],feet[m]}.All(b=>Math.Max(Math.Abs(a.X-b.X),Math.Abs(a.Z-b.Z))>=2)),"there is a way between two beds");
        }
        check(Wilds.Lay((x,z)=>50+(x+z)%2*2,new(0,50,0),2,2)==null && Wilds.Lay((x,z)=>null,new(0,50,0),1,1)==null,"no camp on rough ground or in the water");
        check(Wilds.Lay((x,z)=>x>0 ? 50 : 51,new(0,51,0),4,2) is { } step && step.Heads.All(h=>h.Y==(h.X>0 ? 50 : 51)),"beds lie flat, also where the ground has a step");

        // #413. Where the wood cutters of a camp find the next trees.
        Look? Wood(int x,int z) => new(100+(x>70 ? 40 : 0),Tree:x%10==0 && z%10==0);
        var (trees,whole,_)=Wilds.Trees(Wood,(0,100,0),49,88,24,5);
        check(whole && trees.Count==20 && trees.All(t=>Math.Max(Math.Abs(t.X),Math.Abs(t.Z))==50 && t.Y==100) && trees.Distinct().Count()==20,"the nearest trees outside, and no more than that");
        // On one side a whole wood that nobody may get to.
        check(Wilds.Trees((x,z)=>new(100,Tree:x is >50 and <60 || x==-80 && z==-80),(0,100,0),49,88,24,5) is var (both,_,_) && both.Contains((-80,100,-80)) && both.Count==11,"trees on the other side too, further away");
        check(Wilds.Trees(Wood,(0,100,0),49,88,24,1000) is var (every,_,_) && every.Any(t=>t.X==-80) && every.All(t=>t.X<=70),"none that stands far above them");
        check(Wilds.Trees((x,z)=>z<0 ? null : new(100),(0,100,0),49,60,24,5) is { Trees.Count: 0, Whole: false },"nobody says that there are none while some of the land is not loaded");
        check(Wilds.Trees((x,z)=>new(100),(0,100,0),49,60,24,5) is { Trees.Count: 0, Whole: true },"no tree far and wide");

        // #604. Behind a wood of maple stands one birch. Whoever needs birch has to hear of it.
        string Kind(int x,int y,int z) => (x,z)==(-80,-80) ? "birch" : "maple";
        check(Wilds.Trees(Wood,(0,100,0),49,88,24,5) is var (near,_,_) && !near.Contains((-80,100,-80)) && Wilds.Trees(Wood,(0,100,0),49,88,24,5,Kind,2) is var (kinds,_,many) && kinds.Contains((-80,100,-80)) && kinds.Count==21 && many>150,"the nearest trees of each wood, and how many there are");

        // Who lives there.
        var draw=new Random(3);
        for (int n=0;n<200;n++)
        {
            int count=2+n%4;
            var people=Wilds.People(count,Arrivals.Trades,draw.Next);
            check(people.Length==count && people[0].Duty=="builder" && people[1].Duty=="arborist" && people.Select(p=>p.Duty).Distinct().Count()==count &&
                people.All(p=>Arrivals.Works(p.Duty) && p.Sex is "woman" or "man"),"somebody who builds, somebody who knows wood, and nobody twice");
        }
        check(Enumerable.Range(0,60).SelectMany(_=>Wilds.People(3,Arrivals.Trades,draw.Next).Skip(2)).Select(p=>p.Duty).Distinct().Count()>=4,"no two camps are alike");
        check(Enumerable.Range(0,40).All(_=>Wilds.People(4,Arrivals.Trades,draw.Next).Any(p=>p.Duty=="guard")),"four people are enough for a guard");
        check(Wilds.People(1,Arrivals.Trades,draw.Next).Length==1,"one is enough when there is room for no more");

        // #448. Nearby trees avoided after a recent wolf scare keep the wood cutter inside the village instead of walking afar.
        check(TimberChoice.ShouldWaitForNearby(nearFound: false, nearShunned: true) &&
              !TimberChoice.ShouldWaitForNearby(nearFound: true, nearShunned: true) &&
              !TimberChoice.ShouldWaitForNearby(nearFound: false, nearShunned: false),
            "temporary scare at nearby trees keeps wood cutter in village without blocking normal or distant fallback");
    }
}
