using System;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    public partial class Resident
    {
        sealed class Execution : PassageRoute
        {
            internal Society.Actions Engine;
            internal string Identity, Owner, WorldId, Material;
            internal IInventory StationSlots;
            internal ItemStack Grain;
            internal Task<Step> Choice;
            internal Step Intent;
            internal Task<string> Receipt;
            internal bool Terminal, Cancelled;
            internal bool Returning; // On the way back to the station of this step.
            internal int Replans;
            internal int RouteStops;
            internal bool SteppedBack;
            internal int Ticks;
            internal float? Kindling; // Since when they light a fire again.
            internal bool Rained; // They waited for dry weather in this step.
            internal int Shoves; // How often somebody pushed them away from this step.
        }

        Execution action;
        internal bool Settling => action != null || nightCall != null || Read("unsettled") != "" || (Alive && OpenOrder != null);

        internal bool InVillageWorld() => Api is ICoreServerAPI api && Settings.Here(api.WorldManager.SaveGame);

        // The game owns all entity and inventory reads. No CLI work or blocking waits here.
        void SimulateWork(float dt)
        {
            if (Read("unsettled") != "") { StopForReview("Unconfirmed action"); return; }
            var site = Station;
            var ownerId = Attributes.GetString(Key + "owner");
            var owner = Founder.Beside(this,ownerId);
            if (owner == null || Pos.Dimension != site.dimension ||
                Pos.SquareDistanceTo(site.X + .5, site.Y, site.Z + .5) > 400 ||
                World.BlockAccessor.GetChunkAtBlockPos(site) == null ||
                !ReferenceEquals(World.GetEntityById(EntityId), this))
            {
                Decline("Station or owner unavailable");
                return;
            }
            bool workshop = Read("job") == "workshop";
            bool garden = Read("job") == "garden";
            bool weaving = Read("job") == "weave";
            bool sawing = Read("job") == "carpentry";
            var slots = garden && seedlingCheck != null ? null
                : garden || weaving || sawing ? Storehouse(World, site, owner)
                : workshop ? Basket(World, site, owner) : Quern(World, site, owner);
            if (garden)
            {
                if (seedlingCheck == null && (slots == null || nursery == null)) { Decline("Select the nursery again"); return; }
            }
            else
            {
                if (sawing && (slots == null || lumber == null)) { Decline("Inspect timber stock before reassigning"); return; }
                if (weaving && (slots == null || textiles == null)) { Decline("Inspect the flax chest before reassigning"); return; }
                if (workshop && slots == null) { Decline("Workshop unavailable"); return; }
                if (slots == null) { Decline("Quern unavailable"); return; }
            }
            bool near = Adjacent(site);
            if (!sawing && !weaving && !garden && !workshop && near && action == null && (slots[0].Empty || !slots[1].Empty))
            {
                Write("activity", !slots[1].Empty ? "Collect the output first" : "Waiting for grain");
                return;
            }
            if (action == null)
            {
                if (!Society.Installed || !Guid.TryParseExact(Read("identity"), "N", out _))
                {
                    StopForReview("Society Sim or identity unavailable");
                    return;
                }
                action = new Execution {
                    Identity = Read("identity"), WorldId = World.SavegameIdentifier, Owner = ownerId,
                    Site = site.Copy(), StationSlots = slots,
                    Engine = new Society.Actions(World.SavegameIdentifier, Read("identity"), "order-" + (Stat("orders") + 1),
                        new Need("access", 0), new Need("energy", Stat("energy"), 3), new Need("order", 0),
                        new Need("satiety", Stat("satiety"), 2), new Need("materials", 0))
                };
                Api.Event.OnEntityDespawn += EndExecution;
            }
            var a = action;
            if (a.Identity != Read("identity") || a.WorldId != World.SavegameIdentifier || a.Owner != ownerId ||
                !a.Site.Equals(site) || !ReferenceEquals(slots, a.StationSlots))
            {
                Decline("Assignment changed");
                return;
            }
            if (sawing)
            {
                SawTick(a,owner,near,dt);
                return;
            }
            if (weaving)
            {
                TextileTick(a,owner,near,dt);
                return;
            }
            if (garden)
            {
                GardenTick(a,owner,dt);
                return;
            }
            if (workshop)
            {
                WorkshopTick(a, owner, near, dt);
                return;
            }
            var input = slots[0].Itemstack;
            string material = input?.Collectible?.Code?.ToString();
            var product = input?.Collectible.GetGrindingProperties(World, input)?.GroundStack?.ResolvedItemstack;
            string invalid = input == null ? "Waiting for grain" : !slots[1].Empty ? "Collect the output first" :
                input.StackSize < 1 || input.Collectible.Code.Domain != "game" ||
                input.Collectible.Code.FirstCodePart() != "grain" || product == null ? "Need a grain with a milling recipe" : null;
            // A worker can be sent ahead of a delivery. Once supplied, changing the batch
            // invalidates the trip, even if the replacement has the same item code.
            if (a.Grain != null && (!ReferenceEquals(input, a.Grain) || invalid != null))
            {
                Decline("Mill supplies changed. Reassign the order.");
                return;
            }
            if (invalid == null) a.Grain = input;
            if (a.Choice == null && a.Intent == null)
            {
                if (near && invalid != null)
                {
                    Write("activity", invalid);
                    ReleaseExecution();
                    return;
                }
                if (near && Read("input") != material)
                {
                    Write("input", material);
                    Stat("progress", 0);
                }
                int duration = 32 - Stat("milling");
                int progress = Stat("progress");
                if (duration < 1 || progress < 0 || progress >= duration) { StopForReview("Invalid work progress"); return; }
                a.Material = material;
                var station = $"{site.dimension}-{site.X}-{site.Y}-{site.Z}";
                var work = near
                    ? new Offer("mill", station + "/" + material, duration - progress, 0,
                        new Effect("order", 100), new Effect("energy", -(8 - progress * 8 / duration)))
                    : new Offer("walk", station, 1, (int)Pos.SquareDistanceTo(site.X, site.Y, site.Z), new Effect("access", 100));
                var rest = new Offer("rest", "here", 40, 0, new Effect("energy", 40));
                Write("activity", "Choosing next action");
                a.Choice = Task.Run(() => a.Engine.Choose(work, rest));
                return;
            }
            if (a.Choice != null && !AcceptChoice(a)) return;
            a.Time += dt * Pace(a);
            var verb = a.Intent.Offer.Verb;
            if (verb == "walk")
            {
                if (PassageStep(a, owner, dt)) return;
                if (near)
                {
                    Halt();
                    if (a.Time >= .25f) Acknowledge(true, false);
                }
                else
                {
                    Approach(site, dt);
                    if (!Assigned) Acknowledge(false, true);
                }
                return;
            }
            if (a.Time < .25f) return;
            a.Time = 0;
            a.Ticks++;
            if (verb == "rest")
            {
                Write("activity", "Resting");
                Stat("energy", Math.Min(100, Stat("energy") + 1));
                if (a.Ticks == a.Intent.Offer.Duration)
                {
                    Stat("rests", Stat("rests") + 1);
                    Acknowledge(true, false);
                }
                return;
            }
            if (verb != "mill" || !near || invalid != null || material != a.Material)
            {
                Decline(invalid ?? "Inputs or position changed");
                return;
            }
            MillTick(site, slots, material, product);
        }

        bool AcceptChoice(Execution a)
        {
            if (!a.Choice.IsCompleted) return false;
            if (!a.Choice.IsCompletedSuccessfully)
            {
                StopForReview(a.Choice.Exception?.GetBaseException().Message ?? "Decision cancelled");
                return false;
            }
            a.Intent = a.Choice.Result;
            a.Choice = null;
            if (a.Intent == null) { StopForReview("No feasible action"); return false; }
            a.Time = 0;
            a.Ticks = 0;
            a.Kindling = null;
            a.Shoves = 0;
            a.Rained = false;
            a.StepWaits = 0;
            if (Duties.Specialist(Read("job"))) a.Replans = 0;
            Write("decision", a.Intent.Offer.Verb);
            World.Logger.Notification("Village Society Sim intent {0} {1} score {2}", a.Intent.Token, a.Intent.Offer.Verb, a.Intent.Score);
            return true;
        }

        void Acknowledge(bool success, bool terminal)
        {
            var a = action;
            if (a == null || a.Receipt != null) return;  // Already set aside in this very step, or already told.
            a.Terminal = terminal;
            int elapsedTicks = a.Intent.Offer.Verb == "walk" ? (int)(a.Time * 4) : a.Ticks;
            a.Receipt = Task.Run(() => a.Engine.Settle(a.Intent, success, elapsedTicks));
        }

        bool PollResult()
        {
            var a = action;
            if (a.Cancelled && a.Receipt == null)
            {
                SuspendAction();
                return false;
            }
            if (a.Receipt == null) return true;
            if (!a.Receipt.IsCompleted) return false;
            if (!a.Receipt.IsCompletedSuccessfully)
            {
                StopForReview(a.Receipt.Exception?.GetBaseException().Message ?? "Receipt unavailable");
                return false;
            }
            string outcome = a.Receipt.Result;
            if (outcome == "completed")
            {
                a.RouteStops = 0;
                if (a.Engine.ConfirmedEnergy is int energy)
                {
                    Stat("energy", energy);
                    if (a.Intent.Offer.Verb == "rest") Stat("rests", Stat("rests") + 1);
                }
            }
            if (a.Engine.MeasuredTrips > 0 && a.Intent.Offer.Verb == "walk")
                World.Logger.Notification("Village Society Sim route history {0} legs for {1}",a.Engine.MeasuredTrips,a.Identity);
            World.Logger.Notification("Village Society Sim receipt {0} {1} {2}", a.Intent.Token, a.Intent.Offer.Verb, outcome);
            if (Read("unsettled") == a.Intent.Token) Write("unsettled", "");
            Write("result", a.Intent.Offer.Verb + " " + outcome);
            Write("decision", "");
            bool deposit = a.Intent.Offer.Verb=="deposit";
            bool full = deposit && a.Engine.DestinationFull;
            a.Intent = null;
            a.Receipt = null;
            if (a.Terminal) ReleaseExecution();
            if (deposit && outcome=="completed" && OpenOrder!=null) ForgetOrder();
            if (deposit) ReportDeposit(outcome,full);
            return false;
        }

        void ReportDeposit(string outcome, bool full)
        {
            try
            {
                if (outcome=="completed" && shipment==null && Read("job")=="done")
                    OurVillage?.Report(this,Read("delivery"));
                else if (outcome=="declined" && full && shipment is { Stage:"deposit" } d &&
                    ValidateShipment(Founder.Beside(this,d.Owner))==null && !d.Destination.Any(s=>s.CanTakeFrom(d.Hand)))
                    OurVillage?.Report(this,d.Order,d.Store);
            }
            catch (Exception ex) { World.Logger.Warning("Village delivery report unavailable: {0}",ex.GetType().Name); }
        }

        void Decline(string reason)
        {
            stopReason ??= reason;
            Halt();
            Write("activity", reason);
            if (Assigned) Write("job", "blocked");
            SuspendAction();
        }

        // Manual pause is reversible. Keep a partially worked intent in place, never claim
        // that no work occurred. Recheck the live shipment before any progress on resume.
        bool HoldGrind()
        {
            var a = action;
            if (!Alive || !Assigned || !WatchedAttributes.GetBool(Key+"paused") ||
                shipment is not { Stage:"grind" } d || a==null || a.Cancelled) return false;
            if (a.Receipt!=null || (a.Choice!=null && !AcceptChoice(a))) return true;
            if (a.Intent?.Offer.Verb!="grind" || a.Ticks!=0 || Stat("progress")!=0) return true;

            var step = a.Intent;
            var owner = Founder.Beside(this,d.Owner);
            if (Read("unsettled")!="" || !Adjacent(d.Mill) || !d.Mill.Equals(a.Site) ||
                OurVillage?.Permit(this,d.Owner,"mill")!=d.Ticket ||
                ValidateShipment(owner)!=null)
            {
                Write("unsettled",step.Token);
                StopForReview("Cannot verify interrupted batch");
                return true;
            }
            var seen = new GrindObservation(d.Save,d.Person,d.Order,d.Ticket,
                $"{d.Mill.dimension}/{d.Mill.X}/{d.Mill.Y}/{d.Mill.Z}",Stat("progress"),a.Ticks,
                Stat("energy"),d.Batch.Collectible.Code.ToString(),d.Batch.StackSize,
                d.Quern[1].Empty,d.Hand.Empty,Read("unsettled")=="");
            Write("unsettled",step.Token);
            a.Receipt = Task.Run(() => a.Engine.CancelGrind(step,seen));
            return true;
        }

        bool MeasuredStopPosition(Execution a, Passage gate, out Site position)
        {
            position = null;
            if (a == null || a.Engine.Survey == null || a.Intent?.Offer.Verb != "walk" ||
                a.Receipt != null || a.Choice != null || !Alive || MountedOn != null ||
                a.Identity != Read("identity") || a.WorldId != World.SavegameIdentifier ||
                Read("unsettled") != "" || Adjacent(a.Site))
                return false;
            var p = Pos.AsBlockPos;
            bool clear = Math.Abs(Pos.Y - Level(p)) < .05;
            bool doorway = gate is { Crossing: true } && InDoorway(gate) &&
                Math.Abs(Pos.Y - GroundOf(World.BlockAccessor, p.dimension).Sill(At(gate.At))) < .05 &&
                gate.Door.Same &&
                gate.Door.Opened;
            if (!clear && !doorway)
            {
                var openAt = Leaf.At(World, p) is { Opened: true } ? p
                    : Leaf.At(World, p.UpCopy()) is { Opened: true } ? p.UpCopy() : null;
                if (openAt == null || Math.Abs(Pos.Y - GroundOf(World.BlockAccessor, p.dimension).Sill(At(openAt))) >= .05)
                    return false;
                p = openAt;
            }
            else if (doorway) p = gate.At;
            position = new Site(p.X, p.Y, p.Z, p.dimension);
            return true;
        }

        // #723. From the rim of a firepit a route through a door is visible, but we
        // cannot survey the door until both feet are back on solid ground.
        internal static bool AtRim(double x,double y,double z) =>
            Math.Abs(y)<.05 && Math.Abs(x)+Math.Abs(z)<=.8 && Math.Max(Math.Abs(x),Math.Abs(z))<=.65;

        bool StepOffRim(Execution a)
        {
            if (a.SteppedBack || !Alive || !OnGround || MountedOn!=null || a.Engine.Survey==null ||
                a.Intent?.Offer.Verb!="walk" || a.Receipt!=null || a.Choice!=null || Read("unsettled")!="" ||
                a.Identity!=Read("identity") || a.WorldId!=World.SavegameIdentifier) return false;
            var at=Pos.AsBlockPos;
            if (!float.IsNaN(Level(at)) || World.BlockAccessor.GetBlock(at).FirstCodePart()!="firepit") return false;
            foreach (var dir in BlockFacing.HORIZONTALS)
            {
                var next=at.AddCopy(dir);
                if (!AtRim(Pos.X-next.X-.5,Pos.Y-next.Y,Pos.Z-next.Z-.5) || !Footing(next) || Barred(dir)) continue;
                a.SteppedBack=true;
                var walk=path=new Walker(this);
                if (Follow(walk,new() {new(next.X+.5,next.InternalY,next.Z+.5)},Halt))
                {
                    Write("activity","Stepping away from the firepit");
                    return true;
                }
                Halt();
                break;
            }
            return false;
        }

        void ObstructWalk(string reason)
        {
            var a = action;
            if (a == null || a.Cancelled) return;
            Halt();
            var gate = a.Gate;
            if (gate?.OpenedHere == true)
                World.Logger.Warning("Village passage interrupted at {0}, inspect before continuing", gate.At);
            a.Gate = null;
            a.Surveyed = false;
            a.Crossings = 0;
            a.Face = null;
            a.Replans = 0;
            if (gate==null && StepOffRim(a)) return;
            if (a.RouteStops < 3 && MeasuredStopPosition(a, gate, out var position))
            {
                a.StepWaits = 0;
                a.RouteStops++;
                Write("activity", reason + " Checking another route");
                World.Logger.Notification("Village passage obstructed at {0}, stopping walk at {1} to replan ({2})",
                    gate?.At ?? Pos.AsBlockPos, position, reason);
                var step = a.Intent;
                a.Terminal = false;
                Write("unsettled", step.Token);
                a.Receipt = Task.Run(() => a.Engine.StopWalk(step, position));
                return;
            }
            if (a.RouteStops < 3 && StepSettle.DeferObstruct(Standing, false, gate is { Crossing: true }, a.StepWaits))
            {
                a.StepWaits++;
                a.Pause = StepSettle.PauseSeconds;
                ServerPos.Motion.X = 0;
                ServerPos.Motion.Z = 0;
                Write("activity", reason + " Checking another route");
                return;
            }
            Decline(reason);
        }

        void SuspendAction()
        {
            var a = action;
            if (a == null) return;
            a.Cancelled = true;
            if (builderBatch != null) builderBatch.Move = null; // Somebody else can put in that part (#349).
            var gate=a.Gate;
            if (a.Gate?.OpenedHere == true)
            {
                Write("activity", Read("activity") + " Check the interrupted door.");
                World.Logger.Warning("Village passage interrupted at {0}, inspect before continuing", a.Gate.At);
                a.Gate = null;
            }
            if (a.Receipt != null) { a.Terminal = true; return; }
            if (a.Choice != null && !AcceptChoice(a)) return;
            if (gate != null && MeasuredStopPosition(a, gate, out var position))
            {
                Halt();
                var p=Pos.AsBlockPos;
                if ((p.Equals(gate.Entry) || (gate.Crossing && p.Equals(gate.Exit)) || InDoorway(gate)))
                {
                    var step=a.Intent;
                    a.Terminal=true;
                    Write("unsettled",step.Token);
                    a.Receipt=Task.Run(()=>a.Engine.StopWalk(step,position));
                    return;
                }
            }
            if (a.Engine.Survey!=null && a.Intent!=null &&
                (Read("unsettled")!="" || a.Intent.Offer.Verb is "walk" or "rest"))
            {
                Write("unsettled",a.Intent.Token);
                stopReason ??= "I was interrupted";
                StopForReview("Confirm interrupted specialist custody or position");
                return;
            }
            if (a.Intent?.Offer.Verb=="grind" && a.Ticks<a.Intent.Offer.Duration)
            {
                // A suspension outside the manual-pause path has no unconsumed witness.
                Write("unsettled",a.Intent.Token);
                StopForReview("Unverified interrupted grind");
            }
            else if (a.Intent != null) Acknowledge(false, true);
            else ReleaseExecution();
        }

        void StopForReview(string reason)
        {
            stopReason ??= reason;
            string doing=Read("activity");
            Halt();
            if (Assigned) Write("job", "blocked");
            Write("activity", "Action suspended. Review required.");
            if (!Alive) World.Logger.Notification("{0} is dead, so this ends: {1}", GetName(), reason);
            // A full chest is nothing that the owner of a server has to repair, and neither is a building that somebody stopped.
            else if (Usual(reason) || Afraid || spoiled!=null) World.Logger.Notification("{0} waits: {1}", GetName(), reason);
            else World.Logger.Warning("Village Society Sim suspended: {0}{1}", reason, $" ({GetName()}, {doing}{(stopReason==reason ? "" : ": "+stopReason)})");
            ReleaseExecution();
        }

        // #372. This happens in every village now and then.
        static bool Usual(string reason) => reason != null && (reason.StartsWith("The chest at ", StringComparison.Ordinal) && (reason.Contains(" is full") || reason.EndsWith(NotThere, StringComparison.Ordinal)) || reason.StartsWith(TookIt, StringComparison.Ordinal) || reason==Unwanted || reason==OtherTree || reason.EndsWith(WorkSurvey.Away, StringComparison.Ordinal) ||
            reason.Contains(Blocking, StringComparison.Ordinal) || (reason.StartsWith("There is no", StringComparison.Ordinal) || reason.StartsWith("There are no", StringComparison.Ordinal)) && reason.Contains(" left in ") || Parcel.IsShortage(reason) || reason.Contains(StillNeeds, StringComparison.Ordinal)); // #514, #534, #535, #695
        const string StillNeeds=" still needs ";
        const string Blocking=" stands where the next ";
        const string TookIt="Somebody else took the ";

        void EndExecution(Entity entity, EntityDespawnData reason)
        {
            if (ReferenceEquals(entity, this)) ReleaseExecution();
        }

        void ReleaseExecution()
        {
            var a = action;
            if (a == null) return;
            if (a.Intent?.Offer.Verb=="rest" && Read("dayAction")=="rest")
            {
                ReleaseBed();
                Write("dayAction","");
            }
            Api.Event.OnEntityDespawn -= EndExecution;
            action = null;
            Task pending = lastCall = (Task)a.Receipt ?? a.Choice ?? Task.CompletedTask;
            _ = pending.ContinueWith(t => { _ = t.Exception; a.Engine.Dispose(); }, TaskScheduler.Default);
        }
    }
}
