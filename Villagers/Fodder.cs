using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // How much dry grass lies in the trough. The animals first eat up what somebody else put in there. Where enough of them live nobody fills it any more.
        int InTrough(Workshop home,IPlayer owner) => home?.Places.TryGetValue("trough",out var full)==true && Animals(PenAt(new BlockPos(full.X,full.Y,full.Z,full.Dimension)),full.Dimension).Length>=Herd.Most ? Fodder.Full :
            home?.Places.TryGetValue("trough",out var at)!=true || Resident.Trough(api.World,new BlockPos(at.X,at.Y,at.Z,at.Dimension),owner) is not { } food || food[0].Empty ? 0 :
            food[0].Itemstack.Collectible.Code is { Domain: "game", Path: "drygrass" } ? food[0].StackSize : Fodder.Full;

        void Feed(Resident who,string duty,Workshop home,IPlayer owner)
        {
            var trade=Trade.All[duty];
            if (home==null || !trade.Keeps.All(k=>home.Places.ContainsKey(k.Place)))
            {
                var (places,problem)=who.Settle(duty,owner,Read().Centre,new Chosen(who.GetName(),home));
                if (places==null || !trade.Keeps.All(k=>places.ContainsKey(k.Place))) throw new InvalidOperationException(problem ?? "I have no trough for the animals");
                if (Settle(who,duty,places) is { } news) Say(owner,news);
                home=Read().Home(who.Read("identity"));
            }
            var hay=home.Places["supply"];
            if (ChestAt(hay,owner) is not { } chest) throw new InvalidOperationException($"I cannot open the chest at {Location(new BlockPos(hay.X,hay.Y,hay.Z,hay.Dimension))}");
            int load=Fodder.Load(InTrough(home,owner),CreativeConstruction ? Fodder.Full : Resident.Contents(chest).Where(s=>s.Code=="game:drygrass").Sum(s=>s.Count));
            if (load==0) throw new InvalidOperationException($"I need {Fodder.Portion} dry grass for the animals in the chest at {Location(new BlockPos(hay.X,hay.Y,hay.Z,hay.Dimension))}");
            who.StartErrand(duty,owner,new(hay,home.Places["trough"],Shelf.Hay,new[] {new Parcel("game:drygrass",load,"dry grass")}));
        }
    }

    public partial class Resident
    {
        internal static IInventory Trough(IWorldAccessor world,BlockPos p,IPlayer owner) =>
            MayHandle(world,p,owner) && world.BlockAccessor.GetBlockEntity(p) is BlockEntityTrough { Inventory: { PutLocked: false } food } ? food : null;
        // Chickens and hares eat out of a small one, and no hay fits in there.
        static bool ForHay(BlockEntityTrough trough) => trough.Api?.World.GetItem(new AssetLocation("game:drygrass")) is { } hay &&
            ItemSlotTrough.getContentConfig(trough.Api.World,(trough.Block as BlockTroughBase)?.contentConfigs,new DummySlot(new ItemStack(hay)))!=null;
        // What takes the things that somebody brings.
        internal static IInventory Takes(IWorldAccessor world,BlockPos p,IPlayer owner) => Storehouse(world,p,owner) ?? Trough(world,p,owner);
    }
}
