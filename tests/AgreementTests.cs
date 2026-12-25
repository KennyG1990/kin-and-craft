using System.Text.Json;
using VillageSample;

internal static class AgreementTests
{
    internal static async Task Run(Action<bool,string> check)
    {
        string Key() => Guid.NewGuid().ToString("N");
        var bed = new Site(4,5,6,0);
        var v = Register.Found(Key(), "owner", "Oak", bed);
        foreach (var (title,duty,day) in new[]{("Smith","smith",true),("Miller","mill",true),("Botanist","garden",false)})
        {
            check(Duties.Offered(title,duty,true,out var length)==duty && length=="","eight-hour invitation");
            check((Duties.Offered(title,duty+"-day",true,out length)!=null)==day && length=="day","full day eligibility");
            check((Duties.Offered(title,duty+"-stay",true,out length)!=null)==day && length=="stay",$"{duty} {(day ? "can" : "cannot")} stay for good");
        }
        check(Duties.Offered("Smith","mill",true,out _)==null && Duties.Offered("Smith","smith-day",false,out _)==null &&
            Duties.Offered("Visitor","mill",true,out _)==null && Duties.Offered("Visitor","home",true,out _)=="home" &&
            Duties.Offered("Smith","home-day",true,out _)==null && Duties.Offered("Smith","home-stay",true,out _)=="home" &&
            Duties.Offered("Smith","smith-for-ever",true,out _)==null,"unknown, forged and restricted duties");
        var t = new Proposal(v.World,v.Id,v.Revision,v.Owner,Key(),"mill",bed,Key(),100,12,20);
        var yes = await t.Consider("mill",80);
        var counter = await (t with { Person=Key(), Ticket=Key() }).Consider("garden",90);
        var tired = await (t with { Person=Key(), Ticket=Key() }).Consider("mill",5);
        var home = await (t with { Person=Key(), Ticket=Key(), Duty="home" }).Consider("garden",95);
        Console.WriteLine($"native decisions {yes.Answer} {counter.Answer} {tired.Answer} {home.Answer}");
        check(yes.Answer=="endorse" && counter.Answer=="counter" && tired.Answer=="decline" &&
              home.Answer=="endorse","Society Sim evaluates offer against needs and preference");
        void Reject(Func<Register> attempt,string message)
        {
            try { attempt(); } catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
            { check(true,message); return; }
            throw new Exception(message);
        }
        Register Confirm(Register r,Endorsement e) => r.Confirm(e,"owner",e.Terms.Person,e.Terms.Ticket,50,13,true);
        var waiting=Confirm(v,yes).Admission(t.Ticket,true);
        check(Register.Decode(JsonSerializer.SerializeToUtf8Bytes(waiting),v.World).Active(t.Person,13)==null &&
            waiting.Admission(t.Ticket,false).Allows("owner",t.Person,"mill",13,t.Ticket),"admission pending across save");
        // Somebody who had to go has no bed any more, so they agree again at once.
        var again = t with { Person=Key(), Ends=Proposal.Never };
        for (int turn=1;turn<4;turn++)
        {
            var asked = await (again with { Ticket=Key() }).Consider("mill",80);
            check(asked.Answer=="endorse",$"asked for the {turn}. time to live here: {asked.Answer}");
            check(await Society.ResidentClock.Confirm(asked)==80-8*turn,"moving in costs the same every time");
        }
        // #392. Everybody in a world has the same clock, and it goes on while others work. Who is asked still joins.
        var asks = await (again with { Person=Key(), Ticket=Key() }).Consider("mill",80);
        for (int other=0;other<3;other++)
            await Society.ResidentClock.Confirm(await (again with { Person=Key(), Ticket=Key() }).Consider("mill",80));
        int kept;
        try { kept=await Society.ResidentClock.Confirm(asks); } catch (InvalidDataException e) { Console.WriteLine(e.Message); kept=-1; }
        check(kept==72,$"somebody agrees, three others move in, and then the first one does: {kept}");
        // #183. Someone who stays.
        const double years = 24*9*12*40;
        var staying = await (t with { Person=Key(), Ticket=Key(), Ends=Proposal.Never }).Consider("mill",80);
        check(staying.Answer=="endorse" && staying.Terms.Stays && staying.Terms.Nights && !t.Stays,"someone accepts to stay for good");
        check(!(t with { Ends=t.Starts+25 }).Valid && !(t with { Ends=Proposal.Never*2 }).Valid,"nothing between a day and for good");
        var settled = Confirm(v,staying);
        settled = Register.Decode(JsonSerializer.SerializeToUtf8Bytes(settled),v.World);
        check(settled.Allows("owner",staying.Terms.Person,"mill",years,staying.Terms.Ticket),"after forty years they still live there, also in a saved game");
        var lodger = await (t with { Person=Key(), Ticket=Key(), Revision=settled.Revision }).Consider("mill",80);
        Reject(()=>Confirm(settled,lodger),"nobody else gets their bed");
        var gone = settled.Release("owner",staying.Terms.Ticket);
        check(gone.Active(staying.Terms.Person,years)==null,"the player can still end it");
        var next = await (t with { Person=Key(), Ticket=Key(), Revision=gone.Revision }).Consider("mill",80);
        check(Confirm(gone,next).Active(next.Terms.Person,13)!=null,"then the bed is free again");
        var weaving = await (t with { Person=Key(), Ticket=Key(), Duty="weave" }).Consider("weave",90);
        var textile = Confirm(v,weaving);
        var carpenter = await (t with { Person=Key(), Ticket=Key(), Duty="carpentry" }).Consider("carpentry",90);
        var shop = Confirm(v,carpenter);
        check(shop.Allows("owner",carpenter.Terms.Person,"carpentry",13,carpenter.Terms.Ticket) &&
            !shop.Allows("owner",carpenter.Terms.Person,"weave",13,carpenter.Terms.Ticket) &&
            !shop.Allows("owner",carpenter.Terms.Person,"carpentry",20,carpenter.Terms.Ticket) &&
            !shop.Allows("owner",carpenter.Terms.Person,"carpentry",13,weaving.Terms.Ticket) &&
            !textile.Allows("owner",weaving.Terms.Person,"carpentry",13,weaving.Terms.Ticket),"carpentry scope, expiry and crossed tickets");
        var arborist = await (t with { Person=Key(), Ticket=Key(), Duty="arborist" }).Consider("arborist",90);
        var timber = Confirm(v,arborist);
        check(timber.Allows("owner",arborist.Terms.Person,"arborist",13,arborist.Terms.Ticket) &&
            !timber.Allows("owner",arborist.Terms.Person,"carpentry",13,arborist.Terms.Ticket) &&
            !timber.Allows("owner",arborist.Terms.Person,"arborist",20,arborist.Terms.Ticket) &&
            !timber.Allows("owner",arborist.Terms.Person,"arborist",13,carpenter.Terms.Ticket) &&
            !shop.Allows("owner",carpenter.Terms.Person,"arborist",13,carpenter.Terms.Ticket),"arborist scope, expiry and crossed tickets");
        var potterOffer = await (t with { Person=Key(), Ticket=Key(), Duty="potter" }).Consider("potter",90);
        var pottery = Confirm(v,potterOffer);
        check(pottery.Allows("owner",potterOffer.Terms.Person,"potter",13,potterOffer.Terms.Ticket) &&
            !pottery.Allows("owner",potterOffer.Terms.Person,"arborist",13,potterOffer.Terms.Ticket) &&
            !pottery.Allows("owner",potterOffer.Terms.Person,"potter",20,potterOffer.Terms.Ticket) &&
            !pottery.Allows("owner",potterOffer.Terms.Person,"potter",13,arborist.Terms.Ticket) &&
            !timber.Allows("owner",arborist.Terms.Person,"potter",13,arborist.Terms.Ticket),"potter scope, expiry and crossed tickets");
        var glassOffer = await (t with { Person=Key(), Ticket=Key(), Duty="glass" }).Consider("glass",90);
        var glass = Confirm(v,glassOffer);
        check(glass.Allows("owner",glassOffer.Terms.Person,"glass",13,glassOffer.Terms.Ticket) &&
            !glass.Allows("owner",glassOffer.Terms.Person,"potter",13,glassOffer.Terms.Ticket) &&
            !glass.Allows("owner",glassOffer.Terms.Person,"glass",20,glassOffer.Terms.Ticket) &&
            !glass.Allows("owner",glassOffer.Terms.Person,"glass",13,potterOffer.Terms.Ticket) &&
            !pottery.Allows("owner",potterOffer.Terms.Person,"glass",13,potterOffer.Terms.Ticket),"glass scope, expiry and crossed tickets");
        var cookOffer = await (t with { Person=Key(), Ticket=Key(), Duty="cook" }).Consider("cook",90);
        var cooking = Confirm(v,cookOffer);
        check(cooking.Allows("owner",cookOffer.Terms.Person,"cook",13,cookOffer.Terms.Ticket) &&
            !cooking.Allows("owner",cookOffer.Terms.Person,"baker",13,cookOffer.Terms.Ticket) &&
            !cooking.Allows("owner",cookOffer.Terms.Person,"cook",20,cookOffer.Terms.Ticket) &&
            !cooking.Allows("owner",cookOffer.Terms.Person,"cook",13,glassOffer.Terms.Ticket) &&
            !glass.Allows("owner",glassOffer.Terms.Person,"cook",13,glassOffer.Terms.Ticket),"cook scope, expiry and crossed tickets");
        var bakerOffer = await (t with { Person=Key(), Ticket=Key(), Duty="baker" }).Consider("baker",90);
        var baking = Confirm(v,bakerOffer);
        check(baking.Allows("owner",bakerOffer.Terms.Person,"baker",13,bakerOffer.Terms.Ticket) &&
            !baking.Allows("owner",bakerOffer.Terms.Person,"cook",13,bakerOffer.Terms.Ticket) &&
            !baking.Allows("owner",bakerOffer.Terms.Person,"baker",20,bakerOffer.Terms.Ticket) &&
            !baking.Allows("owner",bakerOffer.Terms.Person,"baker",13,cookOffer.Terms.Ticket) &&
            !cooking.Allows("owner",cookOffer.Terms.Person,"baker",13,cookOffer.Terms.Ticket),"baker scope, expiry and crossed tickets");
        check(textile.Allows("owner",weaving.Terms.Person,"weave",13,weaving.Terms.Ticket) &&
            !textile.Allows("owner",weaving.Terms.Person,"garden",13,weaving.Terms.Ticket) &&
            !textile.Allows("owner",weaving.Terms.Person,"weave",20,weaving.Terms.Ticket) &&
            !textile.Allows("other",weaving.Terms.Person,"weave",13,weaving.Terms.Ticket),"weaver permission scope");
        using (var sim = new Society.Actions(v.World,t.Person,Key(),new Need("materials",0),new Need("order",0)))
        {
            foreach (string verb in new[]{"spin","spin","spin","spin","weave"})
            {
                var offer = new Offer(verb,"stock",4,0,verb=="spin" ? new Effect("materials",25) : new Effect("order",100));
                var step = await sim.Choose(offer);
                check(step != null && step.Offer.Verb==verb && await sim.Settle(step,true,4)=="completed",
                    "repeatable textile operation "+verb);
            }
        }
        Reject(()=>Confirm(v,counter),"counter is not consent");
        Reject(()=>Confirm(v,tired),"refusal is not consent");
        Reject(()=>v.Confirm(yes,"other",t.Person,t.Ticket,50,13,true),"wrong issuer");
        Reject(()=>v.Confirm(yes,"owner",Key(),t.Ticket,50,13,true),"other resident");
        Reject(()=>v.Confirm(yes,"owner",t.Person,Key(),50,13,true),"different offer");
        Reject(()=>v.Confirm(yes,"owner",t.Person,t.Ticket,100,13,true),"expired offer");
        Reject(()=>v.Confirm(yes,"owner",t.Person,t.Ticket,50,13,false),"lost bed");
        var joined = Confirm(v,yes);
        // Rewinding the clock must not let a second booking overlap a future grant.
        var early = home with { Terms = home.Terms with { Revision=joined.Revision, Starts=8, Ends=15 } };
        Register Book(Endorsement e) => joined.Confirm(e,v.Owner,e.Terms.Person,e.Terms.Ticket,50,9,true);
        Reject(()=>Book(early),"rewind cannot share a bed");
        Reject(()=>Book(early with { Terms=early.Terms with { Person=t.Person, Bed=bed with { X=8 } } }),
            "rewind cannot assign one resident twice");
        var conflict = joined with { Revision=3, History=new[] { joined.History[0],new Grant(early.Terms,early.Evidence,false) } };
        Reject(()=>Register.Decode(JsonSerializer.SerializeToUtf8Bytes(conflict),v.World),"overlapping bed on load");
        var adjacent = Book(early with { Terms=early.Terms with { Ends=12 } });
        check(Register.Decode(JsonSerializer.SerializeToUtf8Bytes(adjacent),v.World).History.Length==2,
            "nonoverlapping bookings can meet at the boundary");
        check(Confirm(joined,yes)==joined && joined.History.Length==1,"duplicate confirmation returns original");
        Reject(()=>Confirm(joined,home),"stale proposal");
        var competing = await (home.Terms with {Ticket=Key(),Revision=joined.Revision}).Consider("garden",95);
        Reject(()=>Confirm(joined,competing),"one bed only");
        var room = Confirm(v,home);
        check(room.Active(home.Terms.Person,13)!=null && !room.Allows(v.Owner,home.Terms.Person,"mill",13,home.Terms.Ticket),"housing no work");
        bool Audience(Register r, Proposal p, string who="owner", double at=13, bool delivery=false) =>
            Notices.Allowed(r,who,p.World,p.Person,p.Ticket,at,delivery);
        check(Audience(joined,t,delivery:true) && Audience(room,home.Terms) &&
              !Audience(room,home.Terms,delivery:true),"bed reports do not grant work rights");
        check(!Audience(joined,t,"other") && !Audience(joined,t,at:20) &&
              !Audience(joined,t with { Person=Key() }) && !Audience(joined,t with { Person=Key(), Ticket=Key() }) &&
              !Audience(joined,t with { World=Key() }) && !Audience(joined.Release(v.Owner,t.Ticket),t),
              "reports reject unrelated, expired, forged, stale and withdrawn grants");
        check(Notices.Change(null,t.Ticket,true)==1 && Notices.Change(t.Ticket,t.Ticket,true)==0 &&
              Notices.Change(t.Ticket,t.Ticket,false)==-1 && Notices.Change("",t.Ticket,false)==0 &&
              Notices.Change(t.Ticket,Key(),false)==0,"one alert, one recovery, no stale clear");
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(joined);
        Reject(()=>Register.Decode(bytes,Key()),"other save");
        Reject(()=>Register.Decode(JsonSerializer.SerializeToUtf8Bytes(joined with {Schema=2}),v.World),"unknown schema");
        var saved = Register.Decode(bytes,v.World);
        bool Allowed(Register r,double hour=13) => r.Allows("owner",t.Person,"mill",hour,t.Ticket);
        check(Allowed(saved) && !Allowed(v) && !Allowed(saved,20) && !Allowed(saved,11),"restore, rewind and expiry");
        check(!saved.Allows("other",t.Person,"mill",13,t.Ticket) &&
              !saved.Allows("owner",t.Person,"workshop",13,t.Ticket),"foreign owner and wrong duty");
        Reject(()=>saved.Release("other",t.Ticket),"unauthorized dismissal");
        var ended = saved.Release("owner",t.Ticket);
        check(!Allowed(ended) && !Allowed(Confirm(ended,yes)),"dismissal and stale replay");

        // #256. A helper manages the village. The agreements stay with the founder.
        var helped = Register.Decode(JsonSerializer.SerializeToUtf8Bytes(saved.Helped(new Helper[] {new("friend","Friend"),new("friend","Twice"),new("","Nobody"),null,new("other",null)})),v.World);
        check(helped.Helpers.SequenceEqual(new[] {new Helper("friend","Friend")}) && helped.Managed("friend") && helped.Managed("owner") && !helped.Managed("other") && !helped.Managed(null),
            "a helper is kept once, and unusable ones are left out");
        check(Allowed(helped) && !helped.Allows("friend",t.Person,"mill",13,t.Ticket) && helped.Release("owner",t.Ticket).Managed("friend"),"a helper stays when an agreement ends");
        check(helped.Helped(Array.Empty<Helper>()).Helpers==null && !JsonSerializer.Serialize(saved).Contains("Helpers") && !saved.Managed("friend"),"a village without helpers is saved as before");
    }
}
