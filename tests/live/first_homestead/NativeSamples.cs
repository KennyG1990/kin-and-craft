using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using VillageSample;

internal static class NativeSamples
{
    static string Id()=>Guid.NewGuid().ToString("N");
    static int checks;
    static void Check(bool success,string why)
    {
        if (!success) throw new InvalidOperationException(why);
        Console.WriteLine("PASS "+why);
        ++checks;
    }

    static string home;
    static Dictionary<string,byte[]> Snapshot() =>
        Directory.GetFiles(Path.Combine(home,"residents"),"*",SearchOption.AllDirectories)
            .Where(f=>Path.GetFileName(f)!="writer.lock").ToDictionary(f=>f,File.ReadAllBytes);
    static bool Same(Dictionary<string,byte[]> a,Dictionary<string,byte[]> b) =>
        a.Count==b.Count && a.All(row=>b.TryGetValue(row.Key,out var other) && row.Value.SequenceEqual(other));
    static Site from=new(4,4,1,0),to=new(7,4,1,0),bed=new(1,4,2,0);
    static async Task<(Proposal Terms,Society.Actions Agent,Job Job)> Hire(string world,int distance=2,bool reeds=false)
    {
        var terms=new Proposal(world,Id(),1,"owner",Id(),"builder",bed,Id(),100,16,40);
        var offer=await terms.Consider("builder",90);
        Check(offer.Answer=="endorse" && offer.Option=="builder","Society endorsed builder");
        Check(await Society.ResidentClock.Confirm(offer)==82,"grant confirmed");
        var ticket=reeds ? ReedWork.Ticket(Id()) : Membership.CopperTicket(Id());
        var job=Society.Actions.GatherJob("builder",ticket);
        var view=new WorkSurvey(new Grant(terms,offer.Evidence,false),new []{
            new WorkSite("patch",from,distance,true,false),new WorkSite("store",to,2,true,true),
            new WorkSite("bed",bed,2,true,false)},17,-1,0);
        return (terms,new Society.Actions(world,terms.Person,"builder-"+ticket) {Survey=view},job);
    }

    // The clock must distinguish an interrupted reed trip from a completed
    // deposit after the service has closed and opened again.
    static async Task Basket(bool interrupted)
    {
        var (t,a,job)=await Hire(Id(),reeds:true);
        using var agent=a;
        Check(ReedWork.Order(job.Id) && !Membership.IsCopper(job.Id) &&
            !Membership.PantryOrder(job.Id),"first basket has its own builder order");
        string stage="gather";
        for (int i=0;i<14;i++)
        {
            var step=await agent.NextOf(job,stage);
            var verb=step.Offer.Verb;
            Check(verb=="walk" || verb==stage,"basket action follows the observed stage");
            if (interrupted && verb=="gather")
            {
                await Society.ResidentClock.Release();
                var status=await Society.ResidentClock.Reconcile(t.World,t.Person,job,stage,false,from);
                Check(status==Reconciled.Open,"unfinished reed load reopens without a delivery");
                Check(await Society.ResidentClock.Return(t.World,t.Person,job),"close unfinished gathering as returned");
                await Society.ResidentClock.Release();
                Check(await Society.ResidentClock.Reconcile(t.World,t.Person,job,"deposit",false,from)==Reconciled.Different,
                    "a returned gathering trip cannot resume in the deposit stage");
                return;
            }
            Check(await agent.Settle(step,true,verb=="gather" ? 192 : 6)=="completed","basket action acknowledged");
            if (verb=="deposit")
            {
                await Society.ResidentClock.Release();
                Check(await Society.ResidentClock.Reconcile(t.World,t.Person,job,stage,true,to)==Reconciled.Delivered,
                    "basket delivery confirmed on cold open");
                Check(await Society.ResidentClock.Reconcile(t.World,t.Person,job,stage,false,to)==Reconciled.Different,
                    "completed basket does not reopen as work");
                return;
            }
            if (verb=="gather") stage="deposit";
        }
        throw new InvalidOperationException("basket trip never ended");
    }

