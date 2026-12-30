using System;
using System.Linq;
using System.IO;
using System.Text.Json;

namespace VillageSample
{
    // Server-only witness, separate from the Society order. Never issue a
    // gathering or inventory action from a saved witness. The physical changes
    // and a positive Society response are independent requirements.
    internal sealed record FirstHomesteadSampleEvidence(
        string Ticket,string Person,string Agreement,string WorldId,string House,
        Site First,Site Bin,Site Lead,int BlockId,string Phase,int Amount,
        Stock[] Pack,Stock[] Basket,Stock[] Before)
    {
        internal string Save() => JsonSerializer.Serialize(this);

        internal static FirstHomesteadSampleEvidence Load(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || json.Length>16384) return null;
            try { return JsonSerializer.Deserialize<FirstHomesteadSampleEvidence>(json); }
            catch (JsonException) { return null; }
        }

        // Use the exact slots that were observed, including changes to a
        // pre-existing stack. No net-total tests of an unrelated basket.
        internal bool Complete(string ticket,string person,string agreement,string world,
            string house,Site first,Site basket,Site origin,bool gone,Stock[] pack,Stock[] current)
        {
            return Membership.IsCopper(ticket) && Ticket==ticket && Phase=="stored" &&
                Valid(person) && Person==person && Valid(agreement) && Agreement==agreement &&
                !string.IsNullOrWhiteSpace(world) && WorldId==world &&
                !string.IsNullOrWhiteSpace(house) && House==house && BlockId>0 && gone &&
                origin!=null && first!=null && basket!=null && Lead==origin && First==first && Bin==basket &&
                Lead!=First && Lead!=Bin && First!=Bin && Lead.Dimension==Bin.Dimension && Bin.Dimension==First.Dimension &&
                pack is {Length:6} && Pack is {Length:6} && Pack.All(slot=>slot==default) && Pack.SequenceEqual(pack) &&
                Membership.SampleAdded(Before,Basket,Amount) && current!=null && Basket.SequenceEqual(current);
        }

        internal static bool Confirmed(JsonElement view,string ticket,string actor,string destination)
        {
            static string Field(JsonElement el,string key) =>
                el.ValueKind==JsonValueKind.Object && el.TryGetProperty(key,out var value) &&
                value.ValueKind==JsonValueKind.String ? value.GetString() : null;
            return Membership.IsCopper(ticket) && !string.IsNullOrEmpty(actor) && !string.IsNullOrEmpty(destination) &&
                Field(view,"status")=="delivered" && Field(view,"siteId")==destination &&
                view.TryGetProperty("order",out var order) && Field(order,"orderId")==ticket &&
                Field(order,"actorId")==actor && Field(order,"subjectId")=="ticket/"+ticket &&
                Field(order,"procedureId")=="gathering" && Field(order,"authority")=="agreement" &&
                Field(order,"source")=="server" && Field(order,"destination")==destination &&
                Field(order,"final")=="deposit" && Field(order,"condition")=="gather" &&
                order.TryGetProperty("quantity",out var quantity) && quantity.ValueKind==JsonValueKind.Number &&
                quantity.TryGetInt32(out var count) && count==1 &&
                order.TryGetProperty("version",out var version) && version.ValueKind==JsonValueKind.Number &&
                version.TryGetInt32(out var number) && number==2;
        }

        static bool Valid(string value) => Guid.TryParseExact(value,"N",out var n) && n!=Guid.Empty;

        internal bool Untouched(OrderNote note,string ticket,string person,string agreement,string world,
            string house,Site first,Site basket,Stock[] pack,Stock[] current,bool sourceIntact)
        {
            return Phase=="prepared" && Amount==0 && Before==null && sourceIntact && BlockId>0 &&
                Membership.IsCopper(ticket) && Ticket==ticket && note is
                {Duty:"builder",Stage:"gather",Done:false,Makes:null,Whose:null,Places:{Count:2}} &&
                note.Ticket==ticket && note.Carries is [{Code:"game:nugget-nativecopper",Count:1,Holds:null}] &&
                note.Places.TryGetValue("patch",out var origin) && origin==Lead &&
                note.Places.TryGetValue("store",out var bin) && bin==Bin &&
                Valid(person) && Person==person && Valid(agreement) && Agreement==agreement &&
                !string.IsNullOrWhiteSpace(world) && WorldId==world &&
                !string.IsNullOrWhiteSpace(house) && House==house && First==first && Bin==basket &&
                Lead!=null && First!=null && Bin!=null && Lead!=First && Lead!=Bin && First!=Bin &&
                Lead.Dimension==Bin.Dimension && Bin.Dimension==First.Dimension &&
                pack is {Length:6} && Pack is {Length:6} && Pack.All(slot=>slot==default) && Pack.SequenceEqual(pack) &&
                Basket is {Length:8} && current!=null && Basket.SequenceEqual(current);
        }

