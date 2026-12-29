using System;
using System.Collections.Generic;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        string dayToken;
        float dayTime;
        bool refused;
        BlockEntityQuern working;
        ItemStack grain;
        PassageRoute dayRoute;

        void StopTravel()
        {
            Halt();
            if (dayRoute?.Gate is { OpenedHere:true } gate)
                World.Logger.Warning("Village passage interrupted at {0}, inspect before continuing",gate.At);
            dayRoute=null;
        }

        internal void StopDay()
        {
            StopTravel();
            ReleaseBed();
            Write("activity","Day suspended for review");
        }

        internal void LeaveShift(int energy,DayIntent last,BlockPos head)
        {
            GetUp();
            if (dayToken==null && Read("activity")=="Agreement ended" &&
                !Attributes.HasAttribute(Key+"sleep")) return;
            StopTravel();
            if (Attributes.HasAttribute(Key+"sleep"))
            {
                if (last is not {Verb:"rest"} || Attributes.GetString(Key+"sleep")!=last.Token ||
                    World.BlockAccessor.GetBlockEntity(head) is not BlockEntityBed bed ||
                    bed.MountedBy!=this || MountedOn!=bed || !TryUnmount() ||
                    MountedOn!=null || bed.MountedBy!=null)
                    throw new InvalidOperationException("Could not verify dismount after withdrawal.");
                bed.MarkDirty(true);
                Attributes.RemoveAttribute(Key+"sleep");
                StepOffBed(head);
            }
            SyncDay(energy,null);
            Write("dayAction","");
            Write("activity","Agreement ended");
        }

        void ReleaseBed()
        {
            if (MountedOn is BlockEntityBed {MountedBy: { } other} && other!=this)
            {
                // Somebody else lay down in it before this villager was back in the world.
                MountedOn=null;
                WatchedAttributes.RemoveAttribute("mountedOn");
                Attributes.RemoveAttribute(Key+"sleep");
                return;
            }
            if (MountedOn is BlockEntityBed bed && bed.MountedBy==this && Attributes.HasAttribute(Key+"sleep") && TryUnmount())
            {
                bed.MarkDirty(true);
                Attributes.RemoveAttribute(Key+"sleep");
                StepOffBed(bed.Pos);
            }
        }

        internal void SyncDay(int energy,DayIntent step)
        {
            if (Stat("energy")!=energy) Stat("energy",energy);
            if (dayToken==step?.Token) return;
            StopAmbient();
            StopTravel();
            dayToken=step?.Token;
            working=null;
            grain=null;
            refused=false;
            dayTime=0;
            Write("dayAction",step?.Verb ?? "");
            if (step==null) Write("activity","Between commitments");
        }

        internal bool? PerformDay(Society.Day timeline,Register roster,double hour,IPlayer owner,
            DayIntent step,BlockPos at,bool access,float dt,IEnumerable<Resident> peers)
        {
            bool Refuse(string reason)
            {
                refused=true;
                StopTravel();
                ReleaseBed();
                Write("activity",reason);
                return false;
            }
            if (refused) return false;
            StopAmbient();
            if (!access || Pos.Dimension!=at.dimension) return Refuse("Destination unavailable");
            dayTime+=dt;
            if (step.Verb=="walk")
            {
                if (MountedOn!=null) return Refuse("Still mounted");
                dayRoute ??= new PassageRoute { Site=at.Copy() };
                if (dayTime>24+dayRoute.Length) return Refuse("No route to destination");
                dayRoute.Time=dayTime;
                // Finish the crossing before accepting adjacency on the far side.
                if (PassageStep(dayRoute,owner,dt,step.Token,reason=>Refuse(reason),peers,
                    door=>OurVillage?.ReportDoor(this,step,door)))
                    return refused ? false : null;
                if (BedFoot(World.BlockAccessor,at)!=null ? BesideBed(at) : Adjacent(at))
                {
                    Halt();
                    Write("activity","Reached destination");
                    return true;
                }
                Approach(at,dt);
                Write("activity","Walking to "+(at.Equals(MembershipPosition(roster,hour)) ? "bed" : "the mill"));
                return null;
            }
            Halt();
            if (step.Verb=="rest")
            {
                var bed=World.BlockAccessor.GetBlockEntity(at) as BlockEntityBed;
                if (bed==null) return Refuse("Bed unavailable");
                if (MountedOn==null && !step.Waiting && Attributes.GetString(Key+"sleep")!=step.Token && BesideBed(at)
                    && bed.MountedBy==null && TryMount(bed))
                {
                    Attributes.SetString(Key+"sleep",step.Token);
                    bed.MarkDirty(true);
                }
                if (MountedOn!=bed || bed.MountedBy!=this || Attributes.GetString(Key+"sleep")!=step.Token)
                    return Refuse("Could not confirm sleep");
                Write("activity","Sleeping");
                if (!step.Waiting) return null;
                if (!TryUnmount() || MountedOn!=null || bed.MountedBy!=null)
                    throw new InvalidOperationException("Unconfirmed wake.");
                bed.MarkDirty(true);
                Attributes.RemoveAttribute(Key+"sleep");
                StepOffBed(at);
                Stat("rests",Stat("rests")+1);
                Write("activity","Awake");
                return true;
            }
            if (step.Verb!="mill" || !Adjacent(at) || MountedOn!=null ||
                World.BlockAccessor.GetBlockEntity(at) is not BlockEntityQuern quern ||
                !ReferenceEquals(Quern(World,at,owner),quern.Inventory) || quern.GrindSpeed!=0 ||
                quern.inputGrindTime!=0 || !quern.CanGrind() ||
                quern.InputStack?.Collectible.Code.ToString()!="game:grain-spelt" ||
                quern.InputStack.StackSize is <1 or >2)
                return Refuse("Quern unavailable");
            if (working==null) { working=quern; grain=quern.InputStack; }
            var product=quern.InputGrindProps?.GroundStack?.ResolvedItemstack;
            var output=quern.OutputStack;
            if (quern!=working || grain!=quern.InputStack || product?.Collectible.Code.ToString()!="game:flour-spelt" ||
                product.StackSize!=1 || output!=null && (output.Collectible.Code.ToString()!="game:flour-spelt" ||
                output.Collectible.GetMergableQuantity(output,product,EnumMergePriority.AutoMerge)<1))
                return Refuse("Milling batch changed");
            Write("activity","Milling");
            if (!step.Waiting || dayTime<quern.maxGrindingTime()) return null;
            // 1.22.7 exposes the manual recipe operation as a protected method. Never
            // impersonate a player or substitute a handcrafted item when unavailable.
            var grind=typeof(BlockEntityQuern).GetMethod("grindInput",BindingFlags.NonPublic|BindingFlags.Instance,
                null,Type.EmptyTypes,null);
            if (grind==null) return Refuse("Native milling unavailable");
            int before=grain.StackSize, made=output?.StackSize ?? 0;
            timeline.BeginMill(step,roster,hour);
            grind.Invoke(quern,null);
            quern.MarkDirty(true);
            if ((quern.InputStack?.StackSize ?? 0)!=before-1 ||
                quern.OutputStack?.Collectible.Code.ToString()!="game:flour-spelt" || quern.OutputStack.StackSize!=made+1)
                throw new InvalidOperationException("Unconfirmed quern output.");
            int count=Stat("orders")+1;
            Stat("orders",count);
            Write("memory","I ground game:grain-spelt into game:flour-spelt.");
            Write("work-"+count,Read("memory"));
            RememberWork("mill","flour-spelt",at);
            Write("activity","Finished milling");
            return true;
        }

        BlockPos MembershipPosition(Register v,double hour)
        {
            var p=v.Active(Read("identity"),hour).Terms.Bed;
            return new BlockPos(p.X,p.Y,p.Z,p.Dimension);
        }
    }
}
