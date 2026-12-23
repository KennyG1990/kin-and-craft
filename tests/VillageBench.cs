using System.Diagnostics;
using VillageSample;

// Measures a whole village deciding at once. Uses only calls that also exist before the open session,
// so the same file can time an older checkout.
static class VillageBench
{
    internal static async Task Run(int people)
    {
        string world=Guid.NewGuid().ToString("N");
        string[] trades={"smith","arborist","potter","glass","cook","baker"};
        var crew=new List<(string Duty,string Order,Society.Actions Hand)>();
        var clock=Stopwatch.StartNew();
        for (int i=0;i<people;i++)
        {
            string duty=trades[i%trades.Length], order=Guid.NewGuid().ToString("N");
            crew.Add((duty,order,await SpecialistTests.Hire(duty,order,90,world,new Site(1,4,i+2,0))));
        }
        double hired=clock.Elapsed.TotalSeconds;
        var waits=new List<double>();
        clock.Restart();
        for (int i=0;i<people;i++)
        {
            var (duty,order,hand)=crew[i];
            var each=Stopwatch.StartNew();
            var step=await Next(hand,duty,order,duty=="arborist"?"equip":"gather");
            waits.Add(each.Elapsed.TotalMilliseconds);
            each.Restart();
            if (await hand.Settle(step,true,4)!="completed") throw new Exception("Refused "+duty);
            waits.Add(each.Elapsed.TotalMilliseconds);
        }
        double worked=clock.Elapsed.TotalSeconds;
        foreach (var c in crew) c.Hand.Dispose();
        waits.Sort();
        Console.WriteLine($"BENCH people {people} hire {hired:0.00}s work {worked:0.00}s calls {waits.Count} " +
            $"median {waits[waits.Count/2]:0.0}ms p95 {waits[(int)(waits.Count*.95)]:0.0}ms max {waits[^1]:0.0}ms");
    }

    internal static Task<Step> Next(Society.Actions hand,string duty,string order,string stage) => duty switch {
        "smith"=>hand.NextSmith(order,stage),"arborist"=>hand.NextArborist(order,stage),
        "potter"=>hand.NextPotter(order,stage),"glass"=>hand.NextGlass(order,stage),
        "cook"=>hand.NextCook(order,stage),_=>hand.NextBaker(order,stage)};
}
