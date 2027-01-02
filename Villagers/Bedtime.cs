using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // The agreement that gives somebody their bed.
        internal Grant Lodging(Resident who) => Read()?.Active(who.Read("identity"), Hour);
    }

    // #171. Villagers without work also go to bed at their own hour. The simulation only sends those who have an order.
    public partial class Resident
    {
        const string Idle = "idle", Lying = "balanced-lie";
        const float Soon = 5, Late = 300, Dawdle = 20;
        const int BedtimePacket = 52492, DayPacket = 52494;
        float bedPause, bedPatience = Soon;
        float? dawdle; // They do not all look for their way at once.
        bool ambientToBed;

        // Whoever manages the village decides when somebody goes to bed. How long they sleep is up to them.
        internal void AskBedtime(ICoreClientAPI api, double later) =>
            api.Network.SendEntityPacket(EntityId, BedtimePacket, BitConverter.GetBytes(later));

        // #546. The whole day. An empty one: they live as they like again.
        internal void AskDay(ICoreClientAPI api, string day) => api.Network.SendEntityPacket(EntityId, DayPacket, Encoding.ASCII.GetBytes(day ?? ""));

        void SetDay(IServerPlayer player, byte[] data)
        {
            if (data?.Length is not (null or 0 or Timetable.Hours) || !Alive || OurVillage is not { } village || village.Lodging(this) == null || !village.May(player,Right.Days)) return;
            var day = Timetable.Read(Encoding.ASCII.GetString(data ?? Array.Empty<byte>()));
            if (day == null && data?.Length > 0) return;
            Write("timetable", day?.Text ?? "");
            Write("bedtime", "");
            bedPause = 0;
            bedPatience = Soon;
        }

        public override void OnReceivedClientPacket(IServerPlayer player, int packetid, byte[] data)
        {
            base.OnReceivedClientPacket(player, packetid, data);
            if (packetid == DayPacket && Api is ICoreServerAPI) { SetDay(player, data); return; }
            if (packetid != BedtimePacket || data?.Length != sizeof(double) || !Alive || Api is not ICoreServerAPI server) return;
            double later = BitConverter.ToDouble(data);
            if (Math.Abs(later) is not (> 0 and <= 12) || OurVillage is not { } village || village.Lodging(this) == null || !village.May(player,Right.Days)) return;
            if (Day is { } set) Write("timetable", (set.Shift(Math.Sign(later)) ?? set).Text);
            else Write("bedtime", OwnHours.At(OwnHours.Bedtime + later).Bedtime.ToString("R", CultureInfo.InvariantCulture));
            bedPause = 0;
            bedPatience = Soon;
        }

        // The nearest place beside the bed that they can walk to.
        BlockPos Bedside(IPlayer owner, BlockPos head) =>
            Look(owner, Pos.AsBlockPos, new[] { head }).Ways.To(Faces(head)) is { } way ? At(way[^1].At) : null;

        // It is morning, or there is something to do.
        internal void GetUp()
        {
            bedPatience = Soon;
            bedPause = dawdle ??= Dawdle * TraitList.Draw(Read("identity"), "dawdle").NextSingle();
            if (Attributes.GetString(Key + "sleep") != Idle) return;
            ReleaseBed();
            if (MountedOn != null) return;
            Attributes.RemoveAttribute(Key + "sleep");
            Write("ambient", "");
            Write("activity", "Awake");
            Write("bedLeft", World.Calendar.TotalHours.ToString("R", CultureInfo.InvariantCulture));
        }

        const long Hurried = 90000;
        (long Number, double Hour, long Since) evening = (-1, 0, 0);

        // Time runs fast while the player sleeps. Then a night can pass before they get to their bed.
        void Evening(long night)
        {
            if (evening.Number != night) evening = (night, World.Calendar.TotalHours, World.ElapsedMilliseconds);
        }

        // #186. In the morning the simulation hears about the night, and they have new energy. Half a night is enough.
        void Rested(Membership authority, Site bed)
        {
            var (number, hour, since) = evening;
            evening.Number = -1;
            if (Attributes.GetDouble(Key + "slept", -1) >= 0) return;
            double half = Rest.Length * World.Calendar.HoursPerDay / 48;
            if (Attributes.GetString(Key + "sleep") == Idle &&
                double.TryParse(Read("bedEntered"), NumberStyles.Float, CultureInfo.InvariantCulture, out double entered) &&
                World.Calendar.TotalHours - entered >= half)
                Attributes.SetDouble(Key + "slept", entered);
            else if (number >= 0 && World.Calendar.TotalHours - hour >= half && World.ElapsedMilliseconds - since < Hurried && authority.ResolveOwner() is { } owner &&
                authority.BedAvailable(owner, bed, MountedOn == null ? null : this))
                Attributes.SetDouble(Key + "slept", hour);
        }

        Task<int> nightCall;
        float nightPause;
        int nightFailures;

        // Nothing else begins until the answer is there. True as long as that takes.
        bool TellNight(float dt, Membership authority)
        {
            double entered = Attributes.GetDouble(Key + "slept", -1);
            if (nightCall == null)
            {
                if (entered < 0 || (nightPause -= dt) > 0 || action != null || OpenOrder != null || Read("unsettled") != "" || Assigned || !Society.Installed) return false;
                long night = Rest.Night(entered, World.Calendar.HoursPerDay, out double wake);
                if (night < 0 || authority?.Lodging(this) is not { } grant || !grant.Terms.Nights || !grant.Current(entered))
                {
                    Attributes.RemoveAttribute(Key + "slept");
                    return false;
                }
                string save = World.SavegameIdentifier, person = Read("identity");
                var view = new WorkSurvey(grant, new[] { new WorkSite("bed", grant.Terms.Bed, 1, true, false) }, entered, night, wake);
                nightCall = Task.Run(() => Society.ResidentClock.Slept(save, person, view));
            }
            if (!nightCall.IsCompleted) return true;
            if (nightCall.IsCompletedSuccessfully)
            {
                Stat("energy", nightCall.Result);
                Stat("rests", Stat("rests") + 1);
                Attributes.RemoveAttribute(Key + "slept");
                nightFailures = 0;
            }
            else
            {
                // It must not keep them from their work for ever.
                if (++nightFailures >= 5)
                {
                    Attributes.RemoveAttribute(Key + "slept");
                    nightFailures = 0;
                }
                World.Logger.Warning("A night of {0} does not count yet: {1}", GetName(), nightCall.Exception?.GetBaseException().Message);
                nightPause = 60;
            }
            nightCall = null;
            return false;
        }

        internal bool InBed => MountedOn is BlockEntityBed;

        // True while they sleep.
        bool BedTime(float dt, Membership authority)
        {
            // Somebody without work who is in bed sleeps, also when the game put them back there after loading.
            if (MountedOn is BlockEntityBed && Attributes.GetString(Key + "sleep") != Idle)
            {
                Attributes.SetString(Key + "sleep", Idle);
                Write("activity", "Sleeping");
            }
            var grant = authority?.Lodging(this);
            long night = Rest.Night(World.Calendar.TotalHours, World.Calendar.HoursPerDay, out _);
            if (grant == null || night < 0)
            {
                if (grant != null) Rested(authority, grant.Terms.Bed);
                GetUp();
                return false;
            }
            if (Stays && MountedOn is not BlockEntityBed) return false; // #501
            Evening(night);
            if (MountedOn is BlockEntityBed)
            {
                if (Read("ambient") != Lying) Write("ambient", Lying);
                return true;
            }
            if (Attributes.GetString(Key + "sleep") == Idle)
            {
                // The game took them out of bed: it broke, or there is a storm.
                Attributes.RemoveAttribute(Key + "sleep");
                StopAmbient();
                Write("activity", "Awake");
            }
            CheckWayWake();
            if (ambientMoving || (bedPause -= dt) > 0 || authority.ResolveOwner() is not { } owner) return false;
            // #593. Whoever is the last one up shuts the gate first.
            if (!Guest && !ambientToBed && AtTheGate(authority, owner)) { bedPause = 1.5f; return true; }
            var terms = grant.Terms.Bed;
            var head = new BlockPos(terms.X, terms.Y, terms.Z, terms.Dimension);
            // #933. Not past something that shoots, unless it is only a few steps to a closed room.
            if (authority.UnderFire(Pos.XYZ, head) && !(head.DistanceTo(Pos.AsBlockPos) <= Dodge && Safe(Api.ModLoader.GetModSystem<RoomRegistry>()?.GetRoomForPosition(head), null)))
            {
                bedPause = 5;
                return false;
            }
            // The next try takes longer, for a bed that they cannot get to.
            bedPause = bedPatience;
            bedPatience = Math.Min(Late, bedPatience * 2);
            if (!authority.BedAvailable(owner, terms) || World.BlockAccessor.GetBlockEntity(head) is not BlockEntityBed bed) return false;
            if (BesideBed(head))
            {
                StopAmbient();
                Attributes.SetString(Key + "sleep", Idle);
                if (!TryMount(bed))
                {
                    Attributes.RemoveAttribute(Key + "sleep");
                    return false;
                }
                bed.MarkDirty(true);
                Write("ambient", Lying);
                Write("activity", "Sleeping");
                Write("bedEntered", World.Calendar.TotalHours.ToString("R", CultureInfo.InvariantCulture));
                return true;
            }
            if (Bedside(owner, head) == null)
            {
                var p = Pos.AsBlockPos;
                wayMemory.Fail(Environment.TickCount64, p.X, p.Y, p.Z);
                return false;
            }
            StopAmbient();
            ambientOwner = owner;
            ambientLabel = "Walking to bed";
            ambientRoute = new PassageRoute { Site = head };
            ambientMoving = ambientToBed = true;
            return false;
        }
    }
}
