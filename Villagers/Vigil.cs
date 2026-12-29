using System;
using System.Linq;

namespace VillageSample
{
    // #501. People do what they need, and sometimes what they have to do comes first. A guard who is alone stays up after something
    // went for one of them, and whoever has somebody to take over waits for them. It costs them something, and it has an end.
    internal sealed partial class Membership
    {
        // Something went for one of them. By day it only counts when somebody was hurt.
        internal void Attacked(bool hurt)
        {
            if (!hurt && !Watch.Dark(Hour%Day*24/Day)) return;
            foreach (var guard in api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Guards && Ours(r))) guard.Uneasy=Hour;
        }

        void StayUp(Resident guard)
        {
            guard.Wait(false);
            var own=guard.Nature.Rest(guard.Read("identity"));
            if (guard.Awake>=Watch.Drops) guard.Dropped=Watch.NightOf(Hour*24/Day,own);
            // Whoever manages the village may have set their bedtime. That counts.
            long night=guard.Read("bedtime")!="" ? -1 : Watch.Vigil(Hour*24/Day,(Breach!=null ? Hour : guard.Uneasy)*24/Day,own,guard.Vigil,guard.Awake,guard.Dropped);
            if (night>=0 && night!=guard.Vigil && Read() is { } v) Tell(v,$"{v.Name}: {guard.GetName()} stays up tonight and keeps watch.");
            if (night>=0) guard.Vigil=night;
            guard.Write("watch",night>=0 ? "night" : "");
            guard.OnDuty(night>=0 ? guard.Weary ? "worn" : "alone" : "");
        }
    }

    public partial class Resident
    {
        // When something last went for somebody here, in hours of the world, and for which night they stayed up last.
        internal double Uneasy { get => Attributes.GetDouble(Key+"uneasy",-1e6); set => Attributes.SetDouble(Key+"uneasy",value); }
        internal long Vigil { get => Attributes.GetLong(Key+"vigil",-1); set => Attributes.SetLong(Key+"vigil",value); }
        internal long Dropped { get => Attributes.GetLong(Key+"dropped",long.MinValue); set => Attributes.SetLong(Key+"dropped",value); }
        // How long they have been awake, in hours of a day of 24, less what they have slept since.
        internal double Awake { get => Attributes.GetDouble(Key+"awake"); private set => Attributes.SetDouble(Key+"awake",value); }
        internal bool Weary => Guards && Awake>=Watch.Worn;
        internal bool Stays { get; private set; } // For whoever takes over from them.
        // Whether it is their time of sleep, now or soon.
        internal bool Due => World.Calendar is var c && (Rest.Night(c.TotalHours,c.HoursPerDay,out _)>=0 || Rest.Night(c.TotalHours+Watch.Soon*c.HoursPerDay/24,c.HoursPerDay,out _)>=0);
        // Whoever waited gets their sleep after it, until this hour, also when somebody has set their bedtime.
        internal double Relieved { get => Attributes.GetDouble(Key+"relieved"); private set => Attributes.SetDouble(Key+"relieved",value); }

        long tired;
        internal void Tire()
        {
            double hour=World.Calendar.TotalHours, since=Attributes.GetDouble(Key+"tired",hour), hours=Math.Max(0,hour-since)*24/World.Calendar.HoursPerDay;
            // Nobody knows what was while the land was not loaded. But a night in which the players sleep takes only seconds.
            if (tired==0 || World.ElapsedMilliseconds-tired>90000) hours=Math.Min(1,hours);
            tired=World.ElapsedMilliseconds;
            Attributes.SetDouble(Key+"tired",hour);
            double day=World.Calendar.HoursPerDay;
            // Of a night that somebody stays up for the others they get nothing. In half a day they took turns.
            Awake=hours>=Watch.Hurry && (!Stays || hours>=12) && !InBed ? Watch.Jump(Awake,since*24/day,hour*24/day,h=>Rest.Night(h*day/24,day,out _)>=0) : Watch.Awake(Awake,hours,InBed);
        }

        internal void Wait(bool nobody)
        {
            Stays=nobody && !InBed && Awake<Watch.Drops;
            double hour=World.Calendar.TotalHours, day=World.Calendar.HoursPerDay, wake=0;
            bool night=Stays && OwnHours.Night(hour,day,out wake)>=0;
            if (night && Read("bedtime")!="" && hour>=Relieved) Relieved=wake+Watch.Late*day/24;
            OnDuty(night ? "relief" : "");
        }

        internal void OnDuty(string duty) { if (Read("duty")!=duty) Write("duty",duty); }
    }
}
