using System.Linq;
using System.Threading.Tasks;

namespace VillageSample
{
    internal sealed partial class Society
    {
        internal sealed partial class Actions
        {
            // #187. From the store of somebody else to their own chest. It is part of every trade.
            static readonly (string verb,string result,string site)[] FetchOps = { ("fetch","deposit","from") };
            // #189. Logs out of the store, split beside the axe, and back as firewood.
            static readonly (string verb,string result,string site)[] SplitOps = { ("take_logs","split","logs"), ("split","deposit","tools") };

            // #202. They look at an empty room, and bring the things for their trade there. The rest of the load goes back.
            static readonly (string verb,string result,string site)[] FurnishOps = {
                ("look","gather","site"), ("gather","furnish","supply"), ("furnish","deposit","site")
            };

            // #302. Dry grass from the land around, and whatever is made of something at a chest.
            static readonly (string verb,string result,string site)[] GatherOps = { ("gather","deposit","patch") };
            static readonly (string verb,string result,string site)[] MakeOps = { ("take_goods","make","goods"), ("make","deposit","tools") };
            // #320. With a pickaxe out of the tool chest into the mine, and back.
            static readonly (string verb,string result,string site)[] MineOps = { ("take_tool","dig","tools"), ("dig","stow","patch"), ("stow","deposit","tools") };
            internal static Job MineJob(string duty,string order) => new(order,duty,"mining","take_tool",MineOps);
            internal static Job GatherJob(string duty,string order) => new(order,duty,"gathering","gather",GatherOps);
            internal static Job MakeJob(string duty,string order) => new(order,duty,"making","take_goods",MakeOps);

            internal static Job FurnishJob(string duty,string order) => new(order,duty,"furnishing","look",FurnishOps);
            // #349. They bring a load to the house that the builder is working on, and put it down there.
            internal static Job HelpJob(string duty,string order) => new(order,duty,"helping","gather",BuilderOps);
            internal static Job FetchJob(string duty,string order) => new(order,duty,"fetching","fetch",FetchOps);
            internal static Job SplitJob(string order) => new(order,"arborist","splitting","take_logs",SplitOps);
            internal static string[] SitesOf(Job job) => job.Operations.Select(o=>o.site).Append("store").Distinct().ToArray();
            internal Task<Step> NextOf(Job job,string stage) => NextSpecialist(job,stage);
        }
    }

    internal sealed partial record OrderNote
    {
        // What the simulation knows this order as.
        public bool Helps {get;init;} // #349. Somebody else builds this house, and they lend a hand.
        internal bool Furnishes => House!=null && Duty!="builder" && !Helps;
        internal bool Aside => Carries!=null || Furnishes || Helps; // No order of the trade itself.
        internal bool Gathers => Carries!=null && Places.ContainsKey("patch");
        internal bool Mines => Gathers && Places.ContainsKey("tools") && !Stalks && !Fishes;
        partial void SpecificJob(ref Job job);
        internal Job Job
        {
            get
            {
                Job job = null;
                SpecificJob(ref job);
                return job ?? (Helps ? Society.Actions.HelpJob(Duty,Ticket) : Catches ? Society.Actions.CatchJob(Duty,Ticket) : Slaughters ? Society.Actions.SlaughterJob(Duty,Ticket) : Stalks ? Society.Actions.HuntJob(Duty,Ticket) : Fishes ? Society.Actions.FishJob(Duty,Ticket) : Mines ? Society.Actions.MineJob(Duty,Ticket) : Furnishes ? Society.Actions.FurnishJob(Duty,Ticket) : Gathers ? Society.Actions.GatherJob(Duty,Ticket) : Makes!=null ? Society.Actions.MakeJob(Duty,Ticket) : Carries==null ? Society.Actions.JobOf(Duty,Ticket,More) :
                    Places.ContainsKey("from") ? Society.Actions.FetchJob(Duty,Ticket) : Society.Actions.SplitJob(Ticket));
            }
        }
    }
}
