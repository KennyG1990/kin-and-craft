using Vintagestory.API.Common;
using Vintagestory.Essentials;

namespace VillageSample
{
    // #632. The game steers a walker from point to point, and each has to be met within a tenth of a block. Whoever came to one with some
    // speed missed it, turned, and missed it again. They ran around it in a small circle, for five seconds and more, most of all on a busy server.
    internal sealed class Walker : WaypointsTraverser
    {
        const double Near=1, Reach=.25; // From how far on they turn faster, and how close by they may pass a point.
        const float Quick=3;
        float usual, exact;
        (double X,double Z)? before;

        internal Walker(EntityAgent who) : base(who) { }

        protected override bool BeginGo()
        {
            bool goes=base.BeginGo();
            (usual,exact,before)=(curTurnRadPerSec,TargetDistance,null);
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
                passed=exact<Reach && before is { } from && Course.Passed(from,here,(target.X,target.Z),Reach);
                if (passed) TargetDistance=(float)far+.01f; // For this look only.
            }
            before=here;
            base.OnGameTick(dt);
            if (passed && Active) TargetDistance=exact;
        }
    }
}
