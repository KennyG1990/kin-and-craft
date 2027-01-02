using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #513. All chests of a camp are full. Then nobody can put anything down, no house goes on, and everybody only strolls around.
    // Somebody makes one more chest out of boards and puts it beside the others. As nobody works from it, they lay there what is in the way,
    // beginning with whatever they carry around themselves.
    internal sealed partial class Membership
    {
        const int NearlyFull=2; // #478. With so few free places in each of them they already make the next one.
        const int FullLook=20000, FullFor=60000, NextChest=240000, ChestsAway=24, SparesBeyond=16;
        long fullLook, fullSince;

        bool MakeChest(Register v,Resident who,string duty,IPlayer owner)
        {
            long now=api.World.ElapsedMilliseconds;
            if (duty=="guard" || now<fullLook || !who.HoldsMore(duty) || CottageRises(v)) return false;
            fullLook=now+FullLook;
            if ((Trunk ?? Piles.FirstOrDefault()) is not { } trunk || ChestAt(trunk,owner) is not { } house) { fullSince=0; return false; }
            // #892, #909. First they need one for what all of them find. The chests of a player are not for that.
            bool first=StoreChests(v).Length==0 && Villages.Of(api)?.CampOf(v.Id) is { Heap: null };
            // It does not count when a chest is only full for a moment.
            if (!first && (house.Count(s=>s.Empty)>Tight || Aside(v,owner,over:NearlyFull)!=null)) { fullSince=0; return false; }
            if (fullSince==0) fullSince=now;
            if (!first && now-fullSince<FullFor) return false;
            var spare=Nobodys(v).ToArray();
            if (spare.Length>=Members(v).Count()+SparesBeyond) return false;
            // #941. Enough has to stay for the door and the fireplace of a first cottage. No other house begins before it is finished.
            int least=v.Buildings?.Any(b=>SuppliesCottage(b with {Land=false}))==true ? 2 : 1;
            var wood=Piles.Append(trunk).Concat((v.Workplaces ?? Array.Empty<Workshop>()).SelectMany(w=>w.Places.Values)).Concat(spare).Distinct()
                .Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(p=>p.Chest!=null)
                .SelectMany(p=>Resident.Contents(p.Chest).Where(s=>s.Code!=null).GroupBy(s=>s.Code).Select(g=>(p.At,Code:g.Key,Count:g.Sum(s=>s.Count),Takes:Resident.ChestTakes(g.Key))))
                .Where(s=>s.Takes>0 && s.Count>=least*s.Takes).OrderByDescending(s=>s.Takes).ThenByDescending(s=>s.Count).FirstOrDefault();
            if (wood.At==null || ChestGround(v,who,owner,trunk) is not { } at) return false;
            who.PutUpChest(duty,owner,wood.At,at,wood.Code,wood.Takes);
            fullLook=now+NextChest;
            fullSince=0;
            return true;
        }

        // Open and level ground that belongs to nothing, as close to the chest of the house as possible. Nobody's way leads along there, because all around it is free too.
        BlockPos ChestGround(Register v,Resident who,IPlayer owner,Site trunk)
        {
            var map=api.World.BlockAccessor; var reserved=Spoken(v,false); int asked=0;
            var around=from x in Enumerable.Range(-ChestsAway,2*ChestsAway+1) from z in Enumerable.Range(-ChestsAway,2*ChestsAway+1) orderby x*x+z*z select (X:trunk.X+x,Z:trunk.Z+z);
            foreach (var (x,z) in around)
            {
                if (reserved.Contains((x,z)) || Haunted(x,z) || map.GetMapChunkAtBlockPos(new BlockPos(x,trunk.Y,z,trunk.Dimension))==null) continue;
                var at=new BlockPos(x,Resident.Surface(map,x,z,trunk.Dimension)+1,z,trunk.Dimension);
                if (Math.Abs(at.Y-trunk.Y)>4 || !(Alone ? Grounds(at) : v.Estate.Has(x,z)) || !Resident.HoldsChest(api.World,at,owner)) continue;
                if (++asked>6) return null;
                if (Reach(who,owner,v.Centre)(Place(at))) return at;
            }
            return null;
        }
    }

    public partial class Resident
    {
        internal const string SpareChest="chest-east";
        internal static int ChestTakes(string code) => code==null || !code.StartsWith("game:",StringComparison.Ordinal) ? 0 :
            code.StartsWith("game:plank-",StringComparison.Ordinal) ? 8 : Handwork.Star(code["game:".Length..],Handwork.Logs)!=null ? 2 : 0;

        internal bool HoldsMore(string duty) => Carrier()?.Inventory is { } pack && Pockets(pack,duty).Any(s=>s.Empty);
        internal void PutUpChest(string duty,IPlayer owner,Site from,BlockPos at,string wood,int count) =>
            StartAside(Society.Actions.MakeJob(duty,NewTicket()),owner,new() {["goods"]=Block(from),["tools"]=at,["store"]=at.Copy()},new[] {new Parcel(wood,count,Thing(NameOf(wood["game:".Length..])))},null,SpareChest,true);

        internal static bool HoldsChest(IWorldAccessor world,BlockPos at,IPlayer owner)
        {
            var map=world.BlockAccessor; var ground=map.GetBlock(at.DownCopy());
            bool Free(BlockPos p) => Empty(map.GetBlock(p)) && map.GetBlock(p,BlockLayersAccess.Fluid).Id==0;
            return ground.SideSolid[BlockFacing.UP.Index] && ground.BlockMaterial is EnumBlockMaterial.Soil or EnumBlockMaterial.Gravel or EnumBlockMaterial.Sand or EnumBlockMaterial.Stone && MayHandle(world,at,owner) &&
                (from x in Enumerable.Range(-1,3) from z in Enumerable.Range(-1,3) from y in new[] {0,1} select at.AddCopy(x,y,z)).All(Free) &&
                BlockFacing.HORIZONTALS.All(f=>map.GetBlock(at.AddCopy(f).Down()).SideSolid[BlockFacing.UP.Index]);
        }

        // True when it stands. While somebody is in the way they wait.
        bool SetChest(Execution a,SideJob b,IPlayer owner)
        {
            var map=World.BlockAccessor; var at=a.Site;
            VerifyCook(HoldsChest(World,at,owner),"There is no room for a chest any more");
            if (World.GetIntersectingEntities(at,new[] {new Cuboidf(0,0,0,1,1,1)},e=>e is EntityAgent { Alive: true }).Length>0) { AskForRoom(new[] {at}); return false; }
            var parts=Pockets(b.Pack,b.Job.Duty).Where(s=>!s.Empty && SmithCode(s)==b.Goods[0].Code).ToArray();
            int takes=ChestTakes(b.Goods[0].Code);
            VerifyCook(takes>0 && parts.Sum(s=>s.StackSize)>=takes,"There is not enough wood for a chest");
            var block=World.GetBlock(new AssetLocation("game",SpareChest));
            VerifyCook(block is { Id: >0 },"Nobody knows how to make a chest");
            Write("unsettled",a.Intent.Token);
            foreach (var s in parts) { int n=Math.Min(takes,s.StackSize); s.TakeOut(n); s.MarkDirty(); takes-=n; }
            var stack=new ItemStack(block);
            stack.Attributes.SetString("type","normal-generic");
            foreach (var p in new[] {at,at.UpCopy()}) if (map.GetBlock(p).Id!=0) map.SetBlock(0,p); // Grass and flowers.
            map.SetBlock(block.Id,at,stack);
            if (map.GetBlockEntity(at) is BlockEntityGenericTypedContainer box)
            {
                double x=Pos.X-at.X-.5, z=Pos.Z-at.Z-.5; // It opens towards whoever puts it down.
                box.MeshAngle=(float)(Math.Round(Math.Atan2(x,z)/(Math.PI/2))*(Math.PI/2));
                box.MarkDirty(true);
            }
            map.TriggerNeighbourBlockUpdate(at);
            map.MarkBlockDirty(at);
            if (block.GetSounds(map,at)?.Place is { } sound) World.PlaySoundAt(sound,at,0);
            World.Logger.Notification("Village: {0} puts up another chest at {1}, because all others are full.",GetName(),Membership.DisplayLocation(World,at));
            // What they still carry goes into it.
            OurVillage?.PutUp(Spot(at));
            b.Goods=Pockets(b.Pack,b.Job.Duty).Where(s=>!s.Empty).GroupBy(SmithCode).Select(g=>new Parcel(g.Key,g.Sum(s=>s.StackSize),Thing(g.First().Itemstack.GetName()))).ToArray();
            Carrier().storeInv();
            return true;
        }
    }
}
