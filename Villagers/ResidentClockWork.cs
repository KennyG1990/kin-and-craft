using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed record WorkSite(string Name,Site Position,int Steps,bool Access,bool Accepting);
    // Full says why the store takes nothing, for people to read.
    internal sealed record WorkSurvey(Grant Grant,WorkSite[] Sites,double Hour,long Night,double WakeAt,string Full=null)
    {
        // #418. No way leads to their work and none to their bed. They look for a way to climb out of there by themselves.
        internal const string CutOff="I cannot get anywhere"+Away;
        internal const string Away=" from here.";
        // They can walk around, but not to where the next step of their work is. A gate was shut, or they stand in the hole that they dug. (#879)
        internal string NoWay(string next) => Sites.All(s=>s.Steps<0) ? CutOff : Sites.FirstOrDefault(s=>s.Name==next) is { Steps: <0 } ?
            (next is "store" or "tools" ? "I cannot get to the chest" : "I cannot get to my work")+Away : null;
    }
    internal sealed record Job(string Id,string Duty,string Procedure,string First,
        (string verb,string result,string site)[] Operations);
    internal sealed record Outcome(string State,int Energy,int Journeys);

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            Job specialist;
            internal WorkSurvey Survey { get; set; }
            async Task<Step> NextSpecialist(Job job,string stage)
            {
                if (failed || pending!=null || !Guid.TryParseExact(job.Id,"N",out _) || Survey==null ||
                    (specialist!=null && specialist.Id!=job.Id)) throw new InvalidOperationException("Missing survey or unsettled work.");
                specialist ??= job;
                try
                {
                    var s=await ResidentClock.Choose(saveKey,identity,specialist,stage,Survey);
                    tick=0;
                    return pending=new Step(actor,context,++turn,s.Token,s.Target,s.Offer,s.Offer.Duration,s.Score);
                }
                catch { failed=true; throw; }
            }

            internal async Task<string> StopWalk(Step s,Site position)
            {
                if (failed || specialist==null || !ReferenceEquals(pending,s) || position==null ||
                    s?.Offer.Verb!="walk") throw new InvalidOperationException("No measured journey.");
                await ResidentClock.Stop(saveKey,identity,specialist,s,position);
                pending=null;
                return "stopped";
            }

            async Task<string> ConfirmSpecialist(Step step,bool success,long elapsed)
            {
                var outcome=await ResidentClock.Settle(saveKey,identity,specialist,step,success,elapsed,DestinationFull);
                ConfirmedEnergy=outcome.Energy;
                MeasuredTrips=outcome.Journeys;
                pending=null;
                return outcome.State;
            }
        }

        internal sealed partial class ResidentClock
        {
            static string Address(WorkSite place) => Address(place.Name,place.Position);
            static string Address(string name,Site at) => name+"/"+Alias(JsonSerializer.Serialize(at));

            // The simulation takes 64 ways out of a place and 2048 places, and never forgets one. Somebody who fells trees
            // comes to a new place every day. So everybody knows this many of each kind, and the next one takes the name of
            // the one that they have not seen for the longest time.
            const int Known=6;

            // The name of a place in the simulation. Only for places that were arranged.
            string Named(WorkSite place)
            {
                string own=Node(Address(place));
                foreach (var (name,stands) in map.Moved) if (stands==own) return name;
                return own;
            }

            async Task Arrange(WorkSurvey view,string here)
            {
                foreach (var place in view.Sites)
                {
                    string own=Node(Address(place)), name=Named(place);
                    // Its own name can stand for another place by now.
                    if (name==own && (!map.Sites.Contains(own) || map.Moved.ContainsKey(own)))
                    {
                        var alike=map.Sites.Where(s=>s.StartsWith(Node(place.Name+"/"),StringComparison.Ordinal)).ToArray();
                        // A bed keeps what the simulation knows about its nights.
                        if (place.Name!="bed" && alike.Length>=Known)
                        {
                            var used=view.Sites.Select(Named).Append(here).ToHashSet();
                            name=alike.Where(s=>!used.Contains(s)).OrderBy(s=>map.Seen.GetValueOrDefault(s)).ThenBy(s=>s,StringComparer.Ordinal).First();
                            foreach (var edge in map.Connections.Keys.Where(e=>e.StartsWith(name+">",StringComparison.Ordinal) || e.EndsWith(">"+name,StringComparison.Ordinal)).ToArray())
                            {
                                int to=edge.IndexOf('>');
                                await Change("disconnect",edge[..to],edge[(to+1)..]);
                                map.Connections.Remove(edge);
                            }
                            if (name==own) map.Moved.Remove(name); else map.Moved[name]=own;
                        }
                        else await Site(own);
                    }
                    map.Seen[name]=tick;
                }
            }

            async Task Observe(WorkSurvey view,string here)
            {
                await Arrange(view,here);
                // Earlier work may have gone to other places. A way through one of them could look shorter, but nobody
                // knows now whether it is still there. The next work that needs it measures it again.
                var used=view.Sites.Select(s=>here+">"+Named(s)).ToHashSet();
                foreach (var old in map.Connections.Keys.Where(e=>e.StartsWith(here+">",StringComparison.Ordinal) && !used.Contains(e) && !map.Closed.Contains(e)).ToArray())
                {
                    await Change("disconnect",here,old[(here.Length+1)..]);
                    map.Connections.Remove(old);
                }
                foreach (var site in view.Sites)
                {
                    string id=Named(site);
                    bool reachable=site.Access && site.Steps>=0;
                    if (id!=here)
                    {
                        string edge=here+">"+id;
                        int cost=map.Connections.GetValueOrDefault(edge);
                        // Estimates describe observed steps in units of four cells. Only the
                        // current site gains new outgoing edges. No inferred reverse journeys.
                        int estimate=Math.Max(1,(site.Steps+3)/4);
                        // A confirmed stop closes the previous segment. Require a new
                        // physical observation before reopening its forward passage.
                        if (reachable && map.Closed.Remove(edge)) await Passage(here,id,true);
                        if (reachable && cost!=estimate)
                        {
                            await Change("connect",here,id,estimate);
                            map.Connections[edge]=estimate;
                        }
                        else if (!reachable && cost>0)
                        {
                            await Change("disconnect",here,id);
                            map.Connections.Remove(edge);
                        }
                    }
                    long revision=map.Reports.GetValueOrDefault(id)+1;
                    await cli.Call("reportFacility",new {actorId=actor,siteId=id,source="server",revision,tick,
                        access=reachable,accepting=reachable && site.Accepting,
                        tools=reachable && site.Name is not ("store" or "bed") ? new[]{site.Name}:Array.Empty<string>()});
                    map.Reports[id]=revision;
                }
            }

            // Places used before revisions were recorded were closed once.
            async Task Passage(string from,string to,bool open)
            {
                string edge=from+">"+to;
                int revision=map.Passages.GetValueOrDefault(edge,open?1:0)+1;
                await cli.Call("setPassage",new {from,to,open,revision});
                map.Passages[edge]=revision;
            }

            async Task Disconnect(string from)
            {
                foreach(var edge in map.Connections.Keys.Where(x=>x.StartsWith(from+">",StringComparison.Ordinal)).ToArray())
                {
                    await Change("disconnect",from,edge.Substring(from.Length+1));
                    map.Connections.Remove(edge);
                }
            }

            // Access is a one-step lease. Another resident can advance this save before
            // our next physical survey. Keep the route history but withdraw the executor's
            // station offers so no new operation can reserve a superseded survey.
            async Task ReleaseStations()
            {
                foreach (var id in map.Reports.Keys.Where(id=>id.StartsWith(Node(""),StringComparison.Ordinal)).ToArray())
                {
                    long revision=map.Reports[id]+1;
                    await cli.Call("reportFacility",new {actorId=actor,siteId=id,source="server",revision,tick,
                        access=false,accepting=false,tools=Array.Empty<string>()});
                    map.Reports[id]=revision;
                }
            }

            async Task Sleep(int version)
            {
                await cli.Call("defineAction",new {actionId="sleep",version,resourceId="bed",units=1,duration=2,
                    effects=new[]{new Effect("energy",Refreshed)}.Select(e=>new {needId=e.NeedId,delta=e.Delta})});
                map.Refreshes=Refreshed;
            }

            async Task Night(WorkSurvey view)
            {
                if (view.Night<0 || person.LastNight==view.Night) return;
                var bed=view.Sites.Single(s=>s.Name=="bed");
                Require(bed.Position==view.Grant.Terms.Bed && view.WakeAt>view.Hour &&
                    view.Grant.Terms.Ends>view.WakeAt && bed.Access && bed.Steps>=0,"Bed or overnight rights unavailable.");
                string site=Named(bed);
                // One target for each bed. A place has room for a limited number, and a bed is used for years.
                string target="rest/"+Alias(site);
                await EndRest();
                // #306. Sixty was too little for a day of work. The simulation changes that only while nobody sleeps, so
                // the first one who goes to bed does it.
                if (map.Refreshes!=Refreshed)
                    try { await Sleep(2); }
                    catch (InvalidDataException e) when (e.Message==Refused+"defineAction") { }
                await Supply(site,target,"bed");
                // Solver ticks are shared, not game hours. Allow the six outstanding
                // physical watchdogs (300 seconds at four ticks per second) plus travel.
                // The actual right to mount still ends at the calendar wake boundary.
                long until=tick+6*300*4+96;
                // The simulation keeps 32 commitments for each person, and an ended one still counts. So every night in
                // this bed is the same one.
                var rest=person.Nights.Remove(target,out var before) ? before with {Revision=before.Revision+1} :
                    new Rest("night/"+Alias(actor+"/"+target),target,tick,Forever);
                async Task Promise() => await cli.Call("setCommitment",new {actorId=actor,authority="agreement",goalId=rest.Goal,revision=rest.Revision,
                    actionId="sleep",targetId=target,start=rest.Start,end=rest.End,importance=80,urgency=20});
                try { await Promise(); }
                // Whoever has slept in many beds since then has forgotten this one.
                catch (InvalidDataException) when (before!=null) { rest=new Rest(rest.Goal,target,tick,Forever); await Promise(); }
                await cli.Call("reportDirection",new {actorId=actor,goalId=rest.Goal,goalRevision=rest.Revision,revision=1,
                    tick,until,siteId=site,targetId=target,source="agreement",basis="reported"});
                person.Rest=rest;
                person.Sleep=target;
                person.LastNight=view.Night;
            }

            // #186. A night that somebody slept through without an order. They went to bed and got up in the game already,
            // and now it counts here too. Every night counts once. Returns their energy.
            internal static Task<int> Slept(string save,string identity,WorkSurvey view) =>
                Run(save,identity,async c =>
                {
                    var p=c.person;
                    var terms=view.Grant.Terms;
                    Require(terms.World==save && terms.Person==identity && terms.Ticket==p.Grant && view.Grant.Current(view.Hour) &&
                        view.Night>=0 && p.Pending==null,"No bed, or an unresolved operation.");
                    // With an order the simulation sent them to bed itself.
                    if (p.Order!=null || p.LastNight==view.Night && p.Rest==null) return await c.Energy();
                    await c.Wakeful();
                    await c.Observe(view,(await c.Mind()).GetProperty("place").GetString());
                    await c.Night(view);
                    var idle=new Job(null,terms.Duty,null,null,null);
                    for (int i=0;i<16;i++)
                    {
                        if (!(await c.Mind()).TryGetProperty("step",out var step)) { await c.Advance(c.tick+1); continue; }
                        bool rest=step.GetProperty("purpose").GetString()=="act";
                        Require(!step.TryGetProperty("work",out _) && (!rest || step.GetProperty("targetId").GetString()==p.Sleep),"Something else than sleep.");
                        (p.Pending,p.Since)=(step.GetProperty("token").GetString(),c.map.Revision);
                        var done=await c.Settled(idle,new Step(c.actor,null,0,p.Pending,"bed",new Offer(rest ? "rest" : "walk","bed",rest ? 2 : 0,0),0,0),true,0,false);
                        if (rest) return done.Energy;
                        // Every receipt takes back what was reported about the place.
                        await c.Observe(view,(await c.Mind()).GetProperty("place").GetString());
                    }
                    throw new InvalidDataException("The night did not count.");
                });

            // Somebody who did not sleep as planned is no longer expected in bed. Otherwise they would go there all day,
            // and take no other offer. That night can still count.
            async Task Wakeful()
            {
                bool planned=person.Rest!=null;
                await EndRest();
                if (planned) person.LastNight=-1;
            }

            // A night is over once it was slept through or the next one begins.
            async Task EndRest()
            {
                person.Sleep=null;
                string bed=person.Rest?.Target;
                if (person.Rest is {} rest)
                {
                    rest=rest with {Revision=rest.Revision+1};
                    await cli.Call("setCommitment",new {actorId=actor,authority="agreement",goalId=rest.Goal,revision=rest.Revision,active=false,
                        actionId="sleep",targetId=rest.Target,start=rest.Start,end=rest.End,importance=80,urgency=20});
                    if (rest.End==Forever) person.Nights[rest.Target]=rest;
                    person.Rest=null;
                }
                await Unasked("act");
                if (bed!=null) await Unmade(bed);
            }

            // #307. Everybody shares one timeline. While somebody else works, the simulation can plan a step that nobody here
            // asked for yet. Sleep that is over, and the work of an order that ends, must not stay behind.
            async Task Unasked(string purpose=null)
            {
                if (person.Pending!=null || !(await Mind()).TryGetProperty("step",out var step) ||
                    purpose!=null && step.GetProperty("purpose").GetString()!=purpose) return;
                (person.Pending,person.Since)=(step.GetProperty("token").GetString(),map.Revision);
                await Declined(step);
            }

            // It did not happen in the game.
            async Task Declined(JsonElement step)
            {
                var p=person;
                var (verb,duration)=step.GetProperty("purpose").GetString() switch { "seek" or "explore" or "return" => ("walk",0), "act" => ("rest",2), _ => (p.Condition,1) };
                await Settled(new(p.Order,p.Training,null,null,null),new(actor,p.Order,0,p.Pending,"",new Offer(verb,"",duration,0),0,0),false,0,false);
            }

            internal static Task<Step> Choose(string save,string identity,Job job,string stage,WorkSurvey view) =>
                Run(save,identity,async c =>
                {
                    var p=c.person;
                    var terms=view.Grant.Terms;
                    Require(terms.World==save && terms.Person==identity && terms.Duty==job.Duty &&
                        p.Training==job.Duty && terms.Ticket==p.Grant && view.Grant.Current(view.Hour) &&
                        p.Pending==null,"No matching active grant or unresolved operation.");
                    var place=(await c.Mind()).GetProperty("place").GetString();
                    await c.Arrange(view,place);
                    string dest=c.Named(view.Sites.Single(s=>s.Name=="store"));
                    string locations=Alias(string.Join("|",view.Sites.Select(Address).OrderBy(x=>x)));
                    if (p.Order==null)
                    {
                        Require(stage==job.First && p.Last!=job.Id,"Unexpected first stage or replay.");
                        // #322. In version 1 every step took two, and whoever carries things was worn out by noon.
                        await c.cli.Call("defineProcedure",new {id=job.Procedure,version=2,
                            operations=job.Operations.Select(o=>Actions.Cost(o) is >0 and var cost ?
                                (object)new {id=o.verb,input=o.verb,output=o.result,duration=1,tool=o.site,effects=new[]{new {needId="energy",delta=-cost}}} :
                                new {id=o.verb,input=o.verb,output=o.result,duration=1,tool=o.site})});
                        // Four ticks a second. A kiln can keep them busy for an hour, and they end a failed order themselves.
                        var opened=await c.cli.Call("openOrder",new {orderId=job.Id,actorId=c.actor,subjectId="ticket/"+job.Id,
                            quantity=1,condition=stage,procedureId=job.Procedure,version=2,final="deposit",destination=dest,
                            authority="agreement",source="server",deadline=c.tick+1000000,importance=20});
                        Require(opened.GetProperty("applied").GetBoolean(),"Previously settled order.");
                        p.Order=job.Id;
                        p.Condition=stage;
                        p.Locations=locations;
                    }
                    Require(p.Order==job.Id && p.Condition==stage && p.Locations==locations,"Changed subject, location or stage.");
                    JsonElement step=default;
                    // #502. Whoever cannot go on with their order for a moment looks at places meanwhile that they have not seen for
                    // long, since ab33c7f. Their next station can be free again by now, so they are asked once more. When it is
                    // not, they say what is in the way instead of walking about.
                    for (int asked=0;asked<3;asked++)
                    {
                        await c.Observe(view,place);
                        if (view.Night<0) await c.Wakeful();
                        await c.Night(view);
                        for(int i=0;i<12;i++)
                        {
                            var m=await c.Mind();
                            if(m.TryGetProperty("step",out step)) break;
                            await c.Advance(c.tick+1);
                        }
                        if (step.ValueKind!=JsonValueKind.Object) break;
                        string why=step.GetProperty("purpose").GetString();
                        if (why is not ("explore" or "return") && (why!="act" || p.Sleep!=null)) break;
                        step=default;
                        await c.Unasked();
                    }
                    Require(step.ValueKind==JsonValueKind.Object,stage=="deposit" && view.Full!=null ? view.Full :
                        view.NoWay(stage=="deposit" ? "store" : job.Operations.FirstOrDefault(o=>o.verb==stage).site) ??
                        $"No authorized action. Check route, needs and supplies. ({stage} at {place}: {string.Join(", ",view.Sites.Select(s=>$"{s.Name} {s.Steps}{(s.Access ? "" : " closed")}{(s.Accepting ? "" : " full")}"))})");
                    string purpose=step.GetProperty("purpose").GetString();
                    string targetId=step.GetProperty("destination").GetString();
                    var target=view.Sites.Single(s=>c.Named(s)==targetId);
                    Require(target.Access && target.Steps>=0,"Stale route or closed station.");
                    string verb;
                    if (purpose is "seek" or "explore" or "return")
                    {
                        Require(!step.TryGetProperty("work",out _) && targetId!=place,"Invalid trip.");
                        verb="walk";
                    }
                    else if (purpose=="act")
                    {
                        Require(target.Name=="bed" && targetId==place && p.Sleep!=null &&
                            step.GetProperty("actionId").GetString()=="sleep" &&
                            step.GetProperty("targetId").GetString()==p.Sleep,"Invalid rest.");
                        verb="rest";
                    }
                    else
                    {
                        var w=step.GetProperty("work");
                        bool delivery=stage=="deposit";
                        var rule=delivery ? (verb:"deposit",result:"deposit",site:"store") : job.Operations.Single(o=>o.verb==stage);
                        Require(targetId==place && target.Name==rule.site &&
                            purpose==(delivery?"deliver":"operate") && (!delivery || target.Accepting) &&
                            w.GetProperty("orderId").GetString()==job.Id && w.GetProperty("subjectId").GetString()=="ticket/"+job.Id &&
                            w.GetProperty("procedureId").GetString()==job.Procedure && w.GetProperty("version").GetInt32() is 1 or 2 &&
                            w.GetProperty("quantity").GetInt32()==1 && w.GetProperty("source").GetString()=="server" &&
                            w.GetProperty("input").GetString()==stage && w.GetProperty("output").GetString()==rule.result &&
                            (delivery || w.GetProperty("operation").GetString()==stage),"Unverified physical operation.");
                        verb=rule.verb;
                    }
                    string token=step.GetProperty("token").GetString();
                    Require(!string.IsNullOrWhiteSpace(token),"Missing operation token.");
                    (p.Pending,p.Since)=(token,c.map.Revision);
                    return new Step(c.actor,job.Id,0,token,target.Name,new Offer(verb,target.Name,verb=="rest"?2:1,0),0,0);
                });

            internal static Task<bool> Stop(string save,string identity,Job job,Step s,Site position) =>
                Run(save,identity,c => c.Stopped(job,s,position));

            async Task<bool> Stopped(Job job,Step s,Site position)
            {
                var c=this;
                Require(c.person.Order==job.Id && c.person.Pending==s.Token,"Wrong journey.");
                var mind=await c.Mind();
                var step=mind.GetProperty("step");
                Require(s.Actor==c.actor &&
                    step.GetProperty("token").GetString()==s.Token && !step.TryGetProperty("work",out _),
                    "Wrong journey.");
                string origin=mind.GetProperty("place").GetString();
                string destination=step.GetProperty("destination").GetString();
                // The simulation holds a limited number of places, so a villager's last stop is moved here.
                // Interrupted again on the way out of one, they stop at the other.
                string siteId=c.Node("stop/a");
                if (origin==siteId) siteId=c.Node("stop/b");
                await c.Site(siteId);
                // Routes seen from its last position do not hold here.
                await c.Disconnect(siteId);
                // The measured threshold lies on this segment. No future traversal
                // is authorized by that fact. Keep these links closed to planning.
                foreach(var (from,to) in new[]{(origin,siteId),(siteId,destination)})
                {
                    await c.Change("connect",from,to);
                    await c.Passage(from,to,false);
                    c.map.Closed.Add(from+">"+to);
                }
                var result=await c.cli.Call("stopJourney",new {world=c.map.World,eventId="stop/"+s.Token,
                    actorId=c.actor,revision=0,token=s.Token,origin,destination,siteId,tick=c.tick,
                    mapRevision=c.map.Revision,reason="passageInterrupted"});
                Require(result.GetProperty("applied").GetBoolean() &&
                    (await c.Mind()).GetProperty("place").GetString()==siteId,"Position unconfirmed.");
                await c.ReleaseStations();
                c.person.StopSite=siteId;
                c.person.StopPosition=position;
                c.person.Pending=null;
                return true;
            }

            internal static Task<Outcome> Settle(string save,string identity,Job job,Step receipt,bool success,long elapsed,bool full) =>
                Run(save,identity,c => c.Settled(job,receipt,success,elapsed,full));

            async Task<Outcome> Settled(Job job,Step receipt,bool success,long elapsed,bool full)
            {
                var c=this;
                var p=c.person;
                Require(p.Order==job.Id && p.Pending==receipt.Token,"Unmatched receipt.");
                var mind=await c.Mind();
                var step=mind.GetProperty("step");
                string verb=receipt.Offer.Verb;
                Require(receipt.Actor==c.actor &&
                    step.GetProperty("token").GetString()==receipt.Token,"Unmatched receipt.");
                long due=step.GetProperty("dueTick").GetInt64();
                long started=due-(verb=="walk"?step.GetProperty("travelTicks").GetInt64():receipt.Offer.Duration);
                await c.Advance(Math.Max(due,started+elapsed));
                Require((await c.Mind()).GetProperty("waiting").GetBoolean(),"Early receipt.");
                string site=step.GetProperty("destination").GetString();
                object data=new {actorId=c.actor,token=p.Pending,success};
                if (verb=="walk" && success)
                    data=new {actorId=c.actor,token=p.Pending,success,elapsed=Math.Max(1,elapsed)};
                if (step.TryGetProperty("work",out var w))
                {
                    string condition=w.GetProperty(success?"output":"input").GetString();
                    object work=success ? new {orderId=job.Id,subjectId="ticket/"+job.Id,quantity=1,siteId=site,source="server",condition} :
                        new {orderId=job.Id,subjectId="ticket/"+job.Id,quantity=1,siteId=site,source="server",condition,
                            failure=verb=="deposit" && full?"destinationFull":"interrupted"};
                    data=new {actorId=c.actor,token=p.Pending,success,work};
                    p.Condition=condition;
                }
                if (success && verb=="rest")
                {
                    // Switched off first. A commitment that was kept once is never due again.
                    if (step.TryGetProperty("targetId",out var slept) && slept.ValueKind==JsonValueKind.String) c.map.Used.Add(slept.GetString());
                    if (p.Rest!=null) c.map.Used.Add(p.Rest.Target);
                    await c.EndRest();
                }
                var result=await c.cli.Call("respondAutonomy",data);
                string kind=result.GetProperty("kind").GetString();
                Require(result.GetProperty("actorId").GetString()==c.actor &&
                    result.GetProperty("step").GetProperty("token").GetString()==p.Pending &&
                    (success ? kind==(verb switch {"walk"=>"arrived","rest"=>"completed","deposit"=>"delivered",_=>"processed"})
                       : kind is "refused" or "declined" or "blocked"),"Unexpected settlement.");
                await c.ReleaseStations();
                p.Pending=null;
                if (success && verb=="deposit")
                {
                    p.Last=job.Id;
                    p.Order=null;
                    p.Completed++;
                    // No host executor remains after delivery. Do not promise an unobserved journey.
                    await c.Disconnect(site);
                    await c.Advance(c.tick+1);
                }
                int trips=(await c.cli.Call("routeStatus",new {actorId=c.actor,siteId=site})).GetProperty("history").GetArrayLength();
                return new Outcome(success?"completed":"declined",await c.Energy(),trips);
            }
        }
    }
}
