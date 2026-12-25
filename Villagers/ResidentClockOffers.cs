using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed partial class Society
    {
        internal sealed partial class ResidentClock
        {
            // What the first shift costs. Somebody who has less than that agrees only if a night comes with the work, and rests first.
            const int Joining=8;
            static string Join(string duty,bool tired) => "join/"+duty+(tired ? "/tired" : "");
            static string Admission(Proposal t) => "offer/"+Alias(JsonSerializer.Serialize(t));

            internal static Task<Endorsement> Consider(Proposal terms,string training,int energy) =>
                Run(terms.World,terms.Person,async c =>
                {
                    await c.Register(terms.Person,training,energy);
                    await c.Wakeful();
                    // Nobody is asked while they still live here. Whoever did before has lost that bed.
                    if (c.person.Grant!=null)
                    {
                        await c.cli.Call("reconcileNeedLevel",new {world=c.map.World,actorId=c.actor,needId="lodging",level=0,
                            revision=++c.person.Farewells,tick=c.tick,source="village",reason="They live here no longer.",wake=false});
                        c.person.Grant=null;
                    }
                    // Offer only legal exchanges. A counter must be reviewed as a new offer.
                    var choices=new[]{terms.Duty};
                    if (terms.Duty!="home" && terms.Duty!=training && Duties.Label(training)!=null)
                        choices=choices.Append(training).ToArray();
                    return await c.Ask(terms,choices,Admission(terms));
                });

            async Task<Endorsement> Ask(Proposal terms,string[] choices,string id)
            {
                bool tired=terms.Nights && await Energy()<Joining;
                var other="owner/"+Alias(terms.Owner);
                await cli.Call("bindActor",new {actorId=other,hostKey=other,kind="operator"});
                var mind=await Mind();
                string where=mind.GetProperty("place").GetString();
                await Supply(where,id,"offer");
                foreach (var duty in choices)
                {
                    // Admission reserves one shift of effort. An actual operation pays its own
                    // costs. Refusal and deferral spend nothing and do not restore energy.
                    var effects=duty=="home" || tired ? new[]{new Effect("lodging",100)} :
                        new[]{new Effect("lodging",100),new Effect("energy",-Joining)};
                    await cli.Call("defineAction",new {actionId=Join(duty,tired),version=1,
                        agreementOnly=true,resourceId="offer",duration=1,units=1,
                        requiredTag=duty is "home" or "workshop" ? null : "qualified/"+duty,
                        effects=effects.Select(e=>new {needId=e.NeedId,delta=e.Delta})});
                }
                long now=tick;
                var proposal=new {proposalId=id,revision=1,actorId=actor,other,identityRevision=1,
                    authority="roster",expires=now+2,terms=choices.Select(duty=>new {
                        termId=duty,actionId=Join(duty,tired),version=1,targetId=id,start=now,end=now+2}).ToArray()};
                await cli.Call("permitOffer",new {world=map.World,proposal,revision=1,tick=now,until=now+2,permitted=true});
                await cli.Call("submitOffer",proposal);
                var reply=await cli.Call("considerOffer",new {proposalId=id,revision=1,actorId=actor,authority="roster"});
                var answer=reply.GetProperty("decision").GetString();
                string option=reply.TryGetProperty("termId",out var term)?term.GetString():null;
                string proof=reply.TryGetProperty("token",out var token)?token.GetString():null;
                Require(answer switch {
                    "accept" => option==terms.Duty && proof!=null,
                    "counter" => option!=terms.Duty && choices.Contains(option) && proof!=null,
                    "decline" or "defer" => proof==null,
                    _ => false }, "Unexpected offer result.");
                return new Endorsement(terms, proof, answer=="accept"?"endorse":answer,option,
                    JsonSerializer.SerializeToElement(proposal));
            }

            // Called only once the server has checked the player's confirmation and stored
            // the exact allocation. Reconnecting invalidates the previous external permission.
            internal static Task<int> Confirm(Endorsement e) => Run(e.Terms.World,e.Terms.Person,async c =>
            {
                var t=e.Terms;
                var id=Admission(t);
                Require(e.Answer=="endorse" && e.Option==t.Duty && e.Proposal.GetProperty("proposalId").GetString()==id,
                    "Different reviewed offer.");
                if (c.person.Grant==t.Ticket) return await c.Energy();
                // #392. Everybody in a world has the same clock, and it goes on while others work. Until somebody has read the terms and
                // agrees to them, the offer has often run out. Then the same offer is made once more, for the work that they agreed on.
                if (c.tick>=e.Proposal.GetProperty("expires").GetInt64())
                {
                    e=await c.Ask(t,new[] {t.Duty},id+"/"+c.tick);
                    Require(e.Answer=="endorse" && e.Option==t.Duty,"They changed their mind.");
                    id=e.Proposal.GetProperty("proposalId").GetString();
                }
                await c.cli.Call("permitOffer",new {world=c.map.World,proposal=e.Proposal,revision=2,tick=c.tick,
                    until=e.Proposal.GetProperty("expires").GetInt64(),permitted=true});
                await c.cli.Call("authorizeOffer",new {proposalId=id,revision=1,actorId=c.actor,authority="roster",
                    termId=e.Option,token=e.Evidence,approved=true});
                await c.Advance(c.tick+1);
                var actorState=await c.Mind();
                var step=actorState.GetProperty("step");
                string joined=step.GetProperty("actionId").GetString();
                Require((joined==Join(t.Duty,false) || joined==Join(t.Duty,true)) &&
                    step.GetProperty("targetId").GetString()==id,"Different admission step.");
                await c.Advance(step.GetProperty("dueTick").GetInt64());
                var receipt=await c.cli.Call("respondAutonomy",new {actorId=c.actor,token=step.GetProperty("token").GetString(),success=true});
                Require(receipt.GetProperty("kind").GetString()=="completed","Unsettled enrollment.");
                c.person.Grant=t.Ticket;
                await c.Advance(c.tick+1);
                return await c.Energy();
            });
        }
    }
}
