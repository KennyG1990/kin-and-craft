using System;
using System.Linq;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        // Copper hammer head only. Move the outside edges of a 7x3x2 ingot into the
        // 5x4x2 pattern. No voxel writes. The anvil decides whether the shape passes.
        static readonly (int x,int y,int z,BlockFacing side)[] HammerBlows={
            (9,1,8,BlockFacing.SOUTH),(10,1,8,BlockFacing.WEST),(5,1,8,BlockFacing.SOUTH),
            (4,1,8,BlockFacing.EAST),(5,1,8,BlockFacing.SOUTH),(4,0,8,BlockFacing.EAST),
            (9,1,8,BlockFacing.SOUTH),(10,0,8,BlockFacing.WEST),(5,1,9,BlockFacing.EAST),
            (5,1,8,BlockFacing.SOUTH),(5,1,7,BlockFacing.SOUTH),(4,1,7,BlockFacing.EAST),
            (5,1,9,BlockFacing.EAST),(5,1,8,BlockFacing.SOUTH),(5,1,7,BlockFacing.SOUTH),
            (4,0,7,BlockFacing.EAST),(9,1,9,BlockFacing.WEST),(9,1,8,BlockFacing.SOUTH),
            (9,1,7,BlockFacing.SOUTH),(10,1,7,BlockFacing.WEST),(9,1,9,BlockFacing.WEST),
            (9,1,8,BlockFacing.SOUTH),(9,1,7,BlockFacing.SOUTH),(10,0,7,BlockFacing.WEST),
            (6,1,9,BlockFacing.EAST),(5,1,9,BlockFacing.EAST),(5,1,8,BlockFacing.SOUTH),
            (5,1,7,BlockFacing.SOUTH),(5,1,6,BlockFacing.SOUTH),(4,1,6,BlockFacing.EAST),
            (6,1,9,BlockFacing.EAST),(5,1,9,BlockFacing.EAST),(5,1,8,BlockFacing.SOUTH),
            (5,1,7,BlockFacing.SOUTH),(5,1,6,BlockFacing.SOUTH),(4,0,6,BlockFacing.EAST),
            (10,1,6,null),(10,0,6,null)
        };

        static readonly MethodInfo AnvilClear=typeof(BlockEntityAnvil).GetMethod("clearWorkSpace",BindingFlags.Instance|BindingFlags.NonPublic);

        bool StrikeCopper(SmithBatch b)
        {
            var anvil=(BlockEntityAnvil)b.Stations[4];
            var pack=b.Pack;
            var headSite=anvil.Pos.ToVec3d().Add(.5,.626,.5);
            if (InBits(pack) || b.Part==0 && ReferenceEquals(pack[2].Itemstack,b.Metal) && b.Metal?.Item is ItemIngot cold && !cold.CanWork(b.Metal))
            {
                ColdCopper(pack,"forge it");
                return false;
            }
            if (b.Part>0 && pack[2].Empty && anvil.WorkItemStack!=null && ReferenceEquals(anvil.WorkItemStack,b.Metal) && !anvil.CanWorkCurrent)
            {
                AnvilClear.Invoke(anvil,null);
                VerifySmith(anvil.WorkItemStack==null,"Anvil API changed");
                ColdCopper(pack,"forge it");
                return false;
            }
            if (b.Part==0)
            {
                var metal=pack[2].Itemstack;
                RequireGoods(pack[2],"ingot-copper");
                var ingot=(ItemIngot)metal.Item;
                VerifySmith(anvil.WorkItemStack==null && ReferenceEquals(metal,b.Metal) &&
                    ingot.CanWork(metal) && ingot.GetRequiredAnvilTier(metal)<=anvil.OwnMetalTier,
                    "Need an empty anvil and workable copper");
                var recipe=ingot.GetMatchingRecipes(metal).Single(r=>
                    r.Output.ResolvedItemstack?.Collectible.Code.ToString()=="game:hammerhead-copper");
                // The native interaction requires an EntityPlayer. Bind the native work
                // item directly instead of borrowing the player's active slot.
                var field=typeof(BlockEntityAnvil).GetField("workItemStack",BindingFlags.Instance|BindingFlags.NonPublic);
                VerifySmith(field?.FieldType==typeof(ItemStack),"Anvil API changed");
                var work=ingot.TryPlaceOn(metal,anvil);
                VerifySmith(work!=null,"Cannot place copper ingot");
                pack[2].TakeOut(1);
                pack[2].MarkDirty();
                field.SetValue(anvil,work);
                b.Metal=work;
                anvil.rotation=0;
                anvil.SelectedRecipeId=recipe.RecipeId;
                anvil.MarkDirty(true);
                b.Part++;
            }
            VerifySmith(ReferenceEquals(anvil.WorkItemStack,b.Metal) && anvil.CanWorkCurrent &&
                anvil.SelectedRecipe?.Output.ResolvedItemstack?.Collectible.Code.ToString()=="game:hammerhead-copper",
                "Check workpiece, heat and pattern");
            var hit=HammerBlows[b.Blows];
            VerifySmith(anvil.Voxels[hit.x,hit.y,hit.z]==1,"Unexpected copper shape at blow "+(b.Blows+1));
            var p=new Vec3i(hit.x,hit.y,hit.z);
            UseTool(pack[0],"hammer-copper");
            if (hit.side==null) anvil.OnSplit(p); else anvil.OnUpset(p,hit.side);
            anvil.MarkDirty(true);
            b.Blows++;
            Stat("blows",b.Blows);
            Write("activity",$"Smithing copper · blow {b.Blows}/{HammerBlows.Length}");
            if (b.Blows<HammerBlows.Length) return false;
            var entities=((ICoreServerAPI)Api).World.LoadedEntities;
            var before=entities.Values.OfType<EntityItem>().Select(e=>e.EntityId).ToHashSet();
            anvil.CheckIfFinished(null);
            VerifySmith(anvil.WorkItemStack==null,"Anvil rejected the hammer pattern");
            var item=entities.Values.OfType<EntityItem>().Single(e=>e.Alive && !before.Contains(e.EntityId) &&
                e.Pos.SquareDistanceTo(headSite)<.1 && SmithCode(e.Slot)=="game:hammerhead-copper");
            TransferGoods(item.Slot,pack[2]);
            if (item.Slot.Empty) item.Die(EnumDespawnReason.Removed);
            return true;
        }

        void HaftHammer(IInventory pack,ItemSlot place,ItemSlot handles,IPlayer who)
        {
            RequireGoods(pack[2],"hammerhead-copper");
            RequireGoods(handles,"stick");
            RequireGoods(pack[0],"hammer-copper");
            VerifySmith(place.Empty,"Check the tool bench");
            var handle=handles.Itemstack.Clone();
            handle.StackSize=1;
            ItemSlot[] grid={new DummySlot(pack[2].Itemstack.Clone()),new DummySlot(handle)};
            var recipe=World.GridRecipes.Single(r=>r.Enabled && r.Width==1 && r.Height==2 &&
                r.Output?.Code?.ToString()=="game:hammer-copper" && r.Output.Quantity==1 &&
                r.RequiresTrait==null && r.Matches(who,World,grid,1));
            var output=recipe.Output.ResolvedItemStack.Clone();
            VerifySmith(output.StackSize==1 && output.Collectible.Code.ToString()=="game:hammer-copper" &&
                recipe.ConsumeInput(who,grid,1) && grid.All(s=>s.Empty),"Handle recipe changed");
            TransferGoods(pack[0],place);
            handles.TakeOut(1);
            handles.MarkDirty();
            pack[2].Itemstack=output;
            pack[2].MarkDirty();
        }
    }
}
