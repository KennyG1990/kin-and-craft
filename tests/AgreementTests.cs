using System.Text.Json;
using VillageSample;

internal static class AgreementTests
{
    internal static async Task Run(Action<bool,string> check)
    {
        string Key() => Guid.NewGuid().ToString("N");
        var bed = new Site(4,5,6,0);
        var v = Register.Found(Key(), "owner", "Oak", bed);
        var t = new Proposal(v.World,v.Id,v.Revision,v.Owner,Key(),"mill",bed,Key(),100,12,20);
        var yes = await t.Consider("mill",80,4);
        var counter = await (t with { Ticket=Key() }).Consider("garden",90,0);
        var tired = await (t with { Ticket=Key() }).Consider("mill",5,0);
        var home = await (t with { Person=Key(), Ticket=Key(), Duty="home" }).Consider("garden",95,0);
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
        var weaving = await (t with { Ticket=Key(), Duty="weave" }).Consider("weave",90,0);
        var textile = Confirm(v,weaving);
        var carpenter = await (t with { Ticket=Key(), Duty="carpentry" }).Consider("carpentry",90,0);
        var shop = Confirm(v,carpenter);
        check(shop.Allows("owner",t.Person,"carpentry",13,carpenter.Terms.Ticket) &&
            !shop.Allows("owner",t.Person,"weave",13,carpenter.Terms.Ticket) &&
            !shop.Allows("owner",t.Person,"carpentry",20,carpenter.Terms.Ticket) &&
            !shop.Allows("owner",t.Person,"carpentry",13,weaving.Terms.Ticket) &&
            !textile.Allows("owner",t.Person,"carpentry",13,weaving.Terms.Ticket),"carpentry scope, expiry and crossed tickets");
        var arborist = await (t with { Ticket=Key(), Duty="arborist" }).Consider("arborist",90,0);
        var timber = Confirm(v,arborist);
        check(timber.Allows("owner",t.Person,"arborist",13,arborist.Terms.Ticket) &&
            !timber.Allows("owner",t.Person,"carpentry",13,arborist.Terms.Ticket) &&
            !timber.Allows("owner",t.Person,"arborist",20,arborist.Terms.Ticket) &&
            !timber.Allows("owner",t.Person,"arborist",13,carpenter.Terms.Ticket) &&
            !shop.Allows("owner",t.Person,"arborist",13,carpenter.Terms.Ticket),"arborist scope, expiry and crossed tickets");
        var potterOffer = await (t with { Ticket=Key(), Duty="potter" }).Consider("potter",90,0);
        var pottery = Confirm(v,potterOffer);
        check(pottery.Allows("owner",t.Person,"potter",13,potterOffer.Terms.Ticket) &&
            !pottery.Allows("owner",t.Person,"arborist",13,potterOffer.Terms.Ticket) &&
            !pottery.Allows("owner",t.Person,"potter",20,potterOffer.Terms.Ticket) &&
            !pottery.Allows("owner",t.Person,"potter",13,arborist.Terms.Ticket) &&
            !timber.Allows("owner",t.Person,"potter",13,arborist.Terms.Ticket),"potter scope, expiry and crossed tickets");
        var glassOffer = await (t with { Ticket=Key(), Duty="glass" }).Consider("glass",90,0);
        var glass = Confirm(v,glassOffer);
        check(glass.Allows("owner",t.Person,"glass",13,glassOffer.Terms.Ticket) &&
            !glass.Allows("owner",t.Person,"potter",13,glassOffer.Terms.Ticket) &&
            !glass.Allows("owner",t.Person,"glass",20,glassOffer.Terms.Ticket) &&
            !glass.Allows("owner",t.Person,"glass",13,potterOffer.Terms.Ticket) &&
            !pottery.Allows("owner",t.Person,"glass",13,potterOffer.Terms.Ticket),"glass scope, expiry and crossed tickets");
        var cookOffer = await (t with { Ticket=Key(), Duty="cook" }).Consider("cook",90,0);
        var cooking = Confirm(v,cookOffer);
        check(cooking.Allows("owner",t.Person,"cook",13,cookOffer.Terms.Ticket) &&
            !cooking.Allows("owner",t.Person,"baker",13,cookOffer.Terms.Ticket) &&
            !cooking.Allows("owner",t.Person,"cook",20,cookOffer.Terms.Ticket) &&
            !cooking.Allows("owner",t.Person,"cook",13,glassOffer.Terms.Ticket) &&
            !glass.Allows("owner",t.Person,"cook",13,glassOffer.Terms.Ticket),"cook scope, expiry and crossed tickets");
        var bakerOffer = await (t with { Ticket=Key(), Duty="baker" }).Consider("baker",90,0);
        var baking = Confirm(v,bakerOffer);
        check(baking.Allows("owner",t.Person,"baker",13,bakerOffer.Terms.Ticket) &&
            !baking.Allows("owner",t.Person,"cook",13,bakerOffer.Terms.Ticket) &&
            !baking.Allows("owner",t.Person,"baker",20,bakerOffer.Terms.Ticket) &&
            !baking.Allows("owner",t.Person,"baker",13,cookOffer.Terms.Ticket) &&
            !cooking.Allows("owner",t.Person,"baker",13,cookOffer.Terms.Ticket),"baker scope, expiry and crossed tickets");
        check(textile.Allows("owner",t.Person,"weave",13,weaving.Terms.Ticket) &&
            !textile.Allows("owner",t.Person,"garden",13,weaving.Terms.Ticket) &&
            !textile.Allows("owner",t.Person,"weave",20,weaving.Terms.Ticket) &&
            !textile.Allows("other",t.Person,"weave",13,weaving.Terms.Ticket),"weaver permission scope");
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
        var competing = await (home.Terms with {Ticket=Key(),Revision=joined.Revision}).Consider("garden",95,0);
        Reject(()=>Confirm(joined,competing),"one bed only");
        var room = Confirm(v,home);
        check(room.Active(home.Terms.Person,13)!=null && !room.Allows(v.Owner,home.Terms.Person,"mill",13,home.Terms.Ticket),"housing no work");
        bool Audience(Register r, Proposal p, string who="owner", double at=13, bool delivery=false) =>
            Notices.Allowed(r,who,p.World,p.Person,p.Ticket,at,delivery);
        check(Audience(joined,t,delivery:true) && Audience(room,home.Terms) &&
              !Audience(room,home.Terms,delivery:true),"bed reports do not grant work rights");
        check(!Audience(joined,t,"other") && !Audience(joined,t,at:20) &&
              !Audience(joined,t with { Person=Key() }) && !Audience(joined,t with { Ticket=Key() }) &&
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
    }
}
