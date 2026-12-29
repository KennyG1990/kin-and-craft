using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        // #713. Search real, permitted workplaces and reserve a real output chest.
        // Only the recipe inputs are private to this order. No shared chest is filled.
        bool FreeProduction => OurVillage?.CreativeConstruction==true;
        Trade Production(Trade trade) => FreeProduction && trade.Kind!="site" ? trade with {FreeInputs=true} : trade;

        ItemStack Ingredient(string code,int count)
        {
            var id=new AssetLocation(Codes.Full(code));
            if (World.GetItem(id) is { } item) return new ItemStack(item,count);
            if (World.GetBlock(id) is { Id: >0 } block) return new ItemStack(block,count);
            throw new InvalidOperationException($"Missing recipe input {code}");
        }

        void ProductionInputs(TradeBatch batch,Trade trade,OrderNote saved=null)
        {
            if (saved==null && !FreeProduction) return;
            batch.MaySupply=()=>FreeProduction;
            batch.Inputs=new InventoryGeneric(trade.Goods.Length,"kinandcraft-inputs",Api);
            for (int i=0;i<trade.Goods.Length;i++)
            {
                var g=trade.Goods[i];
                if (g.Count<=0) continue;
                // A restored batch only needs inputs it has yet to pick up. Everything
                // already gathered is in the real pack or the workstation.
                if (saved!=null && !Pending(batch,i)) continue;
                int count=g.Count;
                if (batch is PotterBatch pot && i==0) count=pot.IsFirebricks ? pot.Bricks : pot.Clay;
                if (batch is GlassBatch && i<2) count*=Glazing.Fires;
                if (batch is BakerBatch && i==0) count=Bread.Oven;
                var stack=Ingredient(g.Code,count);
                if (g.Holds=="waterportion")
                    ((BlockLiquidContainerBase)stack.Block).SetContent(stack,Ingredient(g.Holds,Bread.Litre*Bread.Oven));
                batch.Inputs[i].Itemstack=stack;
            }
        }

        // Only supply production parcels. Deliveries, purchases, hunts and hauling
        // between chests always move real stock.
        static bool ProductionParcel(string makes,string whose,Parcel[] goods)
        {
            if (whose==VillageSample.Shelf.Hay) return goods.All(g=>g.Code=="game:drygrass");
            if (whose!=null || makes==null) return false;
            if (makes==Garden.Work) return goods.All(g=>g.Code.StartsWith("game:seeds-",StringComparison.Ordinal) || g.Code==Codes.Full(Garden.Tool));
            if (makes==Coal.Order) return goods.All(g=>g.Code is "game:soil-medium-none" or "game:firewood" or "game:drygrass" or "game:firestarter");
            if (Handwork.With(makes,goods.Select(g=>Codes.Short(g.Code))) is not { } work) return false;
            return goods.All(g=>work.From.Any(f=>Codes.Full(f.Code)==g.Code));
        }

        IInventory Ingredients(Parcel[] goods)
        {
            var inputs=new InventoryGeneric(goods.Length,"kinandcraft-parcel",Api);
            for (int i=0;i<goods.Length;i++) inputs[i].Itemstack=Ingredient(goods[i].Code,goods[i].Count);
            return inputs;
        }

        ItemSlot[] ProductionTools(IInventory chest,Handwork.Work work)
        {
            if (!FreeProduction || work.Tools.Length==0 || chest==null) return Tools(chest,work);
            var tools=new InventoryGeneric(work.Tools.Length,"kinandcraft-tools",Api);
            for (int i=0;i<work.Tools.Length;i++)
            {
                var item=World.Items.FirstOrDefault(t=>t?.Code?.Domain=="game" && t.Tool is { } kind &&
                    kind.ToString().Equals(work.Tools[i],StringComparison.OrdinalIgnoreCase) && t.Durability>work.Wear);
                if (item==null) return null;
                tools[i].Itemstack=new ItemStack(item);
            }
            return tools.ToArray();
        }

        static bool Pending(TradeBatch batch,int i) => batch switch
        {
            SmithBatch when i==7 => batch.Stage!="deposit",
            SmithBatch when i==6 => batch.Stage is "gather" or "smelt" or "cast" or "equip",
            ArboristBatch => batch.Stage=="equip",
            GlassBatch when i==4 => batch.Stage=="take_bricks",
            GlassBatch => batch.Stage is "take_bricks" or "craft_base" or "craft_chimney" or "place_base" or "place_chimney" or "gather",
            _ => batch.Stage=="gather"
        };

        void RestoreInputs(TradeBatch batch,OrderNote saved)
        {
            var trade=batch switch
            {
                SmithBatch smith=>Equipped(batch.Pack,smith.Makes),
                PotterBatch {IsFirebricks:true} pot=>Firebricks.KilnTrade(pot.Bricks),
                GlassBatch {Replacement:true}=>Rebuild,
                _=>Trade.All[saved.Duty]
            };
            ProductionInputs(batch,trade,saved);
            if (batch is BakerBatch baker && batch.Stage=="gather") baker.Working=batch.Inputs[1].Itemstack;
            if (batch is ArboristBatch tree && batch.Stage=="equip") tree.Axe=batch.Inputs[0].Itemstack;
        }
    }
}
