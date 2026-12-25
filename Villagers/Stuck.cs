using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #294. Somebody who cannot walk out of where they are climbs out. Nothing is dug or built for it.
    public partial class Resident
    {
        const int Free=400; // Whoever can walk to so many cells is not caught anywhere.
        const float Still=30, Soaked=8, Slow=1.1f, Quick=1.7f;
        List<Vec3d> climb;
        Vec3d stuckAt;
        float stuckFor, wetFor, climbed;
        int caught; // How often they found no way out.

        // True while they climb.
        bool ClimbOut(float dt,Membership village)
        {
            if (climb!=null) return Climbing(dt);
            if (action!=null || MountedOn!=null || flight || village==null || HasDelivery) { stuckFor=wetFor=0; return false; }
            if (stuckAt==null || Pos.SquareDistanceTo(stuckAt.X,stuckAt.Y,stuckAt.Z)>36)
            {
                // A builder can stand on a half finished roof when the game is loaded again. Nobody has to wait there.
                stuckFor=stuckAt==null && OpenOrder?.House!=null ? Still-5 : 0;
                stuckAt=Pos.XYZ; caught=0;
            }
            wetFor=Swimming || FeetInLiquid ? wetFor+dt : 0;
            if ((stuckFor+=dt)<Still && wetFor<Soaked) return false;
            bool wet=wetFor>=Soaked;
            stuckFor=wetFor=0;
            var owner=village.ResolveOwner();
            if (owner==null || !wet && Roams(Pos.AsBlockPos,owner)) return false;
            var map=World.BlockAccessor;
            var ground=GroundOf(map,Pos.Dimension);
            var start=At(Pos.AsBlockPos);
            var way=Climb.Find(start,c=>Fits(map,At(c)),c=>Holds(map,At(c)),c=>!float.IsNaN(ground.Feet(c)) && !Wet(map,At(c)),c=>Roams(At(c),owner));
            if (way==null)
            {
                if (++caught==3)
                {
                    World.Logger.Notification("Village: {0} is caught at {1}",GetName(),Pos.AsBlockPos);
                    village.Call(this,"cannot get out of there. Somebody closed them in, or something fell on them.");
                }
                return false;
            }
            caught=0;
            StopAmbient();
            Halt();
            climb=way.Skip(1).Select(c=>new Vec3d(c.X+.5,At(c).InternalY+(ground.Feet(c) is var feet && !float.IsNaN(feet) ? feet-c.Y : 0),c.Z+.5)).ToList();
            climbed=0;
            Write("ambient","");
            Write("activity",wet ? "Climbing out of the water" : climb[^1].Y<Pos.InternalY ? "Climbing down" : "Climbing out");
            World.Logger.Notification("Village: {0} climbs from {1} to {2}",GetName(),Pos.AsBlockPos,At(way[^1]));
            return true;
        }

        bool Climbing(float dt)
        {
            var to=climb[0];
            var map=World.BlockAccessor;
            double x=to.X-Pos.X, y=to.Y-Pos.InternalY, z=to.Z-Pos.Z, far=Math.Sqrt(x*x+y*y+z*z), step=dt*(y>.05 ? Slow : Quick);
            var cell=new BlockPos((int)Math.Floor(to.X),(int)Math.Floor(to.Y+.01),(int)Math.Floor(to.Z),0);
            // Somebody built something there meanwhile, or it takes far too long. They think again.
            if ((climbed+=dt)>60 || !Fits(map,cell)) { climb=null; Write("activity",""); return false; }
            if (Math.Abs(x)+Math.Abs(z)>.01) Pos.Yaw=(float)Math.Atan2(x,z);
            if (far<=step) { Pos.SetPos(to); climb.RemoveAt(0); }
            else Pos.SetPos(Pos.X+x/far*step,Pos.InternalY+y/far*step,Pos.Z+z/far*step);
            Pos.Motion.Set(0,0,0);
            PositionBeforeFalling.Set(Pos.X,Pos.Y,Pos.Z); // Nobody falls who climbs.
            if (climb.Count>0) return true;
            climb=null;
            stuckAt=null;
            Write("activity","");
            return false;
        }

        // Whether they can walk about from here.
        bool Roams(BlockPos from,IPlayer owner) => Look(owner,from,new[] {from},Free).Ways.Everywhere().Count>=Free;

        static bool Wet(IBlockAccessor map,BlockPos p) => map.GetBlock(p,BlockLayersAccess.Fluid).IsLiquid();
        // Room for a body, in water too, but not in lava. A fence reaches higher than its own cell.
        static bool Fits(IBlockAccessor map,BlockPos p)
        {
            bool Nothing(BlockPos at) => map.GetBlock(at) is var block && (block.Id==0 || block.GetCollisionBoxes(map,at) is not {Length: >0}) &&
                map.GetBlock(at,BlockLayersAccess.Fluid).BlockMaterial!=EnumBlockMaterial.Lava;
            if (map.GetChunkAtBlockPos(p)==null || !Nothing(p.UpCopy())) return false;
            var here=map.GetBlock(p);
            if (!Nothing(p) && !(here.GetCollisionBoxes(map,p) is {Length: >0} low && low.Max(b=>b.Y2)<=.5f)) return false;
            var below=p.DownCopy();
            return map.GetBlock(below).GetCollisionBoxes(map,below) is not {Length: >0} under || under.Max(b=>b.Y2)<=1.01f;
        }
        // Water carries them. Otherwise a block beside the feet or the hands.
        static bool Holds(IBlockAccessor map,BlockPos p) => Wet(map,p) || BlockFacing.HORIZONTALS.Any(f=>
            new[] {p.AddCopy(f),p.AddCopy(f).Up()}.Any(at=>map.GetBlock(at) is {Id: >0} block && block.GetCollisionBoxes(map,at) is {Length: >0}));
    }
}
