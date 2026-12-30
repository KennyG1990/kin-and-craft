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
    // #294. Somebody who cannot walk out of where they are climbs out. Nothing is dug or built for it.
    public partial class Resident
    {
        const int Free=400; // Whoever can walk to so many cells is not caught anywhere.
        const float Still=30, Soaked=8, Slow=1.1f, Quick=1.7f, Astray=60;
        List<Vec3d> climb, back; // Back: the way that they climbed so far.
        Vec3d stuckAt;
        float stuckFor, wetFor, climbed, climbs;
        int caught; // How often they found no way out.
        long caughtAt;
        float idleFor; // #342. How long nobody has looked whether they could still walk home.
        Task<IReadOnlyList<Cell>> wayOut; // A cave is large, so they look for the way out of it beside the game.

        bool grips, hanging;

        // #342. The game pulls down whoever is in the air, and a climb of three blocks took a quarter of a minute. In a deep hole they lost
        // their hold half way. At the beginning of every tick: nobody hangs in the air who does not climb any more.
        void Grip()
        {
            if (hanging!=grips && GetBehavior<EntityBehaviorControlledPhysics>() is { } body) body.EnableModulesApplication=!(hanging=grips);
            grips=false;
        }

        // True while they climb.
        bool ClimbOut(float dt,Membership village)
        {
            if (climb!=null) return Climbing(dt);
            if (action!=null || MountedOn!=null || flight || village==null || HasDelivery) { stuckFor=wetFor=idleFor=0; wayOut=null; return false; }
            if (wayOut!=null)
            {
                if (!wayOut.IsCompleted) return true;
                var found=wayOut.IsCompletedSuccessfully ? wayOut.Result : null;
                wayOut=null;
                return Begin(found,false,village);
            }
            if (stuckAt==null || Pos.SquareDistanceTo(stuckAt.X,stuckAt.Y,stuckAt.Z)>36)
            {
                // A builder can stand on a half finished roof when the game is loaded again. Nobody has to wait there.
                stuckFor=stuckAt==null && OpenOrder?.House!=null ? Still-5 : 0;
                stuckAt=Pos.XYZ; caught=0; caughtAt=0;
            }
            if (caught>=3 && !Swimming && !FeetInLiquid)
            {
                var p=Pos.AsBlockPos;
                if (WayMemory.LatestNearbyDirty(p.X,p.Y,p.Z,Village.DirtyChunks)<=caughtAt) return false;
                caught=0; caughtAt=0; stuckFor=Still-1;
            }
            wetFor=Swimming || FeetInLiquid ? wetFor+dt : 0;
            stuckFor+=dt; idleFor+=dt;
            if (stuckFor<Still && wetFor<Soaked && idleFor<Astray) return false;
            bool wet=wetFor>=Soaked;
            stuckFor=wetFor=idleFor=0;
            var owner=village.ResolveOwner();
            if (owner==null || !wet && WaitsForGate(village)) return false;
            var map=World.BlockAccessor;
            // #342. A cave can be large, and still nobody gets home from there.
            if (!Guest && Standing && Region(village,owner) is { } home)
            {
                StopAmbient();
                Halt();
                Write("activity","Looking for a way out");
                var quiet=World.GetLockFreeBlockAccessor();
                var floor=GroundOf(quiet,Pos.Dimension);
                var from=At(Pos.AsBlockPos);
                int dimension=Pos.Dimension;
                BlockPos In(Cell c) => new(c.X,c.Y,c.Z,dimension);
                wayOut=Task.Run(()=>Climb.Find(from,c=>Fits(quiet,In(c)),c=>Holds(quiet,In(c)),c=>!float.IsNaN(floor.Feet(c)) && !Wet(quiet,In(c)),home.Contains,56,64,60000));
                return true;
            }
            if (!wet && Roams(Pos.AsBlockPos,owner)) return false;
            var ground=GroundOf(map,Pos.Dimension);
            var start=At(Pos.AsBlockPos);
            return Begin(Climb.Find(start,c=>Fits(map,At(c)),c=>Holds(map,At(c)),c=>!float.IsNaN(ground.Feet(c)) && !Wet(map,At(c)),c=>Roams(At(c),owner)),wet,village);
        }

        // Every place that somebody at home can walk to, when they cannot walk there from here. Null when they can, or when home itself is closed.
        HashSet<Cell> Region(Membership village,IPlayer owner)
        {
            var places=new[] {village.Centre,village.Lodging(this)?.Terms.Bed}.Where(s=>s!=null && s.Dimension==Pos.Dimension).Select(s=>new BlockPos(s.X,s.Y,s.Z,s.Dimension)).ToArray();
            if (places.Length==0 || Math.Abs(Pos.X-places[0].X)>SettlementLogic.HorizontalRadius+village.Walks || Math.Abs(Pos.Z-places[0].Z)>SettlementLogic.HorizontalRadius+village.Walks) return null;
            var doors=places.Select(p=>Faces(p)).Where(f=>f.Length>0).ToArray();
            if (doors.Length==0 || Look(owner,Pos.AsBlockPos,places).Ways.To(doors.SelectMany(f=>f).ToArray())!=null) return null;
            foreach (var face in doors)
                if (Look(owner,At(face[0]),new[] {At(face[0])}).Ways.Everywhere() is { } all && all.Count>=Free) return all.Keys.ToHashSet();
            return null;
        }

        bool Begin(IReadOnlyList<Cell> way,bool wet,Membership village)
        {
            var map=World.BlockAccessor;
            var ground=GroundOf(map,Pos.Dimension);
            if (way!=null && way.Count<2) return false;
            if (way==null)
            {
                caughtAt=Environment.TickCount64;
                if (++caught==3)
                {
                    World.Logger.Notification("Village: {0} is caught at {1}",GetName(),Pos.AsBlockPos);
                    village.Call(this,"cannot get out of there. Somebody closed them in, or something fell on them.");
                }
                if (wayMemory.Failures>0) ambientPause=Math.Max(ambientPause,wayMemory.RemainingDelay(Environment.TickCount64));
                return false;
            }
            caught=0; caughtAt=0;
            StopAmbient();
            Halt();
            climb=way.Skip(1).Select(c=>new Vec3d(c.X+.5,At(c).InternalY+(ground.Feet(c) is var feet && !float.IsNaN(feet) ? feet-c.Y : 0),c.Z+.5)).ToList();
            back=new() {Pos.XYZ};
            climbed=0; climbs=Math.Max(60,climb.Count*2);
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
            // Somebody built something there meanwhile, or it takes far too long. They climb back and think again. Letting go could kill them.
            if ((climbed+=dt)>climbs || far>3 || !Fits(map,cell))
            {
                climb=far<=3 ? back : null; back=null; climbed=0;
                climb?.Reverse();
                grips=climb!=null;
                if (climb==null) Write("activity","");
                return climb!=null;
            }
            grips=true;
            if (Math.Abs(x)+Math.Abs(z)>.01) Pos.Yaw=(float)Math.Atan2(x,z);
            if (far<=step) { Pos.SetPos(to); climb.RemoveAt(0); back?.Add(to); }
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
