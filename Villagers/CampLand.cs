using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // The game counts a bed as a way through, like a door, so somebody could lie down in the bed of a villager. Both sides ask
    // this, because a player sees at once what they do.
    internal static class CampBeds
    {
        internal static void Keep(ICoreAPI api) => api.Event.OnTestBlockAccess+=(IPlayer who,BlockSelection at,EnumBlockAccessFlags what,ref string claimant,EnumWorldAccessResponse said)=>
        {
            if (said!=EnumWorldAccessResponse.Granted || what!=EnumBlockAccessFlags.Use || who==null || api.World.BlockAccessor.GetBlock(at.Position) is not BlockBed ||
                api.World.Claims.Get(at.Position)?.FirstOrDefault(c=>c.OwnedByPlayerUid?.StartsWith(Founder.Itself,StringComparison.Ordinal)==true) is not { } land ||
                land.TestPlayerAccess(who,what)!=EnumPlayerAccessResult.Denied) return said;
            claimant=land.LastKnownOwnerName;
            return EnumWorldAccessResponse.LandClaimed;
        };
    }

    // #295. The chests, beds and houses of a village that belongs to nobody are safe from strangers, as land is that a player
    // has claimed. The game keeps to it by itself, also for what other mods do. Everybody may walk through the doors, and
    // what lies around the houses is free. The village itself acts with the rights of the one it is claimed for.
    internal sealed partial class Membership
    {
        const int FromFire=10; // Blocks from the fire to the farthest bed of a camp.
        string guarded; // What was claimed when somebody last looked.

        // Each second. It is only written down again when there is something new.
        internal void KeepSafe()
        {
            if (Read() is not { } v || !v.Owner.StartsWith(Founder.Itself,StringComparison.Ordinal)) return;
            var land=Settings.Now.CampsAreSafe && Folk>0 ? Guarded(v) : Array.Empty<Cuboidi>();
            string now=v.Name+string.Concat(land.Select(a=>$"|{a.X1},{a.Y1},{a.Z1},{a.X2},{a.Y2},{a.Z2}"));
            if (now==guarded) return;
            var before=api.World.Claims.All.Where(c=>c.OwnedByPlayerUid==v.Owner).ToArray();
            // After a start of the server it is still there.
            if (!(land.Length==0 ? before.Length==0 : before.Length==1 && before[0].LastKnownOwnerName==v.Name && before[0].AllowTraverseEveryone &&
                before[0].Areas.Count==land.Length && before[0].Areas.Zip(land).All(a=>a.First.Equals(a.Second))))
            {
                foreach (var old in before) api.World.Claims.Remove(old);
                if (land.Length>0) api.World.Claims.Add(new() {OwnedByPlayerUid=v.Owner, LastKnownOwnerName=v.Name, Description=v.Name, ProtectionLevel=1, AllowTraverseEveryone=true, Areas=land.ToList()});
            }
            guarded=now;
        }

        // #343. Whoever has nothing to do looks for another place than this, so that the builder has room. In a house that gets one more
        // room they go on living.
        internal bool BuildingSite(BlockPos at) => (Read()?.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Room && !b.Done && b.Was==null && !b.Razes && b.At.Dimension==at.dimension).Any(b=>
        {
            try { return Drawn(b).Beside(at.X,at.Z); }
            catch (InvalidOperationException) { return false; } // Its plan is not here any more.
        });

        // #479. In a house or right beside it, whether it stands, is being built or gets another room.
        internal bool AtBuilding(BlockPos at) => (Read()?.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Room && b.At.Dimension==at.dimension).Any(b=>
        {
            try { return Drawn(b).Beside(at.X,at.Z); }
            catch (InvalidOperationException) { return false; }
        });

        // What stands here belongs to the camp. What a visitor puts down beside it does not.
        internal bool Grounds(BlockPos at) => Read() is { } v && at.dimension==v.Centre.Dimension && Guarded(v).Any(c=>at.X>=c.X1 && at.X<c.X2 && at.Y>=c.Y1 && at.Y<c.Y2 && at.Z>=c.Z1 && at.Z<c.Z2);

        // The camp around the fire, and each house with one block around it, from the moment somebody plans it.
        // The game asks for it each time that somebody uses a chest, so it is only worked out again when the village has changed.
        (Register Of,Cuboidi[] Land) keeps;
        Cuboidi[] Guarded(Register v)
        {
            if (ReferenceEquals(keeps.Of,v)) return keeps.Land;
            var c=v.Centre;
            var camp=new Cuboidi(c.X-FromFire,c.Y-3,c.Z-FromFire,c.X+FromFire+1,c.Y+5,c.Z+FromFire+1);
            var land=(v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Room).Select(b=>
            {
                try { var plan=Standing(b); return new Cuboidi(plan.Corner.X-1,plan.Corner.Y-2,plan.Corner.Z-1,plan.Corner.X+plan.Wide+1,plan.Corner.Y+plan.High+1,plan.Corner.Z+plan.Deep+1); }
                catch (InvalidOperationException) { return null; } // Its plan is not here any more.
            }).Where(a=>a!=null).Prepend(camp).ToArray();
            keeps=(v,land);
            return land;
        }
    }
}
