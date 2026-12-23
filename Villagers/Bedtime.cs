using System;
using System.Globalization;
using System.Linq;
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
        const int BedtimePacket = 52492;
        float bedPause, bedPatience = Soon;
        float? dawdle; // They do not all look for their way at once.
        bool ambientToBed;

        // The owner of the village decides when somebody goes to bed. How long they sleep is up to them.
        internal void AskBedtime(ICoreClientAPI api, double later) =>
            api.Network.SendEntityPacket(EntityId, BedtimePacket, BitConverter.GetBytes(later));

        public override void OnReceivedClientPacket(IServerPlayer player, int packetid, byte[] data)
        {
            base.OnReceivedClientPacket(player, packetid, data);
            if (packetid != BedtimePacket || data?.Length != sizeof(double) || !Alive || Api is not ICoreServerAPI server) return;
            double later = BitConverter.ToDouble(data);
            if (Math.Abs(later) is not (> 0 and <= 12) || Membership.For(server)?.Lodging(this)?.Terms.Owner != player.PlayerUID) return;
            Write("bedtime", Rest.At(Rest.Bedtime + later).Bedtime.ToString("R", CultureInfo.InvariantCulture));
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
            if (grant == null || Rest.Night(World.Calendar.TotalHours, World.Calendar.HoursPerDay, out _) < 0)
            {
                GetUp();
                return false;
            }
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
            if (ambientMoving || (bedPause -= dt) > 0 || authority.ResolveOwner() is not { } owner) return false;
            // The next try takes longer, for a bed that they cannot get to.
            bedPause = bedPatience;
            bedPatience = Math.Min(Late, bedPatience * 2);
            var terms = grant.Terms.Bed;
            var head = new BlockPos(terms.X, terms.Y, terms.Z, terms.Dimension);
            if (!authority.BedAvailable(owner, terms) || World.BlockAccessor.GetBlockEntity(head) is not BlockEntityBed bed) return false;
            if (Adjacent(head))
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
            if (Bedside(owner, head) == null) return false;
            StopAmbient();
            ambientOwner = owner;
            ambientLabel = "Walking to bed";
            ambientRoute = new PassageRoute { Site = head };
            ambientMoving = ambientToBed = true;
            return false;
        }
    }
}
