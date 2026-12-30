using System;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #807. Use one crucible for one mold. The anvil takes nine ingots'
    // worth of copper and the clay has to be broken away once it cools.
    internal sealed class FirstHomesteadCasting
    {
        internal readonly string Mold, Product;
        internal readonly int Units;
        internal readonly bool Breaks;
        internal int Nuggets => Units/5;
        const string Copper="game:ingot-copper", Fired="game:crucible-blue-fired";

        FirstHomesteadCasting(string mold,string product,int units,bool breaks) =>
            (Mold,Product,Units,Breaks)=(mold,product,units,breaks);

        internal static FirstHomesteadCasting For(string mold) => mold switch {
            "game:toolmold-blue-fired-hammer" => new(mold,"game:hammerhead-copper",100,false),
            "game:toolmold-blue-fired-pickaxe" => new(mold,"game:pickaxehead-copper",100,false),
            "game:toolmold-blue-fired-anvil" => new(mold,"game:anvil-copper",900,true),
            _ => null
        };

        // Read only. Take from the source slots in order, leaving any excess.
        // Pack matching piles into the same crucible slot. The original slot numbers
        // matter when there are unrelated goods between two piles of nuggets.
        internal (int Slot,int Target,int Count)[] Charge(Stock[] stock,int slots,int limit)
        {
            if (stock==null || slots is <1 or >4 || limit is <1 or >128 || slots*limit<Nuggets) return null;
            var moves=new System.Collections.Generic.List<(int,int,int)>();
            int remaining=Nuggets;
            for (int i=0;i<stock.Length;i++)
            {
                var s=stock[i];
                if (s.Code!="game:nugget-nativecopper" || s.Holds!=null || s.Count is <1 or >128) continue;
                int take=Math.Min(s.Count,remaining);
                while (take>0)
                {
                    int filled=Nuggets-remaining;
                    int count=Math.Min(take,limit-filled%limit);
                    moves.Add((i,filled/limit,count));
                    remaining-=count;
                    take-=count;
                }
                if (remaining==0) return moves.ToArray();
            }
            return null;
        }

        internal bool Accepts(string mold,int capacity,bool breaks,bool damaged,int level,bool residue,
            string metal,int units,float temperature,bool solid,string product) =>
            mold==Mold && capacity==Units && breaks==Breaks && !damaged && level==0 && !residue &&
            metal==Copper && units==Units && float.IsFinite(temperature) && temperature>0 && !solid && product==Product;

        // #812. The worker must be standing at this mold, still allowed to
        // break here and able to carry the whole casting. This is the only
        // transfer, so a breakaway mold must not also drop its contents.
        internal bool Lift(IWorldAccessor world,BlockEntityToolMold mold,ItemStack metal,
            ItemSlot hand,System.Func<BlockPos,bool> mayBreak)
        {
            if (world?.Side!=EnumAppSide.Server || mold?.Pos==null || hand?.Inventory==null || !hand.Empty ||
                !ReferenceEquals(mold.Api?.World,world) || mayBreak?.Invoke(mold.Pos)!=true) return false;
            var map=world.BlockAccessor;
            bool SameMold() => ReferenceEquals(map.GetBlockEntity(mold.Pos),mold) &&
                ReferenceEquals(map.GetBlock(mold.Pos,BlockLayersAccess.Solid),mold.Block) &&
                mold.Block?.Code?.ToString()==Mold &&
                mold.Block.Attributes?["requiredUnits"].AsInt(-1)==Units &&
                !mold.Shattered && mold.BreaksWhenFilled==Breaks && mold.IsFull &&
                mold.FillLevel==Units && ReferenceEquals(mold.MetalContent,metal) &&
                metal?.Collectible?.Code?.ToString()==Copper && float.IsFinite(mold.Temperature) &&
                !mold.IsHot && mold.IsHardened;
            if (!SameMold() || mold.GetStateAwareMoldedStacks() is not [{ StackSize:1 } result] ||
                result.Collectible?.Code?.ToString()!=Product ||
                (Breaks && mold.GetStateAwareMold() is { Length:>0 }) ||
                !hand.CanHold(new DummySlot(result)) || hand.GetRemainingSlotSpace(result)<1 ||
                !hand.Empty || !SameMold()) return false;

            // Reserve the actual worker slot and debit the metal together,
            // before a block change can notify inventory or block observers.
            hand.Itemstack=result;
            mold.MetalContent=null;
            mold.FillLevel=0;
            bool restored=false;
            try
            {
                if (!Breaks) return true;
                try { map.SetBlock(0,mold.Pos,BlockLayersAccess.Solid); }
                finally
                {
                    // Refusal or an exception before removal. Roll back only
                    // when both ends still match our exact provisional move.
                    if (ReferenceEquals(map.GetBlockEntity(mold.Pos),mold) &&
                        ReferenceEquals(map.GetBlock(mold.Pos,BlockLayersAccess.Solid),mold.Block) &&
                        ReferenceEquals(hand.Itemstack,result) && result.StackSize==1 &&
                        mold.MetalContent==null && mold.FillLevel==0)
                    {
                        hand.Itemstack=null;
                        mold.MetalContent=metal;
                        mold.FillLevel=Units;
                        restored=true;
                    }
                }
                if (restored) return false;
                // A callback may have replaced the block or moved the item.
                // Never issue a second product to compensate for that.
                if (map.GetBlockEntity(mold.Pos)!=null ||
                    map.GetBlock(mold.Pos,BlockLayersAccess.Solid)?.Id!=0 ||
                    !ReferenceEquals(hand.Itemstack,result) || result.StackSize!=1)
                    throw new InvalidOperationException("Inspect changed anvil mold site and pack before resuming");
                return true;
            }
            finally
            {
                try { hand.MarkDirty(); }
                finally
                {
                    // Even a displaced result must leave the surviving
                    // mold empty after a save. An ambiguous order stays held.
                    if (!Breaks || ReferenceEquals(map.GetBlockEntity(mold.Pos),mold))
                        mold.MarkDirty(true);
                }
            }
        }

        // Last check at the work site. The caller owns walking, site access,
        // custody of the pot and the order. No cooled product is issued here.
        internal bool Pour(IWorldAccessor world,BlockEntityToolMold mold,ItemSlot hand,ItemStack expected)
        {
            if (world?.Side!=EnumAppSide.Server || mold?.Pos==null || !ReferenceEquals(mold.Api?.World,world) ||
                !ReferenceEquals(world.BlockAccessor.GetBlockEntity(mold.Pos),mold) ||
                mold.Block?.Code?.ToString()!=Mold || mold.Block.Attributes==null ||
                !mold.CanReceiveAny || hand?.Itemstack is not { StackSize:1, Block:BlockSmeltedContainer pot } stack ||
                !ReferenceEquals(stack,expected) || !hand.CanTake() || pot.Code.ToString()!="game:crucible-blue-smelted" ||
                pot.Attributes==null) return false;
            var content=pot.GetContents(world,stack);
            var metal=content.Key;
            if (metal?.Collectible?.Code?.ToString()!=Copper || content.Value!=Units ||
                !mold.CanReceive(metal) || mold.GetMoldedStacks(metal) is not [{ StackSize:1 } result]) return false;
            float temp=pot.GetTemperature(world,stack);
            if (!Accepts(mold.Block.Code.ToString(),mold.Block.Attributes["requiredUnits"].AsInt(-1),
                mold.BreaksWhenFilled,mold.Shattered,mold.FillLevel,mold.MetalContent!=null,
                metal.Collectible.Code.ToString(),content.Value,temp,pot.HasSolidifed(stack,metal,world),
                result.Collectible.Code.ToString())) return false;
            string code=pot.Attributes["emptiedBlockCode"].AsString();
            if (string.IsNullOrEmpty(code) || world.GetBlock(AssetLocation.Create(code,pot.Code.Domain)) is not { } empty ||
                empty.Code.ToString()!=Fired) return false;
            var emptied=new ItemStack(empty);
            mold.BeginFill(new Vec3d(.25,.5,.5));
            int left=Units;
            try { mold.ReceiveLiquidMetal(metal,ref left,temp); }
            finally
            {
                // A partial pour must never leave the original full pot. Even
                // on a renderer exception the physical mold records the debit.
                if (mold.FillLevel>0)
                {
                    int rest=Math.Max(0,Units-mold.FillLevel);
                    if (rest==0) hand.Itemstack=emptied;
                    else pot.SetContents(stack,metal,rest);
                    try { hand.MarkDirty(); }
                    finally { mold.OnPourOver(); }
                }
            }
            if (left!=0 || mold.FillLevel!=Units || !mold.IsFull || mold.MetalContent?.Collectible?.Code?.ToString()!=Copper)
                throw new InvalidOperationException("Inspect the crucible and mold before resuming an incomplete pour");
            return true;
        }
    }
}
