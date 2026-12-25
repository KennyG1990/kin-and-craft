using VillageSample;
internal static class SpecialistTests
{
    static string Id()=>Guid.NewGuid().ToString("N");
    static readonly Site Bed=new(1,4,2,0);
    internal static string[] Stations(string duty)=> duty switch {
        "smith"=>Society.Actions.SmithSitesForOrder(), "arborist"=>Society.Actions.ArboristSitesForOrder(),
        "potter"=>Society.Actions.PotterSitesForOrder(), "glass"=>Society.Actions.GlassSitesForOrder(),
        "cook"=>Society.Actions.CookSitesForOrder(), "baker"=>Society.Actions.BakerSitesForOrder(),
        "builder"=>Society.Actions.SitesOf(Society.Actions.JobOf("builder","")), _=>throw new Exception(duty)
    };
    // #322. Only real work takes strength. Fetching something and putting it away takes none.
    internal static int Costs(string verb) => verb is "walk" or "rest" or "deposit" or "gather" or "equip" or "stow_tool" or "take_tool" or "stow" or "take_goods" or "take_logs" or "look" or "collect" or "retrieve" ? 0 : 1;
    // What the smith does first that takes strength: everything up to it is done, and it is begun.
    internal static async Task<Step> Smelting(Society.Actions sim,string order)
    {
        for (int i=0;i<6;i++)
        {
            string stage=i<2 ? "gather" : "smelt";
            var s=await sim.NextSmith(order,stage);
            if (s.Offer.Verb=="smelt") return s;
            if (await sim.Settle(s,true,4)!="completed") throw new Exception("Not at the fire");
        }
        throw new Exception("Never at the fire");
    }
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

