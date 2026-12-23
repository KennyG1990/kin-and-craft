using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // Isolated two-miller trial. Only this server callback touches the world.
    internal sealed partial class Membership
    {
        const string DayKey = "villagersample:day1";
        sealed record SavedDay(DayPlan Plan, DayMark Mark);
        DayPlan schedule;
        Society.Day day;
        Task<Society.Day> opening;
        Task advancing;
        bool dayActive, suspended;
        bool awaitingWorld;
        long committed = -1;
        string dayStatus = "No day started.";
        readonly Dictionary<string,Resident> present = new();

        static BlockPos At(Site p) => new BlockPos(p.X,p.Y,p.Z,p.Dimension);

        string DayCommand(IPlayer owner, Register roster, string[] words)
        {
            Require(api.World.AllOnlinePlayers.Length==1 && ReferenceEquals(api.WorldManager.SaveGame,save),
                "Use the isolated single-player trial.");
            if (words.SequenceEqual(new[]{"daystatus"})) return dayStatus;
            Require(!dayActive && save.GetData(DayKey)==null, "A shared day is active.");
            if (words.SequenceEqual(new[]{"daystock"}))
            {
                var p=owner.CurrentBlockSelection?.Position;
                Require(InBounds(owner,roster,p) && api.World.LoadedEntities.Values.OfType<Resident>()
                    .Any(r=>r.Adjacent(p) && !r.Assigned && !r.HasDelivery && !r.Settling &&
                        Permit(r,owner.PlayerUID,"mill")!=null), "Select a nearby contracted miller's quern.");
                var slots=Resident.Quern(api.World,p,owner);
                var grain=owner.InventoryManager.GetHotbarInventory().FirstOrDefault(s =>
                    s.Itemstack?.Collectible.Code.ToString()=="game:grain-spelt" && s.Itemstack.StackSize>=2);
                Require(slots!=null && slots[0].Empty && slots[1].Empty && grain!=null &&
                    !api.World.LoadedEntities.Values.OfType<Resident>().Any(r=>(r.Assigned || r.HasDelivery) && r.Station.Equals(p)),
                    "Need two spelt grain and an idle empty quern.");
                int moved=grain.TryPutInto(api.World,slots[0],2);
                api.World.BlockAccessor.GetBlockEntity(p).MarkDirty(true);
                Require(moved==2,"Incomplete transfer. Inspect the quern.");
                return "Loaded two spelt grain.";
            }
            Require(words.Length==3 && words[0]=="daystart" && pending==null && Society.Installed,
                "Use daystart with two miller IDs after both agreements.");
            Require(roster.History.Count(g=>g.Current(Hour))==2 &&
                !api.World.LoadedEntities.Values.OfType<Resident>().Any(r=>r.Assigned || r.HasDelivery || r.Settling),
                "Use two idle contracted millers.");
            DayResident Station(string id, int offset)
            {
                Require(long.TryParse(id,out long number),"Specify the resident ID.");
                var r=api.World.GetEntityById(number) as Resident;
                r?.GetUp();
                Require(Near(owner,r) && r.MountedOn==null && Permit(r,owner.PlayerUID,"mill")!=null,
                    "Need a nearby contracted miller.");
                var grant=roster.Active(r.Read("identity"),Hour);
                Require(UsableBed(owner,grant.Terms.Bed),"Missing, occupied or blocked bed.");
                var options=BlockFacing.HORIZONTALS.Select(f=>r.Pos.AsBlockPos.AddCopy(f))
                    .Where(p=>InBounds(owner,roster,p) && Resident.Quern(api.World,p,owner)!=null).ToArray();
                Require(options.Length==1,"Stand within five blocks of both millers' separate querns.");
                var at=Place(options[0]);
                var slots=Resident.Quern(api.World,options[0],owner);
                Require(slots[0].Itemstack?.Collectible.Code.ToString()=="game:grain-spelt" &&
                    slots[0].Itemstack.StackSize==2 && slots[1].Empty,"Stock both querns first.");
                var windows=new[] {
                    new DayWindow("mill",4+offset,20+offset),new DayWindow("rest",24+offset,56+offset),
                    new DayWindow("mill",60+offset,84+offset) };
                // The reviewed eight-hour agreement covers only the first shift.
                if (grant.Terms.Ends-grant.Terms.Starts<=8.01) windows=windows.Take(1).ToArray();
                return new DayResident(grant,r.WatchedAttributes.GetInt("village:energy"),at,at,24,windows);
            }
            Require(words[1]!=words[2],"Specify two different millers.");
            var plan=new DayPlan(save.SavegameIdentifier,Hour,new[] {Station(words[1],0),Station(words[2],8)});
            plan.Check(roster,Hour,opening:true);
            StartDay(plan,null);
            return "Opening shared day.";
        }

        void RestoreDay()
        {
            var bytes=save.GetData(DayKey);
            if (bytes==null) return;
            dayActive=true;
            try
            {
                var pair=JsonSerializer.Deserialize<SavedDay>(bytes);
                Require(pair.Mark!=null && pair.Plan.World==save.SavegameIdentifier,"Wrong day save.");
                StartDay(pair.Plan,pair.Mark);
            }
            catch (Exception ex) { SuspendDay(ex); }
        }

        void StartDay(DayPlan plan, DayMark mark)
        {
            var roster=Read();
            double hour=Hour;
            schedule=plan;
            dayActive=true;
            foreach (var r in api.World.LoadedEntities.Values.OfType<Resident>())
                if (r.Alive) r.StopAmbient();
            awaitingWorld=mark!=null;
            dayStatus="Opening shared day.";
            opening=Task.Run(()=>Society.Day.Open(plan,roster,hour,mark));
            api.Event.RegisterGameTickListener(DayTick,100);
            api.Event.ServerRunPhase(EnumServerRunPhase.Shutdown,Retire);
        }

        // #83. A live rebuild disposes the server system without shutting down the
        // world. Look up only this build's existing owner. For() could start a day.
        internal static void RetireDay(ICoreServerAPI server)
        {
            if (server.WorldManager?.SaveGame is { } game && open.TryGetValue(game,out var owner) &&
                ReferenceEquals(owner.api.World,server.World)) owner.Retire();
        }

        bool retired;
        void Retire()
        {
            if (retired) return;
            retired=true;
            suspended=true;
            // Release a settled writer before the replacement starts. Never take
            // an in-flight operation's lease away or manufacture an outcome.
            if (opening is { IsCompleted:false })
                _=opening.ContinueWith(t=>{ if (t.IsCompletedSuccessfully) t.Result.Dispose(); });
            else if (opening is { IsCompletedSuccessfully:true })
                opening.Result.Dispose();
            else if (advancing is { IsCompleted:false })
                _=advancing.ContinueWith(_=>day.Dispose());
            else day?.Dispose();
        }

        void SuspendDay(Exception ex)
        {
            suspended=true;
            dayStatus="Day suspended. Review the paired save.";
            foreach (var r in present.Values) r.StopDay();
            api.Logger.Warning("Village day suspended: {0} {1}",ex.GetBaseException().GetType().Name,
                ex.GetBaseException() is InvalidOperationException ? ex.GetBaseException().Message : "");
        }

        void DayTick(float dt)
        {
            if (suspended) return;
            try
            {
                if (opening!=null)
                {
                    if (!opening.IsCompleted) return;
                    day=opening.GetAwaiter().GetResult();
                    opening=null;
                }
                if (advancing!=null)
                {
                    if (!advancing.IsCompleted) return;
                    advancing.GetAwaiter().GetResult();
                    advancing=null;
                }
                if (api.Server.CurrentRunPhase!=EnumServerRunPhase.RunGame) return;
                Require(ReferenceEquals(api.WorldManager.SaveGame,save) && ReferenceEquals(For(api),this),
                    "World changed.");
                var roster=Read();
                double hour=Hour;
                schedule.Check(roster,hour);
                if (committed!=day.Mark.Batch)
                {
                    save.StoreData(DayKey,JsonSerializer.SerializeToUtf8Bytes(new SavedDay(schedule,day.Mark)));
                    committed=day.Mark.Batch;
                }
                // During reconnect the owner object and bed passengers can exist before
                // the world is playable. Missing observations cannot settle a host step.
                if (api.World.PlayerByUid(roster.Owner) is not IServerPlayer owner ||
                    owner.ConnectionState!=EnumClientState.Playing || owner.Entity?.Alive!=true ||
                    api.World.AllOnlinePlayers.Length!=1) return;
                var map=api.World.BlockAccessor;
                var steps=day.Steps;
                foreach (var actor in schedule.Residents)
                {
                    var id=actor.Terms.Person;
                    var r=api.World.LoadedEntities.Values.OfType<Resident>().SingleOrDefault(p=>p.Read("identity")==id);
                    if (r!=null && !r.Alive && day.Permitted(actor,roster,hour) &&
                        present.TryGetValue(id,out var known) && ReferenceEquals(r,known))
                    {
                        Died(r);
                        roster=Read();
                    }
                    if (!day.Permitted(actor,roster,hour)) continue;
                    if (map.GetChunkAtBlockPos(At(actor.Terms.Bed)) is not {Disposed:false} ||
                        map.GetChunkAtBlockPos(At(actor.Station)) is not {Disposed:false}) return;
                    if (r==null && !present.ContainsKey(id)) return;
                    Require(Current(r) && !r.Settling && !r.Assigned && !r.HasDelivery &&
                        (!present.TryGetValue(id,out var prior) || ReferenceEquals(prior,r)), "Resident changed.");
                    present[id]=r;
                }
                var results=new List<DayResult>();
                // Finish checking the active residents first. A pending chunk
                // must not discard a stop before we can submit this batch.
                foreach (var actor in schedule.Residents.Where(a=>!day.Permitted(a,roster,hour)))
                {
                    var id=actor.Terms.Person;
                    var r=api.World.LoadedEntities.Values.OfType<Resident>().SingleOrDefault(p=>p.Read("identity")==id);
                    var step=steps.SingleOrDefault(s=>s.Person==id);
                    bool available=Current(r) && !r.Assigned && !r.HasDelivery &&
                        (!present.TryGetValue(id,out var previous) || ReferenceEquals(previous,r));
                    if (step is { Verb:"walk" })
                    {
                        Require(available && actor.Station!=null,"Missing traveller during withdrawal.");
                        var origin=step.Destination==actor.Station ? actor.Terms.Bed : actor.Station;
                        var stop=r.WithdrawalStop(step,At(origin),At(step.Destination),owner);
                        if (stop!=null) results.Add(new DayResult(step,false,Place(stop)));
                    }
                    if (available) r.LeaveShift(day.Energy(id),step,At(actor.Terms.Bed));
                }
                if (awaitingWorld)
                {
                    // Reconcile both sides of the native mount before allowing any effect.
                    foreach (var sleep in steps.Where(s=>s.Verb=="rest"))
                    {
                        if (!day.Permitted(schedule.Residents.Single(a=>a.Terms.Person==sleep.Person),roster,hour)) continue;
                        var r=present[sleep.Person];
                        var head=map.GetBlockEntity(At(sleep.Destination)) as BlockEntityBed;
                        if (r.Attributes.GetString("village:sleep")!=sleep.Token && r.MountedOn==null) continue;
                        Require(head!=null && head.MountedBy==r && r.MountedOn==head &&
                            r.Attributes.GetString("village:sleep")==sleep.Token,
                            "Saved sleep and native passenger do not agree.");
                    }
                    awaitingWorld=false;
                }
                foreach (var actor in schedule.Residents)
                {
                    if (!day.Permitted(actor,roster,hour)) continue;
                    string id=actor.Terms.Person;
                    var resident=present[id];
                    var step=steps.SingleOrDefault(s=>s.Person==id);
                    resident.SyncDay(day.Energy(id),step);
                    if (step==null) continue;
                    bool bed=actor.Terms.Bed==step.Destination;
                    bool access=bed ? UsableBed(owner,actor.Terms.Bed,resident.MountedOn==null ? null : resident)
                        : Resident.Quern(api.World,At(step.Destination),owner)!=null;
                    if (!access && resident.Read("activity")!="Destination unavailable")
                        api.Logger.Warning("Day access denied at tick {0}, bed {1}, mounted {2}, permission {3}",
                            day.Mark.Tick,bed,resident.MountedOn!=null,
                            api.World.Claims.TestAccess(owner,At(step.Destination),EnumBlockAccessFlags.Use));
                    var result=resident.PerformDay(day,roster,hour,owner,step,At(step.Destination),access,dt,present.Values);
                    if (result.HasValue && step.Waiting) results.Add(new DayResult(step,result.Value));
                }
                int active=schedule.Residents.Count(r=>day.Permitted(r,roster,hour));
                dayStatus=$"Day tick {day.Mark.Tick} batch {committed}. Active agreements {active}.";
                if (results.Count==0 && day.Mark.Tick>=schedule.Clock(hour) && committed>0 &&
                    !day.Changed(roster,hour) && !steps.Any(s=>s.Waiting &&
                        !day.Permitted(schedule.Residents.Single(a=>a.Terms.Person==s.Person),roster,hour))) return;
                var observations=results.ToArray();
                advancing=Task.Run(()=>day.Advance(roster,hour,observations));
            }
            catch (Exception ex) { SuspendDay(ex); }
        }
    }
}
