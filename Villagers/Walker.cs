using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.Essentials;

namespace VillageSample
{
    // #632. The game steers a walker from point to point, and each has to be met within a tenth of a block. Whoever came to one with some
    // speed missed it, turned, and missed it again. They ran around it in a small circle, for five seconds and more, most of all on a busy server.
    internal sealed class Walker : WaypointsTraverser
    {
        const double Near=1, Reach=.25; // From how far on they turn faster, and how close by they may pass a point.
        const float Quick=3;
        const int SteepDrop = 4;
        float usual, exact, normalSpeed;
        (double X,double Z)? before;
        readonly BlockPos probe = new(0);

        internal Walker(EntityAgent who) : base(who) { }

        protected override bool BeginGo()
        {
            bool goes=base.BeginGo();
            (usual,exact,normalSpeed,before)=(curTurnRadPerSec,TargetDistance,movingSpeed,null);
            return goes;
        }

        // #705. Slow down when approaching water or a drop steeper than four blocks ahead.
        bool HazardAhead((double X, double Z) here)
        {
            var map = entity.World?.BlockAccessor;
            if (map == null || target == null) return false;
            int floorY = (int)Math.Floor(entity.Pos.Y);
            probe.dimension = entity.Pos.Dimension;
            foreach (var (cx, cz) in Course.ForwardCells(here, (target.X, target.Z)))
            {
                probe.Set(cx, floorY, cz);
                if (map.GetChunkAtBlockPos(probe) == null) continue;
                if (map.GetBlock(probe, BlockLayersAccess.Fluid).Id != 0) return true;
                probe.Set(cx, floorY - 1, cz);
                if (map.GetBlock(probe, BlockLayersAccess.Fluid).Id != 0) return true;
                bool solidBelow = false;
                for (int down = 1; down <= SteepDrop + 1; down++)
                {
                    probe.Set(cx, floorY - down, cz);
                    if (map.GetBlock(probe).SideSolid[BlockFacing.UP.Index]) { solidBelow = true; break; }
                }
                if (!solidBelow) return true;
            }
            return false;
        }

        public override void OnGameTick(float dt)
        {
            var here=(entity.Pos.X,entity.Pos.Z);
            bool passed=false;
            if (Active && target!=null)
            {
                double far=Course.Gap(here,(target.X,target.Z));
                // The game turns whoever stands right on a point to the south. They go straight on instead, and turn to the next one in the next step.
                curTurnRadPerSec=far<.1 ? 0 : far<Near ? usual*Quick : usual;
                movingSpeed = Course.HazardSpeed(normalSpeed, HazardAhead(here));
                passed=exact<Reach && before is { } from && Course.Passed(from,here,(target.X,target.Z),Reach);
                if (passed) TargetDistance=(float)far+.01f; // For this look only.
            }
            before=here;
            base.OnGameTick(dt);
            if (passed && Active) TargetDistance=exact;
        }
    }
}
