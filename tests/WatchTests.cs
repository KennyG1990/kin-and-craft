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

        // Two new ones have been up for the same time. Whoever has the night stays up, and not the other one with them.
        check(Watch.Stays(new[] {("a",3.0,true),("b",9.0,false)})=="b" && Watch.Stays(new[] {("a",3.0,true),("b",3.0,false)})=="b" && Watch.Stays(new[] {("b",3.0,true),("a",3.0,false)})=="a",
            "nobody waits for the one who has the night");
        check(Watch.Stays(new[] {("a",16.0,true),("b",6.0,true)})=="b" && Watch.Stays(new[] {("a",3.0,false),("b",9.0,false)})=="a" && Watch.Stays(new[] {("a",30.0,true)})=="a" && Watch.Stays(Array.Empty<(string,double,bool)>())==null,
            "when both are to go to bed, the one who has been up longer goes first");

        // #501. A single guard, hour by hour: when they are up at night, and when they are in bed.
        (string Bed,double Most) Days(params double[] attacks)
        {
            long kept=-1; double awake=0,most=0; var bed=new System.Text.StringBuilder();
            for (int n=0;n<24*5;n++)
            {
                double hour=240+12+n, last=attacks.Select(a=>240+a).Where(a=>a<=hour).DefaultIfEmpty(-1e6).Max(); // From noon.
                long night=Watch.Vigil(hour,last,early,kept,awake);
                if (night>=0) kept=night;
                bool sleeps=(night>=0 ? late : early).Night(hour,24,out _)>=0;
                awake=Watch.Awake(awake,1,sleeps); most=Math.Max(most,awake);
                bed.Append(sleeps ? 'z' : '.');
            }
            return (bed.ToString(),most);
        }
        string Slept(string bed,int day) => string.Join(",",Enumerable.Range(0,24).Where(h=>24*day-12+h is >=0 and var at && at<bed.Length && bed[at]=='z')); // The hours of that day.
        var (quiet,least)=Days();
        check(Slept(quiet,1)=="0,1,2,3,4,5,22,23" && least<Watch.Worn,"a single guard sleeps at night as long as nothing happens");
        var (after,long1)=Days(18);
        check(Slept(after,1)=="8,9,10,11,12,13,14,15,22,23" && Slept(after,2)=="0,1,2,3,4,5,22,23","after an attack in the evening they stay up for one night, and sleep in the morning: "+Slept(after,1));
        check(long1>=Watch.Worn && long1<Watch.Drops,$"that wears them out, and no more than that: {long1} hours awake");
        var (night1,_)=Days(26);
        check(Slept(night1,1)=="0,1,8,9,10,11,12,13,14,15" && Slept(night1,2)=="8,9,10,11,12,13,14,15,22,23",$"after an attack at two they do not go back to bed, and keep the next night as well: {Slept(night1,1)} and {Slept(night1,2)}");
        var (again,long2)=Days(21,45,69,93);
        check(Enumerable.Range(1,3).All(d=>Slept(again,d)=="8,9,10,11,12,13,14,15") && long2<Watch.Drops,"when something comes every evening they keep the nights, and sleep by day");
        check(Watch.Vigil(240+22,240+21,early,-1,Watch.Drops)<0,"after forty hours nobody can keep it up");
        check(Watch.Vigil(240+10,240+9,early,-1,3)<0 && Watch.Vigil(240+17,240+9,early,-1,10)>=0,"after an attack in the morning they do not go to bed by day, and stay up the next night");
        // Too much for them in the middle of a night: they lie down once, and stay in bed.
        long begun=-1, dropped=long.MinValue; double up=36; var lies=new List<bool>();
        for (double hour=240+20;hour<240+30;hour+=.25)
        {
            if (up>=Watch.Drops) dropped=Watch.NightOf(hour,early);
            long night=Watch.Vigil(hour,240+18,early,begun,up,dropped);
            if (night>=0) begun=night;
            lies.Add((night>=0 ? late : early).Night(hour,24,out _)>=0);
            up=Watch.Awake(up,.25,lies[^1]);
        }
        check(lies.Zip(lies.Skip(1)).Count(l=>l.First!=l.Second)==1 && !lies[0] && lies[^1],"whoever goes to bed worn out stays there: "+string.Concat(lies.Select(l=>l ? 'z' : '.')));
        check(Watch.Awake(39,8,false)==Watch.Drops && Watch.Awake(Watch.Drops,8,true)==16,"after a night in bed they are fit for some hours, however long they were awake before");
        check(Watch.Party(15)==1 && Watch.Party(30)==2 && Watch.Party(44)==2 && Watch.Party(66)==3,"a wolf is something for one of them, and two wolves or a bear are not");
        bool Night(double h) => h%24 is >=22 or <6;
        double Jump(double awake,double from,double to) => Math.Round(Watch.Jump(awake,from,to,Night),6);
        check(Jump(4,10,32)==2 && Jump(4,10,20)==14 && Jump(16,22,30)==0 && Jump(16,22,34)==4 && Jump(10,23.5,27)==0 && Jump(39,10,20)==Watch.Drops && Jump(4,10,24*30+8)==2,
            "when the clock is turned on, only the hours of their night count as sleep");
        check(Watch.Awake(26,8,true)==2 && Watch.Awake(5,8,true)==0 && Watch.Awake(5,2,false)==7,"an hour of sleep makes up for three");
        check(Watch.Dark(2) && Watch.Dark(21) && !Watch.Dark(12),"by day a fright alone does not count");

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

        // #446. Distance-scaled guard path search cadence.
        check(Watch.RouteWait(8,0)==Watch.RouteClose && Watch.RouteWait(16,0)==Watch.RouteClose,
            "guards keep 0.8s cadence at close combat range");
        check(Math.Abs(Watch.RouteWait(32,0)-1.76f)<.01f && Watch.RouteWait(80,0)==Watch.RouteFar,
            "guards slow down replans as distance grows across the village");
        check(Watch.RouteWait(32,2)>Watch.RouteWait(32,0) && Watch.RouteWait(80,6)==Watch.RouteMax,
            "repeated missed approaches back off up to RouteMax");
        check(Watch.RouteWait(double.NaN,0)==Watch.RouteFar && Watch.RouteWait(double.PositiveInfinity,1)<=Watch.RouteMax,
            "non-finite distance handles cleanly");
    }
}
