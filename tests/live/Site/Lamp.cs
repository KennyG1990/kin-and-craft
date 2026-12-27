using System;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageTestSite
{
    // #687. A guard with a burning torch in the other hand, beside a bed or in it.
    static class Lamp
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly BlockPos head = new(512054, 3, 512021, 0);

        internal static TextCommandResult Lie(IWorldAccessor world, bool lies)
        {
            var map = world.BlockAccessor;
            map.SetBlock(world.GetBlock(new AssetLocation("bed-wood-head-south")).Id, head);
            map.SetBlock(world.GetBlock(new AssetLocation("bed-wood-feet-south")).Id, head.SouthCopy());
            var guard = (EntityAgent)world.ClassRegistry.CreateEntity(world.GetEntityType(new AssetLocation("villagersample:resident-halvar")));
            guard.Pos.SetPos(head.X + 1.5, head.Y, head.Z + .5);
            world.SpawnEntity(guard);
            object Of(string name) => (guard.GetType().GetProperty(name, All) ?? guard.GetType().BaseType.GetProperty(name, All)).GetValue(guard);
            guard.GetType().GetMethod("Carrier", All).Invoke(guard, null);
            if (Of("OtherHand") is not ItemSlot hand) return TextCommandResult.Error("They have no other hand.");
            hand.Itemstack = new ItemStack(world.GetBlock(new AssetLocation("torch-basic-lit-up")));
            guard.GetType().GetMethod("Shown", All).Invoke(guard, new object[] { hand });
            // Without a village they have no bedtime and get up at once. So nobody thinks any more, as when an admin switches the villagers off.
            if (lies) { var now = guard.GetType().Assembly.GetType("VillageSample.Settings").GetProperty("Now", All | BindingFlags.Static).GetValue(null); now.GetType().GetProperty("Enabled").SetValue(now, false); }
            if (lies && !guard.TryMount(map.GetBlockEntity(head) as BlockEntityBed)) return TextCommandResult.Error("They do not lie down.");
            return TextCommandResult.Success($"Lamp {guard.EntityId}, in bed {Of("InBed")}.");
        }

        // What the game of the player sees of them.
        internal static TextCommandResult Shine(IWorldAccessor world, long id) => world.GetEntityById(id) is not EntityAgent who ? TextCommandResult.Error("Nobody there.") :
            TextCommandResult.Success($"Seen in bed {who.MountedOn is BlockEntityBed}, light {(who.LightHsv is { } light ? light[2] : 0)}.");
    }
}
