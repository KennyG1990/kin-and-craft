using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #548. The click on a shared chest, before the game opens it. Whoever may not take from it can still put in what they hold in their hand, when their rank allows that.
    // Only the server does something here. The client has it too, because the server tells it which behaviours a block has.
    internal sealed class ChestGift : BlockBehavior
    {
        internal const string Name="kinandcraft.ChestGift";
        public ChestGift(Block block) : base(block) {}

        // Every kind of chest that the game opens for a click.
        internal static void Keep(ICoreServerAPI api)
        {
            foreach (var block in api.World.Blocks.Where(b=>b?.BlockBehaviors?.Any(x=>x is BlockBehaviorContainer)==true && !b.BlockBehaviors.Any(x=>x is ChestGift)))
                block.BlockBehaviors=block.BlockBehaviors.Prepend(new ChestGift(block)).ToArray();
        }

        public override bool OnBlockInteractStart(IWorldAccessor world,IPlayer who,BlockSelection at,ref EnumHandling handling)
        {
            if (world.Api is not ICoreServerAPI api || who is not IServerPlayer player || SharedChests.Shut(api,who,at?.Position) is not { } village ||
                world.BlockAccessor.GetBlockEntity(at.Position) is not BlockEntityGenericTypedContainer chest) return true; // The game goes on as always.
            handling=EnumHandling.PreventSubsequent;
            var hand=player.InventoryManager.ActiveHotbarSlot;
            if (hand?.Empty!=false || !village.May(who,Right.PutIn))
            {
                player.SendIngameError("villagechest",village.May(who,Right.PutIn) ? "Your rank does not let you open this chest. Click it with something in your hand to put that in." : "This chest belongs to everybody who lives here. Your rank does not let you use it.");
                return false;
            }
            var gift=hand.Itemstack.Clone(); int many=hand.StackSize;
            // Where some of it lies already first, so that one stack stays one stack.
            foreach (var slot in chest.Inventory.OrderBy(s=>s.Empty)) { if (hand.Empty) break; hand.TryPutInto(world,slot,hand.StackSize); }
            many-=hand.StackSize;
            if (many<=0) { player.SendIngameError("villagechest","There is no room for that in this chest."); return false; }
            hand.MarkDirty(); chest.MarkDirty();
            village.Brought(who,many/(double)System.Math.Max(1,gift.Collectible.MaxStackSize));
            player.SendMessage(Vintagestory.API.Config.GlobalConstants.GeneralChatGroup,$"You put {many} {gift.GetName()} into a chest of {village.Title}.",EnumChatType.Notification);
            return true;
        }
    }
}