    static async Task Cold()
    {
        var (t,a,job)=await Hire(Id());
        using var agent=a;
        string stage="gather";
        var verbs=new List<string>();
        for (int i=0;i<14;i++)
        {
            var step=await agent.NextOf(job,stage);
            string verb=step.Offer.Verb;
            if (verb!="walk" && verb!=stage) throw new InvalidOperationException("unexpected step");
            string ack=await agent.Settle(step,true,6);
            Check(ack=="completed","isolated Society "+verb+" receipt");
            verbs.Add(verb);
            if (verb=="deposit") break;
            if (verb=="gather") stage="deposit";
        }
        Check(verbs.Count(v=>v=="gather")==1 && verbs.Last()=="deposit","one gathering then one deposit");
        await Society.ResidentClock.Release();
        var snapshot=Snapshot();
        Check(snapshot.Count>1,"initial generation published");
        var n=Society.ResidentClock.Launches;
        Task<string> Read(string person=null,string agreement=null,string ticket=null,Site store=null,
            Site source=null,Site bunk=null,bool cancel=false) =>
            Society.ResidentClock.CopperStatus(t.World,person??t.Person,agreement??t.Ticket,ticket??job.Id,
                store??to,source??from,bunk??bed,cancel);
        var first=await Read();
        Console.WriteLine("Cold response "+first);
        Check(first==Reconciled.Delivered,"actual delivered order on cold open");
        Check(Society.ResidentClock.Launches==n+1,"exactly one new native session");
        Check(await Read(person:Id())==Reconciled.Different,"another worker rejected");
        Check(await Read(agreement:Id())==Reconciled.Different,"another agreement rejected");
        Check(await Read(ticket:Membership.CopperTicket(Id()))==Reconciled.Different,"another marked order rejected");
        Check(await Read(store:bed)==Reconciled.Different,"wrong basket rejected");
        Check(await Read(source:to)==Reconciled.Different,"wrong source rejected");
        Check(await Read(bunk:from)==Reconciled.Different,"wrong bed rejected");
        Check(await Read(cancel:true)==Reconciled.Different,"a completed order cannot be returned");
        Check(await Read()==Reconciled.Delivered,"the original delivery is unchanged");
        await Society.ResidentClock.Release();
        Check(Same(snapshot,Snapshot()),"queries left all published generations byte-identical");
    }

    static async Task<bool> ReturnBeforePickup(int distance)
    {
        var (t,a,job)=await Hire(Id(),distance);
        using var agent=a;
        Task<string> Status(bool cancel=true) => Society.ResidentClock.CopperStatus(
            t.World,t.Person,t.Ticket,job.Id,to,from,bed,cancel);
        var original=Snapshot();
        Check(await Status()==Reconciled.Unopened && Same(original,Snapshot()),"no order to return before dispatch");
        var step=await agent.NextOf(job,"gather");
        Check(step.Offer.Verb=="walk","first step is a real trip order");
        var pending=Snapshot();
        var timing=await Society.ResidentClock.SampleTiming(t.World,t.Person);
        Check(Same(pending,Snapshot()),"timing probe did not publish");
        var early=timing.due>timing.tick || !timing.waiting;
        Console.WriteLine($"Timing {distance} steps. Tick {timing.tick}, due {timing.due}, waiting {timing.waiting}");
        var decision=await Status();
        Console.WriteLine("Return response "+decision);
        if (early)
        {
            Check(decision=="retry" && Same(pending,Snapshot()),"cannot advance a journey that is not due");
            Check(await agent.Settle(step,true,6)=="completed","regular clock completed the journey");
            await Society.ResidentClock.Release();
            Check(await Status()=="returned","return the untouched gathering job after reopening");
        }
        else Check(decision=="returned","return an already due trip without delivering");
        await Society.ResidentClock.Release();
        var final=Snapshot();
        Check(await Status()=="returned" && Same(final,Snapshot()),"no second return on replay");
        Check(await Status(false)==Reconciled.Different && Same(final,Snapshot()),"a return is never a delivery");
        return early;
    }

