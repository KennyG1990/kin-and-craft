using VillageSample;

// #207. What a guard takes on, who has the night, and where the round goes.
static class WatchTests
{
    internal static void Run(Action<bool,string> check)
    {
        check(Watch.Fit(20,20) && Watch.Fit(7,20) && !Watch.Fit(6.9,20),"whoever is badly hurt runs as well");
        // The health that the game gives them: a wolf 15, drifters 12 to 54, bears 34 to 66.
        check(Watch.Dares(15,1) && Watch.Dares(22,1) && !Watch.Dares(30,1) && !Watch.Dares(44,1),"one guard takes on a wolf, and no bear");
        check(Watch.Dares(44,2) && !Watch.Dares(66,2) && Watch.Dares(66,3) && !Watch.Dares(1,0),"together they take on more");

        check(Watch.Nights(new[] {("a",22.0)}).Count==0,"a single guard sleeps at night");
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
