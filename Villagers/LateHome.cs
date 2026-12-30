using System;
using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // Somebody stands outside while a draw gate of the village is shut, and somebody who is awake inside can open it for them. (#593)
        internal bool LockedOut(Resident who)
        {
            var all=GateWinch.All(api);
            if (all.Count==0 || Read() is not { } v) return false;
            if (WallGround is var line && !ReferenceEquals(walled.Line,line)) walled=(line,Within(v));
            foreach (var winch in all)
            {
                if (winch.Up || winch.Middle is not { } gate || winch.Pos.dimension!=who.Pos.Dimension || !OurGate(v,winch)) continue;
                bool Out(Resident r)
                {
                    var at=((int)Math.Floor(r.Pos.X),(int)Math.Floor(r.Pos.Z));
                    if (walled.Land is { } land) return !land.Contains(at) && !line.Contains(at);
                    return (winch.Along ? (r.Pos.Z-gate.Z)*(v.Centre.Z+.5-gate.Z) : (r.Pos.X-gate.X)*(v.Centre.X+.5-gate.X))<0;
                }
                if (Out(who) && api.World.LoadedEntities.Values.OfType<Resident>().Any(r=>r!=who && r.Alive && !r.Guest && !r.InBed && !r.Helpless && !r.Skips(winch.Pos) && Ours(r) && !Out(r))) return true;
            }
            return false;
        }
    }

    public partial class Resident
    {
        const long Knocks=240000; // So long they wait for somebody to open. Nobody stays outside all night when nobody comes.
        long knocking;

        // Whoever comes home late does not climb over the wall of their own village like somebody in a pit.
        bool WaitsForGate(Membership village)
        {
            if (Guest || !village.LockedOut(this)) { knocking=0; return false; }
            long now=World.ElapsedMilliseconds;
            if (knocking==0) knocking=now;
            return now-knocking<Knocks;
        }
    }
}
