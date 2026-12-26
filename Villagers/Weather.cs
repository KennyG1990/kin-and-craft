using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #266. Rain and snow put out a fire under the open sky. What is in it stays, but it doesn't catch again by itself.
    // So villagers look at the sky before they light one, and light it again when the rain came anyway.
    public partial class Resident
    {
        const double Drizzle=.04; // From here on the game cools a fire.

        // Whether it rains into this cell now or within some hours. Nothing falls through a roof.
        bool Wet(BlockPos p,double hours)
        {
            if (World.BlockAccessor.GetRainMapHeightAt(p.X,p.Z)>p.Y) return false;
            var sky=Api.ModLoader.GetModSystem<WeatherSystemBase>();
            double now=World.Calendar.TotalDays, day=World.Calendar.HoursPerDay;
            for (double h=0;h<hours+.25;h+=.25)
                if (sky.GetPrecipitation(p.X+.5,p.Y+.5,p.Z+.5,now+h/day)>Drizzle) return true;
            return false;
        }

        // How many hours pass in the village during so many seconds of work.
        double HoursOf(float seconds) => seconds*World.Calendar.SpeedOfTime*World.Calendar.CalendarSpeedMul/3600;

        // False while they wait for dry weather that lasts long enough. They sleep at night, and come back to it.
        bool Dry(Execution a,BlockPos fire,double hours)
        {
            if (!Wet(fire,hours))
            {
                // What comes after a long wait gets its own time.
                if (a.Rained && a.Time>60) { CloseStep(a); return false; }
                a.Rained=false;
                return true;
            }
            a.Rained=true;
            a.Kindling=null;
            Write("activity",Waiting);
            RecheckFiring(a);
            return false;
        }
        // True while they wait until a storm is over, before they begin what cannot be left alone for so long.
        bool StormNear(Execution a,float seconds,string what)
        {
            bool near=Danger.Due(Api,HoursOf(seconds));
            if (near) Write("activity","Waiting until the storm is over before I "+what);
            if (near) RecheckFiring(a);
            else if (a.Rained && a.Time>60) CloseStep(a);
            else return a.Rained=false;
            return a.Rained=true;
        }
        internal const string Waiting="Waiting for dry weather. A roof would keep the rain off my fire";

        // False while the fire is out. Taking the firestarter to it needs four seconds, as the first time.
        bool Burns(Execution a,BlockPos fire,bool burning,double hours,System.Action light,bool again=true)
        {
            if (burning) { a.Kindling=null; return true; }
            if (!Dry(a,fire,hours)) return false;
            a.Kindling??=a.Time;
            Write("activity",again ? "Lighting the fire again after the rain" : "Lighting the fire");
            if (a.Time-a.Kindling<4) return false;
            a.Kindling=null;
            light();
            return true;
        }

        // The same for a firepit. It has to have some fuel left.
        bool FirepitBurns(Execution a,BlockEntityFirepit pit,float seconds,System.Action wear,bool again=true)
        {
            bool burning=pit.IsBurning || pit.IsSmoldering && !pit.fuelSlot.Empty;
            if (!burning && pit.fuelSlot.Empty)
                throw new InvalidOperationException($"The fire at {Membership.DisplayLocation(World,pit.Pos)} went out and has no fuel left. Please put some into it");
            return Burns(a,pit.Pos,burning,HoursOf(seconds),()=>
            {
                wear();
                pit.canIgniteFuel=true;
                pit.igniteFuel();
                if (!pit.IsBurning) throw new InvalidOperationException("The fire does not catch");
                pit.MarkDirty(true);
                Carrier().storeInv();
            },again);
        }
    }
}
