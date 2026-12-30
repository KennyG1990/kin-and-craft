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
        void SurveyTrade(Execution a,IPlayer owner,string[] sites,System.Func<string,BlockPos> resolve)
        {
            var service=OurVillage;
            var grant=service.WorkGrant(this,owner);
            var head=grant.Terms.Bed;
            var locations=sites.ToDictionary(s=>s,resolve);
            var bed=new BlockPos(head.X,head.Y,head.Z,head.Dimension);
            locations.Add("bed",bed);
            var floor=SurveyFloor(owner,locations.Values);
            int Steps(Dictionary<BlockPos,int> floor,BlockPos p) => Faces(p).Select(c=>floor.GetValueOrDefault(At(c),-1)).Where(n=>n>=0).DefaultIfEmpty(-1).Min();
            if (aside!=null) aside.Onto=null;
            string full=null;
            var observations=locations.Select(pair=>
            {
                var p=pair.Value;
                var key=pair.Key;
                int steps=Steps(floor,p);
                // A building front is a meeting point, not a solid workstation. On a slope
                // the front itself may be the only reachable cell on its level (#708).
                if (key=="site" && builderBatch is { Trade:null } builder && p.Equals(builder.SitePos))
                {
                    builder.AtFront=false;
                    if (steps<0 && Footing(p) && Survey(p,p,owner) is { } route)
                    {
                        steps=route.Length;
                        builder.AtFront=true;
                    }
                }
                // #360. They dug the first place away, and more of it lies further on. The order keeps the place that it began with.
                if (steps<0 && key=="patch" && aside is { Stage: "gather" } dug)
                {
                    bool keep=false;
                    KeepSpecificPatch(dug,ref keep);
                    if (!keep && (ReedWork.Order(dug.Ticket) ? service.NextReeds(this,owner,Spot(p)) :
                        service.Onward(this,owner,dug.Goods[0].Code["game:".Length..],Spot(p))) is { } on)
                    {
                        dug.Onto=Block(on);
                        steps=Steps(SurveyFloor(owner,new[] {dug.Onto}),dug.Onto);
                    }
                }
                // #365. The animal is somewhere else by now.
                if (key=="patch" && aside is { Catches: true, Stage: "catch" } hunt && service.Quarry(this,owner,hunt.Places["store"],hunt.Goods[0].Code) is { } beast)
                {
                    hunt.Beast=beast;
                    hunt.Onto=beast.Pos.AsBlockPos;
                    steps=Steps(SurveyFloor(owner,new[] {hunt.Onto}),hunt.Onto);
                }
                bool access=MayHandle(World,p,owner);
                bool accepting=false;
                if (key=="bed") access &= service.BedAvailable(owner,head);
                if (key=="store")
                {
                    var slots=Takes(World,p,owner);
                    bool trough=slots!=null && Trough(World,p,owner)==slots; // #366. All the food lies in the first slot of it.
                    // #513, #782. Only the worker making this store can return to empty ground.
                    bool comes=access && slots==null && (aside?.Makes==SpareChest || WeavingHere(aside,owner,p));
                    access &= slots!=null;
                    IEnumerable<ItemSlot> Load()=>Pockets(Carrier().Inventory,aside!=null ? grant.Terms.Duty : "");
                    accepting=access && (aside?.Catches==true || trough ? aside?.Catches==true || slots[0].Empty || slots[0].StackSize<Fodder.Full && TakesBack(slots.Take(1),Load()) : slots.Any(s=>s.Empty) || (aside!=null || OpenOrder?.House!=null || grant.Terms.Duty=="builder") && TakesBack(slots,Load()));
                    if (comes) access=accepting=true;
                    // #411. A builder of a camp takes the rest to another chest.
                    if (access && !accepting && builderBatch!=null && aside==null && Load().FirstOrDefault(s=>!s.Empty) is { } rests)
                        accepting=service.RoomFor(rests,owner,new Site(p.X,p.Y,p.Z,p.dimension),Array.Empty<Site>())!=null;
                    if (access && !accepting)
                    {
                        var rest=string.Join(", ",Load().Where(s=>!s.Empty).GroupBy(s=>s.Itemstack.GetName()).Select(g=>$"{g.Sum(s=>s.StackSize)} {g.Key}"));
                        full=$"The {(trough ? "trough" : "chest")} at {Membership.DisplayLocation(World,p)} is full"+(rest=="" ? "" : ". I still have "+rest);
                    }
                }
                return new WorkSite(key,new Site(p.X,p.Y,p.Z,p.dimension),steps,access,accepting);
            }).ToArray();
            double hour=World.Calendar.TotalHours;
            long night=WorkNight(grant,hour,out double wake);
            a.Engine.Survey=new WorkSurvey(grant,observations,hour,night,wake,full);
        }

        partial void KeepSpecificPatch(SideJob b, ref bool keep);

        long WorkNight(Grant grant,double hour,out double wake)
        {
            // An hour is enough to finish what is ready in the morning.
            long night=Rest.Night(hour,World.Calendar.HoursPerDay,grant.Terms.Ends-1,out wake);
            return grant.Terms.Nights ? night : -1;
        }

        // A lit kiln or bloomery runs independently. At a calendar boundary, or after some
        // minutes, close only the observation, with no product or energy credit. The simulation
        // can now pick the next step against the unchanged, still firing order.
        bool RecheckFiring(Execution a)
        {
            var view=a.Engine.Survey;
            bool evening=view.Night<0 && WorkNight(view.Grant,World.Calendar.TotalHours,out _)>=0;
            if (!evening && a.Time<240) return false;
            CloseStep(a);
            return true;
        }

        void CloseStep(Execution a)
        {
            a.Ticks=Math.Max(1,(int)(a.Time*4));
            Acknowledge(false,false);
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
            var service=OurVillage;
            var grant=service.WorkGrant(this,owner);
            var survey=a.Engine.Survey;
            var head=grant.Terms.Bed;
            if (grant!=survey.Grant || !service.BedAvailable(owner,head,MountedOn==null?null:this))
                throw new InvalidOperationException("Bed or agreement changed.");
            if (a.Intent.Offer.Verb=="walk" || a.Returning)
            {
                if (MountedOn!=null || a.Time>70+a.Length) throw new InvalidOperationException("Cannot reach assigned bed.");
                Write("activity","Walking to bed");
                if (PassageStep(a,owner,dt)) return true;
                if (!BesideBed(a.Site)) { Approach(a.Site,dt); return true; }
                Halt();
                if (a.Time>=.25f) Arrive(a);
                return true;
            }
            Halt();
            if (a.Intent.Offer.Verb!="rest" || survey.Night<0 ||
                World.BlockAccessor.GetBlockEntity(a.Site) is not BlockEntityBed bed)
                throw new InvalidOperationException("No bed for confirmed sleep.");
            if (MountedOn==null && !Attributes.HasAttribute(Key+"sleep") && BesideBed(a.Site) &&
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
            StepOffBed(a.Site);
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