    static async Task NearbyWorker()
    {
        string world=Id();
        var (first,later,laterJob)=await Hire(world,60);
        using var a=later;
        var (other,nearby,nearbyJob)=await Hire(world,2);
        using var b=nearby;
        var pending=await a.NextOf(laterJob,"gather");
        Check(pending.Offer.Verb=="walk","neighbor is en route");
        var now=await b.NextOf(nearbyJob,"gather");
        Check(now.Offer.Verb=="walk","second resident has a different route");
        var when=await Society.ResidentClock.SampleTiming(world,other.Person);
        Check(when.waiting && when.tick>=when.due,"second task can be returned now");
        var probe=await Society.ResidentClock.ObserveOther(world,first.Person);
        var otherTick=await Society.ResidentClock.SampleTiming(world,first.Person);
        Check(!otherTick.waiting && otherTick.due>otherTick.tick,"first journey still underway");
        var result=await Society.ResidentClock.CopperStatus(world,other.Person,other.Ticket,nearbyJob.Id,to,from,
            other.Bed,true);
        Check(result=="returned","second worker returned only their own untouched order");
        Check(Enumerable.SequenceEqual<byte>(probe,await Society.ResidentClock.ObserveOther(world,first.Person)),
            "unrelated actor profile and pending step unchanged");
        Check(otherTick==await Society.ResidentClock.SampleTiming(world,first.Person),"neighbor timing unchanged");
        await Society.ResidentClock.Release();
        Check(await Society.ResidentClock.CopperStatus(world,other.Person,other.Ticket,nearbyJob.Id,to,from,
            other.Bed,true)=="returned","second return remains closed");
        Check(Enumerable.SequenceEqual<byte>(probe,await Society.ResidentClock.ObserveOther(world,first.Person)),
            "unrelated actor still has the same order after cold open");
        Check(await a.Settle(pending,true,6)=="completed","first resident can complete original journey");
        var fresh=await a.NextOf(laterJob,"gather");
        Check(fresh.Offer.Verb=="gather","first resident retained their original order");
        Check(await a.Settle(fresh,true,6)=="completed","first resident can finish gathering");
        await Society.ResidentClock.Release();
    }

    static async Task Cook(bool empty)
    {
        var terms=new Proposal(Id(),Id(),1,"owner",Id(),"cook",bed,Id(),100,16,Proposal.Never);
        var offer=await terms.Consider("cook",90);
        Check(offer.Answer=="endorse" && offer.Option=="cook","Society endorsed a cook with a bed");
        int e=await Society.ResidentClock.Confirm(offer);
        Check(e>0,"cook agreement is active");
        var view=new WorkSurvey(new Grant(terms,offer.Evidence,false),new []{
            new WorkSite("patch",from,12,true,false),new WorkSite("store",to,11,true,true),
            new WorkSite("bed",bed,2,true,false)},17,-1,0);
        string prior="";
        for (int n=0;n<(empty?2:1);n++)
        {
            bool lost=n==0 && empty;
            string id=Membership.PantryTicket(Id(),n==1);
            var job=Society.Actions.GatherJob("cook",id);
            Check(job.Duty=="cook" && job.Id==id && job.First=="gather" &&
                Membership.PantryOrder(id) && !Membership.IsCopper(id),"unambiguous marked cook task");
            var phases=new List<string>();
            foreach(string stage in new[]{"gather","deposit"})
            {
                using(var agent=new Society.Actions(terms.World,terms.Person,"cook-"+id){Survey=view})
                {
                    for (int i=0;i<8;i++)
                    {
                        var step=await agent.NextOf(job,stage);
                        string verb=step.Offer.Verb;
                        Check(verb=="walk" || verb==stage,"expected cook stage "+verb);
                        Check(await agent.Settle(step,true,6)=="completed","cook "+verb+" acknowledged");
                        phases.Add(verb);
                        if (verb==stage) break;
                    }
                }
                await Society.ResidentClock.Release();
                string state=await Society.ResidentClock.Reconcile(terms.World,terms.Person,job,"deposit",
                    stage=="deposit",stage=="gather"?from:to);
                Check(state==(stage=="gather"?Reconciled.Open:Reconciled.Delivered),"cook cold restart after "+stage);
            }
            Check(phases.SequenceEqual(new[]{"walk","gather","walk","deposit"}),"walk out, gather, return, deposit");
            string stateMarker=id+(lost?" empty":" carrying");
            var pack=new Stock[6];
            const string good="game:mushroom-lobster-normal";
            if(!lost) pack[0]=new(good,2);
            Check(Membership.ReturningFood(id,stateMarker,false,pack,good,2)==(lost?0:2),
                "host contract on restored "+(lost?"empty":"loaded")+" trip");
            Check(Membership.EmptyReturn(id,id,stateMarker,"done","deposit completed",lost?"":id)==lost,
                "only a proven empty first trip can dispatch again");
            if(prior!="")
            {
                Check(prior!=id && !Membership.EmptyReturn(id,id,id+" empty","done","deposit completed",""),
                    "no third trip even if replacement patch was empty");
                Check(await Society.ResidentClock.Reconcile(terms.World,terms.Person,
                    Society.Actions.GatherJob("cook",prior),"deposit",true,to)==Reconciled.Different,
                    "stale first receipt cannot prove new delivery");
            }
            prior=id;
        }
        await Society.ResidentClock.Release();
    }

