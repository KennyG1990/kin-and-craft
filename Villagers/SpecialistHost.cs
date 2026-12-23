using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        internal Grant WorkGrant(Resident who,IPlayer owner)
        {
            var current=Read()?.Active(who.Read("identity"),Hour);
            if (current==null || current.Terms.Owner!=owner.PlayerUID || !who.HasPermit(current.Terms.Ticket) ||
                current.Terms.Duty!=who.Read("job")) throw new InvalidOperationException("Work authority changed.");
            return current;
        }

        internal bool BedAvailable(IPlayer owner,Site bed,Resident occupant=null) => UsableBed(owner,bed,occupant);
    }

    public partial class Resident
    {
        // Observable floor distances only. A threshold that this resident cannot operate is
        // not an exit. The native traverser and door checks validate each physical journey.
        // It ends once every target is found. Without targets it covers all it can.
        Dictionary<BlockPos,int> SurveyFloor(IPlayer owner,IEnumerable<BlockPos> targets=null,BlockPos from=null)
        {
            var start=from ?? Pos.AsBlockPos;
            var distance=new Dictionary<BlockPos,int>();
            var queue=new PriorityQueue<(BlockPos Cell,int Cost),int>();
            var missing=targets?.ToHashSet();
            distance[start]=0;
            queue.Enqueue((start,0),0);
            while (queue.Count>0 && distance.Count<1536 && missing?.Count!=0)
            {
                var (cell,cost)=queue.Dequeue();
                if (cost>distance[cell]) continue;
                foreach (var dir in BlockFacing.HORIZONTALS)
                {
                    var next=cell.AddCopy(dir);
                    missing?.Remove(next);
                    int steps=1;
                    if (!Footing(next))
                    {
                        var door=World.BlockAccessor.GetBlockEntity(next)?.GetBehavior<BEBehaviorDoor>();
                        if (door==null || door.facingWhenClosed.Axis!=dir.Axis) continue;
                        var exit=next.AddCopy(dir);
                        var crossing=new Passage {Entry=cell,At=next,Exit=exit,Door=door,Direction=dir,
                            Facing=door.facingWhenClosed,InitiallyOpen=door.Opened};
                        if (!AuthorizedDoor(crossing,owner)) continue;
                        steps=2;
                        next=exit;
                    }
                    int nextCost=cost+steps;
                    if (distance.TryGetValue(next,out int old) && old<=nextCost) continue;
                    distance[next]=nextCost;
                    queue.Enqueue((next,nextCost),nextCost);
                }
            }
            return distance;
        }

        void SurveyTrade(Execution a,IPlayer owner,string[] sites,System.Func<string,BlockPos> resolve)
        {
            var service=Membership.For((ICoreServerAPI)Api);
            var grant=service.WorkGrant(this,owner);
            var head=grant.Terms.Bed;
            var locations=sites.ToDictionary(s=>s,resolve);
            var bed=new BlockPos(head.X,head.Y,head.Z,head.Dimension);
            locations.Add("bed",bed);
            var floor=SurveyFloor(owner,locations.Values);
            var observations=locations.Select(pair=>
            {
                var p=pair.Value;
                var key=pair.Key;
                int steps=BlockFacing.HORIZONTALS.Select(d=>floor.GetValueOrDefault(p.AddCopy(d),-1))
                    .Where(n=>n>=0).DefaultIfEmpty(-1).Min();
                bool access=MayHandle(World,p,owner);
                bool accepting=false;
                if (key=="bed") access &= service.BedAvailable(owner,head);
                if (key=="store")
                {
                    var slots=Storehouse(World,p,owner);
                    access &= slots!=null;
                    accepting=access && slots.Any(s=>s.Empty);
                }
                return new WorkSite(key,new Site(p.X,p.Y,p.Z,p.dimension),steps,access,accepting);
            }).ToArray();
            double hour=World.Calendar.TotalHours;
            long night=WorkNight(grant,hour,out double wake);
            a.Engine.Survey=new WorkSurvey(grant,observations,hour,night,wake);
        }

        long WorkNight(Grant grant,double hour,out double wake)
        {
            double length=World.Calendar.HoursPerDay;
            long day=(long)Math.Floor(hour/length);
            double now=hour-day*length;
            long night=now>=length*21/24 ? day : now<length/4 ? day-1 : -1;
            wake=(night+1)*length+length/4;
            // An hour is enough to finish what is ready in the morning. With less than that they stay up.
            if (grant.Terms.Ends-grant.Terms.Starts<=8.01 || wake+1>grant.Terms.Ends) night=-1;
            return night;
        }

        // A lit kiln or bloomery runs independently. At a calendar boundary, or after some
        // minutes, close only the observation, with no product or energy credit. The simulation
        // can now pick the next step against the unchanged, still firing order.
        bool RecheckFiring(Execution a)
        {
            var view=a.Engine.Survey;
            bool evening=view.Night<0 && WorkNight(view.Grant,World.Calendar.TotalHours,out _)>=0;
            if (!evening && a.Time<240) return false;
            a.Ticks=Math.Max(1,(int)(a.Time*4));
            Acknowledge(false,false);
            return true;
        }

        // Only a Society Sim step naming this resident's assigned bed can mount it.
        static BlockPos AssignedBed(Execution a)
        {
            var h=a.Engine.Survey.Grant.Terms.Bed;
            return new BlockPos(h.X,h.Y,h.Z,h.Dimension);
        }

        bool BedStep(Execution a,IPlayer owner,float dt)
        {
            if (a.Intent.Target!="bed") return false;
            var service=Membership.For((ICoreServerAPI)Api);
            var grant=service.WorkGrant(this,owner);
            var survey=a.Engine.Survey;
            var head=grant.Terms.Bed;
            if (grant!=survey.Grant || !service.BedAvailable(owner,head,MountedOn==null?null:this))
                throw new InvalidOperationException("Bed or agreement changed.");
            if (a.Intent.Offer.Verb=="walk" || a.Returning)
            {
                if (MountedOn!=null || a.Time>70) throw new InvalidOperationException("Cannot reach assigned bed.");
                Write("activity","Walking to bed");
                if (PassageStep(a,owner,dt)) return true;
                if (!Adjacent(a.Site)) { Approach(a.Site,dt); return true; }
                Halt();
                if (a.Time>=.25f) Arrive(a);
                return true;
            }
            Halt();
            if (a.Intent.Offer.Verb!="rest" || survey.Night<0 ||
                World.BlockAccessor.GetBlockEntity(a.Site) is not BlockEntityBed bed)
                throw new InvalidOperationException("No bed for confirmed sleep.");
            if (MountedOn==null && !Attributes.HasAttribute(Key+"sleep") && Adjacent(a.Site) &&
                bed.MountedBy==null && World.Calendar.TotalHours<survey.WakeAt && TryMount(bed))
            {
                Attributes.SetString(Key+"sleep",a.Intent.Token);
                bed.MarkDirty(true);
                Write("dayAction","rest");
                Write("activity","Sleeping");
                Write("bedReceipt",a.Intent.Token);
                Write("bedEntered",World.Calendar.TotalHours.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
            }
            if (MountedOn!=bed || bed.MountedBy!=this || Attributes.GetString(Key+"sleep")!=a.Intent.Token)
                throw new InvalidOperationException("Unconfirmed bed occupancy.");
            if (World.Calendar.TotalHours<survey.WakeAt || a.Time<.5f) return true;
            if (!TryUnmount() || MountedOn!=null || bed.MountedBy!=null)
                throw new InvalidOperationException("Unconfirmed wake.");
            bed.MarkDirty(true);
            Attributes.RemoveAttribute(Key+"sleep");
            Write("dayAction","");
            Write("activity","Awake");
            Write("bedLeft",World.Calendar.TotalHours.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
            a.Ticks=2;
            Acknowledge(true,false);
            return true;
        }
    }
}
