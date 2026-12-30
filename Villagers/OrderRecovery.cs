using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // The agreement behind this ticket is over. False when that cannot be told now.
        internal bool Ended(Resident person,string ticket)
        {
            if (!Current(person)) return false;
            try { return Read() is { } v && v.Active(person.Read("identity"),Hour)?.Terms.Ticket!=ticket; }
            catch (Exception) { return false; }
        }
    }

    // #155. A trade order survives a closed game, a break and a problem. The villager looks at what was finished,
    // tells the simulation, and goes on. If that keeps failing, they put the goods back and end the order.
    public partial class Resident
    {
        abstract class TradeBatch
        {
            internal string Ticket,Stage;
            internal IInventory Pack,Supply;
            internal int[] Slots; // Where the goods of the trade lie, in its order.
            internal InventoryGeneric Inputs;
            internal Func<bool> MaySupply;
            internal static ItemSlot SlotAt(IInventory box,int[] slots,int good) =>
                box!=null && ToolRefresh.SlotIndex(slots,good,box.Count) is >=0 and var idx
                    ? box[idx]
                    : throw new InvalidOperationException("The chest changed while I was working");
            internal ItemSlot From(int good,IInventory chest=null)
            {
                if (Inputs==null) return SlotAt(chest ?? Supply,Slots,good);
                // Recheck the founder at pickup, including after loading an order.
                if (!Inputs[good].Empty && Stage is ("gather" or "take_bricks" or "equip" or "haft") && !MaySupply())
                    throw new InvalidOperationException("Creative supplies are no longer available");
                return Inputs[good];
            }
            internal ItemSlot From(IInventory box,int good) => From(good,box);
            // #361. A tool goes back to where it lay. When something else lies there now (or the chest shrank), any free place will do.
            internal void Clear(params int[] goods)
            {
                if (Inputs!=null || Slots==null || Supply==null) return;
                var empty=Supply.Select(s=>s.Empty).ToArray();
                foreach (int good in goods)
                {
                    int free=ToolRefresh.FreeSlot(Slots,good,empty);
                    if (free>=0) (Slots=(int[])Slots.Clone())[good]=free;
                }
            }
            internal float Last;
            internal virtual string Step => OrderNote.StepOf(Stage,0,0);
        }

        // #442. A camp shares firestarters and tools. Somebody else may have used one and put it back more worn or in another slot.
        // Creative orders keep their own inputs in b.Inputs (#713) and must not scan the real chest.
        static int RefreshTool(TradeBatch b, int good, string path, int minDurability, string name)
        {
            string full = "game:" + path;
            if (b.Inputs != null)
            {
                var s = b.From(good);
                var found = s.Empty ? default : new ToolSlot(s.Itemstack.Collectible.Code.ToString(), s.StackSize,
                    s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack));
                return ToolRefresh.Ready(found, full, minDurability)
                    ? found.Durability
                    : throw new InvalidOperationException(TookIt + name);
            }
            var seen = new ToolSlot[b.Supply.Count];
            for (int i = 0; i < b.Supply.Count; i++)
            {
                var s = b.Supply[i];
                seen[i] = s.Empty ? default : new ToolSlot(s.Itemstack.Collectible.Code.ToString(), s.StackSize,
                    s.Itemstack.Collectible.GetRemainingDurability(s.Itemstack));
            }
            var picked = ToolRefresh.Pick(seen, b.Slots, good, full, minDurability)
                ?? throw new InvalidOperationException(TookIt + name);
            if (picked.Slot != b.Slots[good])
            {
                b.Slots = (int[])b.Slots.Clone();
                b.Slots[good] = picked.Slot;
            }
            return picked.Durability;
        }

        sealed class Recovery
        {
            internal readonly Patience Patience=new();
            internal string Why="";
            internal bool Active,Ending,StationCleared;
            internal Task<string> Look;
            internal Task<bool> Close;
            internal BlockPos Chest;
            internal int Carried;
            internal float Rest,Away;
            internal int Nowhere; // #478. So often no chest had room for what they carry.
            internal int Caged; // So often there was no room to let the animal out.
            internal readonly HashSet<BlockPos> Skipped=new();
        }

        const float Lonely=60; // Seconds that they wait for land that is not there.
        OrderNote order;
        bool orderLoaded;
        Recovery recovery;
        string stopReason;
        string spoiled; // Why nothing can come of what they have in hand.
        bool elsewhere; // #505. They have not begun yet, and do the same work in another place right away.
        void Spoil(string why)
        {
            spoiled=why;
            mishap=true;
            StopForReview(why);
        }
        Task lastCall;

        // An order that is not finished. It lasts from the start of the order until the simulation confirms its end.
        internal OrderNote OpenOrder
        {
            get
            {
                if (!orderLoaded) order=OrderNote.Load(Attributes.GetString(Key+"order"));
                orderLoaded=true;
                return order;
            }
        }

        void Remember(OrderNote note)
        {
            if (order==null && note!=null) Attributes.SetDouble(Key+"begun",World.Calendar.TotalHours);
            order=note;
            orderLoaded=true;
            if (note!=null) Attributes.SetString(Key+"order",note.Save());
            else Attributes.RemoveAttribute(Key+"order");
        }

        // After every tick of trade work.
        void KeepOrder(string duty)
        {
            var known=OpenOrder;
            if (Read("job")=="done")
            {
                if (known is {Done:false}) Remember(known with {Stage="deposit",Done=true});
                return;
            }
            var now=Batch(duty);
            if (now!=null && (known==null || known.Ticket!=now.Ticket || known.Step!=now.Step)) Remember(Describe(duty));
        }

        void ForgetOrder()
        {
            // A side job is part of the work that comes next, so there is no break after it.
            if (OpenOrder!=null && Attributes.GetDouble(Key+"begun",-1) is >=0 and var begun)
            {
                double took=(World.Calendar.TotalHours-begun)*24/World.Calendar.HoursPerDay;
                if (took<Rest.Length) WatchedAttributes.SetDouble(Key+"lasts",Lasting.After(WatchedAttributes.GetDouble(Key+"lasts"),took)); // Not when they slept in between.
            }
            Attributes.RemoveAttribute(Key+"begun");
            if (OpenOrder?.Aside!=true && !elsewhere) WatchedAttributes.SetDouble(Key+"finished",World.Calendar.TotalHours);
            elsewhere=false;
            aside=null;
            builderBatch=null;
            Remember(null);
            recovery=null;
            stopReason=null;
            WatchedAttributes.SetBool(Key+"paused",false);
        }

        // Why this villager cannot start an order in their trade now, or null.
        internal string CannotStart(string duty) =>
            OpenOrder!=null ? $"{GetName()} is still busy with an earlier order. {Read("activity")}" :
            InVillageWorld() && Duties.Training(Read("trade"))==duty && !Assigned && !Settling && !HasDelivery && Society.Installed &&
            (Read(duty+"Order")=="" || (Read("job")=="done" && Read("result") is "deposit completed" or "order returned"))
                ? null : Read("trade")+" unavailable";

        void BeginExecution(string duty,string ticket,string owner)
        {
            action=new Execution { Identity=Read("identity"),Owner=owner,WorldId=World.SavegameIdentifier,
                Engine=new Society.Actions(World.SavegameIdentifier,Read("identity"),duty+"-"+ticket) };
            Api.Event.OnEntityDespawn+=EndExecution;
        }

        // The simulation has them at this station already. In the game they may have been pushed away since.
        void Arrive(Execution a,TradeBatch b=null)
        {
            if (!a.Returning) { Acknowledge(true,false); return; }
            a.Returning=false;
            a.Time=0;
            if (b!=null) b.Last=0;
        }

        // Somebody can push them away while they work. They go back and carry on with what is there.
        bool Pushed(Execution a,bool there,TradeBatch b)
        {
            if (there) return false;
            if (++a.Shoves>20) throw new InvalidOperationException("I cannot stand still at "+a.Intent.Target);
            a.Returning=true;
            a.Time=0;
            a.Kindling=null;
            b.Last=0;
            return true;
        }

        // True while an unfinished order needs attention. Nothing else happens in that time.
        bool RecoverOrder(float dt)
        {
            if (OpenOrder is not { } note || !Alive || (action!=null && recovery?.Active!=true)) return false;
            bool hold=false;
            HoldSpecificRecovery(note,ref hold);
            if (hold) return true;
            var r=recovery??=new Recovery();
            // Nobody can end the break of someone whose agreement is over.
            if (WatchedAttributes.GetBool(Key+"paused") &&
                OurVillage?.Ended(this,Attributes.GetString(Key+"ticket"))==true)
                WatchedAttributes.SetBool(Key+"paused",false);
            bool paused=WatchedAttributes.GetBool(Key+"paused");
            if (!r.Active)
            {
                r.Active=true;
                r.Why=stopReason??"";
                if (!paused && !ran) r.Patience.Failed(note.Step); // A break is not a failure, and neither is running away.
                ran=false;
                Halt();
                if (Assigned) Write("job","blocked");
            }
            if (MountedOn!=null)
            {
                var slept=(MountedOn as BlockEntityBed)?.Pos.Copy();
                ReleaseBed();
                if (MountedOn!=null && !TryUnmount()) return true;
                if (slept!=null) StepOffBed(slept);
            }
            Attributes.RemoveAttribute(Key+"sleep");
            if (Read("dayAction")=="rest") Write("dayAction","");
            if (paused)
            {
                Halt();
                Write("activity","On break");
                return true;
            }
            // An earlier call to the simulation can still be under way.
            if (lastCall is {IsCompleted:false}) return true;
            try { Recover(r,note,dt); }
            catch (Exception e)
            {
                World.Logger.Warning("Village order recovery stopped: {0}",e.ToString());
                r.Look=null;
                r.Close=null;
                r.Ending=false;
                ReleaseExecution();
                TryLater(r,note,e.Message);
            }
            return true;
        }

        partial void HoldSpecificRecovery(OrderNote note, ref bool hold);

        void TryLater(Recovery r,OrderNote note,string why)
        {
            r.Why=why;
            r.Patience.Failed(note.Step);
        }

        static string Sentence(string text) => text=="" ? "" : text[^1] is '.' or '!' or '?' ? text+" " : text+". ";

        void Recover(Recovery r,OrderNote note,float dt)
        {
            string save=World.SavegameIdentifier, person=Read("identity");
            var job=note.Job;
            if (r.Close!=null)
            {
                if (!r.Close.IsCompleted) return;
                var closed=r.Close;
                r.Close=null;
                closed.GetAwaiter().GetResult();
                EndOrder(note,"order returned",$"I could not {(note.Whose!=null ? "fetch it" : "finish the order")}. {Sentence(r.Why)}".TrimEnd());
                return;
            }
            var service=OurVillage;
            var owner=Founder.Beside(this,Attributes.GetString(Key+"owner"));
            var gone=note.Places.Where(p=>World.BlockAccessor.GetChunkAtBlockPos(Block(p.Value))==null).Select(p=>p.Key).ToArray();
            // #417. The wood and the stones of a camp can be far from its middle, where no player is near. Others need the tools meanwhile.
            bool outside=gone.Length>0 && gone.All(p=>p is "tree" or "next" or "patch");
            r.Away=outside ? r.Away+dt : 0;
            if (service==null || owner==null || !InVillageWorld() || !Society.Installed || gone.Length>0 && r.Away<Lonely)
            {
                Write("activity","Waiting to go on with my order");
                return;
            }
            if (r.Ending) { PutAway(r,note,job,owner,dt); return; }
            // #586. Wait with the felling axe while the tool chest is full, without ending the order or putting the axe elsewhere.
            if (r.Look==null && note.Duty=="arborist" && note.Stage=="stow_tool" &&
                note.Places.TryGetValue("tools",out var toolsSite) &&
                Storehouse(World,Block(toolsSite),owner) is { } toolsBox && toolsBox.All(s=>!s.Empty) &&
                !service.Ended(this,note.Ticket))
            {
                r.Why=$"The chest at {Membership.DisplayLocation(World,Block(toolsSite))} is full. I still have the felling axe.";
                Write("activity",r.Why);
                return;
            }
            if (r.Look==null)
            {
                Write("activity",(Sentence(r.Why)+(note.Done ? "Checking my delivery" : spoiled!=null ? "" : "Trying again soon")).TrimEnd());
                if (!r.Patience.Ready(dt)) return;
                var here=Spot(Pos.AsBlockPos);
                r.Look=Task.Run(()=>Society.ResidentClock.Reconcile(save,person,job,note.Stage,note.Done,here));
                return;
            }
            if (!r.Look.IsCompleted) return;
            var look=r.Look;
            r.Look=null;
            if (!look.IsCompletedSuccessfully)
            {
                // Nothing is known, so nothing can be decided.
                r.Why=look.Exception?.GetBaseException().Message??"The simulation did not answer";
                r.Patience.Hold();
                World.Logger.Warning("Village order recovery waits: {0}",r.Why);
                return;
            }
            string state=look.Result;
            World.Logger.Notification("Village order {0} of {1} is {2} at {3}",note.Ticket,person,state,note.Step);
            Write("unsettled","");
            Write("decision","");
            if (state==Reconciled.Delivered) { EndOrder(note,"deposit completed","Finished my order"); return; }
            bool known=state==Reconciled.Open || (state==Reconciled.Unopened && note.Stage==job.First);
            bool permitted=HasPermit(service.Permit(this,owner.PlayerUID,note.Duty));
            if (known && !permitted && !service.Ended(this,Attributes.GetString(Key+"ticket")))
            {
                r.Patience.Hold();
                return;
            }
            bool wanted=note.House==null || service.Planned(note.House);
            string left=note.Carries!=null && note.Stage==job.First && !outside ? NothingLeft(note,owner) : null;
            // #535. The others took the materials while they walked there. They come again when there are some.
            if (left==null && note.House!=null && r.Why.Contains(StillNeeds,StringComparison.Ordinal) && Carrier()?.Inventory.All(s=>s.Empty)!=false) left=r.Why;
            // #478. Another chest has room for it, so nobody waits in front of the full one.
            // When none of those that it belongs into has any, they soon look for any chest at all.
            bool full=note is { Carries: { }, Stage: "deposit" or "stow" } && CarriedHome(note) is { } load && Storehouse(World,Block(note.Places["store"]),owner) is { } box && !box.Any(s=>s.CanTakeFrom(load)) &&
                (r.Patience.Twice || service.RoomFor(load,owner,note.Places["store"],Array.Empty<Site>())!=null);
            // #909. Nobody tries a chest again that is not there any more. They take the goods to another one.
            bool broken=note is { Carries: { }, Stage: "deposit" or "stow" } && ChestGone(Block(note.Places["store"]));
            // #505. They chose this tree before they knew that an animal keeps coming back to it. The next one they look for is somewhere else.
            bool haunted=note.Stage is "equip" or "fell" && note.Places.TryGetValue("tree",out var stem) && service.Haunted(stem.X,stem.Z);
            // #932. Somebody stands idle where the next part goes. They do something else meanwhile, and look again a minute later.
            bool occupied=r.Patience.Twice && r.Why.Contains(Blocking,StringComparison.Ordinal);
            if (!known || !permitted || !wanted || left!=null || spoiled!=null || outside || full || broken || haunted || occupied || r.Patience.Exhausted)
            {
                if (!permitted) r.Why="The work agreement ended";
                else if (!wanted)
                {
                    r.Why=note.Furnishes && r.Why!="" ? r.Why : Unwanted;
                    if (!note.Furnishes) Write("gaveUp",note.Ticket); // Whoever stopped it knows, and whoever helped is glad that it is done.
                }
                else if (!known) r.Why="The order was changed elsewhere";
                else if (haunted && !dared) { elsewhere=true; Write("gaveUp",note.Ticket); }
                else if (left!=null) r.Why=left;
                else if (spoiled!=null) r.Why=spoiled;
                else if (outside) (r.Why,mishap)=("Nobody is near the place that I was going to",true); // They look again after a minute.
                else if (occupied) { mishap=true; occupiedUntil=World.ElapsedMilliseconds+Blind; }
                r.Ending=true;
                r.Chest=null;
                r.Skipped.Clear();
                return;
            }
            Restore(note,owner);
            Write("job",note.Duty);
            Write(note.Duty+"Problem","");
            stopReason=null;
            r.Active=false;
            BeginExecution(note.Duty,note.Ticket,owner.PlayerUID);
        }

        // What they bring home, without the tool that belongs somewhere else.
        ItemSlot CarriedHome(OrderNote note) => Carrier()?.Inventory.Where((s,n)=>!s.Empty && note.Home(n,SmithCode(s))?.Site!="tools").FirstOrDefault();

        void EndOrder(OrderNote note,string result,string activity)
        {
            ReleaseExecution();
            spoiled=null;
            if (result=="order returned")
            {
                Write(note.Duty+"Problem",recovery.Why);
                Write("returnedAside",note.Aside ? note.Ticket : "");
                // They may have broken the bloomery already. The next order may then build a new one there.
                if (note.Duty=="glass" && !note.Aside) Write("glassSite",GlassLocation(Block(note.Places["bloomery"]),note.Ticket));
            }
            else Write("returnedAside","");
            Write("job","done");
            Write("result",result);
            Write("activity",activity);
            ForgetOrder();
        }

        // One stack at a time, on foot, into the slot it came from if that is free. Then the order ends.
        void PutAway(Recovery r,OrderNote note,Job job,IPlayer owner,float dt)
        {
            var pack=Carrier().Inventory;
            if (note.Catches && HasBeast)
                try { LetOut(null,false); } // #365. It is free again.
                catch (InvalidOperationException e) when (++r.Caged>=Tries)
                {
                    // Perhaps the kind is gone together with another mod. Nobody carries a crate for ever.
                    World.Logger.Warning("Village: {0} gives up the animal in the crate. {1}",GetName(),e.Message);
                    foreach (var crate in pack.Where(Holds)) { crate.Itemstack=null; crate.MarkDirty(); }
                    Carrier().storeInv();
                }
            if (note.Duty=="glass") TakeApart(pack);
            if (note.Makes==Garden.Work && note.Count("creative")==1)
            {
                foreach (var slot in pack.Where(s=>!s.Empty && (Plain(s)?.StartsWith("seeds-",StringComparison.Ordinal)==true || Plain(s)==Garden.Tool)).ToArray())
                {
                    slot.Itemstack=null;
                    slot.MarkDirty();
                }
                Carrier().storeInv();
            }
            int carried=note.NextToPutAway(pack.Select(SmithCode).ToArray());
            // #782. No chest exists yet. Return the unfinished order, keeping
            // its verified reeds in the same pack for the next outing.
            if (carried>=0 && KeepFirstReeds(note,owner,pack)) carried=-1;
            if (carried>=0 && note.VirtualInput(carried,SmithCode(pack[carried])))
            {
                pack[carried].Itemstack=null;
                pack[carried].MarkDirty();
                Carrier().storeInv();
                return;
            }
            // #478. Every chest is full. They keep it in their pack and do something else, such as making a chest, until there is room.
            if (carried>=0 && r.Nowhere>1) carried=-1;
            if (carried<0)
            {
                if (!r.StationCleared && StationClear.Owned(note) is { } owned && note.Places.TryGetValue(owned.SiteKey,out var stationSite))
                {
                    var pending=new PendingClear(note.Duty,owned.Kind,stationSite,note.Count("recipe"),note.Count("clay"),note.Vessel,StationClear.TrackedDrops(note));
                    var stationState=InspectStation(pending,owner);
                    if (stationState is StationState.Empty or StationState.Foreign)
                    {
                        r.StationCleared=true;
                    }
                    else if (stationState==StationState.Hot)
                    {
                        if (StationClear.Deferred(owned,OurVillage?.Ended(this,note.Ticket)==true))
                        {
                            AddPendingClear(pending);
                            r.StationCleared=true;
                        }
                        else
                        {
                            ReleaseExecution();
                            Halt();
                            Write("activity",Sentence(r.Why)+"Waiting for the station to cool");
                            return;
                        }
                    }
                    else
                    {
                        var site=Block(stationSite);
                        if (action==null || !site.Equals(action.Site))
                        {
                            ReleaseExecution();
                            BeginExecution(note.Duty,note.Ticket,owner.PlayerUID);
                            action.Site=site;
                            r.Rest=0;
                        }
                        var act=action;
                        act.Time+=dt;
                        void SkipStation(string _)
                        {
                            Halt();
                            ReleaseExecution();
                            r.StationCleared=true;
                        }
                        if (!Adjacent(site) || !Footing(Pos.AsBlockPos))
                        {
                            if (act.Time>120 || act.Replans>=BlockFacing.HORIZONTALS.Length) { SkipStation("No route"); return; }
                            if (!PassageStep(act,owner,dt,note.Ticket,SkipStation,((ICoreServerAPI)Api).World.LoadedEntities.Values.OfType<Resident>()) && action!=null)
                                Approach(site,dt);
                            Write("activity",Sentence(r.Why)+(owned.Kind=="drops" ? "Picking up dropped goods" : "Clearing the "+owned.Kind));
                            return;
                        }
                        Halt();
                        Pos.Yaw=(float)Math.Atan2(site.X+.5-Pos.X,site.Z+.5-Pos.Z);
                        if ((r.Rest+=dt)<.5f) return;
                        r.Rest=0;
                        r.StationCleared=TakeFromStation(pending,owner,pack);
                        ReleaseExecution();
                        return;
                    }
                }
                ReleaseExecution();
                string save=World.SavegameIdentifier, person=Read("identity");
                r.Close=Task.Run(()=>Society.ResidentClock.Return(save,person,job));
                return;
            }
            var goods=pack[carried];
            // Everything has its own chest, so choose again for each thing.
            if (r.Chest==null || r.Carried!=carried || action==null || Shelf(note,r.Chest,owner,carried,goods)==null)
            {
                ReleaseExecution();
                r.Carried=carried;
                r.Chest=ChestFor(r,note,owner,carried,goods);
                if (r.Chest==null)
                {
                    if (note.Aside && !note.Catches && note.Count("creative")!=1 && ++r.Nowhere>1) return;
                    r.Ending=false;
                    r.Why=$"I cannot reach a chest with room for {goods.Itemstack.GetName()}";
                    r.Patience.Stuck();
                    return;
                }
                BeginExecution(note.Duty,note.Ticket,owner.PlayerUID);
                action.Site=r.Chest;
            }
            var a=action;
            a.Time+=dt;
            void Skip(string reason)
            {
                Halt();
                r.Skipped.Add(r.Chest);
                r.Chest=null;
            }
            if (!Adjacent(r.Chest) || !Footing(Pos.AsBlockPos))
            {
                if (a.Time>120 || a.Replans>=BlockFacing.HORIZONTALS.Length) { Skip("No route"); return; }
                if (!PassageStep(a,owner,dt,note.Ticket,Skip,((ICoreServerAPI)Api).World.LoadedEntities.Values.OfType<Resident>()) &&
                    r.Chest!=null) Approach(r.Chest,dt);
                Write("activity",Sentence(r.Why)+"Putting the goods back");
                return;
            }
            Halt();
            Pos.Yaw=(float)Math.Atan2(r.Chest.X+.5-Pos.X,r.Chest.Z+.5-Pos.Z);
            if ((r.Rest+=dt)<.5f) return;
            r.Rest=0;
            var shelf=Shelf(note,r.Chest,owner,carried,goods);
            int count=goods.StackSize;
            if (goods.TryPutInto(World,shelf,count)<=0 && goods.StackSize==count) { Skip("Not accepted"); return; }
            goods.MarkDirty();
            shelf.MarkDirty();
            Carrier().storeInv();
            World.BlockAccessor.GetBlockEntity(r.Chest).MarkDirty(true);
        }

        // Back to its own slot if that is free. Anything else goes on a stack of the same, or to the last free slot.
        ItemSlot Shelf(OrderNote note,BlockPos chest,IPlayer owner,int carried,ItemSlot goods)
        {
            if (Storehouse(World,chest,owner) is not { } box) return null;
            bool Fits(ItemSlot s) => s.CanTakeFrom(goods) && (s.Empty || s.GetRemainingSlotSpace(goods.Itemstack)>0);
            if (note?.Home(carried,SmithCode(goods)) is { } home && Block(note.Places[home.Site]).Equals(chest) &&
                home.Slot>=0 && home.Slot<box.Count && Fits(box[home.Slot])) return box[home.Slot];
            return box.FirstOrDefault(s=>!s.Empty && Fits(s)) ?? box.LastOrDefault(Fits);
        }

        BlockPos ChestFor(Recovery r,OrderNote note,IPlayer owner,int carried,ItemSlot goods)
        {
            var api=(ICoreServerAPI)Api;
            var taken=api.World.LoadedEntities.Values.OfType<Resident>().Where(o=>!ReferenceEquals(o,this) && o.Alive)
                .SelectMany(o=>o.HeldPlaces()).Concat((OurVillage?.Others(Read("identity")) ?? new()).Keys.Select(Block)).ToHashSet();
            var own=note?.Home(carried,SmithCode(goods))?.Site is { } s ? new[] {Block(note.Places[s]),Block(note.Places["store"])} :
                note?.Places.ContainsKey("store")==true ? new[] {Block(note.Places["store"])} : Array.Empty<BlockPos>();
            var others=SettlementScan.Stations(api,Estate.New(Spot(Pos.AsBlockPos))).Where(s=>s.Entity is BlockEntityGenericTypedContainer)
                .Select(s=>s.At.Copy()).Where(p=>!taken.Contains(p) && (OurVillage is not { Alone: true } camp || camp.Grounds(p))).OrderByDescending(p=>OurVillage?.Fitting(Spot(p),goods,owner) ?? 0).ThenBy(p=>Pos.SquareDistanceTo(p.X+.5,p.Y,p.Z+.5));
            return own.Concat(others).FirstOrDefault(p=>!r.Skipped.Contains(p) && OurVillage?.KeptOut(Spot(p))!=true && OurVillage?.InBedroom(Spot(p))!=true &&
                Shelf(note,p,owner,carried,goods)!=null);
        }
    }
}