    public static async Task<int> Run()
    {
        home=Environment.GetEnvironmentVariable("VILLAGE_SOCIETY_HOME");
        // The session cleanup also visits old working files. Never reuse an
        // existing simulation directory, even if it has no resident records.
        if (string.IsNullOrWhiteSpace(home) || !Path.IsPathFullyQualified(home) ||
            Path.GetFullPath(home)!=Path.Combine(Environment.CurrentDirectory,"receipt-only") ||
            Environment.GetEnvironmentVariable("VILLAGE_SEMANTIC")!="0" ||
            !Directory.Exists(home) || File.GetAttributes(home).HasFlag(FileAttributes.ReparsePoint) ||
            new DirectoryInfo(home).GetFileSystemInfos() is not [DirectoryInfo {Name:"engine"} engine] ||
            engine.Attributes.HasFlag(FileAttributes.ReparsePoint) || !Society.Installed)
        {
            Console.Error.WriteLine("Native checks require a fresh receipt-only folder containing only engine.");
            return 2;
        }
        try
        {
            await Basket(true);
            await Basket(false);
            await Cook(false);
            await Cook(true);
            await NearbyWorker();
            await Cold();
            bool shortTrip=await ReturnBeforePickup(2);
            bool longTrip=await ReturnBeforePickup(60);
            Check(shortTrip || longTrip,"covered a future journey");
            Check(!shortTrip || !longTrip,"covered an already due journey");
            Console.WriteLine("PASSED "+checks+" native checks.");
            return 0;
        }
        catch(Exception e)
        {
            var frame=new System.Diagnostics.StackTrace(e,true).GetFrames().FirstOrDefault(f=>f.GetFileName()!=null && f.GetMethod()?.Name!="Check");
            Console.WriteLine("FAILED "+e.GetType().Name+" after "+checks+" checks in "+
                Path.GetFileName(frame?.GetFileName())+" line "+frame?.GetFileLineNumber());
            if (e is InvalidOperationException && e.Message.Length<75 && e.Message.All(c=>char.IsLetter(c)||c==' '))
                Console.WriteLine(e.Message);
            return 1;
        }
        finally { await Society.ResidentClock.Release(); }
    }
}

namespace VillageSample
{
    internal sealed partial class Society
    {
        internal sealed partial class ResidentClock
        {
            internal static async Task<byte[]> ObserveOther(string world,string worker)
            {
                using var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(10));
                await Gate.WaitAsync(timeout.Token);
                try
                {
                    var session=open??throw new Exception("session unavailable");
                    string id="npc/"+Alias(Alias(world)+"/"+worker);
                    var previous=session.Engine.token;
                    try
                    {
                        session.Engine.token=timeout.Token;
                        var view=await session.Engine.Call("autonomyStatus",new {actorId=id});
                        var state=view.GetProperty("actor");
                        return System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new {
                            profile=session.Map.People[id],step=state.GetProperty("step"),
                            waiting=state.GetProperty("waiting"),place=state.GetProperty("place")});
                    }
                    finally { session.Engine.token=previous; }
                }
                finally { Gate.Release(); }
            }

            // Fixture-only read of the running local engine. Never publish or advance.
            internal static async Task<(long tick,long due,bool waiting)> SampleTiming(string world,string worker)
            {
                using var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(10));
                await Gate.WaitAsync(timeout.Token);
                try
                {
                    var session=open??throw new Exception("native session unavailable");
                    string id="npc/"+Alias(Alias(world)+"/"+worker);
                    var previous=session.Engine.token;
                    try
                    {
                        session.Engine.token=timeout.Token;
                        var view=await session.Engine.Call("autonomyStatus",new {actorId=id});
                        long tick=view.GetProperty("tick").GetInt64();
                        var state=view.GetProperty("actor");
                        bool waiting=state.GetProperty("waiting").GetBoolean();
                        long due=state.GetProperty("step").GetProperty("dueTick").GetInt64();
                        return (tick,due,waiting);
                    }
                    finally { session.Engine.token=previous; }
                }
                finally { Gate.Release(); }
            }
        }
    }
}
