using System;
using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // #799. A hired cutter with a usable bed can borrow the
        // first axe for a single tree. The basket stays the builder's workplace.
        long nextTimber;
        internal static bool FirstLog(Stock[] items)
        {
            if (items is not {Length:8} || items.Count(s=>s.Code==null)<Trade.All["arborist"].Free) return false;
            if (items.Any(s=>s.Code!=null && (s.Code=="game:firewood" ||
                s.Code.StartsWith("game:log-placed-",StringComparison.Ordinal)))) return false;
            return items.Any(s=>s.Code=="game:"+Handwork.FlintAxe && s.Count==1 && s.Left>Trade.Worn);
        }

        // A real, occupied agreement establishes who the spare bed is for.
        // The builder's firstCot marker only prevents building the same bed twice.
        static Proposal CottageCutter(Register v,double hour)
        {
            Proposal cutter=null;
            foreach (var g in v.History)
            {
                if (g.AwaitingReceipt && !g.Released) return null;
                if (!g.Current(hour) || g.Terms.Duty!="arborist") continue;
                if (cutter!=null) return null;
                cutter=g.Terms;
            }
            if (cutter is not { Valid:true,Stays:true,Bed:{ } bed } ||
                cutter.World!=v.World || cutter.VillageId!=v.Id || cutter.Owner!=v.Owner ||
                !SettlementLogic.InBounds(v.Estate,bed.Dimension,bed.X,bed.Y,bed.Z) ||
                v.History.Any(g=>g.Current(hour) && !ReferenceEquals(g.Terms,cutter) &&
                    (g.Terms.Person==cutter.Person || g.Terms.Bed==bed))) return null;
            return cutter;
        }

        bool HousedCutter(Register v,IPlayer owner,Resident expected=null)
        {
            if (CottageCutter(v,Hour) is not { } agreement ||
                Loaded(agreement.Person) is not {Alive:true} cutter ||
                expected!=null && !ReferenceEquals(expected,cutter) ||
                !Current(cutter) || !Ours(cutter)) return false;
            return UsableBed(owner,agreement.Bed,cutter.InBed ? cutter : null);
        }

        bool FirstTimber(Resident who,IPlayer owner)
        {
            long now=api.World.ElapsedMilliseconds;
            if (now<nextTimber || Alone || CreativeConstruction || !who.Alive || who.Guest ||
                who.Helpless || who.InBed || who.Assigned || who.Fights || who.Careful ||
                who.OpenOrder!=null || who.Asked!=0 || who.Told || Called(who) || !Ours(who) ||
                Read() is not { } v || v.Owner!=owner.PlayerUID || v.Buildings?.Count(b=>!b.Quit)!=1 ||
                who.Pos.Dimension!=v.Centre.Dimension || owner.Entity?.Pos.Dimension!=v.Centre.Dimension ||
                StockLevel.Wanted(v.Wanted,Usual,"arborist")==0 || !who.AwaitingFirstTree()) return false;
            string id=who.Read("identity");
            if (v.Home(id)!=null || !Current(who) ||
                who.FreePockets("arborist")!=6 || !who.ReadyForFirstTree()) return false;
            nextTimber=now+5000;
            var house=v.Buildings.First(b=>!b.Quit);
            if (!SuppliesCottage(house) ||
                string.IsNullOrEmpty(house.Person) || v.Active(house.Person,Hour)?.Terms.Duty!="builder" ||
                Loaded(house.Person) is not { } builder || !Ours(builder) || !Current(builder) ||
                builder.Pos.Dimension!=v.Centre.Dimension || builder.OpenOrder!=null || builder.Assigned ||
                !HousedCutter(v,owner,who) ||
                builder.Read("firstBasket")?.Split(' ') is not [var source,var x,var y,var z,var dim] ||
                source!=house.Id || !int.TryParse(x,out int a) || !int.TryParse(y,out int b) ||
                !int.TryParse(z,out int c) || !int.TryParse(dim,out int d) ||
                !SettlementLogic.InBounds(v.Estate,d,a,b,c)) return false;
            var at=new Site(a,b,c,d);
            if (v.Home(house.Person) is not {Duty:"builder"} home || !home.Places.ContainsValue(at) ||
                v.Workplaces.Any(w=>w.Person!=house.Person && w.Places.ContainsValue(at)) ||
                ChestAt(at,owner) is not {Count:8} box || builder.Uses(at) ||
                api.World.LoadedEntities.Values.OfType<Resident>().Any(r=>r!=who && r!=builder && r.Alive &&
                    Ours(r) && (r.Uses(at) || r.OpenOrder?.Places?.Values.Contains(at)==true)) ||
                api.World.BlockAccessor.GetBlock(Block(at)).Code.ToString()!="game:stationarybasket-east" ||
                !FirstLog(Resident.Contents(box)) || box.Count(s=>Resident.Fells(s,0))!=1) return false;
            var plan=Standing(house);
            if (plan?.Name!="woodland cottage" || !builder.Needing(house,plan,box).Lacks.ContainsKey("firewood")) return false;
            return who.FellForHearth(owner,v.Centre,at);
        }
    }

    public partial class Resident
    {
        // A returned first job may be reconsidered once. Bind the exception
        // to a single settled ticket. Old saves without the witness remain
        // closed. A new assignment or any unsettled work vetoes it.
        internal static bool ReturnedFirstTree(string first,string order,string job,string result,
            string unsettled,string witness,string current)
            => !string.IsNullOrEmpty(first) && first==order && job=="done" && result=="order returned" &&
               unsettled=="" && !string.IsNullOrEmpty(current) && witness==first+" "+current;

        internal bool AwaitingFirstTree()
        {
            var first=Read("firstTree");
            if (first=="") return true;
            var note=Read("firstTreeOffer");
            return note.StartsWith(first+" ",StringComparison.Ordinal) &&
                ReturnedFirstTree(first,Read("arboristOrder"),Read("job"),Read("result"),
                    Read("unsettled"),note,note[(first.Length+1)..]);
        }

        internal bool ReadyForFirstTree()
        {
            double h=World.Calendar.TotalHours,day=World.Calendar.HoursPerDay;
            return !InTalk && !OnBreak && !Afraid && MountedOn==null && CannotStart("arborist")==null &&
                !Tired("arborist") && !Attributes.HasAttribute(Key+"slept") &&
                Rest.Night(h,day,out _)<0 && Rest.Night(h+Quiet,day,out _)<0;
        }

        // Use the normal tree planner and the same persisted society order as
        // StartOrder. Only its storage policy differs for this first delivery.
        internal bool FellForHearth(IPlayer owner,Site centre,Site basket)
        {
            const string duty="arborist";
            var trade=Trade.All[duty] with { Stores=false };
            var chosen=new Chosen();
            chosen.Pick(trade,"tools",basket);
            TradeBatch batch;
            Vintagestory.API.MathTools.BlockPos tree;
            try { (batch,tree,_)=PlanArborist(trade,owner,centre,chosen); }
            catch (InvalidOperationException ex)
            {
                if (ex.Message!=Looking) Lacking(ex.Message);
                return false;
            }
            if (batch is not ArboristBatch wood || Spot(wood.ToolsPos)!=basket ||
                Spot(wood.StorePos)!=basket || wood.Built || !ReferenceEquals(wood.Supply,wood.Store)) return false;
            // After a cancelled order, only the same undamaged tree, same
            // site and same axe life can qualify. Planning checks the loaded
            // tree again, including ownership, path and space for all drops.
            var at=wood.TreePos;
            if (wood.Axe?.Collectible?.Code?.ToString()!="game:"+Handwork.FlintAxe ||
                wood.StartDurability<=Trade.Worn || wood.WoodBlocks<1 || at==null) return false;
            string offer=FormattableString.Invariant(
                $"{basket.Dimension}/{basket.X}/{basket.Y}/{basket.Z} {at.X}/{at.Y}/{at.Z} {wood.BaseCode} {wood.WoodBlocks} {wood.StartDurability}");
            string previous=Read("firstTree");
            if (previous!="" && !ReturnedFirstTree(previous,Read("arboristOrder"),Read("job"),
                Read("result"),Read("unsettled"),Read("firstTreeOffer"),offer)) return false;
            wood.Goes=false;
            batch.Ticket=Guid.NewGuid().ToString("N");
            batch.Pack=Carrier().Inventory;
            AssignDuty(tree,owner,duty);
            TakeOn(batch);
            Write(duty+"Order",batch.Ticket);
            Write("result","");
            Write(duty+"Problem","");
            Write("lacking","");
            BeginExecution(duty,batch.Ticket,owner.PlayerUID);
            KeepOrder(duty);
            Write("firstTreeOffer",previous=="" ? batch.Ticket+" "+offer : "");
            Write("firstTree",batch.Ticket);
            return true;
        }
    }
}
