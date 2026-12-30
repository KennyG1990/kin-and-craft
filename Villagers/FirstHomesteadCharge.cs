using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        // The caller must hold a distinct first-smith order. It must never
        // resume as the existing one-ingot job after a reload or a fault.
        internal bool ChargeFirstCopper(IPlayer owner,string ticket,FirstHomesteadCasting shape,
            BlockEntityFirepit pit,System.Func<string,bool> ownsOrder)
        {
            if (World?.Side!=EnumAppSide.Server || pit?.Pos==null || shape==null || owner==null ||
                !Guid.TryParseExact(ticket,"N",out _) || Read("firstHeat")!="" || ownsOrder==null ||
                pit.Inventory is not InventorySmelting station) return false;
            var bag=Carrier();
            var pack=bag.Inventory;
            var site=pit.Pos.Copy();
            string stamp=FormattableString.Invariant(
                $"{ticket} {shape.Mold} {site.X} {site.Y} {site.Z} {site.dimension}");
            bool locked=false;
            bool AtFire() => Alive && !Guest && !Helpless && !InBed && !Fights && MountedOn==null &&
                Adjacent(site) && Footing(Pos.AsBlockPos) && ownsOrder(ticket) &&
                Read("firstHeat")== (locked ? stamp : "") &&
                OpenOrder==null && HasPermit(OurVillage?.Permit(this,owner.PlayerUID,"smith")) &&
                MayHandle(World,site,owner) && ReferenceEquals(pit.Api?.World,World) &&
                ReferenceEquals(World.BlockAccessor.GetBlockEntity(site),pit) && site.Equals(pit.Pos) &&
                ReferenceEquals(World.BlockAccessor.GetBlock(site,BlockLayersAccess.Solid),pit.Block) &&
                ReferenceEquals(pit.Inventory,station) && ReferenceEquals(Carrier().Inventory,pack) &&
                !pit.IsBurning && !pit.IsSmoldering && pit.furnaceTemperature is >=0 and <=60 &&
                !World.AllOnlinePlayers.Any(station.HasOpened);
            bool Reserve()
            {
                if (!AtFire()) return false;
                Write("firstHeat",stamp);
                locked=true;
                return true;
            }
            void Save()
            {
                try { bag.storeInv(); }
                finally { pit.MarkDirty(true); }
            }
            return FirstHomesteadCharge.Load(World,shape,pack,station,AtFire,Reserve,pit.canSmeltInput,Save);
        }
    }

    // #814. A cold charge is not an ingot. The new first-smith order
    // owns the pack until it reconciles this station and its receipt.
    internal static class FirstHomesteadCharge
    {
        const string Ore="game:nugget-nativecopper", Pot="game:crucible-blue-fired";
        static string Code(ItemSlot slot) => slot?.Itemstack?.Collectible?.Code?.ToString();

        // Test and production use the same transfers. A declined preflight
        // spends nothing. Once reserved, every failure requires inspection.
        internal static bool Load(IWorldAccessor world,FirstHomesteadCasting shape,IInventory pack,
            InventorySmelting hearth,System.Func<bool> access,System.Func<bool> reserve,
            System.Func<bool> accepted,System.Action persist)
        {
            if (world?.Side!=EnumAppSide.Server || shape==null || pack==null || hearth==null ||
                pack.Count is <2 or >16 || hearth.Count!=7 || ReferenceEquals(pack,hearth) ||
                access==null || reserve==null || accepted==null || persist==null) return false;
            bool Allowed() => access() && !pack.TakeLocked && !pack.PutLocked &&
                !hearth.PutLocked && !hearth.TakeLocked;
            if (!Allowed() || hearth.Any(s=>!s.Empty)) return false;
            var from=pack.ToArray();
            var to=hearth.ToArray();
            if (from.Length!=pack.Count || to.Length!=7 ||
                from.Any(s=>!ReferenceEquals(s?.Inventory,pack)) || to.Any(s=>!ReferenceEquals(s?.Inventory,hearth)) ||
                from.Concat(to).Distinct().Count()!=from.Length+7) return false;
            var sources=from.Select(s=>s.Itemstack).ToArray();
            var count=from.Select(s=>s.StackSize).ToArray();
            var codes=from.Select(Code).ToArray();
            if (sources.Where(s=>s!=null).Distinct(System.Collections.Generic.ReferenceEqualityComparer.Instance).Count()!=sources.Count(s=>s!=null))
                return false;
            var pots=from.Where(s=>Code(s)==Pot).ToArray();
            if (pots is not [var pot] || pot.StackSize!=1 || !pot.CanTake() || !to[1].CanTakeFrom(pot) ||
                pot.Itemstack.Block is not BlockSmeltingContainer block || block.Attributes==null ||
                block.Attributes["cookingContainerSlots"].AsInt(0)!=4 || block.Attributes["storageType"].AsInt(0)!=4)
                return false;
            var moves=shape.Charge(from.Select(s=>new Stock(Code(s),s.StackSize)).ToArray(),4,
                Math.Min(128,block.Attributes["maxContainerSlotStackSize"].AsInt(999)));
            if (moves==null) return false;
            foreach (var m in moves)
            {
                var source=from[m.Slot];
                if (!source.CanTake() || source.Itemstack.Item is not { } nugget || nugget.MaxStackSize!=128 ||
                    nugget.CombustibleProps is not { SmeltedRatio:20,RequiresContainer:true,MeltingPoint:>0 } recipe ||
                    recipe.SmeltedStack?.StackSize!=1 ||
                    recipe.SmeltedStack?.ResolvedItemstack?.Collectible?.Code?.ToString()!="game:ingot-copper")
                    return false;
            }

            int[] filled=new int[7];
            ItemStack[] placed=new ItemStack[7];
            bool Same()
            {
                if (!Allowed()) return false;
                for (int i=0;i<count.Length;i++)
                    if (!ReferenceEquals(pack[i],from[i]) || count[i]!=from[i].StackSize ||
                        count[i]>0 && Code(from[i])!=codes[i] ||
                        !ReferenceEquals(from[i].Itemstack,count[i]>0 ? sources[i] : null)) return false;
                for (int i=0;i<7;i++)
                    if (!ReferenceEquals(hearth[i],to[i]) || filled[i]!=to[i].StackSize ||
                        !ReferenceEquals(to[i].Itemstack,placed[i]) ||
                        filled[i]>0 && Code(to[i])!=(i==1 ? Pot : Ore)) return false;
                return true;
            }
            if (!Same() || !reserve()) return false;
            void Require(bool ok)
            {
                if (!ok) throw new InvalidOperationException("Inspect the worker pack and charged hearth before proceeding");
            }
            void Move(int index,int target,int n)
            {
                var source=from[index];
                var sink=to[target];
                Require(Same() && source.CanTake() && Code(source)==(target==1 ? Pot : Ore) &&
                    sink.CanTakeFrom(source) && sink.GetRemainingSlotSpace(source.Itemstack)>=n);
                if (sink.Empty && n==source.StackSize)
                {
                    // Native TakeOutWhole calls the pack observer before the
                    // empty destination receives anything. Move the same whole
                    // stack across both slots first, then notify both observers.
                    Require(sink.Inventory.CanContain(sink,source));
                    var whole=source.Itemstack;
                    source.Itemstack=null;
                    sink.Itemstack=whole;
                    try { sink.OnItemSlotModified(whole); }
                    finally { source.OnItemSlotModified(whole); }
                }
                else
                {
                    int moved=source.TryPutInto(world,sink,n);
                    if (moved!=n)
                        throw new InvalidOperationException($"Inspect hearth slot {target}. Expected {n} from pack slot {index}, moved {moved}, now {sink.StackSize}");
                }
                count[index]-=n;
                filled[target]+=n;
                placed[target]=sink.Itemstack;
                Require(Same());
            }
            try
            {
                Move(Array.IndexOf(from,pot),1,1);
                Require(hearth.CookingSlots.Length==4 && hearth.CookingSlots.SequenceEqual(to.Skip(3)));
                foreach (var m in moves) Move(m.Slot,3+m.Target,m.Count);
                var recipe=BlockSmeltingContainer.GetSingleSmeltableStack(
                    hearth.CookingSlots.Select(s=>s.Itemstack).ToArray());
                Require(filled.Skip(3).Sum()==shape.Nuggets && recipe?.output?.Collectible?.Code?.ToString()=="game:ingot-copper" &&
                    Math.Round(recipe.stackSize*100)==shape.Units && accepted() && Same());
            }
            finally
            {
                // Removing the vessel can eject its contents. Never try to
                // undo a partial move by deleting or recreating either end.
                persist();
            }
            Require(Same());
            return true;
        }
    }
}
