using System;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        // The client opens the builder's conversation on the same click that
        // offers reeds. Never end the talk, or accept on another speaker's turn.
        internal static bool CanDiscussReeds(string founder,bool listening,string speaker) =>
            !string.IsNullOrWhiteSpace(founder) && (!listening || speaker==founder);

        internal bool CanDiscussReeds(string founder) => CanDiscussReeds(founder,InTalk,talker);
    }

    internal sealed partial class Membership
    {
        // #821. Loose ore can come home with sticks and stones. Keep
        // the first basket for the cottage and give a choice to whoever may put things into the chests.
        (string Owner,long Worker,string House,Site From,ItemStack Stack,int Count,long Until) oreOffer;

        static bool OreContribution(string order,Site store,string tag,string placing,int count,
            bool founder,bool idle,int stores,Piece[] left,Stock[] goods) =>
            founder && idle && stores==1 && count>=ReedWork.Need && placing=="" &&
            !string.IsNullOrWhiteSpace(order) && store!=null &&
            tag==$"{order} {store.X} {store.Y} {store.Z} {store.Dimension}" && DoorWaiting(left,goods);

        static bool OrePlace(Cell c,System.Func<Cell,bool> free,System.Func<Cell,bool> keep,
            System.Func<Cell,Cell,Cell,bool> path) =>
            keep(c) && free(c) && Ways.Sides(c).Any(side=>free(side) && path(c,c,side));

        string OreBasket(Register v,Building house,Resident worker,IServerPlayer player,ItemSlot source)
        {
            var world=api.World;
            var map=world.BlockAccessor;
            var plan=Standing(house);
            var first=worker.Read("firstBasket");
            bool Idle() => worker.Alive && Current(worker) && Ours(worker) && !worker.Guest && !worker.Helpless &&
                worker.Asked==0 && !worker.Told && worker.CanDiscussReeds(v.Owner) && !worker.Settling && !worker.Assigned &&
                !worker.Fights && !worker.HasDelivery && !worker.Careful && worker.OpenOrder==null &&
                !worker.InBed && worker.MountedOn==null && worker.Pos.Dimension==v.Centre.Dimension &&
                worker.FreePockets("builder")==6 && !Called(worker) && worker.CanSupplyHome();
            bool Offering() => May(v,player,Right.PutIn) && player.Entity?.Alive==true &&
                player.WorldData?.CurrentGameMode==EnumGameMode.Survival && player.Entity.Controls.ShiftKey &&
                player.Entity.Pos.Dimension==v.Centre.Dimension && player.Entity.Pos.SquareDistanceTo(worker.Pos.XYZ)<=16 &&
                ReferenceEquals(player.InventoryManager.ActiveHotbarSlot,source) && source.CanTake() && ReedWork.Tops(source);
            if (!SuppliesCottage(house) || !Offering() || !Idle() || worker.Read("oreBasket")!="" ||
                v.Home(house.Person) is not {Duty:"builder"} builder || !OnlyCottage(Map,plan) ||
                Mines.All.Any() || WallGround.Any() || Within(v)!=null) return null;
            Site OnlyStore(bool debited=false)
            {
                var stores=FirstStores(v.Estate,player).Take(2).ToArray();
                if (stores is not [var one] || map.GetBlock(one).Code.ToString()!="game:stationarybasket-east") return null;
                var site=Place(one);
                if (!builder.Places.ContainsValue(site) || v.Workplaces.Any(w=>w.Person!=house.Person &&
                    w.Places.ContainsValue(site)) || ChestAt(site,player) is not {Count:8} chest ||
                    ToolChest(v,"saw",player)!=null || api.World.LoadedEntities.Values.OfType<Resident>()
                        .Any(r=>r.Alive && Ours(r) && (r.Uses(site) || r.Carries().Any(s=>Resident.IsTool(s,"saw"))))) return null;
                if (debited) return site;
                return OreContribution(house.Id,site,worker.Read("firstBasket"),worker.Read("oreBasket"),source.StackSize,
                    Offering(),Idle(),stores.Length,Resident.Missing(world,house,plan),Resident.Contents(chest)) ? site : null;
            }
            if (OnlyStore() is not { } from) return null;
            long now=world.ElapsedMilliseconds;
            var offer=oreOffer;
            oreOffer=default;
            if (offer.Owner!=v.Owner || offer.Worker!=worker.EntityId || offer.House!=house.Id || offer.From!=from ||
                !ReferenceEquals(offer.Stack,source.Itemstack) || offer.Count!=source.StackSize || now>offer.Until)
            {
                oreOffer=(v.Owner,worker.EntityId,house.Id,from,source.Itemstack,source.StackSize,now+12000);
                return "I'll weave a separate ore basket. Sneak and offer again to give me 24 cattail tops.";
            }

            var reserved=plan.Space.Concat(plan.Front).Select(c=>(c.X,c.Z)).ToHashSet();
            BlockPos AtCell(Cell c)=>new(c.X,c.Y,c.Z,from.Dimension);
            // MayBreak checks MayHandle (use permission and lock) and build permission.
            bool Empty(BlockPos p)=>map.GetChunkAtBlockPos(p)!=null && Resident.MayBreak(world,p,player) &&
                !KeptOut(Place(p)) && map.GetBlock(p).Id==0 && map.GetBlock(p,BlockLayersAccess.Fluid).Id==0 &&
                map.GetBlockEntity(p)==null;
            bool Free(Cell c)
            {
                var p=AtCell(c);
                return !reserved.Contains((c.X,c.Z)) && StarterStorage(v.Estate,Zoned,p.dimension,c.X,c.Y,c.Z) &&
                    Empty(p) && Empty(p.UpCopy()) && map.GetChunkAtBlockPos(p.DownCopy())!=null &&
                    map.GetBlockEntity(p.DownCopy())==null && Resident.Earth(map.GetBlock(p.DownCopy())) &&
                    Resident.Footing(map,p);
            }
            bool Clear(BlockPos p)
            {
                if (world.GetEntitiesAround(p.ToVec3d().Add(.5,0,.5),1.3f,2f,e=>e is EntityAgent && e.Alive)
                    .Any(e=>Math.Abs(e.Pos.X-p.X-.5)<.9 && Math.Abs(e.Pos.Z-p.Z-.5)<.9)) return false;
                BlockSelection hit=null;
                EntitySelection nobody=null;
                world.RayTraceForSelection(worker.Pos.XYZ.Add(0,1.25,0),p.ToVec3d().Add(.5,.5,.5),
                    ref hit,ref nobody,(pos,block)=>block.CollisionBoxes is {Length:>0},_=>false);
                return hit==null;
            }
            var beds=SettlementScan.Stations(api,v.Estate).Where(s=>s.Entity is BlockEntityBed)
                .Select(s=>s.At.Copy()).ToArray();
            var sealedBeds=beds.Where(p=>SealedCottageBed(v,player,plan,p)).ToArray();
            var keep=worker.CotAccess(player,beds.Except(sealedBeds).ToArray(),plan.Front.First(),Block(from),out var path);
            if (keep==null) return "I can't keep the paths open here.";
            var feet=worker.Pos.AsBlockPos;
            var place=(from dx in Enumerable.Range(-3,7)
                from dz in Enumerable.Range(-3,7)
                from dy in new[]{0,1,-1}
                let p=feet.AddCopy(dx,dy,dz)
                let distance=worker.Pos.SquareDistanceTo(p.X+.5,p.Y,p.Z+.5)
                where distance<=Resident.Swath*Resident.Swath
                orderby distance
                where OrePlace(new(p.X,p.Y,p.Z),Free,keep,path) && Clear(p)
                select p).FirstOrDefault();
            if (place==null) return "I need clear ground and a way back to each bed.";
            var chest=ReedWork.Weave(world,player,source);
            if (chest==null || !ReferenceEquals(offer.Stack,source.Itemstack) || source.StackSize!=offer.Count ||
                OnlyStore()!=from || worker.Read("firstBasket")!=first || sealedBeds.Any(p=>!SealedCottageBed(v,player,plan,p)) ||
                !OrePlace(new(place.X,place.Y,place.Z),Free,keep,path) || !Clear(place)) return null;
            string target=$"{house.Id} {place.X} {place.Y} {place.Z} {place.dimension}";
            bool StillClear()
            {
                if (!Idle() || OnlyStore(true)!=from || !May(player,Right.PutIn) || worker.Read("firstBasket")!=first ||
                    worker.Read("oreBasket")!="placing "+target || Read() is not { } latest ||
                    latest.Owner!=v.Owner || latest.Revision!=v.Revision ||
                    player.Entity?.Alive!=true || player.WorldData?.CurrentGameMode!=EnumGameMode.Survival ||
                    player.Entity.Pos.Dimension!=v.Centre.Dimension || player.Entity.Pos.SquareDistanceTo(worker.Pos.XYZ)>16 ||
                    worker.Pos.SquareDistanceTo(place.X+.5,place.Y,place.Z+.5)>Resident.Swath*Resident.Swath ||
                    ChestAt(from,player) is not {Count:8} original ||
                    !DoorWaiting(Resident.Missing(world,house,plan),Resident.Contents(original)) ||
                    !OnlyCottage(Map,plan) || Mines.All.Any() || WallGround.Any() || Within(v)!=null ||
                    sealedBeds.Any(p=>!SealedCottageBed(v,player,plan,p))) return false;
                var current=SettlementScan.Stations(api,v.Estate).Where(s=>s.Entity is BlockEntityBed)
                    .Select(s=>s.At.Copy()).ToArray();
                if (!beds.ToHashSet().SetEquals(current)) return false;
                var open=worker.CotAccess(player,current.Except(sealedBeds).ToArray(),plan.Front.First(),Block(from),out var fresh);
                return open!=null && OrePlace(new(place.X,place.Y,place.Z),Free,open,fresh) && Clear(place);
            }
            worker.Write("oreBasket","placing "+target);
            var taken=source.TakeOut(ReedWork.Need);
            source.MarkDirty();
            const string uncertain="Check the last ore basket before trying again.";
            if (taken?.Item?.Code?.ToString()!="game:cattailtops" || taken.StackSize!=ReedWork.Need ||
                source.StackSize!=offer.Count-ReedWork.Need || !StillClear()) return uncertain;
            map.SetBlock(chest.Block.Id,place,chest);
            map.MarkBlockDirty(place);
            if (map.GetBlock(place).Id!=chest.Block.Id || Resident.Storehouse(world,place,player) is not {Count:8} slots ||
                slots.Any(s=>!s.Empty)) return uncertain;
            worker.Write("oreBasket",target);
            worker.Pos.Yaw=(float)Math.Atan2(place.X+.5-worker.Pos.X,place.Z+.5-worker.Pos.Z);
            worker.Write("activity","Weaving a basket for ore");
            return "The ore basket is ready.";
        }
    }
}
