using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace VillageSample
{
    // Captured on the server thread only after checking the live grant, station and stack references.
    internal sealed record GrindObservation(string Save, string Resident, string Order, string Ticket,
        string Station, int Progress, int Ticks, int Energy, string Material, int Count, bool OutputEmpty,
        bool HandEmpty, bool Settled);

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            int millRevision=1;
            bool resurvey;

            internal async Task<string> CancelGrind(Step step, GrindObservation seen)
            {
                if (failed || step==null || !ReferenceEquals(step,pending) || engine==null ||
                    step.Offer.Verb!="grind" || step.Target!="mill" || input!="grind" || tick>=step.Due ||
                    seen is not { Progress:0, Ticks:0, Material:"game:grain-spelt", Count:1, OutputEmpty:true,
                        HandEmpty:true, Settled:true, Energy:>=0 and <=100 } ||
                    string.IsNullOrEmpty(seen.Save) || Alias(seen.Save)!=world || seen.Resident!=identity ||
                    seen.Order!=millOrder || !Guid.TryParseExact(seen.Ticket,"N",out _) ||
                    string.IsNullOrWhiteSpace(seen.Station))
                    throw new InvalidOperationException("Missing evidence for an untouched grind.");
                cancel.CancelAfter(TimeSpan.FromSeconds(12));
                try
                {
                    var view=await engine.Call("orderStatus",new { orderId=millOrder });
                    var work=view.GetProperty("pending");
                    if (view.GetProperty("holder").GetString()!=actor || view.GetProperty("siteId").GetString()!="mill" ||
                        view.GetProperty("order").GetProperty("authority").GetString()!="agreement" ||
                        work.GetProperty("operation").GetString()!="grind" || work.GetProperty("orderId").GetString()!=millOrder ||
                        work.GetProperty("subjectId").GetString()!=subject || work.GetProperty("started").GetInt64()!=tick-1)
                        throw new InvalidDataException("The pending operation changed.");
                    var request=new { actorId=actor, orderId=millOrder, token=step.Token, authority="agreement",
                        assignment=work.GetProperty("assignment").GetInt64(), identity=work.GetProperty("identity").GetInt64(),
                        tick, evidenceId=Guid.NewGuid().ToString("N"), unconsumed=true,
                        work=new { orderId=millOrder, subjectId=subject, quantity=1, siteId="mill", source="server",
                            condition="grind", failure="interrupted" } };
                    // Keep both simulation generations and the exact request for independent replay.
                    // Never infer success from a journal or resubmit after an ambiguous response.
                    await engine.Call("save",new {});
                    var root=Path.Combine(Home,"actions",world);
                    var slot=Path.Combine(root,context+".sim");
                    var file=Path.Combine(root,context+"-"+request.evidenceId);
                    File.Copy(slot,file+".before");
                    var record=JsonSerializer.SerializeToUtf8Bytes(new {
                        world,context,request,step.Due,seen.Ticket,seen.Station,seen.Progress,seen.Ticks,seen.Energy,
                        seen.Material,seen.Count,seen.OutputEmpty,seen.HandEmpty,seen.Settled });
                    using (var f=new FileStream(file+".json",FileMode.CreateNew,FileAccess.Write))
                    {
                        f.Write(record);
                        f.Flush(true);
                    }
                    if (!File.ReadAllBytes(file+".json").SequenceEqual(record))
                        throw new InvalidDataException("Grind journal changed.");
                    var result=await engine.Call("cancelOperation",request);
                    var state=await engine.Call("behaviorStatus",new { actorId=actor, targetId="pause" });
                    int energy=state.GetProperty("levels").EnumerateArray()
                        .Single(n=>n.GetProperty("needId").GetString()=="energy").GetProperty("level").GetInt32();
                    if (result.GetProperty("kind").GetString()!="cancelled" ||
                        result.GetProperty("actorId").GetString()!=actor || result.GetProperty("tick").GetInt64()!=tick ||
                        result.GetProperty("step").GetProperty("token").GetString()!=step.Token || energy!=seen.Energy)
                        throw new InvalidDataException("Unconfirmed cancellation.");
                    await engine.Call("save",new {});
                    File.Copy(slot,file+".after");
                    ConfirmedEnergy=energy;
                    pending=null;
                    resurvey=true;
                    return "cancelled";
                }
                catch { failed=true; throw; }
                finally { cancel.CancelAfter(System.Threading.Timeout.Infinite); }
            }
        }
    }
}
