using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        static string SmithCode(ItemSlot slot)=>slot.Itemstack?.Collectible.Code.ToString();
        const string Nuggets="nugget-nativecopper", Bits="metalbit-copper"; // Both melt to the same copper.
        static string Copper(ItemSlot slot) => SmithCode(slot)=="game:"+Bits ? Bits : Nuggets;
        static void RequireGoods(ItemSlot slot,string code,int count=1)
        {
            VerifySmith(SmithCode(slot)=="game:"+code && slot.StackSize>=count,"Missing "+code);
        }
        void TransferGoods(ItemSlot from,ItemSlot to,int count=1)
        {
            var code=SmithCode(from);
            VerifySmith(!from.Empty && from.StackSize>=count && to.Empty && from.TryPutInto(World,to,count)==count &&
                SmithCode(to)==code && to.StackSize==count,"Cannot move "+code);
            from.MarkDirty();
            to.MarkDirty();
        }
        void UseTool(ItemSlot slot,string code)
        {
            RequireGoods(slot,code);
            var tool=slot.Itemstack.Collectible;
            int before=tool.GetRemainingDurability(slot.Itemstack);
            VerifySmith(before>1,"Replace worn "+code);
            tool.DamageItem(World,this,slot,1);
            VerifySmith(!slot.Empty && tool.GetRemainingDurability(slot.Itemstack)==before-1,"Unconfirmed wear "+code);
            slot.MarkDirty();
        }

        bool WorkSmith(Execution a,SmithBatch b,IPlayer who)
        {
            var pack=b.Pack;
            var box=Storehouse(World,a.Site,who);
            switch (b.Stage)
            {
                case "gather":
                    Write("activity","Collecting firewood, charcoal and copper");
                    if (a.Time<2) return false;
                    string[] codes={"firewood","charcoal",Copper(box[b.Slots[2]]),"firestarter","tongs","crucible-blue-fired"};
                    int[] counts={1,10,20,1,1,1};
                    int needed=pack[3].Empty ? 6 : 3;
                    for(int i=0;i<needed;i++) RequireGoods(box[b.Slots[i]],codes[i],counts[i]);
                    for(int i=0;i<needed;i++) TransferGoods(box[b.Slots[i]],pack[i],counts[i]);
                    break;
                case "smelt": return SmeltCopper(a,b);
                case "cast": return CastCopper(b);
                case "equip":
                    Write("activity","Taking the workshop hammer");
                    if (a.Time<1) return false;
                    var hammer=box[b.Slots[6]];
                    RequireGoods(hammer,"hammer-copper");
                    VerifySmith(hammer.Itemstack.Collectible.GetRemainingDurability(hammer.Itemstack)>b.Makes.Uses,
                        "Need a serviceable smith hammer");
                    TransferGoods(hammer,pack[0]);
                    break;
                case "heat": return HeatCopper(a,b);
                case "shape": return StrikeCopper(b);
                case "haft":
                    Write("activity","Fitting the copper head to a handle");
                    if (a.Time<2) return false;
                    FitHandle(b.Makes,pack,box[b.Slots[6]],box[b.Slots[7]],who);
                    break;
                case "deposit":
                    Write("activity","Storing the new "+b.Makes.Called);
                    if (a.Time<1) return false;
                    RequireGoods(pack[2],b.Makes.Tool);
                    var destination=box.FirstOrDefault(s=>s.Empty && s.CanTakeFrom(pack[2]));
                    VerifySmith(destination!=null,"Need a free hammer slot");
                    TransferGoods(pack[2],destination);
                    break;
                default: throw new InvalidOperationException("Unexpected operation");
            }
            World.BlockAccessor.GetBlockEntity(a.Site).MarkDirty(true);
            return true;
        }

        bool SmeltCopper(Execution a,SmithBatch b)
        {
            var pit=(BlockEntityFirepit)b.Stations[1];
            var pack=b.Pack;
            if (b.Part==0 && StormNear(a,240,"melt copper")) return false;
            if (b.Part<2 && !Dry(a,pit.Pos,HoursOf(120))) return false;
            if (b.Part==0)
            {
                VerifySmith(!pit.IsBurning && !pit.IsSmoldering && pit.Inventory.All(s=>s.Empty),"Need a cold empty hearth");
                RequireGoods(pack[5],"crucible-blue-fired");
                RequireGoods(pack[2],Copper(pack[2]),20);
                RequireGoods(pack[0],"firewood");
                RequireGoods(pack[1],"charcoal",10);
                TransferGoods(pack[5],pit.inputSlot);
                TransferGoods(pack[2],pit.Inventory[3],20);
                TransferGoods(pack[0],pit.fuelSlot);
                VerifySmith(pit.canSmeltInput(),"Invalid copper charge");
                pit.MarkDirty(true);
                Write("activity","Lighting firewood under the crucible");
                b.Part++;
                return false;
            }
            if (b.Part==1)
            {
                if (a.Time<4) return false;
                VerifySmith(pit.GetIgnitableState(a.Time)==EnumIgniteState.IgniteNow,"Cannot light firepit");
                UseTool(pack[3],"firestarter");
                pit.canIgniteFuel=true;
                pit.igniteFuel();
                VerifySmith(pit.IsBurning,"Fire did not catch");
                TransferGoods(pack[1],pit.fuelSlot,6);
                pit.MarkDirty(true);
                b.Part++;
            }
            Write("activity",$"Smelting copper · {pit.InputStackTemp:0} C · hearth {pit.furnaceTemperature:0} C");
            if (pit.outputSlot.Empty)
            {
                FirepitBurns(a,pit,120,()=>UseTool(pack[3],"firestarter"));
                return false;
            }
            VerifySmith(pit.outputSlot.Itemstack.Block is BlockSmeltedContainer,"Unexpected crucible output");
            UseTool(pack[4],"tongs");
            TransferGoods(pit.outputSlot,pack[5]);
            pit.MarkDirty(true);
            return true;
        }

        // #300. Whoever had to leave comes back to cold copper. Nothing is lost, but this order is over. As with a chisel
        // in the game an ingot gives twenty bits, whether anybody has begun to forge it or not.
        void ColdCopper(IInventory pack,string when)
        {
            if (pack[2].Empty || SmithCode(pack[2])!="game:"+Bits) pack[2].Itemstack=new ItemStack(World.GetItem(new AssetLocation("game",Bits)),20);
            pack[2].MarkDirty();
            Carrier().storeInv();
            Spoil($"The copper went cold before I could {when}, so I made copper bits of it");
        }
        static bool InBits(IInventory pack) => SmithCode(pack[2])=="game:"+Bits; // Since before the server was closed.

        bool CastCopper(SmithBatch b)
        {
            var mold=(BlockEntityIngotMold)b.Stations[2];
            var pack=b.Pack;
            if (b.Part==0)
            {
                var pot=pack[5].Itemstack;
                if (InBits(pack)) { ColdCopper(pack,"pour it"); return false; }
                var container=(BlockSmeltedContainer)pot.Block;
                var contents=container.GetContents(World,pot);
                int units=contents.Value;
                float temp=container.GetTemperature(World,pot);
                var empty=World.GetBlock(AssetLocation.Create(container.Attributes["emptiedBlockCode"].AsString(),container.Code.Domain));
                if (empty?.Code.ToString()=="game:crucible-blue-fired" && units==100 && contents.Key?.Collectible.Code.ToString()=="game:ingot-copper" &&
                    container.HasSolidifed(pot,contents.Key,World) && pack[2].Empty)
                {
                    pack[5].Itemstack=new ItemStack(empty);
                    pack[5].MarkDirty();
                    ColdCopper(pack,"pour it");
                    return false;
                }
                VerifySmith(empty?.Code.ToString()=="game:crucible-blue-fired" && units==100 &&
                    contents.Key?.Collectible.Code.ToString()=="game:ingot-copper" && !container.HasSolidifed(pot,contents.Key,World) &&
                    mold.FillLevelLeft==0 && mold.ContentsLeft==null && mold.CanReceive(contents.Key),
                    $"Cannot cast {units} units of {contents.Key?.Collectible.Code} at {temp:0} C");
                mold.BeginFill(new Vintagestory.API.MathTools.Vec3d(.25,.5,.5));
                mold.ReceiveLiquidMetal(contents.Key,ref units,temp);
                VerifySmith(units==0 && mold.IsFullLeft,"Partial pour");
                pack[5].Itemstack=new ItemStack(empty);
                pack[5].MarkDirty();
                mold.OnPourOver();
                mold.MarkDirty(true);
                b.Metal=mold.ContentsLeft;
                b.Part++;
            }
            VerifySmith(mold.IsFullLeft && b.Metal!=null && ReferenceEquals(mold.ContentsLeft,b.Metal),
                "Mold changed during cooling");
            Write("activity",$"Cooling 100 units of copper · {mold.TemperatureLeft:0} C");
            if (!mold.IsHardenedLeft) return false;
            var ingot=mold.GetStateAwareContentsLeft();
            VerifySmith(ingot?.Collectible.Code.ToString()=="game:ingot-copper" && ingot.StackSize==1 && pack[2].Empty,
                "Check hardened copper ingot");
            mold.ContentsLeft=null;
            mold.FillLevelLeft=0;
            pack[2].Itemstack=b.Metal=ingot;
            pack[2].MarkDirty();
            mold.MarkDirty(true);
            return true;
        }

        bool HeatCopper(Execution a,SmithBatch b)
        {
            var forge=(BlockEntityForge)b.Stations[3];
            var pack=b.Pack;
            var anvil=b.Stations[4].Pos;
            if (InBits(pack)) { ColdCopper(pack,"forge it"); return false; }
            if (b.Part==0 && StormNear(a,200,"heat the copper")) return false;
            if (b.Part<2 && !(Dry(a,forge.Pos,HoursOf(150)) && Dry(a,anvil,HoursOf(150)))) return false; // Until the last blow, or the metal gets cold.
            if (b.Part==0)
            {
                VerifySmith(!forge.IsBurning && forge.Inventory.All(s=>s.Empty) &&
                    ReferenceEquals(pack[2].Itemstack,b.Metal),"Check the forge and ingot");
                RequireGoods(pack[1],"charcoal",4);
                TransferGoods(pack[1],forge.FuelSlot,4);
                TransferGoods(pack[2],forge.WorkItemSlot);
                b.Metal=forge.WorkItemStack;
                Write("activity","Lighting charcoal in the forge");
                forge.MarkDirty(true);
                b.Part++;
            }
            if (a.Time<4) return false;
            if (b.Part==1)
            {
                UseTool(pack[3],"firestarter");
                forge.TryIgnite();
                b.Part++;
            }
            VerifySmith(ReferenceEquals(b.Metal,forge.WorkItemStack),"Check forge heat and stock");
            if (!forge.IsBurning && forge.FuelLevel<=0 && b.Metal!=null)
            {
                forge.WorkItemSlot.Itemstack=null; // All the charcoal is gone.
                forge.MarkDirty(true);
                ColdCopper(pack,"forge it");
                return false;
            }
            if (!Burns(a,forge.Pos,forge.IsBurning,HoursOf(150),()=>
            {
                UseTool(pack[3],"firestarter");
                forge.TryIgnite();
                Carrier().storeInv();
            })) return false;
            float temp=b.Metal.Collectible.GetTemperature(World,b.Metal);
            Write("activity",$"Heating copper ingot · {temp:0} C");
            // Workability belongs to the metal. Leave heat for the walk without asking
            // a charcoal forge for a temperature above its own ceiling.
            if (!((ItemIngot)b.Metal.Item).CanWork(b.Metal))
            {
                VerifySmith(temp<forge.MaxTemperature,"Forge cannot reach working heat");
                return false;
            }
            // Copper cools below its working heat in half a game hour. Take it out at
            // nearly the full heat of the forge, so all the blows fit in on a short day too.
            if (temp<Math.Min(740,forge.MaxTemperature-10)) return false;
            if (!Dry(a,anvil,HoursOf(45))) return false; // It stays warm in the forge. On the anvil the rain would cool it.
            UseTool(pack[4],"tongs");
            TransferGoods(forge.WorkItemSlot,pack[2]);
            b.Metal=pack[2].Itemstack;
            forge.MarkDirty(true);
            return true;
        }
    }
}
