using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        Deed[] sales;
        internal Deed[] Sales => sales??=LandSale.Read(save.GetData(Kept("bought")));

        internal static ItemSlot[] Purse(IPlayer who) => new[] {"hotbar","backpack"}.Select(n=>who.InventoryManager?.GetOwnInventory(n)).Where(i=>i!=null).SelectMany(i=>i).Where(s=>s?.Itemstack?.Collectible?.Code?.ToString()==LandSale.Money).ToArray();
        internal static int Money(IPlayer who) => Purse(who).Sum(s=>s.StackSize);

        // Null when the plot is theirs from now on, or why not. Nobody pays for a plot that they do not get. Two players who want the same one come one after the other.
        string Buy(Register v,IPlayer who,int[] at)
        {
            if (!May(v,who,Right.Land)) return "buyer";
            if (at is not { Length: 2 } || Villages.Of(api) is not { } all) return "apart";
            var plot=(X:at[0],Z:at[1]); int bought=Sales.Length, price=LandSale.Price(bought);
            if (LandSale.Refuses(v.Estate,plot,all.Lands(this),bought) is { } no) return no;
            if (api.World.BlockAccessor.GetMapChunkAtBlockPos(new BlockPos(plot.X*Estate.Size,v.Centre.Y,plot.Z*Estate.Size,v.Centre.Dimension))==null) return "unseen";
            if (Claimed(v,plot)) return "claimed";
            bool free=who.WorldData.CurrentGameMode==EnumGameMode.Creative;
            var purse=Purse(who);
            if (!free && purse.Sum(s=>s.StackSize)<price) return "money";
            int left=free ? 0 : price;
            foreach (var slot in purse) { if (left==0) break; int n=Math.Min(left,slot.StackSize); slot.TakeOut(n); slot.MarkDirty(); left-=n; }
            sales=Sales.Append(new Deed(plot.X,plot.Z,free ? 0 : price,who.PlayerName,Hour)).ToArray();
            save.StoreData(Kept("bought"),LandSale.Save(sales));
            Store(v,v with {Plots=v.Estate.With(plot).Kept});
            blocksChanged=true;
            nextHouse=Math.Min(nextHouse,Hour+.25); sheltered.Clear(); // What had no place can have one now.
            api.Logger.Notification("Village: {0} has bought land for {1}, for {2} rusty gears. It has {3} plots now.",who.PlayerName,v.Name,free ? 0 : price,v.Estate.Plots.Count+1);
            return null;
        }
    }
}
