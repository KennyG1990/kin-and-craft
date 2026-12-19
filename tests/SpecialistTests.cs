using VillageSample;
internal static class SpecialistTests
{
    static string Id()=>Guid.NewGuid().ToString("N");
    static readonly Site Bed=new(1,4,2,0);
    internal static string[] Stations(string duty)=> duty switch {
        "smith"=>Society.Actions.SmithSitesForOrder(), "arborist"=>Society.Actions.ArboristSitesForOrder(),
        "potter"=>Society.Actions.PotterSitesForOrder(), "glass"=>Society.Actions.GlassSitesForOrder(),
        "cook"=>Society.Actions.CookSitesForOrder(), "baker"=>Society.Actions.BakerSitesForOrder(), _=>throw new Exception(duty)
    };
    internal static async Task<Society.Actions> Hire(string duty,string order,int energy=90,string world=null,Site bed=null)
    {
        bed??=Bed;
        var t=new Proposal(world??Id(),Id(),1,"owner",Id(),duty,bed,Id(),100,16,40);
        var offer=await t.Consider(duty,energy);
        if(offer.Answer!="endorse" || offer.Option!=duty) throw new Exception("No consent: "+offer.Answer);
        var available=await Society.ResidentClock.Confirm(offer);
        if(available!=energy-8) throw new Exception("Wrong initial cost "+available);
        var view=Stations(duty).Select((s,i)=>new WorkSite(s,new Site(i+4,4,1,0),1,true,s=="store"))
            .Append(new WorkSite("bed",bed,2,true,false)).ToArray();
        return new Society.Actions(t.World,t.Person,order) {Survey=new WorkSurvey(new Grant(t,offer.Evidence,false),view,17,-1,0)};
    }

    internal static async Task Shared(Action<bool,string> check)
    {
        string world=Id();
        string[] trades={"smith","arborist","potter","glass","cook","baker"};
        var crew=new List<(string Duty,string Order,Society.Actions Contract)>();
        foreach (var duty in trades)
        {
            var order=Id();
            crew.Add((duty,order,await Hire(duty,order,32,world,new Site(1,4,crew.Count+2,0))));
        }
        await Task.WhenAll(crew.Select(async x=>
        {
            try { await Run(check,x.Duty,x.Contract,x.Order); }
            catch(Exception e) { Console.WriteLine($"FAILED {x.Duty} {e.Message} {e.InnerException?.Message}"); throw; }
        }));
        check(true,"six residents, same timeline, two deliveries each");
    }

