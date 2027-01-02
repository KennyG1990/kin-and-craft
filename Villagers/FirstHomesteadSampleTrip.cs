using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // #819. This integration requires gather, deposit and recovery
        // hooks in the host. Without the integration file dispatch stays off.
        // Tag this subtype in the order itself. Ordinary tickets come from
        // Guid.NewGuid (v4). A v8 UUID with an application tag survives the
        // existing order format even if the separate observations are lost.
        internal static string CopperTicket(string ticket) =>
            "c0819"+ticket[5..12]+"8"+ticket[13..];

        internal static bool IsCopper(string id) =>
            Guid.TryParseExact(id,"N",out _) && id.StartsWith("c0819",StringComparison.OrdinalIgnoreCase) && id[12]=='8';

        internal static bool NeedsSampleReview(string job,string saved,string live) =>
            IsCopper(job) || (!string.IsNullOrEmpty(job) && (job==saved || job==live));

        internal static bool CanStartSample(string ticket,string delivered,string job,string result,string unsettled,string previous) =>
            unsettled=="" && (ticket=="" && delivered=="" || IsCopper(ticket) && ticket==delivered &&
                ticket==previous && job=="done" && result=="deposit completed");

        internal static bool ExactSamplePack(Stock[] pack,int amount) =>
            amount is >=1 and <=3 && SampleOrders.Exact(pack,amount);

        internal static bool SampleAdded(Stock[] before,Stock[] after,int expected)
        {
            if (expected is <1 or >3 || before is not {Length:8} || after is not {Length:8}) return false;
            const string ore="game:nugget-nativecopper";
            long increase=0;
            for (int i=0;i<before.Length;i++)
            {
                var was=before[i];
                var got=after[i];
                if (was==got) continue;
                if (got.Code!=ore || got.Holds!=null || got.Count<=was.Count || got.Room<0 ||
                    got.Left!=int.MaxValue || was.Holds!=null) return false;
                if (was.Code==null)
                {
                    if (was!=default) return false;
                }
                else if (was.Code!=ore || was.Count<=0 || was.Left!=got.Left ||
                    (long)was.Room+was.Count!=(long)got.Room+got.Count) return false;
                increase+=(long)got.Count-was.Count;
            }
            return increase==expected;
        }

        readonly SampleOrders surfaceOrders=new();

        internal sealed record SampleTrip(string Ticket,string House,Site First,Site Bin,Site Lead,
            Resident Worker,IInventory Pack,IInventory Store,int BlockId,string Person,string Agreement,string WorldId);

        partial void SpecificSampleSupport(ref bool supported) => supported=true;

        partial void DispatchSample(Resident worker,IPlayer owner,Site store,Site lead,ref bool started)
        {
            if (!CanStartSample(worker.Read("oreTicket"),worker.Read("oreDelivered"),worker.Read("job"),
                worker.Read("result"),worker.Read("unsettled"),worker.Read("builderOrder")) ||
                worker.Read("firstBasket")?.Split(' ') is not [var id,var x,var y,var z,var dim] ||
                !int.TryParse(x,out int a) || !int.TryParse(y,out int b) || !int.TryParse(z,out int c) ||
                !int.TryParse(dim,out int d) || ChestAt(store,owner) is not { } box) return;
            var first=new Site(a,b,c,d);
            started=worker.StartSample(this,owner,id,first,store,lead,box);
        }

        // This is a live order. Do not substitute a new basket or a nearby
        // object while a worker is on the way. Never infer a vein below it.
        internal bool CheckSample(SampleTrip trip,IPlayer owner,Resident worker,bool collecting)
        {
            var site=trip.Lead;
            if (Alone || CreativeConstruction || !ReferenceEquals(trip.Worker,worker) ||
                owner?.Entity?.Alive!=true || owner.WorldData?.CurrentGameMode!=EnumGameMode.Survival ||
                !worker.Alive || worker.Guest || worker.Helpless || worker.Fights || worker.MountedOn!=null ||
                !Ours(worker) || !Current(worker) || Read() is not { } v || v.Owner!=owner.PlayerUID ||
                v.Centre.Dimension!=worker.Pos.Dimension || owner.Entity.Pos.Dimension!=v.Centre.Dimension ||
                v.Buildings?.Count(h=>!h.Quit)!=1 ||
                trip.WorldId!=api.World.SavegameIdentifier || worker.Read("identity")!=trip.Person ||
                v.Active(trip.Person,Hour)?.Terms is not {Duty:"builder"} grant || grant.Ticket!=trip.Agreement ||
                grant.World!=trip.WorldId || grant.Owner!=v.Owner ||
                worker.Read("firstBasket")!=$"{trip.House} {trip.First.X} {trip.First.Y} {trip.First.Z} {trip.First.Dimension}" ||
                SampleStore(trip.House,worker.Read("oreBasket"),trip.First,v.Estate)!=trip.Bin ||
                v.Home(worker.Read("identity")) is not {Duty:"builder"} home || !home.Places.ContainsValue(trip.First) ||
                v.Workplaces.Any(w=>w.Places.ContainsValue(trip.Bin)) ||
                !ReferenceEquals(ChestAt(trip.Bin,owner),trip.Store) || trip.Store.Count!=8 ||
                api.World.BlockAccessor.GetBlock(Block(trip.Bin)).Code.ToString()!="game:stationarybasket-east" ||
                !RoomForSamples(Resident.Contents(trip.Store),6,api.World.LoadedEntities.Values.OfType<Resident>()
                    .Any(r=>r!=worker && r.Alive && SampleBusy(trip.Bin,r.Uses(trip.Bin),r.OpenOrder?.Places?.Values)))) return false;
            if (!collecting) return true;
            if (Unfinished(v,worker.Read("identity")) is not {Drawing:not null} house ||
                house.Id!=trip.House || house.Land || house.Razes || house.Was!=null || house.Room ||
                house.Person!=worker.Read("identity") || ChestAt(trip.First,owner) is not {Count:8} original ||
                Standing(house) is not { Name:"woodland cottage" } plan ||
                !DoorWaiting(Resident.Missing(api.World,house,plan),Resident.Contents(original)) ||
                ToolChest(v,"saw",owner)!=null || !SettlementLogic.InBounds(v.Estate,site.Dimension,site.X,site.Y,site.Z))
                return false;
            var map=api.World.BlockAccessor;
            var pos=Block(site);
            if (map.GetChunkAtBlockPos(pos)==null || map.GetChunkAtBlockPos(pos.UpCopy())==null) return false;
            var actual=map.GetBlock(pos);
            return actual.Id==trip.BlockId && SameSample(site,Place(pos),actual.Code?.ToString(),Gives(actual).Goods,
                map.GetTerrainMapheightAt(pos),map.GetBlock(pos,BlockLayersAccess.Fluid).Id==0 &&
                map.GetBlock(pos.UpCopy(),BlockLayersAccess.Fluid).Id==0,
                worker.MayTake(pos,Find.For(SurfaceMetal),owner,null),map.GetBlock(pos.UpCopy()).Id==0,
                KeptOut(site) || Shunned(site.X,site.Z) || Spoken(v).Contains((site.X,site.Z)));
        }

        internal bool SealedSample(SampleTrip trip,string code,int rolled,int transferred,bool gone,Stock[] before) =>
            surfaceOrders.Pickup(trip.Ticket,trip.Lead,trip.Bin,trip.Worker,trip.Pack,trip.Store,
                code,rolled,transferred,gone,before,Resident.Contents(trip.Pack));

        internal bool BeginSampleDeposit(SampleTrip trip,Resident worker,IInventory pack,Stock[] stock) =>
            surfaceOrders.BeginDeposit(trip.Ticket,trip.Lead,trip.Bin,worker,pack,trip.Store,stock,
                false,Resident.Contents(pack));
    }

    public partial class Resident
    {
        // The persistent marker prevents recovering an ordinary mixed pickup
        // from an incomplete trip. The live references are never serialized.
        static Stock[] SampleSlots(IInventory bag) => bag.Select(Stocked).ToArray();
        Membership.SampleTrip surfaceTrip;
        const string SampleNugget="game:nugget-nativecopper";
        const string CheckTrip="Check the surface copper order before sending another worker.";

        // Persist observations only on the server. No world or owner
        // identifiers are broadcast to clients. A missing receipt never
        // authorizes the generic loose-goods recovery path to retry a trip.
        void ObserveSample(Membership.SampleTrip trip,string phase,int count,Stock[] stock,Stock[] before=null)
        {
            var observed=new FirstHomesteadSampleEvidence(trip.Ticket,trip.Person,trip.Agreement,
                trip.WorldId,trip.House,trip.First,trip.Bin,trip.Lead,trip.BlockId,phase,count,
                SampleSlots(trip.Pack),stock,before);
            Attributes.SetString(Key+"sampleEvidence",observed.Save());
        }

        partial void KeepSpecificPatch(SideJob b,ref bool keep)
        {
            if (Membership.PantryOrder(b.Ticket)) { keep=true; return; }
            if (OwnSample(b)) keep=true;
        }

        System.Threading.Tasks.Task<string> sampleReview;
        string reviewing;
        long checkAgain;
        long leaveSampleUntil;
        int reviewBackoff;

        // The ordinary recovery can put the worker's load in another chest
        // or pursue a different patch. Neither is valid for a marked order.
        partial void HoldSpecificRecovery(OrderNote note,ref bool hold)
        {
            if (Membership.PantryOrder(note.Ticket)) { hold|=HoldPantry(note); return; }
            if (!Membership.NeedsSampleReview(note.Ticket,Read("oreTicket"),surfaceTrip?.Ticket)) return;
            hold=true;
            if (Read("activity")!=CheckTrip)
            {
                Halt();
                Write("job","blocked");
                Write("activity",CheckTrip);
            }
            if (lastCall is {IsCompleted:false} || action!=null ||
                World.ElapsedMilliseconds<checkAgain || sampleReview is {IsCompleted:false} ||
                WatchedAttributes.GetBool(Key+"paused") || MountedOn!=null || !InVillageWorld() ||
                !Society.Installed || Read("oreTicket")!=note.Ticket || (Read("oreDelivered")==note.Ticket)!=note.Done ||
                Read("builderOrder")!=note.Ticket || !ReferenceEquals(World.GetEntityById(EntityId),this)) return;
            checkAgain=World.ElapsedMilliseconds+5000;
            var evidence=FirstHomesteadSampleEvidence.Load(Attributes.GetString(Key+"sampleEvidence"));
            if (evidence==null || note.Done && !evidence.Matches(note) || evidence.Lead==null || evidence.Bin==null ||
                evidence.First==null || evidence.Bin.Dimension!=Pos.Dimension || evidence.Lead.Dimension!=Pos.Dimension ||
                OurVillage is not { } service || Founder.Beside(this,Attributes.GetString(Key+"owner")) is not { } owner ||
                service.Permit(this,owner.PlayerUID,"builder") is not { } agreement || !HasPermit(agreement) ||
                Carrier()?.Inventory is not { } pack || service.ChestAt(evidence.Bin,owner) is not {Count:8} store) return;
            var lead=Block(evidence.Lead);
            var map=World.BlockAccessor;
            string save=World.SavegameIdentifier,person=Read("identity");
            if (map.GetChunkAtBlockPos(lead)==null ||
                map.GetBlock(Block(evidence.Bin)).Code?.ToString()!="game:stationarybasket-east" ||
                Read("firstBasket")!=$"{evidence.House} {evidence.First.X} {evidence.First.Y} {evidence.First.Z} {evidence.First.Dimension}" ||
                Read("oreBasket")!=$"{evidence.House} {evidence.Bin.X} {evidence.Bin.Y} {evidence.Bin.Z} {evidence.Bin.Dimension}") return;
            if (!note.Done)
            {
                if (Read("unsettled")!="" || !evidence.Untouched(note,note.Ticket,person,agreement,save,
                    evidence.House,evidence.First,evidence.Bin,SampleSlots(pack),SampleSlots(store),
                    map.GetBlock(lead).Id==evidence.BlockId)) return;
            }
            else if (!evidence.Complete(note.Ticket,person,agreement,save,evidence.House,evidence.First,evidence.Bin,
                    note.Places["patch"],map.GetBlock(lead).Id==0,SampleSlots(pack),SampleSlots(store))) return;
            if (sampleReview==null)
            {
                string ticket=note.Ticket;
                var bin=evidence.Bin;
                var site=evidence.Lead;
                var bed=service.WorkGrant(this,owner)?.Terms.Bed;
                if (bed==null) return;
                reviewing=note.Ticket;
                sampleReview=System.Threading.Tasks.Task.Run(()=>
                    Society.ResidentClock.CopperStatus(save,person,agreement,ticket,bin,site,bed,!note.Done));
                return;
            }
            if (reviewing!=note.Ticket) return;
            if (!sampleReview.IsCompletedSuccessfully || sampleReview.Result=="retry")
            {
                if (sampleReview.IsFaulted) _=sampleReview.Exception;
                sampleReview=null;
                reviewBackoff=Math.Min(reviewBackoff+1,5);
                checkAgain=World.ElapsedMilliseconds+(5000L<<reviewBackoff);
                return;
            }
            if (!note.Done)
            {
                if (sampleReview.Result is not ("returned" or Reconciled.Unopened)) return;
                sampleReview=null;
                surfaceTrip=null;
                reviewBackoff=0;
                leaveSampleUntil=World.ElapsedMilliseconds+90000;
                Write("decision","");
                Write("oreTicket","");
                Write("oreDelivered","");
                recovery??=new Recovery();
                recovery.Why="The surface copper is out of reach.";
                EndOrder(note,"order returned","Left that copper in place");
                return;
            }
            if (!evidence.Settled(note,sampleReview.Result,true)) return;
            reviewBackoff=0;
            sampleReview=null;
            surfaceTrip=null;
            Write("decision","");
            Write("unsettled","");
            EndOrder(note,"deposit completed","Stored copper nuggets");
        }

        internal bool StartSample(Membership village,IPlayer owner,string house,Site first,Site bin,Site lead,IInventory store)
        {
            if (World.ElapsedMilliseconds<leaveSampleUntil || action!=null || aside!=null || OpenOrder!=null || Careful || !CanSupplyHome() ||
                FreePockets("builder")!=6 || !ReferenceEquals(village,OurVillage)) return false;
            string ticket=Membership.CopperTicket(NewTicket());
            var trip=new Membership.SampleTrip(ticket,house,first,bin,lead,this,Carrier().Inventory,store,
                World.BlockAccessor.GetBlock(Block(lead)).Id,Read("identity"),
                village.Permit(this,owner.PlayerUID,"builder"),World.SavegameIdentifier);
            if (trip.Agreement==null || !village.CheckSample(trip,owner,this,true)) return false;
            var job=Society.Actions.GatherJob("builder",ticket);
            ObserveSample(trip,"prepared",0,SampleSlots(store));
            surfaceTrip=trip;
            Write("oreTicket",ticket);
            StartAside(job,owner,new() {["patch"]=Block(lead),["store"]=Block(bin)},
                new[] {new Parcel(SampleNugget,1,"copper nuggets")},null);
            return true;
        }

        bool OwnSample(SideJob order) => order?.Ticket is {Length:>0} ticket &&
            Membership.NeedsSampleReview(ticket,Read("oreTicket"),surfaceTrip?.Ticket);

        Membership.SampleTrip ConfirmSample(Execution a,SideJob b,IPlayer owner,bool gather)
        {
            var trip=surfaceTrip;
            VerifyCook(trip!=null && Read("oreTicket")==trip.Ticket && Read("oreDelivered")!=trip.Ticket &&
                b.Ticket==trip.Ticket && b.Job.Id==trip.Ticket && b.Job.Duty=="builder" && b.Whose==null &&
                b.Places.TryGetValue("patch",out var patch) && Spot(patch)==trip.Lead &&
                b.Places.TryGetValue("store",out var target) && Spot(target)==trip.Bin &&
                Spot(a.Site)==(gather ? trip.Lead : trip.Bin) && Adjacent(a.Site) && Footing(Pos.AsBlockPos) &&
                b.Goods is [{ Code:SampleNugget }] && Read("unsettled")=="" &&
                ReferenceEquals(b.Pack,trip.Pack) && ReferenceEquals(b.Pack,Carrier().Inventory) &&
                OurVillage?.CheckSample(trip,owner,this,gather)==true,CheckTrip);
            return trip;
        }

        partial void TrySpecificGather(Execution a,SideJob b,IPlayer owner,ref bool handled,ref bool enough)
        {
            if (Membership.PantryOrder(b.Ticket)) { GatherFood(a,b,owner,ref handled,ref enough); return; }
            if (!OwnSample(b)) return;
            VerifyCook(!handled,CheckTrip);
            handled=true;
            var trip=ConfirmSample(a,b,owner,true);
            var map=World.BlockAccessor;
            var from=Block(trip.Lead);
            var before=SampleSlots(b.Pack);
            VerifyCook(b.Goods[0].Count==1 && FreePockets("builder")==6,CheckTrip);
            var drops=map.GetBlock(from).Drops;
            VerifyCook(drops is {Length:1} && drops[0].Tool==null &&
                drops[0].ResolvedItemstack?.Collectible.Code.ToString()==SampleNugget,CheckTrip);
            ObserveSample(trip,"rolling",0,SampleSlots(trip.Store));
            var actual=drops[0].GetNextItemStack();
            VerifyCook(actual?.Collectible.Code.ToString()==SampleNugget && actual.StackSize is >=1 and <=3,CheckTrip);
            int count=actual.StackSize;
            var material=new DummySlot(actual);
            var pocket=b.Pack.FirstOrDefault(s=>s.Empty && s.CanTakeFrom(material) && s.GetRemainingSlotSpace(actual)>=count);
            VerifyCook(pocket!=null && ReferenceEquals(ConfirmSample(a,b,owner,true),trip),CheckTrip);

            // Use the same single drop roll and no additional loose drops as
            // the ordinary gathering action. Latch before changing the world.
            ObserveSample(trip,"taking",count,SampleSlots(trip.Store));
            Write("unsettled",a.Intent.Token);
            map.BreakBlock(from,null,0);
            bool Gone()=>map.GetChunkAtBlockPos(from)!=null && map.GetBlock(from).Id==0;
            VerifyCook(Gone() && ReferenceEquals(Carrier().Inventory,b.Pack) && FreePockets("builder")==6,CheckTrip);
            int moved=material.TryPutInto(World,pocket,count);
            pocket.MarkDirty();
            Carrier().storeInv();
            VerifyCook(material.Empty && ReferenceEquals(b.Pack,Carrier().Inventory) &&
                OurVillage.SealedSample(trip,SampleNugget,count,moved,Gone(),before),CheckTrip);
            ObserveSample(trip,"carried",count,SampleSlots(trip.Store));
            b.Goods=new[] {new Parcel(SampleNugget,count,"copper nuggets")};
            if (Read("surfaceLead")=="")
                Write("surfaceLead",$"{trip.Lead.X} {trip.Lead.Y} {trip.Lead.Z} {trip.Lead.Dimension}");
            enough=true;
        }

        partial void BeforeSideDeposit(Execution a,SideJob b,IPlayer owner,string duty,ref bool handled)
        {
            if (Membership.PantryOrder(b.Ticket)) { DepositFood(a,b,owner,duty,ref handled); return; }
            if (!OwnSample(b)) return;
            VerifyCook(!handled && duty=="builder",CheckTrip);
            handled=true;
            var trip=ConfirmSample(a,b,owner,false);
            var before=SampleSlots(trip.Store);
            int count=b.Goods[0].Count;
            VerifyCook(Membership.ExactSamplePack(SampleSlots(b.Pack),count) &&
                OurVillage.BeginSampleDeposit(trip,this,b.Pack,before),CheckTrip);
            ObserveSample(trip,"depositing",count,before);
            Carry(a,b,owner,duty,false);
            VerifyCook(ReferenceEquals(Carrier().Inventory,trip.Pack) && FreePockets(duty)==6 &&
                ReferenceEquals(OurVillage.ChestAt(trip.Bin,owner),trip.Store) &&
                Membership.SampleAdded(before,SampleSlots(trip.Store),count),CheckTrip);
            ObserveSample(trip,"stored",count,SampleSlots(trip.Store),before);
            Write("oreDelivered",trip.Ticket);
            surfaceTrip=null;
        }
    }
}
