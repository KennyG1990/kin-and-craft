using System;
using System.Linq;
using System.Text.Json;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #782. A real gather order. Its return site is the one place where the
    // worker will make the missing store, never a substitute for an existing one.
    internal static partial class ReedWork
    {
        internal const string Goods="cattailtops", Code="game:"+Goods;
        internal static string Ticket(string id) => "a0782"+id[5..12]+"8"+id[13..];
        internal static bool Order(string id) => Guid.TryParseExact(id,"N",out _) &&
            id.StartsWith("a0782",StringComparison.Ordinal) && id[12]=='8';

        internal sealed record Trip(string Ticket,string World,string Owner,string Worker,string Agreement,
            string House,Site Patch,Site Store)
        {
            internal bool Matches(string saved) => Order(Ticket) && !string.IsNullOrEmpty(Agreement) &&
                Patch!=null && Store!=null && Patch.Dimension==Store.Dimension && Patch!=Store &&
                JsonSerializer.Serialize(this)==saved;

            internal static Trip Load(string saved)
            {
                if (string.IsNullOrEmpty(saved)) return null;
                try { return JsonSerializer.Deserialize<Trip>(saved); }
                catch (JsonException) { return null; }
            }
        }

        internal static bool Pack(int amount,int observed,bool returning) =>
            amount>=0 && amount<=Need && amount==observed && (!returning || amount==Need);
    }

    internal sealed partial class Membership
    {
        // Take searches the whole swath. Reject a boundary patch rather than
        // letting an adjacent unowned plant become the next harvest.
        internal static bool ReedReach(Estate land,Site patch)
        {
            const int r=Resident.Swath;
            for (int x=-r;x<=r;x++) for (int z=-r;z<=r;z++)
                if (x*x+z*z<=r*r && !SettlementLogic.InBounds(land,patch.Dimension,patch.X+x,patch.Y,patch.Z+z))
                    return false;
            return true;
        }

        internal bool OwnReeds(Site patch) => Read() is { } v && ReedReach(v.Estate,patch);

        internal static void KeepReedPatches(Estate estate,Site centre,int[,] heights)
        {
            for (int x=0;x<=2*Wide;x++) for (int z=0;z<=2*Wide;z++)
                if (heights[x,z]>0 && !ReedReach(estate,new Site(centre.X-Wide+x,heights[x,z],centre.Z-Wide+z,centre.Dimension)))
                    heights[x,z]=0;
        }

        Lying ReedSurvey(Register v)
        {
            var land=Look(v);
            if (land.High.TryGetValue(ReedWork.Goods,out var heights)) KeepReedPatches(v.Estate,v.Centre,heights);
            return land;
        }

        internal Site NextReeds(Resident who,IPlayer owner,Site from) => Read() is { } v ?
            Patch(ReedSurvey(v),v,who,owner,ReedWork.Goods,from,
                api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray())?.At : null;

        bool FirstReeds(Resident who,IPlayer owner,Register v,Building house)
        {
            if (who.Settling || who.HasDelivery || !who.CanSupplyHome() ||
                !ReedHome(who,owner,v,house) || FirstStores(v.Estate,owner).Any()) return false;
            int carried=who.PreviousReeds(this,owner,house.Id);
            if (carried<0) return false;
            int missing=ReedWork.Need-carried;
            var land=ReedSurvey(v);
            if (missing>0 && (land.Count(ReedWork.Goods)<missing ||
                Fetchable(v,land,ReedWork.Goods,missing)<missing))
            {
                who.Lacking($"I still need {missing} reachable cattail tops to weave our first chest.");
                return false;
            }
            var others=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            var plan=Standing(house);
            var entry=plan.Front.First();
            var walk=Reach(who,owner,v.Centre);
            var ground=(from x in Enumerable.Range(-8,17)
                        from z in Enumerable.Range(-8,17)
                        orderby x*x+z*z
                        from y in new[] {0,-1,1,-2,2}
                        let p=new BlockPos(entry.X+x,entry.Y+y,entry.Z+z,v.Centre.Dimension)
                        where BasketGround(v,owner,plan,p) && walk(Place(p)) && !others.Any(r=>r.Uses(Place(p)))
                        select p).FirstOrDefault();
            if (ground==null) return false;
            // Already gathered everything before interruption. Use the same
            // local pickup convention as Unload and cut nothing on this trip.
            var patch=missing>0 ? Patch(land,v,who,owner,ReedWork.Goods,Place(ground),others)?.At :
                BlockFacing.HORIZONTALS.Select(f=>who.Pos.AsBlockPos.AddCopy(f))
                    .Where(p=>!p.Equals(ground) && Resident.MayHandle(api.World,p,owner) &&
                        SettlementLogic.InBounds(v.Estate,p.dimension,p.X,p.Y,p.Z)).Select(Place).FirstOrDefault();
            if (patch==null) return false;
            try
            {
                if (!who.StartReeds(this,owner,house.Id,patch,Place(ground),carried)) return false;
                who.Write("errand",who.Read("builderOrder"));
                who.Write("lacking","");
                return true;
            }
            catch (InvalidOperationException ex) { who.Lacking(ex.Message); return false; }
        }

        bool ReedHome(Resident who,IPlayer owner,Register v,Building house) =>
            !reedFault && !Alone && !CreativeConstruction && owner.WorldData?.CurrentGameMode==EnumGameMode.Survival &&
            v.Owner==owner.PlayerUID && Ours(who) && Current(who) && who.Pos.Dimension==v.Centre.Dimension &&
            who.Read("firstBasket")=="" && who.Read("oreBasket")=="" && who.Read("basketPending")=="" &&
            !who.Guest && !who.Careful &&
            Lodging(who)?.Terms.Duty=="builder" && house.Person==who.Read("identity") && SuppliesCottage(house) &&
            v.Buildings?.Count(b=>!b.Quit)==1;

        bool BasketGround(Register v,IPlayer owner,Plan plan,BlockPos p)
        {
            var world=api.World;
            var map=world.BlockAccessor;
            return StarterStorage(v.Estate,Zoned,p.dimension,p.X,p.Y,p.Z) && map.GetChunkAtBlockPos(p)!=null &&
                map.GetBlock(p).Id==0 && map.GetBlockEntity(p)==null && map.GetBlockEntity(p.DownCopy())==null &&
                !plan.Space.Concat(plan.Front).Concat(plan.Yard).Any(c=>c.X==p.X && c.Z==p.Z) &&
                !Paths.ContainsKey((p.X,p.Z)) && !WallGround.Contains((p.X,p.Z)) &&
                !KeptOut(Place(p)) && !Shunned(p.X,p.Z) && Resident.MayBreak(world,p,owner) &&
                Resident.HoldsChest(world,p,owner);
        }

        internal Building ReedSite(Resident worker,IPlayer owner,ReedWork.Trip trip,string saved)
        {
            if (Read() is not { } v || Unfinished(v,trip.Worker) is not { } house ||
                !(trip with {House=house.Id}).Matches(saved) || !ReedHome(worker,owner,v,house) ||
                !SettlementLogic.InBounds(v.Estate,trip.Patch.Dimension,trip.Patch.X,trip.Patch.Y,trip.Patch.Z) ||
                !BasketGround(v,owner,Standing(house),Block(trip.Store))) return null;
            return house;
        }

        internal string WeaveHere(Resident worker,IPlayer owner,Building house,BlockPos at,ItemSlot source,string token)
        {
            if (Read() is not { } v || FirstStores(v.Estate,owner).Any() ||
                ReedWork.Weave(api.World,owner,source) is not { } chest) return "Check the first chest site and recipe.";
            worker.Write("unsettled",token);
            return PlaceBasket(worker,owner,house,at,source,chest,true);
        }

        internal bool StillNeedsBasket(Resident worker,IPlayer owner,string id) =>
            Read() is { } v && Unfinished(v,worker.Read("identity")) is { } house && house.Id==id &&
            ReedHome(worker,owner,v,house) && !FirstStores(v.Estate,owner).Any();
    }

    public partial class Resident
    {
        const string ReedStamp=Key+"reedTrip", ReedCount=Key+"reedCount";
        const string CheckReeds="Check the first chest and the reeds in my pack.";
        internal void SaveReedPack() => Carrier().storeInv();

        bool SavedReeds(Membership village,IPlayer owner,ReedWork.Trip trip,string ticket,string house,int count)
        {
            if (trip==null || ticket!=Read("builderOrder") || Read("unsettled")!="" ||
                !ReedWork.Pack(count,Attributes.GetInt(ReedCount,-1),false)) return false;
            var expected=new ReedWork.Trip(ticket,World.SavegameIdentifier,owner.PlayerUID,Read("identity"),
                village.Permit(this,owner.PlayerUID,"builder"),house,trip.Patch,trip.Store);
            return expected.Matches(Attributes.GetString(ReedStamp));
        }

        bool KeepFirstReeds(OrderNote note,IPlayer owner,IInventory pack)
        {
            if (!ReedWork.Order(note.Ticket) || note.Duty!="builder" || note.Done || !note.Gathers ||
                note.Carries is not [{Code:ReedWork.Code,Count:ReedWork.Need}] || OurVillage is not { } village ||
                ReedWork.Trip.Load(Attributes.GetString(ReedStamp)) is not { } trip ||
                !note.Places.TryGetValue("store",out var site) || site!=trip.Store ||
                !note.Places.TryGetValue("patch",out var patch) || patch!=trip.Patch) return false;
            return SavedReeds(village,owner,trip,note.Ticket,trip.House,CarriedReeds(pack)) &&
                village.StillNeedsBasket(this,owner,trip.House);
        }

        internal int PreviousReeds(Membership village,IPlayer owner,string house)
        {
            if (FreePockets("builder")==6) return 0;
            if (Carrier()?.Inventory is not {Count:6} pack || Read("result")!="order returned") return -1;
            int count=CarriedReeds(pack);
            var trip=ReedWork.Trip.Load(Attributes.GetString(ReedStamp));
            return SavedReeds(village,owner,trip,Read("returnedAside"),house,count) ? count : -1;
        }

        internal bool StartReeds(Membership village,IPlayer owner,string house,Site patch,Site store,int carried)
        {
            if (village.Permit(this,owner.PlayerUID,"builder") is not { } permit ||
                !ReferenceEquals(village,OurVillage) || aside!=null || Settling || !CanSupplyHome()) return false;
            var trip=new ReedWork.Trip(ReedWork.Ticket(NewTicket()),World.SavegameIdentifier,owner.PlayerUID,
                Read("identity"),permit,house,patch,store);
            var job=Society.Actions.GatherJob("builder",trip.Ticket);
            Attributes.SetString(ReedStamp,JsonSerializer.Serialize(trip));
            Attributes.SetInt(ReedCount,carried);
            StartAside(job,owner,new(){["patch"]=Block(patch),["store"]=Block(store)},
                new[]{new Parcel(ReedWork.Code,ReedWork.Need,"cattail tops")},null,null,carried>0);
            return true;
        }

        Building ReedOrder(SideJob b,IPlayer owner,BlockPos at)
        {
            if (b==null || !ReedWork.Order(b.Ticket) || b.Ticket!=b.Job.Id || b.Ticket!=Read("builderOrder") ||
                b.Job.Duty!="builder" || b.Whose!=null || b.Makes!=null || b.Lost ||
                b.Goods is not [{Code:ReedWork.Code,Count:ReedWork.Need}] ||
                !b.Places.TryGetValue("patch",out var patch) || !b.Places.TryGetValue("store",out var store) ||
                !at.Equals(store) || !ReferenceEquals(b.Pack,Carrier().Inventory) || Read("unsettled")!="" ||
                OurVillage is not { } village || village.Permit(this,owner.PlayerUID,"builder") is not { } permit ||
                !HasPermit(permit)) return null;
            var person=Read("identity");
            var trip=new ReedWork.Trip(b.Ticket,World.SavegameIdentifier,owner.PlayerUID,person,permit,
                null,Spot(patch),Spot(store));
            return village.ReedSite(this,owner,trip,Attributes.GetString(ReedStamp));
        }

        bool WeavingHere(SideJob b,IPlayer owner,BlockPos at) => ReedOrder(b,owner,at)!=null;

        static int CarriedReeds(IInventory pack)
        {
            var slots=pack.Where(s=>!s.Empty).ToArray();
            return slots.Length==0 ? 0 : slots.Length==1 && ReedWork.Tops(slots[0]) ? slots[0].StackSize : -1;
        }

        partial void TrySpecificSide(Execution a,SideJob b,IPlayer owner,ref bool specific,ref bool complete)
        {
            if (!ReedWork.Order(b.Ticket)) return;
            specific=true;
            bool gather=a.Intent.Offer.Verb=="gather";
            if (gather && a.Time-b.Last<Gathered(b).Each) return;
            var site=b.Places["store"];
            var house=ReedOrder(b,owner,site);
            int n=CarriedReeds(b.Pack);
            VerifyCook(house!=null && Adjacent(a.Site) && Footing(Pos.AsBlockPos) &&
                ReedWork.Pack(n,Attributes.GetInt(ReedCount,-1),!gather),CheckReeds);
            if (gather)
            {
                b.Last=a.Time;
                if (n==ReedWork.Need) { complete=true; return; }
                var wanted=b.Goods;
                VerifyCook(OurVillage.OwnReeds(Spot(a.Site)),CheckReeds);
                // Keep the ordinary harvest, but rank each subsequent patch
                // against current land before moving instead of using Onward.
                int hops=b.Hops;
                bool exhausted;
                try { b.Hops=Hops; exhausted=Take(a,b,owner); }
                finally { b.Hops=hops; }
                int now=CarriedReeds(b.Pack);
                VerifyCook(now>=n && now<=n+1,CheckReeds);
                Attributes.SetInt(ReedCount,now);
                if (now==ReedWork.Need) { complete=true; return; }
                if (!exhausted) return;
                // The ordinary gatherer brings a short load home. We cannot
                // deposit it on bare ground. Look beyond the route home too.
                b.Goods=wanted;
                b.Lost=false;
                var next=OurVillage.NextReeds(this,owner,Spot(a.Site));
                VerifyCook(next!=null && !Block(next).Equals(a.Site) && ++b.Hops<=ReedWork.Need,
                    "There are no more cattails left in reach.");
                MoveOn(a,Block(next));
                return;
            }
            VerifyCook(a.Intent.Offer.Verb=="deposit" && a.Site.Equals(site),CheckReeds);
            if (World.GetIntersectingEntities(site,new[]{new Cuboidf(0,0,0,1,1,1)},e=>e is EntityAgent {Alive:true}).Length>0)
            {
                AskForRoom(new[]{site});
                return;
            }
            var error=OurVillage.WeaveHere(this,owner,house,site,b.Pack.Single(s=>!s.Empty),a.Intent.Token);
            VerifyCook(error==null && CarriedReeds(b.Pack)==0,error ?? CheckReeds);
            complete=true;
        }
    }
}