    internal static async Task Run(Action<bool,string> check,string duty,Society.Actions hired=null,string order=null)
    {
        order??=Id();
        using var first=hired??await Hire(duty,order,32);
        var view=first.Survey;
        var terms=view.Grant.Terms;
        var stage=duty=="arborist"?"equip":"gather";
        var observed=0;
        var sleeps=0;
        int energy=24;
        async Task Deny(WorkSurvey change,string name)
        {
            using var rejected=new Society.Actions(terms.World,terms.Person,order){Survey=change};
            try { await rejected.NextSmith(order,stage); }
            catch(InvalidDataException) { check(true,name); return; }
            throw new Exception("Unexpected authority "+name);
        }
        if (duty=="smith" && hired==null)
        {
            using var journey=await Hire("smith",order);
            var root=Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"),"residents",
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(journey.Survey.Grant.Terms.World)))[..24]);
            Task<Step> pending;
            using(var reader=new FileStream(Path.Combine(root,"latest.json"),FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                pending=journey.NextSmith(order,"gather");
                var until=DateTime.UtcNow.AddSeconds(15);
                while (!pending.IsCompleted && !Directory.EnumerateFiles(root,"*.sim.json").Any() &&
                    DateTime.UtcNow<until) await Task.Delay(5);
                if (OperatingSystem.IsWindows()) check(!pending.IsCompleted &&
                    Directory.EnumerateFiles(root,"*.sim.json").Any(),"snapshot reader blocked the rename");
                await Task.Delay(75);
            }
            var trip=await pending;
            check(!Directory.EnumerateFiles(root,"*.sim.json").Any(),"one generation published after reader released");
            var stop=new Site(2,4,1,0);
            check(trip.Offer.Verb=="walk" && await journey.StopWalk(trip,stop)=="stopped","measured stop, no arrival");
            try { await journey.Settle(trip,true,4); throw new Exception("False arrival"); }
            catch(InvalidOperationException) { check(true,"old arrival rejected"); }
            var old=journey.Survey.Grant.Terms;
            using var again=new Society.Actions(old.World,old.Person,order) {Survey=journey.Survey};
            var replanned=await again.NextSmith(order,"gather");
            check(replanned.Offer.Verb=="walk" && replanned.Target=="yard" &&
                replanned.Token!=trip.Token,"replan from measured stop before gathering");
            await Deny(view with { Grant=view.Grant with { Released=true } },"withdrawn permission");
            await Deny(view with { Grant=view.Grant with { Terms=terms with { Ticket=Id() } } },"crossed grant");
            await Deny(view with { Hour=terms.Ends },"expired grant");
            await Deny(view with { Sites=view.Sites.Select(x=>x with { Steps=-1 }).ToArray() },"no known path");
            await Deny(view with { Night=0,WakeAt=30,Hour=21,
                Sites=view.Sites.Select(x=>x.Name=="bed"?x with { Access=false }:x).ToArray() },"denied bed");
        }
        for(int iteration=0;iteration<2;iteration++)
        {
            if (iteration>0) order=Id();
            stage=duty=="arborist"?"equip":"gather";
            using var sim=new Society.Actions(terms.World,terms.Person,order);
            for(int step=0;step<40;step++)
            {
                sim.Survey=observed==0?view : sleeps==0?view with {Hour=21,Night=0,WakeAt=30}:view with {Hour=30};
                var s=await (duty switch {
                    "smith"=>sim.NextSmith(order,stage),"arborist"=>sim.NextArborist(order,stage),
                    "potter"=>sim.NextPotter(order,stage),"glass"=>sim.NextGlass(order,stage),
                    "cook"=>sim.NextCook(order,stage),_=>sim.NextBaker(order,stage)});
                string verb=s.Offer.Verb;
                Console.WriteLine($"{duty} {iteration} {stage} {s.Target} {verb}");
                if(verb=="rest")
                {
                    check(s.Target=="bed" && observed>0 && iteration==0,"rest at assigned bed after starting work");
                    sleeps++;
                    energy=Math.Min(100,energy+60);
                }
                else if(verb!="walk" && verb!="deposit")
                {
                    check(verb==stage,"ordered operation");
                    energy-=2;
                    observed++;
                    stage=duty switch {
                        "smith"=>Society.Actions.SmithOutput(stage),"arborist"=>Society.Actions.ArboristOutput(stage),
                        "potter"=>Society.Actions.PotterOutput(stage),"glass"=>Society.Actions.GlassOutput(stage),
                        "cook"=>Society.Actions.CookOutput(stage),_=>Society.Actions.BakerOutput(stage)};
                }
                int elapsed=hired==null ? 4 : duty switch {
                    "smith"=>120, "glass"=>48, "baker"=>17, "potter"=>30, "cook"=>7, _=>2 };
                check(await sim.Settle(s,true,elapsed)=="completed" && sim.ConfirmedEnergy==energy,"durable energy "+energy);
                if(verb=="deposit")
                {
                    check(sleeps==1,"single overnight rest, uninterrupted second order");
                    try { await sim.Settle(s,true,4); throw new Exception("Duplicate deposit"); }
                    catch(InvalidOperationException) { check(true,"inert duplicate receipt"); }
                    if (duty=="smith") {stage="gather"; await Deny(view with {Hour=30},"replayed settled order");}
                    break;
                }
                if(step==39) throw new Exception("No delivery");
            }
        }
    }
}
