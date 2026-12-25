using System;
using VillageSample;

// #207. What a guard takes on, who has the night, and where the round goes.
static class WatchTests
{
    internal static void Run(Action<bool,string> check)
    {
        check(Watch.Fit(20,20) && Watch.Fit(7,20) && !Watch.Fit(6.9,20),"whoever is badly hurt runs as well");
        check(Watch.Fit(12,20,false) && !Watch.Fit(11,20,false) && Watch.Fit(11,20),"nobody who is hurt begins the next fight, and whoever is in one goes on");
        // The health that the game gives them: a wolf 15, drifters 12 to 54, bears 34 to 66.
        check(Watch.Dares(15,1) && Watch.Dares(22,1) && !Watch.Dares(30,1) && !Watch.Dares(44,1),"one guard takes on a wolf, and no bear");
        check(Watch.Dares(44,2) && !Watch.Dares(66,2) && Watch.Dares(66,3) && !Watch.Dares(1,0),"together they take on more");
        check(!Watch.Scares(15,1) && Watch.Scares(15,2) && !Watch.Scares(66,2) && Watch.Scares(66,3),"two people make enough noise for a wolf, and three for a bear");
        // #450. Bowtorns 10 to 32, shivers and drifters from 12.
        check(Watch.Holds(10,2) && Watch.Holds(6,1) && !Watch.Holds(7,1) && !Watch.Holds(3,0), "those who are left go on when it has lost enough");
        var starts=Watch.Starts(new[] {(28d,1d),(14d,1d),(28d,.8d)});
        check(starts[2]==0 && starts[0]==2000 && starts[1]==6000 && Watch.Starts(Array.Empty<(double,double)>()).Length==0, "whoever has the shortest way leaves last: "+string.Join(" ",starts));
        check(Watch.Pause(0)==0 && Watch.Pause(1)==180000 && Watch.Pause(2)==360000 && Watch.Pause(9)==1200000, "after each time that it did not work they wait longer");
        check(Watch.Joins(10)==2 && Watch.Joins(13)==3 && Watch.Joins(18)==3 && Watch.Joins(20)==4 && Watch.Joins(25)==0 && Watch.Joins(66)==0,"several of them beat a weak machine without a guard, and leave a strong one alone");
        var (east,south)=Watch.Away(new[] {(-28.0,0.0),(28.0,3.0),(30.0,-2.0),(29.0,1.0)});
        check(Math.Abs(east)<.4 && Math.Abs(south)>.9,"it runs out between them, not from one to the other");
        (east,south)=Watch.Away(new[] {(-28.0,6.0),(28.0,9.0),(30.0,4.0)});
        check(south<-.9,"once it is on its way out it goes on that way");
        (east,south)=Watch.Away(new[] {(9.0,0.0)});
        check(east<-.9 && Math.Abs(south)<.1,"it runs straight from a single one");

        check(Watch.Nights(new[] {("a",22.0)}).Count==0,"a single guard sleeps at night");
        // #370.
        check(Grudge.Turns(false,.5) && !Grudge.Turns(true,.5),"the first blow of a stranger is one too many, and a player of the village can have an accident");
        double harm=Grudge.Add(Grudge.Add(0,1e6,4,false),1,4,false);
        check(harm==8 && !Grudge.Turns(true,harm) && Grudge.Turns(true,Grudge.Add(harm,2,4,false)),"it adds up, and the third blow is too much");
        check(Grudge.Add(harm,25,1,false)==1,"after a day nobody thinks of it any more");
        check(Grudge.Turns(true,Grudge.Add(0,1e6,2,true)),"nobody forgives a death");
        check(Watch.Nights(new[] {("a",22.0),("b",24.5)}).SetEquals(new[] {"b"}),"the night owl has the night");
        check(Watch.Nights(new[] {("c",22.0),("a",22.0),("b",22.0)}).SetEquals(new[] {"a"}) && Watch.Nights(new[] {("b",22.0),("c",22.0),("a",22.0)}).SetEquals(new[] {"a"}),"always the same one, in whatever order they are asked");
        // Two of them, hour by hour: one is always awake.
        var early=new Rest(22,8); var late=early.At(early.Bedtime+Watch.Late);
        check(Enumerable.Range(0,96).All(n=>early.Night(240+n/4.0,24,out _)<0 || late.Night(240+n/4.0,24,out _)<0),"somebody is awake at every hour");
        check(late.Night(240+12,24,out _)>=0 && late.Night(240+2,24,out _)<0,"whoever has the night sleeps by day");

        var middle=(X:100,Z:-50);
        var empty=Watch.Round(middle,Array.Empty<(int,int)>());
        double Off((int X,int Z) p) => Math.Sqrt(Math.Pow(p.X-middle.X,2)+Math.Pow(p.Z-middle.Z,2));
        check(empty.Length==12 && empty.Distinct().Count()==12 && empty.All(p=>Off(p) is >7 and <9),"a small camp has a small round");
        var things=new[] {(100,-50),(120,-50),(98,-40),(100,-79)};
        var round=Watch.Round(middle,things);
        check(round.Any(p=>p.X>=124) && round.Any(p=>p.Z<=-83) && round.Min(p=>p.X)>=80,"it goes around the houses, and as far out as they stand");
        check(Watch.Round(middle,new[] {(400,-50)}).All(p=>Off(p)<=43),"nobody leaves the village for it");
        check(Watch.Through(8) is >2.9f and <3 && Watch.Through(.5f)==0 && Watch.Sees<Watch.Leaves && Watch.Close<Watch.Sees,"leather helps, and they do not follow for ever");
        // The first fight of a guard: the wolf had less than one left, and they turned round and died.
        check(Watch.Wins(5.6,.6,14.4,14.4) && !Watch.Wins(5.6,20,14,14.4) && !Watch.Wins(5,5,0,15),"whoever is winning goes on, also when it hurts");
    }
}