    internal static async Task Routes(Action<bool,string> check)
    {
        static System.Text.Json.JsonDocument Checkpoint(string world)
        {
            var alias=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(world)))[..24];
            var path=Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"),"residents",alias,"latest.json");
            return System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(path));
        }
        static WorkSurvey Scale(WorkSurvey s,string site,int steps) =>
            s with { Sites=s.Sites.Select(x=>x.Name==site?x with { Steps=steps }:x).ToArray() };
        static WorkSurvey Crossing(WorkSurvey s,int outsideSteps) =>
            s with { Sites=s.Sites.Select(x=>x with { Steps=outsideSteps }).ToArray() };
        static WorkSurvey BlockAll(WorkSurvey s) =>
            s with { Sites=s.Sites.Select(x=>x with { Steps=-1 }).ToArray() };

        // 1. Observed shortcut reduces directed connection cost without inferring unvisited reverse edges.
        {
            string order=Id();
            using var sim=await Hire("smith",order,90);
            var terms=sim.Survey.Grant.Terms;
            var inside=sim.Survey;
            sim.Survey=Scale(inside,"yard",20);
            var walk=await sim.NextSmith(order,"gather");
            check(walk.Offer.Verb=="walk" && walk.Target=="yard","initial long exterior walk");
            check(await sim.Settle(walk,true,20)=="completed","long arrival");
            using (var doc=Checkpoint(terms.World))
            {
                var conns=doc.RootElement.GetProperty("Connections").EnumerateObject().ToList();
                check(conns.Any(p=>p.Name.Contains(">") && p.Value.GetInt32()==5),"initial estimate cost 5");
                var yardNode=conns.First(p=>p.Value.GetInt32()==5).Name.Split('>')[1];
                check(!conns.Any(p=>p.Name.StartsWith(yardNode+">",StringComparison.Ordinal)),"no inferred reverse edge");
            }
            var g=await sim.NextSmith(order,"gather");
            check(await sim.Settle(g,true,4)=="completed","gather");
            // Returning inside from yard requires long route (Steps=20 -> cost 5).
            sim.Survey=Crossing(inside,20);
            var backWalk=await sim.NextSmith(order,"smelt");
            check(backWalk.Offer.Verb=="walk" && backWalk.Target=="fire","long return to fire");
            check(await sim.Settle(backWalk,true,20)=="completed","arrive fire via long route");
            var fireEdgeKey="";
            using (var doc=Checkpoint(terms.World))
            {
                var conns=doc.RootElement.GetProperty("Connections").EnumerateObject().ToList();
                var hit=conns.Single(p=>{
                    var parts=p.Name.Split('>');
                    return parts.Length==2 && parts[0].Contains("/yard/") && parts[1].Contains("/fire/");
                });
                fireEdgeKey=hit.Name;
                check(hit.Value.GetInt32()==5,"yard->fire edge recorded at cost 5");
            }
            sim.Survey=inside;
            foreach (var op in new[]{"smelt","cast","equip","heat","shape","haft","deposit"})
            {
                var w=await sim.NextSmith(order,op);
                while (w.Offer.Verb=="walk") { check(await sim.Settle(w,true,4)=="completed","walk "+op); w=await sim.NextSmith(order,op); }
                check(await sim.Settle(w,true,op=="smelt"?120:6)=="completed",op);
            }

            // Order 2: shortcut opens between yard and workshop (Steps=8 -> cost 2).
            string order2=Id();
            using var second=new Society.Actions(terms.World,terms.Person,order2){Survey=Crossing(inside,8)};
            var sWalk=await second.NextSmith(order2,"gather");
            while (sWalk.Offer.Verb=="walk") { check(await second.Settle(sWalk,true,8)=="completed","o2 walk yard"); sWalk=await second.NextSmith(order2,"gather"); }
            check(sWalk.Offer.Verb=="gather" && await second.Settle(sWalk,true,4)=="completed","o2 gather");
            second.Survey=Crossing(inside,8);
            var tFire=await second.NextSmith(order2,"smelt");
            check(tFire.Offer.Verb=="walk" && tFire.Target=="fire","o2 walk fire shortcut");
            using (var doc=Checkpoint(terms.World))
            {
                var updated=doc.RootElement.GetProperty("Connections").GetProperty(fireEdgeKey).GetInt32();
                check(updated==2,"shortcut observation updated edge cost from 5 to 2");
            }
        }

        // 2. Mid-crossing StopWalk closes segment, reopens from StopSite on alternate route observation, completes order.
        {
            string order=Id();
            using var tripHost=await Hire("smith",order,90);
            var terms=tripHost.Survey.Grant.Terms;
            var baseView=tripHost.Survey;
            tripHost.Survey=Scale(baseView,"yard",8);
            var firstWalk=await tripHost.NextSmith(order,"gather");
            check(firstWalk.Offer.Verb=="walk" && firstWalk.Target=="yard","walk via primary route");
            var stopSite=new Site(50,4,28,0);
            check(await tripHost.StopWalk(firstWalk,stopSite)=="stopped","mid-crossing StopWalk");
            try { await tripHost.Settle(firstWalk,true,4); throw new Exception("Stale arrival accepted"); }
            catch(InvalidOperationException) { check(true,"stale arrival rejected after StopWalk"); }

            string stopNode, yardNode;
            using (var doc=Checkpoint(terms.World))
            {
                var p=doc.RootElement.GetProperty("People").EnumerateObject().Single().Value;
                stopNode=p.GetProperty("StopSite").GetString();
                var sp=p.GetProperty("StopPosition");
                check(stopNode.Contains("/stop/") && sp.GetProperty("X").GetInt32()==50 && sp.GetProperty("Z").GetInt32()==28,"saved StopSite & StopPosition");
                var closed=doc.RootElement.GetProperty("Closed").EnumerateArray().Select(x=>x.GetString()).ToHashSet();
                var match=closed.Single(x=>x.StartsWith(stopNode+">",StringComparison.Ordinal));
                yardNode=match.Split('>')[1];
                check(closed.Contains(stopNode+">"+yardNode),"closed interrupted segment");
            }

            // #148. A save made while a villager stood at a stop, before the number of changes to a link was kept.
            var alias=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(terms.World)))[..24];
            var pointer=Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"),"residents",alias,"latest.json");
            var saved=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(pointer)).AsObject();
            check(saved.Remove("Passages"),"an earlier save has no such record");
            File.WriteAllText(pointer,saved.ToJsonString());

            using var replanHost=new Society.Actions(terms.World,terms.Person,order){Survey=Scale(baseView,"yard",17)};
            var altWalk=await replanHost.NextSmith(order,"gather");
            check(altWalk.Offer.Verb=="walk" && altWalk.Target=="yard" && altWalk.Token!=firstWalk.Token,"replanned walk from StopSite");
            using (var doc=Checkpoint(terms.World))
            {
                var closed=doc.RootElement.GetProperty("Closed").EnumerateArray().Select(x=>x.GetString()).ToHashSet();
                var conns=doc.RootElement.GetProperty("Connections");
                check(!closed.Contains(stopNode+">"+yardNode),"reopened StopSite->yard only after alternate observation");
                check(conns.GetProperty(stopNode+">"+yardNode).GetInt32()==5,"alternate route cost 5 recorded");
            }
            check(await replanHost.Settle(altWalk,true,17)=="completed","alternate route arrival");
            foreach (var op in new[]{"gather","smelt","cast","equip","heat","shape","haft","deposit"})
            {
                replanHost.Survey=Scale(baseView,"yard",17);
                var s=await replanHost.NextSmith(order,op);
                if (s.Offer.Verb=="walk") { check(await replanHost.Settle(s,true,4)=="completed","walk "+op); s=await replanHost.NextSmith(order,op); }
                check(await replanHost.Settle(s,true,op=="smelt"?120:6)=="completed","replan "+op);
            }
            check(replanHost.ConfirmedEnergy==77,"exact energy balance after StopWalk + replan (90-8-5)");
        }

        // 3. Total obstruction after StopWalk leaves Closed intact, refuses action, and grants zero arrival.
        {
            string order=Id();
            using var host=await Hire("smith",order,90);
            var terms=host.Survey.Grant.Terms;
            var walk=await host.NextSmith(order,"gather");
            check(await host.StopWalk(walk,new Site(50,4,27,0))=="stopped","stop on total block");
            string stopNode, yardNode;
            using (var doc=Checkpoint(terms.World))
            {
                var p=doc.RootElement.GetProperty("People").EnumerateObject().Single().Value;
                stopNode=p.GetProperty("StopSite").GetString();
                var closed=doc.RootElement.GetProperty("Closed").EnumerateArray().Select(x=>x.GetString()).ToHashSet();
                yardNode=closed.Single(x=>x.StartsWith(stopNode+">",StringComparison.Ordinal)).Split('>')[1];
            }
            using var blocked=new Society.Actions(terms.World,terms.Person,order){Survey=BlockAll(host.Survey)};
            try { await blocked.NextSmith(order,"gather"); throw new Exception("Expected route refusal"); }
            catch(InvalidDataException) { check(true,"total obstruction refused"); }
            using (var doc=Checkpoint(terms.World))
            {
                var closed=doc.RootElement.GetProperty("Closed").EnumerateArray().Select(x=>x.GetString()).ToHashSet();
                var p=doc.RootElement.GetProperty("People").EnumerateObject().Single().Value;
                check(closed.Contains(stopNode+">"+yardNode),"closed segment stayed closed without observation");
                check(p.GetProperty("Completed").GetInt32()==0 && p.GetProperty("Pending").ValueKind==System.Text.Json.JsonValueKind.Null,"no phantom arrival or pending step");
            }
        }
    }

    // #148. A village runs for years. One villager is interrupted on the way out of the same chest on every
    // order, and sometimes again right after. A place in the simulation has room for 64 exits.
    internal static async Task Interrupted(Action<bool,string> check)
    {
        const int orders=70;
        string order=Id();
        using var hired=await Hire("arborist",order,90);
        var view=hired.Survey;
        var terms=view.Grant.Terms;
        var alias=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(terms.World)))[..24];
        var pointer=Path.Combine(Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME"),"residents",alias,"latest.json");
        (int Sites,int Stops,int Closed,int Passages) Count()
        {
            using var doc=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(pointer));
            var sites=doc.RootElement.GetProperty("Sites").EnumerateArray().Select(x=>x.GetString()).ToArray();
            return (sites.Length,sites.Count(x=>x.Contains("/stop/")),doc.RootElement.GetProperty("Closed").GetArrayLength(),
                doc.RootElement.TryGetProperty("Passages",out var known) ? known.EnumerateObject().Count() : 0);
        }
        (int Sites,int Stops,int Closed,int Passages) early=default;
        for (int done=1;done<=orders;done++)
        {
            string stage="equip";
            int stops=done%10==0?3:1; // Interrupted again before getting anywhere.
            for (;;)
            {
                // Each session starts over, as it does after a real interruption. A night every five orders keeps them fit.
                using var sim=new Society.Actions(terms.World,terms.Person,order) {Survey=view with {Hour=21,Night=done/5,WakeAt=30}};
                var s=await sim.NextArborist(order,stage);
                if (s.Offer.Verb=="walk" && stops-->0)
                {
                    if (await sim.StopWalk(s,new Site(30+stops,4,done,0))!="stopped") throw new Exception("Not stopped");
                    using var now=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(pointer));
                    var here=now.RootElement.GetProperty("People").EnumerateObject().Single().Value.GetProperty("StopSite").GetString();
                    if (now.RootElement.GetProperty("Connections").EnumerateObject().Any(x=>x.Name.StartsWith(here+">",StringComparison.Ordinal)))
                        throw new Exception("Routes from the last stop were kept");
                    continue;
                }
                if (await sim.Settle(s,true,3)!="completed") throw new Exception("Not completed");
                if (s.Offer.Verb=="deposit") break;
                if (s.Offer.Verb!="walk" && s.Offer.Verb!="rest") stage=Society.Actions.ArboristOutput(stage);
            }
            if (done==20) early=Count();
            order=Id();
        }
        var late=Count();
        Console.WriteLine($"after 20 orders {early}, after {orders} {late}");
        check(late.Stops is 1 or 2,"interrupted on "+orders+" orders, one villager uses at most two stop places");
        check(late.Sites==early.Sites && late.Closed<=2*2*late.Sites && late.Passages<=2*2*late.Sites,
            "later interruptions add no places, and links only between those there are");
    }

    // One villager keeps the same bed for years. A place in the simulation has room for 256 targets.
    internal static async Task Nights(Action<bool,string> check)
    {
        const int nights=270;
        string order=Id();
        using var hired=await Hire("arborist",order,90);
        var view=hired.Survey;
        var terms=view.Grant.Terms;
        int slept=0;
        for (int night=0;night<nights;night++)
        {
            for (bool rested=false;!rested;)
            {
                using var sim=new Society.Actions(terms.World,terms.Person,order) {Survey=view with {Hour=21,Night=night,WakeAt=30}};
                Step s;
                try { s=await sim.NextArborist(order,"equip"); }
                catch(Exception e) { throw new Exception($"Night {night}: {e.Message} {e.InnerException?.Message}"); }
                rested=s.Offer.Verb!="walk" || s.Target!="bed";
                if (s.Offer.Verb=="rest") slept++;
                if (s.Offer.Verb=="equip") throw new Exception("Worked at night "+night);
                if (await sim.Settle(s,true,3)!="completed") throw new Exception("Not completed");
            }
        }
        check(slept==nights,$"slept {slept} of {nights} nights in the same bed");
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
                    "cook"=>sim.NextCook(order,stage),"builder"=>sim.NextOf(Society.Actions.JobOf("builder",order),stage),_=>sim.NextBaker(order,stage)});
                string verb=s.Offer.Verb;
                Console.WriteLine($"{duty} {iteration} {stage} {s.Target} {verb}");
                if(verb=="rest")
                {
                    check(s.Target=="bed" && observed>0 && iteration==0,"rest at assigned bed after starting work");
                    sleeps++;
                    energy=Math.Min(100,energy+90);
                }
                else if(verb!="walk" && verb!="deposit")
                {
                    check(verb==stage,"ordered operation");
                    energy-=Costs(verb);
                    observed++;
                    stage=duty switch {
                        "smith"=>Society.Actions.SmithOutput(stage),"arborist"=>Society.Actions.ArboristOutput(stage),
                        "potter"=>Society.Actions.PotterOutput(stage),"glass"=>Society.Actions.GlassOutput(stage),
                        "cook"=>Society.Actions.CookOutput(stage),"builder"=>Society.Actions.OutputOf(Society.Actions.JobOf("builder",""),stage),_=>Society.Actions.BakerOutput(stage)};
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