        internal static bool Ready(JsonElement mind,string pending,string ticket,string patch,long tick)
        {
            return mind.ValueKind==JsonValueKind.Object &&
                mind.TryGetProperty("waiting",out var waiting) && waiting.ValueKind==JsonValueKind.True &&
                mind.TryGetProperty("step",out var step) && OwnStep(step,pending,ticket,patch) &&
                step.TryGetProperty("dueTick",out var due) && due.ValueKind==JsonValueKind.Number &&
                due.TryGetInt64(out long deadline) && deadline>=0 && deadline<=tick;
        }

        internal static bool OwnStep(JsonElement step,string pending,string ticket,string patch)
        {
            static string Field(JsonElement el,string key) =>
                el.ValueKind==JsonValueKind.Object && el.TryGetProperty(key,out var value) &&
                value.ValueKind==JsonValueKind.String ? value.GetString() : null;
            if (string.IsNullOrEmpty(pending) || !Membership.IsCopper(ticket) || string.IsNullOrEmpty(patch) ||
                Field(step,"token")!=pending || Field(step,"destination")!=patch) return false;
            if (!step.TryGetProperty("work",out var work)) return Field(step,"purpose") is "seek" or "return";
            return Field(step,"purpose")=="operate" && Field(work,"orderId")==ticket &&
                Field(work,"subjectId")=="ticket/"+ticket && Field(work,"procedureId")=="gathering" &&
                Field(work,"operation")=="gather" && Field(work,"input")=="gather" &&
                Field(work,"output")=="deposit" && Field(work,"source")=="server" &&
                work.TryGetProperty("quantity",out var quantity) && quantity.ValueKind==JsonValueKind.Number &&
                quantity.TryGetInt32(out var q) && q==1;
        }

        internal bool Matches(OrderNote note) =>
            note is {Duty:"builder",Stage:"deposit",Done:true,Makes:null,Whose:null,Places:{Count:2}} &&
            note.Ticket==Ticket && note.Carries is [{Code:"game:nugget-nativecopper",Holds:null} goods] &&
            goods.Count==Amount && note.Places.TryGetValue("patch",out var origin) && origin==Lead &&
            note.Places.TryGetValue("store",out var bin) && bin==Bin;

