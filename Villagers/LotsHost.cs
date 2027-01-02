using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #911. The game says when a player sets a block or takes one away.
    internal sealed partial class Villages
    {
        const string LotsKey="kinandcraft:begun";
        Lots lots; double lotsDay=-1, lotsSwept; int lotsKept;
        internal Lots Lots
        {
            get
            {
                if (lots!=null) return lots;
                lots=Lots.Read(save.GetData(LotsKey));
                lotsKept=lots.Count; // When all of them are gone before the world is saved, that has to be saved too.
                return lots;
            }
        }

        void WatchLots()
        {
            api.Event.DidPlaceBlock+=Placed;
            api.Event.DidBreakBlock+=Removed;
        }
        void LeaveLots()
        {
            api.Event.DidPlaceBlock-=Placed;
            api.Event.DidBreakBlock-=Removed;
            KeepLots();
        }
        void Placed(IServerPlayer who,int old,BlockSelection at,ItemStack with)
        {
            if (who!=null && at?.Position is { } p && Part(api.World.BlockAccessor.GetBlock(p),p) && !Helps(p)) Lots.Put(who.PlayerUID,p.X,p.Z,p.dimension,Today);
        }
        void Removed(IServerPlayer who,int old,BlockSelection at)
        {
            if (who!=null && at?.Position is { } p && Part(api.World.GetBlock(old),p) && !Helps(p)) Lots.Take(who.PlayerUID,p.X,p.Z,p.dimension,Today);
        }
        double Today => api.World.Calendar.TotalDays;

        // Whether somebody builds with that. Torches, plants and paths are nothing to build a house around, and earth only counts where it is higher than the land around it.
        bool Part(Block block,BlockPos p)
        {
            if (block is null or { Id: 0 } or { Replaceable: >=6000 } || block.CollisionBoxes is not { Length: >0 } || block.Code.Path.StartsWith("log-grown-",StringComparison.Ordinal) || block.FirstCodePart()=="rock") return false;
            var map=api.World.BlockAccessor;
            return block.BlockMaterial switch
            {
                EnumBlockMaterial.Leaves or EnumBlockMaterial.Snow or EnumBlockMaterial.Ice or EnumBlockMaterial.Water or EnumBlockMaterial.Lava or EnumBlockMaterial.Fire or EnumBlockMaterial.Ore => false,
                EnumBlockMaterial.Plant => block.SideSolid.All && !Danger.Cave(map,p), // Hay.
                EnumBlockMaterial.Soil or EnumBlockMaterial.Gravel or EnumBlockMaterial.Sand => p.Y>Danger.Land(map,p),
                _ => !Membership.IsPath(block) && !Danger.Cave(map,p)
            };
        }
        // Somebody who helps with a house of the villagers, or furnishes one, begins nothing of their own.
        bool Helps(BlockPos p) => !Lots.Has(p.X,p.Z,p.dimension) && Founded.Any(v=>v.Centre.Dimension==p.dimension && v.Estate.Has(p.X,p.Z,Beside) && v.Builds(p.X,p.Z));

        // Every second. The days of a player only pass while they are here.
        internal void CountDays(IEnumerable<IServerPlayer> here)
        {
            double now=Today, more=lotsDay<0 ? 0 : Math.Clamp(now-lotsDay,0,1);
            lotsDay=now;
            foreach (var who in here) Lots.Here(who.PlayerUID,more);
            if (now-lotsSwept is >=0 and <.5) return;
            lotsSwept=now;
            Lots.Forget(now,Year);
        }
        internal double Year => Math.Max(12,api.World.Calendar.DaysPerYear);
        internal void KeepLots()
        {
            if (lots==null || lots.Count==0 && lotsKept==0) return;
            save.StoreData(LotsKey,lots.Save());
            lotsKept=lots.Count;
        }
        internal bool BegunNear(Site at,int wide) => Lots.Begun((at.X-wide,at.Z-wide,at.X+wide,at.Z+wide),at.Dimension,Today,Year).Count>0;
    }

    internal sealed partial class Membership
    {
        // What the players have drawn themselves is in Wishes. Zoned is that and the land of others, on which nobody of the village begins anything.
        Zones open; HashSet<(int X,int Z)> theirRoom=new();
        List<Lot> theirLots=new(); HashSet<(int X,int Z)> theirPlots=new(), claimed=new(); // What players have begun, what the founder has claimed for themself, and what others have.
        (int Lots,int Claims,double Day) theirs=(-1,0,-1); long nextTheirs; int theirTurn;
        HashSet<(int X,int Z)> taken=new(); // All of that together, without roads and fences, which go right through the land.
        const int LookForTheirs=5000;
        internal Zones Zoned => open ?? Wishes;

        internal void LookForLots()
        {
            long now=api.World.ElapsedMilliseconds;
            if (now<nextTheirs && nextTheirs-now<=LookForTheirs || Read() is not { } v || Villages.Of(api) is not { } all) return;
            nextTheirs=now+LookForTheirs;
            var c=v.Centre; int far=v.Estate.Reach+Ringwork.Outskirts+1; var land=(West:c.X-far,North:c.Z-far,East:c.X+far,South:c.Z+far);
            var claims=Claims(v,far); double day=Math.Floor(api.World.Calendar.TotalDays*2)/2;
            var seen=(all.Lots.Turn,claims.Aggregate(v.Estate.Plots.Count,(sum,one)=>HashCode.Combine(sum,one)),day);
            if (seen==theirs) return;
            theirs=seen;
            HashSet<(int X,int Z)> Cells(bool own) => claims.Where(a=>a.Own==own).SelectMany(a=>from x in Enumerable.Range(a.West,a.East-a.West+1) from z in Enumerable.Range(a.North,a.South-a.North+1) select (x,z)).ToHashSet();
            (theirLots,theirPlots,claimed)=(all.Lots.Begun(land,c.Dimension,api.World.Calendar.TotalDays,all.Year),Cells(true),Cells(false));
            var before=taken; taken=theirLots.Where(l=>!l.Long).SelectMany(l=>l.Cells).Concat(theirPlots).Concat(claimed).ToHashSet();
            // A wall of which nothing stands yet goes around what is new there. Otherwise only the pieces wait that would lie on it.
            if (TheirWall is { } ring && !ring.Parts.Any(p=>Of(v,p)!=null) && WallGround.Overlaps(taken.Except(before)))
            {
                TheirWall=null; nextWall=Hour;
                api.Logger.Notification("Village: {0} thinks of another line for the wall, because somebody has begun to build there or has claimed the land.",v.Name);
            }
            var room=Lots.Around(theirLots.SelectMany(l=>l.Cells).Concat(theirPlots).Concat(claimed)); room.RemoveWhere(p=>!v.Estate.Has(p.X,p.Z,Ringwork.Outskirts+1));
            if (room.SetEquals(theirRoom)) return;
            bool more=!room.IsSubsetOf(theirRoom);
            theirRoom=room; open=Wishes.With(room); zoned++; theirTurn++;
            api.Logger.VerboseDebug("Village: {0} leaves {1} blocks of land to others: {2} buildings that players have begun, and {3} claims.",v.Name,room.Count,theirLots.Count,claims.Length);
            if (more) Replan(v);
        }

        // Claims of the game on this land, as far as it goes. One in which the villagers live and the founder may build protects the village, whoever made it: the founder, their group or a friend.
        (int West,int North,int East,int South,bool Own)[] Claims(Register v,int far)
        {
            var c=v.Centre; var around=new Cuboidi(c.X-far,c.Y-SettlementLogic.VerticalRadius,c.Z-far,c.X+far+1,c.Y+SettlementLogic.VerticalRadius,c.Z+far+1);
            var claims=api.World.Claims.All?.Where(o=>o?.Areas?.Any(a=>a.Intersects(around))==true).ToArray() ?? Array.Empty<LandClaim>();
            if (claims.Length==0) return Array.Empty<(int,int,int,int,bool)>();
            (int X,int Z)[] homes=null;
            bool Protects(LandClaim o)
            {
                homes??=Members(v).Select(g=>g.Terms.Bed).Where(b=>b!=null).Select(b=>(b.X,b.Z)).Concat((v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Room && !b.Quit && (b.Done || Known(b) is { } plan && Underway(b,plan))).Select(b=>(b.At.X,b.At.Z))).Append((c.X,c.Z)).ToArray();
                return o.Areas.Any(a=>homes.Any(h=>h.X>=a.MinX && h.X<a.MaxX && h.Z>=a.MinZ && h.Z<a.MaxZ));
            }
            var self=Rights(v);
            bool Lets(LandClaim o) => o.OwnedByPlayerUid==v.Owner || self!=null && o.TestPlayerAccess(self,EnumBlockAccessFlags.BuildOrBreak) is
                EnumPlayerAccessResult.OkOwner or EnumPlayerAccessResult.OkGroup or EnumPlayerAccessResult.OkGrantedPlayer or EnumPlayerAccessResult.OkGrantedGroup;
            return claims.Select(o=>(Claim:o,Own:o.OwnedByPlayerUid==v.Owner)).Where(o=>!Lets(o.Claim) || !Protects(o.Claim)).SelectMany(o=>o.Claim.Areas.Where(a=>a.Intersects(around)).Select(a=>
                (Math.Max(a.MinX,around.MinX),Math.Max(a.MinZ,around.MinZ),Math.Min(a.MaxX,around.MaxX)-1,Math.Min(a.MaxZ,around.MaxZ)-1,o.Own))).Where(a=>a.Item3>=a.Item1 && a.Item4>=a.Item2).Distinct().OrderBy(a=>a).ToArray();
        }

        // Whether the villagers have begun with it. A block that a player put there for a house of their own does not make it one of the village.
        // Nor is a house forgotten that an earlier version has opened already for another room.
        bool Underway(Building b,Plan plan) => b.Done || b.Begun || b.Was is { } old && Known(old) is { } whole && Resident.Missing(api.World,old,whole).Length>0 || plan.Pieces.Length>Resident.Missing(api.World,b,plan).Length && Villages.Of(api)?.Lots is var lots && plan.Space.All(p=>lots?.Has(p.X,p.Z,b.At.Dimension)!=true);
        internal bool Builds(int x,int z) => Read()?.Buildings?.Any(b=>!b.Room && !b.Quit && Math.Max(Math.Abs(b.At.X-x),Math.Abs(b.At.Z-z))<=Broadest && Known(b) is { } plan &&
            plan.Space.Concat(plan.Yard).Any(p=>p.X==x && p.Z==z) && Underway(b,plan))==true;
        // Its plan, or null when that is not here any more.
        Plan Known(Building b) { try { return Standing(b); } catch (InvalidOperationException) { return null; } }
        const int Broadest=48; // No house reaches further from its corner.
        // A villager has put the first part of it there, or taken the first bit of earth away.
        internal void Touched(Building house) { if (!house.Begun) Keep(house with {Begun=true}); }
    }
}
