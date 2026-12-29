using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace VillageSample
{
    // #155. What the simulation makes of an order after an interruption.
    internal static class Reconciled
    {
        internal const string Open="open", Unopened="unopened", Delivered="delivered", Different="different";
    }

    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            // More work comes first: a new bloomery for the glassmaker, or fresh water for the baker.
            internal static Job JobOf(string duty,string order,bool more=false) => (duty,more) switch
            {
                ("smith",false) => new(order,duty,"smithing","gather",SmithOps),
                ("arborist",false) => new(order,duty,"forestry","equip",ArboristOps),
                ("potter",false) => new(order,duty,"pottery","gather",PotterOps),
                ("potter",true) => new(order,duty,"pottery-bricks","gather",BrickKilnOps),
                ("glass",false) => new(order,duty,"glassmaking","gather",GlassOps),
                ("glass",true) => new(order,duty,"glassmaking-rebuild","take_bricks",ReplacementOps),
                ("cook",false) => new(order,duty,"cooking","gather",CookOps),
                ("builder",false) => new(order,duty,"building","gather",BuilderOps),
                ("baker",false) => new(order,duty,"baking","gather",BakerOps),
                ("breeder",false) => FetchJob(duty,order), // #366. They only carry food to the trough.
                ("baker",true) => new(order,duty,"baking-refill","refill",RefillOps),
                (_,false) when Duties.Word(duty) => MakeJob(duty,order), // #425. Also of a mod that is not there any more.
                _ => throw new System.ArgumentException("Unknown trade "+duty)
            };
            // #322. The strength that a step takes, so that a night gives enough for a whole day. Taking something out of a chest, putting it
            // back and picking up what they made takes none. A wood cutter needs half a minute for a tree, and a day has 32.
            internal static int Cost((string verb,string result,string site) o) =>
                o.verb is "equip" or "stow_tool" or "take_tool" or "stow" or "take_goods" or "take_logs" or "look" or "collect" or "retrieve" || o.verb=="gather" && o.site!="patch" ? 0 : 1;
            // The energy that a whole order takes. With less they would stop in the middle of it.
            internal static int Effort(string duty) =>
                System.Math.Max(JobOf(duty,"").Operations.Sum(Cost),duty is "glass" or "baker" or "potter" ? JobOf(duty,"",true).Operations.Sum(Cost) : 0);
            internal static string OutputOf(Job job,string stage) =>
                stage=="deposit" ? stage : job.Operations.Single(o=>o.verb==stage).result;
        }

        internal sealed partial class ResidentClock
        {
            // The game was interrupted while an order ran. Stage is what the goods in the game are ready for, and
            // done means that they were delivered. The last step may have finished there without being confirmed here.
            // That one is confirmed now. A step that did not finish is refused, and a walk ends where they stand.
            internal static Task<string> Reconcile(string save,string identity,Job job,string stage,bool done,Site here) =>
                Run(save,identity,async c =>
                {
                    if (!c.map.People.TryGetValue(c.actor,out var p)) return done ? Reconciled.Different : Reconciled.Unopened;
                    if (p.Order!=null && p.Pending!=null)
                    {
                        // A step of some other order never counts.
                        bool ours=p.Order==job.Id;
                        var open=job with {Id=p.Order};
                        var step=(await c.Mind()).GetProperty("step");
                        string token=step.GetProperty("token").GetString(), purpose=step.GetProperty("purpose").GetString();
                        Require(token==p.Pending,"Unknown step.");
                        long due=step.GetProperty("dueTick").GetInt64();
                        Step Receipt(string verb,int duration) => new(c.actor,open.Id,0,token,"",new Offer(verb,"",duration,0),0,0);
                        if (purpose is "seek" or "explore" or "return")
                            await c.Stopped(open,Receipt("walk",0),here);
                        else if (purpose=="act")
                            await c.Settled(open,Receipt("rest",2),false,0,false);
                        else
                        {
                            bool delivery=p.Condition=="deposit";
                            bool finished=ours && (delivery ? done : stage!=p.Condition && stage==Actions.OutputOf(job,p.Condition));
                            await c.Settled(open,Receipt(p.Condition,1),finished,0,false);
                        }
                    }
                    return p.Order==null ? (p.Last!=job.Id ? (done ? Reconciled.Different : Reconciled.Unopened) :
                            done ? Reconciled.Delivered : Reconciled.Different)
                        : p.Order==job.Id && !done && p.Condition==stage ? Reconciled.Open : Reconciled.Different;
                });

            // The goods are back in a chest. Whatever order is still open here ends as returned, not as delivered.
            // It cannot be opened again. A step that is still unconfirmed has to be reconciled first.
            internal static Task<bool> Return(string save,string identity,Job job) =>
                Run(save,identity,async c =>
                {
                    if (!c.map.People.TryGetValue(c.actor,out var p)) return false;
                    await c.Wakeful();
                    if (p.Order==null) { p.Last=job.Id; return false; }
                    if (p.Pending==null) await c.Unasked();
                    string place=(await c.Mind()).GetProperty("place").GetString();
                    long assignment=(await c.cli.Call("orderStatus",new {orderId=p.Order})).GetProperty("assignment").GetInt64();
                    var closed=await c.cli.Call("returnOrder",new {orderId=p.Order,actorId=c.actor,authority="agreement",assignment,
                        siteId=place,subjectId="ticket/"+p.Order,quantity=1,condition=p.Condition});
                    Require(closed.GetProperty("applied").GetBoolean(),"Order not closed.");
                    p.Last=p.Order;
                    p.Order=null;
                    await c.Disconnect(place);
                    return true;
                });
        }
    }
}