        internal bool Settled(OrderNote note,string result,bool physical) =>
            physical && result==Reconciled.Delivered && Matches(note);
    }

    internal sealed partial class Society
    {
        internal sealed partial class ResidentClock
        {
            // A failed receipt lookup must never settle somebody else's
            // overdue work. The ordinary Run method sweeps all actors.
            // Here we load only a published, modern generation. A save
            // restore, creation or migration belongs to the regular clock.
            internal static async System.Threading.Tasks.Task<string> CopperStatus(string save,string person,
                string agreement,string ticket,Site basket,Site lead,Site bed,bool cancel)
            {
                const string retry="retry";
                int epoch=System.Threading.Volatile.Read(ref openings.Value);
                using var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(15));
                await Gate.WaitAsync(timeout.Token).ConfigureAwait(false);
                try
                {
                    bool Current() => epoch==System.Threading.Volatile.Read(ref openings.Value) && !waiting.ContainsKey(save);
                    if (!Current() || !Installed || !Membership.IsCopper(ticket)) return retry;
                    string world=Alias(save);
                    var root=Path.Combine(Home,"residents",world);
                    using var claim=new FileStream(Path.Combine(root,"writer.lock"),FileMode.Open,FileAccess.Read,FileShare.None);
                    if (open==null)
                    {
                        var map=JsonSerializer.Deserialize<Map>(File.ReadAllBytes(Path.Combine(root,"latest.json")));
                        if (map?.World!=world || !map.Carried || map.Digest==null || !Name(map.Digest) ||
                            HashFile(Path.Combine(root,map.Digest+".sim"))!=map.Digest) return retry;
                        using var host=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"host.json")));
                        if (host.RootElement.GetProperty("world").GetString()!=world ||
                            !host.RootElement.TryGetProperty("compaction",out _)) return retry;
                        if (!Current()) return retry;
                        open=await Session.Start(world,root,timeout.Token).ConfigureAwait(false);
                    }
                    var session=open;
                    if (!Current() || !session.Current(root)) return retry;
                    string actor="npc/"+Alias(world+"/"+person);
                    var clock=new ResidentClock {cli=session.Engine,map=session.Map,actor=actor};
                    if (!clock.map.People.TryGetValue(actor,out var p) || p.Grant!=agreement || p.Training!="builder" ||
                        lead==null || bed==null || basket==null) return Reconciled.Different;
                    if (cancel && p.Order==null && p.Pending==null && p.Last!=ticket) return Reconciled.Unopened;
                    if (!(p.Order==null && p.Pending==null && p.Last==ticket ||
                        cancel && p.Order==ticket && p.Condition=="gather")) return Reconciled.Different;
                    var sites=new[]{Address("patch",lead),Address("store",basket),Address("bed",bed)};
                    if (p.Locations!=Alias(string.Join("|",sites.OrderBy(x=>x)))) return Reconciled.Different;
                    string dest=clock.Named(new WorkSite("store",basket,0,true,true));
                    string patch=clock.Named(new WorkSite("patch",lead,0,true,true));
                    bool Remapped(string address,string name,Site where) =>
                        clock.map.Moved.TryGetValue(address,out var stands) && stands!=clock.Node(Address(name,where));
                    if (Remapped(dest,"store",basket) || Remapped(patch,"patch",lead)) return Reconciled.Different;
                    var previous=session.Engine.token;
                    try
                    {
                        session.Engine.token=timeout.Token;
                        var view=await session.Engine.Call("orderStatus",new {orderId=ticket}).ConfigureAwait(false);
                        if (!Current() || !session.Current(root)) return retry;
                        if (!cancel) return FirstHomesteadSampleEvidence.Confirmed(view,ticket,actor,dest)
                            ? Reconciled.Delivered : Reconciled.Different;
                        var order=view.GetProperty("order");
                        if (order.GetProperty("orderId").GetString()!=ticket || order.GetProperty("actorId").GetString()!=actor ||
                            order.GetProperty("subjectId").GetString()!="ticket/"+ticket ||
                            order.GetProperty("authority").GetString()!="agreement" ||
                            order.GetProperty("destination").GetString()!=dest ||
                            order.GetProperty("procedureId").GetString()!="gathering") return Reconciled.Different;
                        if (p.Order==null) return view.GetProperty("status").GetString()=="returned"
                            ? "returned" : Reconciled.Different;

                        // Explicitly return an untouched order. No generic
                        // Wakeful, Unasked, handoff, transfer or delivery.
                        await clock.Refresh();
                        var mind=await clock.Mind();
                        if (p.Pending!=null)
                        {
                            // Do not Advance the shared clock. In particular
                            // it may set up other residents' night-time beds.
                            if (!FirstHomesteadSampleEvidence.Ready(mind,p.Pending,ticket,patch,clock.tick)) return retry;
                            object response=new {actorId=actor,token=p.Pending,success=false};
                            if (mind.GetProperty("step").TryGetProperty("work",out _))
                                response=new {actorId=actor,token=p.Pending,success=false,
                                    work=new {orderId=ticket,subjectId="ticket/"+ticket,quantity=1,siteId=patch,
                                        source="server",condition="gather",failure="interrupted"}};
                            var answered=await clock.cli.Call("respondAutonomy",response);
                            Require(answered.GetProperty("actorId").GetString()==actor &&
                                answered.GetProperty("step").GetProperty("token").GetString()==p.Pending &&
                                answered.GetProperty("kind").GetString() is "refused" or "declined" or "blocked",
                                "Unconfirmed return step.");
                            await clock.ReleaseStations();
                            p.Pending=null;
                            mind=await clock.Mind();
                        }
                        else if (mind.TryGetProperty("step",out _)) return retry;
                        Require(!mind.TryGetProperty("step",out _) && Current() && p.Order==ticket &&
                            p.Pending==null && p.Condition=="gather","Changed gathering step.");
                        string place=mind.GetProperty("place").GetString();
                        long assignment=view.GetProperty("assignment").GetInt64();
                        var closed=await clock.cli.Call("returnOrder",new {orderId=ticket,actorId=actor,authority="agreement",
                            assignment,siteId=place,subjectId="ticket/"+ticket,quantity=1,condition="gather"});
                        Require(closed.GetProperty("applied").GetBoolean(),"Sample order not returned.");
                        p.Last=ticket;
                        p.Order=null;
                        if (place.StartsWith(clock.Node(""),StringComparison.Ordinal))
                            await clock.Disconnect(place);
                        Require(Current() && session.Current(root),"Changed generation.");
                        await session.Publish(timeout.Token).ConfigureAwait(false);
                        return "returned";
                    }
                    catch
                    {
                        // A failed write must roll back. A timed-out read
                        // cannot leave an unconsumed response for somebody else.
                        await Drop(true).ConfigureAwait(false);
                        throw;
                    }
                    finally { session.Engine.token=previous; }
                }
                finally { Gate.Release(); }
            }
        }
    }
}
