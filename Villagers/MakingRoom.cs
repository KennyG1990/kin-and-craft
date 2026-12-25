using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;
using Vintagestory.API.Common;

namespace VillageSample
{
    // #346. Whoever has nothing to do steps aside for somebody who wants to pass a doorway or to build.
    public partial class Resident
    {
        long askedForRoom=-60000;

        void AskForRoom(IEnumerable<BlockPos> cells)
        {
            if (World.ElapsedMilliseconds-askedForRoom is >=0 and <2000) return;
            askedForRoom=World.ElapsedMilliseconds;
            var places=cells.ToArray();
            foreach (var who in places.SelectMany(c=>World.GetIntersectingEntities(c,new[] {new Cuboidf(0,0,0,1,2,1)},e=>e is Resident && e!=this)).Distinct().Cast<Resident>()) who.StepAside(places);
        }

        // Two blocks further, to the nearest place, and under the roof when they are under one.
        void StepAside(BlockPos[] places)
        {
            if (!Alive || Helpless || action!=null || Assigned || HasDelivery || ambientMoving && path!=null || climb!=null || wayOut!=null || flight || foe!=null || MountedOn!=null || InTalk) return;
            if (OurVillage is not { DayActive: false } village || village.ResolveOwner() is not { } owner) return;
            var from=Pos.AsBlockPos;
            bool dry=IsUnderRoof();
            bool Far(BlockPos p) => places.All(c=>Math.Max(Math.Abs(c.X-p.X),Math.Abs(c.Z-p.Z))>=2) && !village.BuildingSite(p);
            var near=Look(owner,from,new[] {from},400).Ways.Everywhere().OrderBy(c=>c.Value).Select(c=>At(c.Key)).Where(p=>Footing(p) && Far(p)).Take(60).ToArray();
            var to=(dry ? near.FirstOrDefault(p=>SettlementScan.IsEnclosedShelter(World.BlockAccessor,p.X,p.Y,p.Z,p.dimension)) : null) ?? near.FirstOrDefault();
            if (to==null) return;
            StopAmbient();
            ambientOwner=owner;
            ambientLabel="Making room";
            ambientRoute=new PassageRoute {Site=to};
            ambientMoving=true;
            Write("activity",ambientLabel);
        }
    }
}
