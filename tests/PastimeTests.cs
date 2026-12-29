using VillageSample;

// #545. What people do in their free hours: what they like, and what the simulation makes of it.
static class PastimeTests
{
    internal static async Task Run(Action<bool,string> check)
    {
        var all=Pastime.All.Select(p=>p.Code).ToArray();
        check(all.Distinct().Count()==all.Length && Pastime.All.All(p=>p.Company+p.Play+p.Calm+p.Faith is >0 and <=Pastime.Full),"every pastime gives something, and none gives everything");
        var people=Enumerable.Range(0,400).Select(n=>(Id:Guid.NewGuid().ToString("N"),Traits:new[] {n%2==0 ? "friendly" : "gruff"},Faith:n%4==0 ? "none" : "grove")).ToArray();
        var likes=people.ToDictionary(p=>p.Id,p=>Pastime.Likes(p.Id,p.Traits,p.Faith));
        check(likes.Values.All(l=>l.Count==all.Length && l.Values.All(v=>v is >=-100 and <=100)),"likings are within their bounds");
        check(people.All(p=>Pastime.Likes(p.Id,p.Traits,p.Faith).SequenceEqual(likes[p.Id])),"the same person always likes the same");
        double Of(string trait,string code) => people.Where(p=>p.Traits[0]==trait).Average(p=>likes[p.Id][code]);
        check(Of("friendly","talk")>Of("gruff","talk")+60 && Of("gruff","view")>Of("friendly","view")+15,"friendly people like company, and gruff ones like to be alone");
        check(likes.Values.Select(l=>l.MaxBy(x=>x.Value).Key).Distinct().Count()>=7,"their favourites are not the same");
        check(Pastime.Never("prayer","none") && Pastime.Never("prayer",null) && !Pastime.Never("prayer","bell") && !Pastime.Never("fire",null),"whoever believes in nothing never prays");
        string Left(string offers,params string[] before) => string.Join(" ",Pastime.Fresh(offers.Split(' '),before));
        check(Left("a b c d e","a","b","c")=="a d e" && Left("a b c","c","b")=="a c" && Left("a b","a","b")=="a b" && Left("a","a")=="a","nobody does the same again right away, unless there is hardly anything else");

        // With the simulation: twelve people, and four times something to do in each of ten evenings.
        if (!Society.Installed) throw new InvalidOperationException("This check needs the simulation.");
        string save="pastimes-"+Guid.NewGuid().ToString("N");
        string[] traits={"friendly","gruff","easygoing","quick","hardworking","slow"}, faiths={"hearth","none","grove","bell"};
        var twelve=Enumerable.Range(0,12).Select(n=>(Id:$"{n:x32}",Traits:new[] {traits[n%6]},Faith:faiths[n%4])).ToArray();
        var did=twelve.ToDictionary(p=>p.Id,_=>new List<string>()); var last=twelve.ToDictionary(p=>p.Id,_=>(string)null);
        var clock=System.Diagnostics.Stopwatch.StartNew(); long worst=0;
        async Task Evening(int day,params string[] gone)
        {
            for (int turn=0;turn<4;turn++)
            {
                var asks=twelve.Select(p=>new FreePerson(p.Id,Pastime.Likes(p.Id,p.Traits,p.Faith),all.Where(c=>!gone.Contains(c) && !Pastime.Never(c,p.Faith)).ToDictionary(c=>c,c=>10),last[p.Id])).ToArray();
                long from=clock.ElapsedMilliseconds;
                var now=await Society.PastimeClock.Choose(save,asks,day*24+20+turn*.6);
                worst=Math.Max(worst,clock.ElapsedMilliseconds-from);
                foreach (var p in twelve) { last[p.Id]=now.GetValueOrDefault(p.Id); if (now.TryGetValue(p.Id,out var does)) did[p.Id].Add(does); }
            }
        }
        for (int day=0;day<10;day++) { await Evening(day); if (day==4) await Society.PastimeClock.Release(); }
        foreach (var p in twelve) Console.WriteLine($"      {p.Traits[0]}, {p.Faith}: "+string.Join(", ",did[p.Id].GroupBy(d=>d).OrderByDescending(g=>g.Count()).Select(g=>$"{g.Key} {g.Count()}")));
        Console.WriteLine($"      the slowest answer for twelve people took {worst} ms");
        check(did.Values.All(d=>d.Count>=30),"in most free hours they find something that they want to do");
        check(did.Values.All(d=>d.Distinct().Count()>=3),"nobody does less than three different things");
        check(did.Values.Select(d=>d.GroupBy(x=>x).MaxBy(g=>g.Count()).Key).Distinct().Count()>=3,"they do not all prefer the same");
        check(twelve.Where(p=>p.Faith=="none").All(p=>!did[p.Id].Contains("prayer")) && twelve.Where(p=>p.Faith!="none").Any(p=>did[p.Id].Contains("prayer")),"some pray, and whoever believes in nothing never does");
        double Together(string trait) => twelve.Where(p=>p.Traits[0]==trait).Average(p=>did[p.Id].Count(d=>d is "talk" or "stroll" or "dance" or "child")/(double)did[p.Id].Count);
        check(Together("friendly")>Together("gruff"),$"friendly people spend more of their time with others ({Together("friendly"):p0} and {Together("gruff"):p0})");
        // Something that never comes about is not asked for again and again.
        var one=twelve[0]; int talks=0;
        for (int n=0;n<20;n++)
        {
            var now=await Society.PastimeClock.Choose(save,new[] {new FreePerson(one.Id,Pastime.Likes(one.Id,one.Traits,one.Faith),all.Where(c=>!Pastime.Never(c,one.Faith)).ToDictionary(c=>c,c=>10),last[one.Id])},300+n*.6);
            string does=now.GetValueOrDefault(one.Id);
            if (does is "talk" or "stroll") talks++;
            last[one.Id]=does is "talk" or "stroll" ? "" : does; // Nobody is ever free to come along.
        }
        check(talks is >0 and <12,$"whoever never finds company tries, and does other things too ({talks} of 20)");
        // Others keep asking somebody for a talk, whatever they had chosen. Then they do not look for company on their own.
        int alone=0;
        for (int n=0;n<20;n++)
        {
            var now=await Society.PastimeClock.Choose(save,new[] {new FreePerson(one.Id,Pastime.Likes(one.Id,one.Traits,one.Faith),new[] {"talk","view","stones","animal","fire","walk"}.ToDictionary(c=>c,c=>10),"talk")},400+n*.6);
            if (now.GetValueOrDefault(one.Id)=="talk") alone++;
        }
        check(alone==0,"whoever was asked for a talk by somebody else has had their talk");
        // The clock of the world was put back.
        check((await Society.PastimeClock.Choose(save,new[] {new FreePerson(one.Id,new Dictionary<string,int>(),new Dictionary<string,int> {["fire"]=3},null)},5))!=null,"a clock that goes back does no harm");
        check((await Society.PastimeClock.Choose(save,new[] {new FreePerson("somebody new",new Dictionary<string,int>(),new Dictionary<string,int>(),null)},320)).Count==0,"where there is nothing to do nobody does anything");
        await Society.PastimeClock.Release();
        check(!Society.PastimeClock.Running,"the simulation of their free time closes with the world");
    }
}
