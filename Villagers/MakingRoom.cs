using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.MathTools;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #346. Whoever has nothing to do steps aside for somebody who wants to pass a doorway or to build.
    public partial class Resident
    {
        long askedForRoom=-60000;

        // Firm: they have asked for a while. An animal that got walled in finds no way out by itself.
        void AskForRoom(IEnumerable<BlockPos> cells,bool firm=false)
        {
            if (World.ElapsedMilliseconds-askedForRoom is >=0 and <2000) return;
            askedForRoom=World.ElapsedMilliseconds;
            var places=cells.ToArray();
            foreach (var who in places.SelectMany(c=>World.GetIntersectingEntities(c,new[] {new Cuboidf(0,0,0,1,2,1)},e=>e is Resident && e!=this)).Distinct().Cast<Resident>()) who.StepAside(places);
            foreach (var beast in places.SelectMany(c=>World.GetIntersectingEntities(c,new[] {new Cuboidf(0,0,0,1,2,1)},e=>e is EntityAgent { Alive: true } and not (EntityPlayer or Resident))).Distinct()) if (!firm || !LeadOut(beast)) Shoo(beast,places);
        }

        // #358. An animal does not know that something is built there. It runs from them, and is pushed to the next free place in case
        // it does not. A trader stays where they are, and nobody pushes something of the rust world.
        // Aim: where it has to go, when that is not all the same.
        void Shoo(Entity beast,BlockPos[] places,BlockPos aim=null)
        {
            if (beast is EntityTradingHumanoid || Danger.Of(beast) && !Danger.Shy(beast)) return;
            if (!(aim==null ? Danger.Startle(beast,beast.Pos.X-Pos.X,beast.Pos.Z-Pos.Z) : Danger.Startle(beast,aim.X+.5-beast.Pos.X,aim.Z+.5-beast.Pos.Z))) return; // Something that stands there for good.
            var at=beast.Pos.AsBlockPos;
            var to=aim ?? BlockFacing.HORIZONTALS.SelectMany(f=>new[] {at.AddCopy(f),at.AddCopy(f).Down()}).Where(p=>Footing(p) && !places.Contains(p))
                .OrderBy(p=>Math.Pow(p.X+.5-beast.Pos.X,2)+Math.Pow(p.Z+.5-beast.Pos.Z,2)).FirstOrDefault();
            if (to==null) return;
            double x=to.X+.5-beast.Pos.X, z=to.Z+.5-beast.Pos.Z, far=Math.Max(.1,Math.Sqrt(x*x+z*z));
            beast.Pos.Motion.Add(x/far*Push,Push/2,z/far*Push);
        }
        const double Push=.15;

        // #479. To the nearest open ground outside the building.
        bool LeadOut(Entity beast)
        {
            if (beast is EntityTradingHumanoid || Danger.Of(beast) && !Danger.Shy(beast) || OurVillage is not { } village) return false;
            var at=beast.Pos.AsBlockPos; var map=World.BlockAccessor;
            var to=(from x in Enumerable.Range(-Yard,2*Yard+1) from z in Enumerable.Range(-Yard,2*Yard+1) orderby x*x+z*z
                let p=new BlockPos(at.X+x,Surface(map,at.X+x,at.Z+z,at.dimension)+1,at.Z+z,at.dimension) where p.Y>=at.Y-6 && p.Y<=at.Y+2 && !village.AtBuilding(p) && Footing(p) select p).FirstOrDefault();
            if (to==null) return false;
            World.Logger.Notification("Village: {0} leads a {1} out of the building, to {2}.",GetName(),beast.GetName(),Membership.DisplayLocation(World,to));
            beast.TeleportTo(to);
            return true;
        }
        const int Yard=12;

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
