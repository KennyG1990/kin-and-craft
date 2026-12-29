using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        (object Line,HashSet<(int X,int Z)> Land) walled;

        // Whether a gate belongs to this village: it stands in its wall or beside its houses. In a village of a player also any other one around it, unless somebody
        // else has put up the winch. What a visitor has built beside a camp is theirs.
        internal bool OurGate(GateWinch winch) => Read() is { } v && OurGate(v,winch);
        bool OurGate(Register v,GateWinch winch) => SettlementLogic.InBounds(v.Estate,winch.Pos.dimension,winch.Pos.X,winch.Pos.Y,winch.Pos.Z,Ringwork.Outskirts) && ReferenceEquals(Villages.Of(api)?.At(new EntityPos(winch.Pos.X,winch.Pos.Y,winch.Pos.Z)),this) &&
            (!Alone && (winch.Maker=="" || v.Managed(winch.Maker)) || winch.Middle is { } gate && (WallGround.Contains(((int)Math.Floor(gate.X),(int)Math.Floor(gate.Z))) || Grounds(gate.AsBlockPos)));

        // What there is to do at a draw gate of the village, for somebody who has nothing else to do. Guards first.
        internal (GateWinch Winch,string Do)? GateWork(Resident who,IPlayer owner)
        {
            var all=GateWinch.All(api);
            if (all.Count==0 || Read() is not { } v) return null;
            long now=api.World.ElapsedMilliseconds; string id=who.Read("identity");
            Resident[] people=null;
            foreach (var winch in all.Where(w=>now>=w.Paused && (w.Keeper.Who==id || now>=w.Keeper.Until) && !who.Skips(w.Pos) && SettlementLogic.InBounds(v.Estate,w.Pos.dimension,w.Pos.X,w.Pos.Y,w.Pos.Z,Ringwork.Outskirts)).OrderBy(w=>who.Pos.SquareDistanceTo(w.Pos.X,w.Pos.Y,w.Pos.Z)))
            {
                if (!winch.Knows(owner) || winch.Middle is not { } gate || !OurGate(v,winch)) continue;
                people??=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && Ours(r)).ToArray();
                if (WallGround is var line && !ReferenceEquals(walled.Line,line)) walled=(line,Within(v));
                bool Out(Entity e)
                {
                    var at=((int)Math.Floor(e.Pos.X),(int)Math.Floor(e.Pos.Z));
                    if (walled.Land is { } land) return !land.Contains(at) && !line.Contains(at);
                    // A wall that a player has built. They are outside when the gate lies between them and the middle of the village.
                    double side=winch.Along ? (e.Pos.Z-gate.Z)*(v.Centre.Z+.5-gate.Z) : (e.Pos.X-gate.X)*(v.Centre.X+.5-gate.X);
                    return side<0;
                }
                double Nearest(IEnumerable<Entity> some,bool hunts=false) => some.Where(e=>e.Alive && e.Pos.Dimension==winch.Pos.dimension && Out(e)).Select(e=>hunts ? Danger.Off(e,gate) : e.Pos.DistanceTo(gate)).DefaultIfEmpty(double.MaxValue).Min();
                double foe=Nearest(roams,true), own=Math.Min(Nearest(people.Where(r=>!r.InBed)), // Whoever sleeps in a house outside does not want to come in.
                    Nearest(api.World.AllOnlinePlayers.Where(p=>p.Entity!=null && p.WorldData?.CurrentGameMode!=EnumGameMode.Spectator && Manages(v,p) && p.Entity.Pos.DistanceTo(gate)<=Gatekeeping.Close).Select(p=>p.Entity)));
                bool open=Gatekeeping.Open(api.World.Calendar.HourOfDay,foe,own);
                if (winch.Leaves(open,own<double.MaxValue,foe<=Gatekeeping.Close) || Gatekeeping.Next(open,winch.Up,winch.Down,winch.Barred,winch.Wants) is not { } next) continue;
                if (next=="wait" && winch.Slow) { winch.Trouble(); continue; } // Something stays below it. It comes down by itself when that is gone.
                bool alarm=foe<=Gatekeeping.Close;
                // Whoever is outside cannot get to the winch while the gate is shut, so somebody inside does it.
                if (Out(who) && !winch.Up && people.Any(r=>r!=who && !r.Guest && !r.InBed && !r.Helpless && !Out(r))) continue;
                if (!who.Guards)
                {
                    if (alarm && who.Pos.DistanceTo(gate)>foe) continue;
                    if (!alarm && people.Any(r=>r.Guards && r!=who && !r.Guest && !r.InBed && !r.Helpless && !r.Skips(winch.Pos) && !Out(r))) continue;
                }
                return (winch,next);
            }
            return null;
        }
    }

    public partial class Resident
    {
        (BlockPos To,int Times) winchWay;
        readonly Dictionary<BlockPos,long> winchLater=new(); // Those that they could not get to or use, and until when they leave them alone.
        internal bool Skips(BlockPos winch) => winchLater.TryGetValue(winch,out long until) && World.ElapsedMilliseconds<until;

        // True while they have something to do at a draw gate.
        bool AtTheGate(Membership village,IPlayer owner)
        {
            if (owner==null || village.GateWork(this,owner) is not { } work) return false;
            long now=World.ElapsedMilliseconds; var at=work.Winch.Pos; string id=Read("identity");
            bool Later(int seconds)
            {
                winchWay=default; winchLater[at.Copy()]=now+seconds*1000L;
                if (work.Winch.Keeper.Who==id) work.Winch.Keeper=default; // Somebody else may get there.
                return false;
            }
            if (World.Claims.TestAccess(owner,at,EnumBlockAccessFlags.Use)!=EnumWorldAccessResponse.Granted) return Later(180);
            // Not in the gateway, where the gate would wait for them.
            var spot=BlockFacing.HORIZONTALS.Select(f=>at.AddCopy(f)).Where(p=>Footing(p) && !work.Winch.Below(p)).OrderBy(p=>Pos.SquareDistanceTo(p.X+.5,p.Y,p.Z+.5)).FirstOrDefault();
            if (spot==null) return Later(180);
            string says=Gatekeeping.Says(work.Do);
            if (!AmbientAtTarget(spot))
            {
                winchWay=spot.Equals(winchWay.To) ? (spot,winchWay.Times+1) : (spot,1);
                if (winchWay.Times>4) return Later(180); // They do not get there.
                work.Winch.Keeper=(id,now+10000+(long)(1500*Pos.DistanceTo(spot.ToVec3d())));
                ambientOwner=owner; ambientVisitingPeer=false; ambientLabel=says; ambientRoute=new PassageRoute {Site=spot}; ambientMoving=true; ambientTravelTime=0;
                Write("ambient",""); Write("activity",ambientLabel);
                return true;
            }
            winchWay=default;
            work.Winch.Keeper=(id,now+15000);
            string wrong=work.Do switch
            {
                "unbar" => work.Winch.Bar(false,null,owner),
                "bar" => work.Winch.Bar(true,null,owner),
                "up" => work.Winch.Ask("up",owner),
                "down" => work.Winch.Ask("down",owner),
                _ => null
            };
            if (wrong!=null) return Later(60);
            if (work.Do is "up" or "crank") work.Winch.Crank(2.5f);
            Pos.Yaw=(float)Math.Atan2(at.X+.5-Pos.X,at.Z+.5-Pos.Z);
            Write("ambient",work.Do is "bar" or "unbar" ? "balanced-knock" : "balanced-pot-stir"); Write("activity",says);
            return true;
        }
    }
}
