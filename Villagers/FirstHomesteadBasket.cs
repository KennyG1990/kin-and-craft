using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #782. A contribution is an offer, not access to the player's backpack.
    // Nothing is withdrawn until the builder has a safe place and a matching recipe.
    public sealed class BasketOffer : ModSystem
    {
        ICoreServerAPI server;
        public override bool ShouldLoad(ICoreAPI api) => !OldId.Twice(api);
        public override void StartServerSide(ICoreServerAPI api)
        {
            server=api;
            api.Event.OnPlayerInteractEntity+=Offer;
        }
        public override void Dispose()
        {
            if (server!=null) server.Event.OnPlayerInteractEntity-=Offer;
            base.Dispose();
        }
        void Offer(Entity target,IPlayer player,ItemSlot slot,Vec3d hit,int mode,ref EnumHandling handling)
        {
            if (target is not Resident worker || player is not IServerPlayer giver ||
                mode!=(int)EnumInteractMode.Interact || handling!=EnumHandling.PassThrough ||
                giver.Entity?.Controls.ShiftKey!=true || giver.WorldData.CurrentGameMode!=EnumGameMode.Survival ||
                !ReferenceEquals(giver.InventoryManager.ActiveHotbarSlot,slot) || !ReedWork.Tops(slot) ||
                !giver.Entity.Alive || giver.Entity.Pos.Dimension!=worker.Pos.Dimension ||
                giver.Entity.Pos.SquareDistanceTo(worker.Pos.XYZ)>16) return;
            if (Villages.Of(server)?.At(worker.Pos) is not { } village ||
                village.FirstBasket(worker,giver,slot) is not string result) return;
            handling=EnumHandling.PreventSubsequent;
            giver.SendMessage(GlobalConstants.GeneralChatGroup,worker.GetName()+": "+result,EnumChatType.Notification);
        }
    }

    internal static partial class ReedWork
    {
        internal const int Need=24;
        internal static bool Tops(ItemSlot slot) => slot?.Itemstack?.Item?.Code?.ToString()=="game:cattailtops";
        internal static ItemStack Weave(IWorldAccessor world,IPlayer owner,ItemSlot source)
        {
            if (!Tops(source) || source.StackSize<Need) return null;
            var grid=Enumerable.Range(0,9).Select(i=>(ItemSlot)new DummySlot(i==4 ? null :
                source.Itemstack.Clone())).ToArray();
            for (int i=0;i<9;i++) if (i!=4) grid[i].Itemstack.StackSize=3;
            var recipes=world.GridRecipes.Where(r=>r.Enabled && r.Width==3 && r.Height==3 &&
                r.RequiresTrait==null && r.Output?.Code?.ToString()=="game:stationarybasket-east" &&
                r.Output.Quantity==1 && r.Matches(owner,world,grid,3)).Take(2).ToArray();
            if (recipes.Length!=1) return null;
            var result=recipes[0].Output.ResolvedItemStack?.Clone();
            if (result?.Block==null || result.StackSize!=1 || result.Attributes.GetString("type")!="reed" ||
                result.Attributes.GetBool("isPerPlayer") || !recipes[0].ConsumeInput(owner,grid,3) ||
                grid.Any(s=>!s.Empty)) return null;
            return result;
        }
    }

    public partial class Resident
    {
        internal static bool FirstStoreKind(string code,BlockEntityGenericTypedContainer box) =>
            box is {isPerPlayer:false,retrieveOnly:false} && TradeStorage(code,box);

        internal void RememberBasket()
        {
            Write("memory","I wove our first chest from 24 cattail tops.");
            Write("activity","Weaving a reed chest");
        }
    }

    internal sealed partial class Membership
    {
        (string Player,long Worker,ItemStack Stack,long Until) reedOffer;
        bool reedFault;
        // A shared container remains a store while a player has it open.
        // Actual delivery still goes through Storehouse and requires closed slots.
        internal static bool StarterStorage(Estate land,Zones zones,int dimension,int x,int y,int z) =>
            SettlementLogic.InBounds(land,dimension,x,y,z) && !zones.Kept(x,z);

        System.Collections.Generic.IEnumerable<BlockPos> FirstStores(Estate land,IPlayer owner)
        {
            var world=api.World;
            foreach (var (at,entity) in SettlementScan.Stations(api,land))
            {
                if (entity is not BlockEntityGenericTypedContainer box ||
                    !Resident.FirstStoreKind(world.BlockAccessor.GetBlock(at).Code?.ToString(),box) ||
                    !ReferenceEquals(world.BlockAccessor.GetBlockEntity(at),box) ||
                    KeptOut(Place(at)) || InBedroom(Place(at)) || !Resident.MayHandle(world,at,owner) ||
                    box.Inventory is not {Count:>0,PutLocked:false,TakeLocked:false}) continue;
                yield return at;
            }
        }
        internal string FirstBasket(Resident worker,IServerPlayer player,ItemSlot source)
        {
            var v=Read();
            if (v==null || Alone || CreativeConstruction || !May(v,player,Right.PutIn) || !Ours(worker) ||
                !worker.Alive || worker.Guest || worker.Helpless || worker.Assigned || worker.OpenOrder!=null ||
                worker.InBed || Lodging(worker)?.Terms.Duty!="builder" || Rights(v) is not IServerPlayer owner ||
                v.Buildings?.Count(b=>!b.Quit)!=1 ||
                Unfinished(v,worker.Read("identity")) is not { Drawing: not null } house ||
                house.Person!=worker.Read("identity") || !ReedWork.Tops(source)) return null;
            if (reedFault || worker.Read("basketPending")!="") return "Check the last basket before giving me more reeds.";
            if (worker.Read("firstBasket")!="" || worker.Read("oreBasket")!="")
                return OreBasket(v,house,worker,player,source);
            var world=api.World;
            var map=world.BlockAccessor;
            if (!SuppliesCottage(house)) return "This house needs a stocked chest. Keep the reeds.";
            if (FirstStores(v.Estate,owner).Any()) return null;
            if (source.StackSize<ReedWork.Need) return "I need 24 cattail tops for our first chest.";
            if (reedOffer.Player!=player.PlayerUID || reedOffer.Worker!=worker.EntityId ||
                !ReferenceEquals(reedOffer.Stack,source.Itemstack) || world.ElapsedMilliseconds>reedOffer.Until)
            {
                reedOffer=(player.PlayerUID,worker.EntityId,source.Itemstack,world.ElapsedMilliseconds+12000);
                return "I can weave our first chest. Sneak and offer these again to give me 24 cattail tops.";
            }
            reedOffer=default;
            var plan=Standing(house);
            var reserved=plan.Space.Concat(plan.Front).Select(c=>(c.X,c.Z)).ToHashSet();
            var feet=worker.Pos.AsBlockPos;
            bool Safe(BlockPos p) => StarterStorage(v.Estate,Zoned,p.dimension,p.X,p.Y,p.Z) &&
                !reserved.Contains((p.X,p.Z)) && Resident.MayBreak(world,p,owner) && Resident.MayBreak(world,p,player) &&
                map.GetBlock(p).Id==0 && map.GetBlock(p,BlockLayersAccess.Fluid).Id==0 && map.GetBlockEntity(p)==null &&
                map.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index] && map.GetBlockEntity(p.DownCopy())==null &&
                !world.GetEntitiesAround(p.ToVec3d().Add(.5,0,.5),1.1f,1.9f,e=>e is EntityAgent && e.Alive)
                    .Any(e=>Math.Abs(e.Pos.X-p.X-.5)<.86 && Math.Abs(e.Pos.Z-p.Z-.5)<.86);
            bool Reach(BlockPos p)
            {
                BlockSelection obstruction=null;
                EntitySelection nobody=null;
                world.RayTraceForSelection(worker.Pos.XYZ.Add(0,1.25,0),p.ToVec3d().Add(.5,.5,.5),
                    ref obstruction,ref nobody,(pos,block)=>block.CollisionBoxes is { Length:>0 },_=>false);
                return obstruction==null;
            }
            var at=(from dx in Enumerable.Range(-3,7)
                    from dz in Enumerable.Range(-3,7)
                    where dx!=0 || dz!=0
                    from dy in new[]{0,1,-1}
                    let pos=feet.AddCopy(dx,dy,dz)
                    let distance=worker.Pos.SquareDistanceTo(pos.X+.5,pos.Y,pos.Z+.5)
                    where distance<=Resident.Swath*Resident.Swath
                    orderby distance
                    where Safe(pos) && Reach(pos)
                    select pos).FirstOrDefault();
            if (at==null) return "I need clear, solid ground beside me for the chest.";
            var chest=ReedWork.Weave(world,player,source);
            if (chest==null) return "I cannot weave a chest from these reeds here.";
            return PlaceBasket(worker,owner,house,at,source,chest,false) ?? "Our first chest is ready.";
        }

        string PlaceBasket(Resident worker,IPlayer owner,Building house,BlockPos at,ItemSlot source,ItemStack chest,bool fromPack)
        {
            var map=api.World.BlockAccessor;
            reedFault=true;
            var target=$"{house.Id} {at.X} {at.Y} {at.Z} {at.dimension}";
            worker.Write("basketPending",target);
            // Both changes run in this server tick. Never debit an unverified
            // placement or replay a partially completed exchange on reload.
            map.SetBlock(chest.Block.Id,at,chest);
            if (map.GetBlock(at).Id!=chest.Block.Id ||
                Resident.Storehouse(api.World,at,owner) is not { Count:8 } slots || slots.Any(s=>!s.Empty))
                return "Check the new chest before trying again.";
            var taken=source.TakeOut(ReedWork.Need);
            source.MarkDirty();
            if (fromPack) worker.SaveReedPack();
            if (taken?.StackSize!=ReedWork.Need) return "Check the reed contribution before trying again.";
            map.MarkBlockDirty(at);
            worker.Write("firstBasket",target);
            worker.Write("basketPending","");
            reedFault=false;
            worker.Pos.Yaw=(float)Math.Atan2(at.X+.5-worker.Pos.X,at.Z+.5-worker.Pos.Z);
            worker.RememberBasket();
            return null;
        }
    }
}
