using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #622. The baker of a community that nobody owns. They grind the grain that everybody harvested, fetch water in a bucket, and bake
    // enough for all of them.
    internal sealed partial class Membership
    {
        internal const string Bakehouse="bakehouse";
        const string Bucket="game:woodbucket";
        double dry=double.MinValue/2; // When somebody last found no water that they can walk to.

        // How many loaves should lie there.
        int BreadFor(Register v) => Math.Max(StockLevel.Wanted(v.Wanted,Usual,"baker"),2*Eaters(v).Length);

        // What the next bread needs and nobody brings: a bucket, water in it, and flour. True when they began with something.
        bool ForBread(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (duty!="baker" || home?.Places.GetValueOrDefault("supply") is not { } at || ChestAt(at,owner) is not { } supply || who.FreePockets(duty)==0 || Looking(home)) return false;
            // Somebody who died or went away has left something in the oven, and nobody bakes in a full one.
            if (home.Places.GetValueOrDefault("oven") is { } stands && home.Places.GetValueOrDefault("store") is { } shelf && Resident.Leftover(api.World,Block(stands)) is { } left && ChestAt(shelf,owner)?.Any(s=>s.Empty)==true &&
                !api.World.LoadedEntities.Values.OfType<Resident>().Any(r=>r!=who && r.Alive && r.Uses(stands))) { who.Unbake(duty,owner,stands,shelf,left); return true; }
            if (CreativeConstruction || InStore(Trade.All[duty],home,owner)>=BreadFor(v)) return false;
            var can=Reach(who,owner,v.Centre);
            // The bucket came with the things for the bakehouse, so it can still lie with those of the builder.
            var others=Kitchen(v).Select(p=>(At:p,Whose:Shelf.Common)).Append((At:Trunk,Whose:Shelf.House)).Where(p=>p.At!=null && p.At!=at && can(p.At))
                .Select(p=>(p.At,p.Whose,Chest:ChestAt(p.At,owner))).Where(c=>c.Chest!=null).ToArray();
            static bool Pail(ItemSlot s) => !s.Empty && s.StackSize==1 && Resident.Stocked(s) is { Code: Bucket, Holds: null or "waterportion" };
            bool Room(string code) => Fits(supply,code);

            var pail=supply.Where(Pail).OrderByDescending(s=>Resident.Stocked(s).Holds!=null ? Resident.Stocked(s).Left : 0).FirstOrDefault();
            if (pail==null)
            {
                var from=others.FirstOrDefault(c=>c.Chest.Any(Pail));
                if (from.Chest==null || !supply.Any(s=>s.Empty)) return false;
                who.StartErrand(duty,owner,new(from.At,at,from.Whose,new[] {new Parcel(Bucket,1,"bucket",Resident.Stocked(from.Chest.First(Pail)).Holds)}));
                return true;
            }
            var water=Resident.Stocked(pail);
            if ((water.Holds==null ? 0 : water.Left)<Bread.Oven*Bread.Litre && Hour-dry is <0 or >=12)
            {
                if (who.Bank(owner,v.Centre) is { } bank) { who.Draw(duty,owner,at,bank,water.Holds); return true; }
                dry=Hour;
            }

            if (supply.Where(s=>!s.Empty && Bread.Flour(Resident.Plain(s))).Select(s=>s.StackSize).DefaultIfEmpty(0).Max()>=Bread.Oven) return false;
            var flour=others.SelectMany(c=>c.Chest.Where(s=>!s.Empty && Bread.Flour(Resident.Plain(s))).Select(s=>(c.At,c.Whose,Slot:s))).OrderByDescending(f=>f.Slot.StackSize).FirstOrDefault(f=>Room(Resident.Plain(f.Slot)));
            if (flour.Slot!=null)
            {
                who.StartErrand(duty,owner,new(flour.At,at,flour.Whose,new[] {new Parcel(Codes.Full(Resident.Plain(flour.Slot)),flour.Slot.StackSize,flour.Slot.Itemstack.GetName().ToLowerInvariant())}));
                return true;
            }
            if (Quern(v,can) is not { } quern) return false;
            var harvest=others.Select(c=>(c.At,c.Chest)).Prepend((At:at,Chest:supply)).ToArray();
            int spare=harvest.SelectMany(c=>c.Chest).Where(s=>!s.Empty && Bread.Ground(Resident.Plain(s))!=null).Sum(s=>s.StackSize)-Bread.Porridge;
            if (spare<=0) return false;
            var grain=harvest.SelectMany(c=>c.Chest.Where(s=>!s.Empty && Bread.Ground(Resident.Plain(s))!=null).GroupBy(Resident.Plain)
                .Select(g=>(c.At,Code:g.Key,Count:g.Sum(s=>s.StackSize)))).Where(g=>Room(Bread.Ground(g.Code))).OrderByDescending(g=>Math.Min(Bread.Grist,g.Count)).ThenByDescending(g=>g.At==at).FirstOrDefault();
            if (grain.Code==null) return false;
            who.Grind(duty,owner,grain.At,quern,at,grain.Code,Math.Min(Math.Min(Bread.Grist,spare),grain.Count));
            return true;
        }

        // The quern that stands in one of their houses.
        Site Quern(Register v,System.Func<Site,bool> can) => (v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Done && !b.Quit)
            .SelectMany(b=>Standing(b).Pieces.Where(p=>p.Role=="quern").Select(p=>new Site(p.At.X,p.At.Y,p.At.Z,b.At.Dimension)))
            .FirstOrDefault(p=>Resident.Mills(api.World.BlockAccessor.GetBlock(Block(p))) && can(p));

        // Whether there is something to bake with, or will be: grain or flour that lies in one of their chests.
        bool Harvested(Register v,IPlayer self) => Kitchen(v).Select(p=>ChestAt(p,self)).Where(c=>c!=null).SelectMany(c=>c)
            .Where(s=>!s.Empty && (Bread.Ground(Resident.Plain(s))!=null || Bread.Flour(Resident.Plain(s)))).Sum(s=>s.StackSize)>=Bread.Grist;
    }

    public partial class Resident
    {
        internal static bool Mills(Block block) => block?.Code?.Domain=="game" && block.FirstCodePart()=="quern";

        internal void Grind(string duty,IPlayer owner,Site from,Site quern,Site to,string grain,int count) =>
            StartAside(Society.Actions.MakeJob(duty,NewTicket()),owner,new() {["goods"]=Block(from),["tools"]=Block(quern),["store"]=Block(to)},
                new[] {new Parcel(Codes.Full(grain),count,Thing(NameOf(grain)))},null,Bread.Ground(grain));

        // What lies in an oven that is out, or null.
        internal static ItemStack Leftover(IWorldAccessor world,BlockPos at) => world.BlockAccessor.GetBlockEntity(at) is BlockEntityOven { IsBurning: false } oven ? oven.Inventory.FirstOrDefault(s=>!s.Empty)?.Itemstack : null;
        internal void Unbake(string duty,IPlayer owner,Site oven,Site to,ItemStack left) =>
            StartAside(Society.Actions.GatherJob(duty,NewTicket()),owner,new() {["patch"]=Block(oven),["store"]=Block(to)},new[] {new Parcel(left.Collectible.Code.ToString(),1,Thing(left.GetName()))},VillageSample.Shelf.Oven);
        bool Empty(Execution a,SideJob b)
        {
            var bag=Pockets(b.Pack,b.Job.Duty).ToArray();
            if (Leftover(World,a.Site)!=null)
            {
                var oven=(BlockEntityOven)World.BlockAccessor.GetBlockEntity(a.Site);
                Write("unsettled",a.Intent.Token);
                foreach (var from in oven.Inventory.Where(s=>!s.Empty))
                    if ((bag.FirstOrDefault(s=>!s.Empty && s.CanTakeFrom(from)) ?? bag.FirstOrDefault(s=>s.Empty)) is { } to) from.TryPutInto(World,to,from.StackSize);
                if (OvenBakingData?.GetValue(oven) is OvenItemData[] data) foreach (var one in data) if (one!=null) one.CurHeightMul=1;
                oven.MarkDirty(true);
                foreach (var s in bag) s.MarkDirty();
                Carrier().storeInv();
            }
            b.Lost=bag.All(s=>s.Empty);
            if (!b.Lost) b.Goods=bag.Where(s=>!s.Empty).GroupBy(SmithCode).Select(g=>new Parcel(g.Key,g.Sum(s=>s.StackSize),Thing(g.First().Itemstack.GetName()))).ToArray();
            return true;
        }

        internal void Draw(string duty,IPlayer owner,Site chest,BlockPos bank,string holds) =>
            StartAside(Society.Actions.MakeJob(duty,NewTicket()),owner,new() {["goods"]=Block(chest),["tools"]=bank,["store"]=Block(chest)},
                new[] {new Parcel("game:woodbucket",1,"bucket",holds)},null,Bread.Water);

        // Fresh water that lies open or under ice, at this place or right below it.
        BlockPos Spring(BlockPos at)
        {
            var map=World.BlockAccessor;
            bool Wet(BlockPos p) => map.GetBlock(p,BlockLayersAccess.Fluid) is var fluid && (fluid.LiquidCode=="water" || Frozen(fluid)) && map.GetBlock(p,BlockLayersAccess.Solid).Id==0;
            return Wet(at) ? at.Copy() : map.GetBlock(at,BlockLayersAccess.Solid) is var over && (over.Id==0 || Weed(over)) && Wet(at.DownCopy()) ? at.DownCopy() : null;
        }
        // The nearest place beside water, seen from the bank where they can stand. Null when there is none.
        internal BlockPos Bank(IPlayer owner,Site centre) => SurveyFloor(owner,centre).OrderBy(c=>c.Value).SelectMany(c=>BlockFacing.HORIZONTALS.Select(d=>c.Key.AddCopy(d)))
            .FirstOrDefault(p=>Spring(p)!=null && MayHandle(World,p,owner));

        void Fill(SideJob b,BlockPos at)
        {
            var bucket=Pockets(b.Pack,b.Job.Duty).FirstOrDefault(s=>!s.Empty && SmithCode(s)=="game:woodbucket");
            VerifyCook(bucket?.Itemstack.Block is BlockLiquidContainerBase,"My bucket is gone");
            var spring=Spring(at);
            VerifyCook(spring is not null,"There is no water here any more");
            if (World.BlockAccessor.GetBlock(spring,BlockLayersAccess.Fluid) is var ice && Frozen(ice)) ice.OnBlockBroken(World,spring,null); // #928. Water is below it.
            ((BlockLiquidContainerBase)bucket.Itemstack.Block).TryFillFromBlock(bucket,this,spring);
            bucket.MarkDirty();
            VerifyCook(Stocked(bucket).Holds=="waterportion","I could not fill my bucket");
            b.Goods=new[] {new Parcel("game:woodbucket",1,"bucket of water","waterportion")};
            Carrier().storeInv();
        }

        // One more grain. True when all of them are ground. It takes as long as when a player turns the quern.
        bool Mill(SideJob b,BlockPos at)
        {
            VerifyCook(Mills(World.BlockAccessor.GetBlock(at)),"The quern is gone");
            var bag=Pockets(b.Pack,b.Job.Duty).ToArray();
            ItemSlot Grain() => bag.FirstOrDefault(s=>!s.Empty && (Bread.Ground(Plain(s))==b.Makes || b.Makes==Firebricks.PowderFlint && Plain(s)==Firebricks.CalcinedFlint));
            if (Grain() is { } grain)
            {
                var flour=grain.Itemstack.Collectible.GrindingProps?.GroundStack?.ResolvedItemstack;
                VerifyCook(flour!=null && Codes.Short(flour.Collectible.Code.ToString())==b.Makes,NoRecipe);
                var to=bag.FirstOrDefault(s=>!s.Empty && Plain(s)==b.Makes && s.StackSize+flour.StackSize<=s.Itemstack.Collectible.MaxStackSize) ?? bag.FirstOrDefault(s=>s.Empty);
                VerifyCook(to!=null,"My pack is full");
                grain.TakeOut(1);
                if (to.Empty) to.Itemstack=flour.Clone(); else to.Itemstack.StackSize+=flour.StackSize;
                foreach (var s in bag) s.MarkDirty();
                World.PlaySoundAt(new AssetLocation("game:sounds/block/quern"),at.X+.5,at.Y+.5,at.Z+.5,null,true,12,.6f);
                b.Goods=bag.Where(s=>!s.Empty).GroupBy(SmithCode).Select(g=>new Parcel(g.Key,g.Sum(s=>s.StackSize),Thing(g.First().Itemstack.GetName()))).ToArray();
                Carrier().storeInv();
            }
            return Grain()==null;
        }
    }
}
