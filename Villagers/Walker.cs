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
        const float Careful=.012f; // Less than a block in a second. After a step down they land on the next block and not behind it.
        float usual, exact, full, looked; bool edge;
        (double X,double Z)? before;

        internal Walker(EntityAgent who) : base(who) { }

        protected override bool BeginGo()
        {
            bool goes=base.BeginGo();
            (usual,exact,before,full,looked,edge)=(curTurnRadPerSec,TargetDistance,null,movingSpeed,1,false);
            return goes;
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
                // #705. Somebody who ran down a hill towards the bend at a deep hole flew over the edge. So they slow down when it goes far down straight ahead.
                if ((looked+=dt)>=.1f) (looked,edge)=(0,Drops());
                movingSpeed=edge ? Math.Min(full,Careful) : full;
                if (edge) curTurnRadPerSec*=full/movingSpeed; // They turn as fast as ever.
                passed=exact<Reach && before is { } from && Course.Passed(from,here,(target.X,target.Z),Reach);
                if (passed) TargetDistance=(float)far+.01f; // For this look only.
            }
            before=here;
            base.OnGameTick(dt);
            if (passed && Active) TargetDistance=exact;
        }

        // Whether nothing holds them any more within two and a half blocks straight ahead. Down a steep hill there is always something four blocks lower. Water does not hold them either.
        const int Deep=4;
        bool Drops()
        {
            double x=Math.Sin(entity.Pos.Yaw), z=Math.Cos(entity.Pos.Yaw); int feet=(int)Math.Floor(entity.Pos.Y+.1);
            var map=entity.World.BlockAccessor; var at=new BlockPos(entity.Pos.Dimension); var last=(X:int.MinValue,Z:0);
            for (double ahead=.6;ahead<2.5;ahead+=.6)
            {
                var c=(X:(int)Math.Floor(entity.Pos.X+x*ahead),Z:(int)Math.Floor(entity.Pos.Z+z*ahead));
                if (c==last) continue;
                last=c; bool holds=false;
                for (int y=feet+1;y>=feet-Deep && !holds;y--)
                {
                    var block=map.GetBlock(at.Set(c.X,y,c.Z));
                    if (block.IsLiquid()) break;
                    holds=block.Id!=0 && block.GetCollisionBoxes(map,at) is { Length: >0 };
                }
                if (!holds) return true;
            }
            return false;
        }
    }
}
