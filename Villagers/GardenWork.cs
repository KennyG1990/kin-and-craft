using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample.Library;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #486. A camp digs beds behind a fence, sows what still gets ripe, and brings it in.
    internal sealed partial class Membership
    {
        static readonly string[] Vegetables={"turnip","carrot","onion","parsnip","cabbage"};
        Garden.Crop[] crops;
        Garden.Crop[] Crops => crops ??= Vegetables.Select(k=>
        {
            if (api.World.GetBlock(new AssetLocation("game","crop-"+k+"-1"))?.CropProps is not { } p || api.World.GetItem(new AssetLocation("game","seeds-"+k))==null) return null;
            double months=p.TotalGrowthDays>0 ? p.TotalGrowthDays/12 : p.TotalGrowthMonths;
            return new Garden.Crop(k,(int)p.RequiredNutrient,months*api.World.Calendar.DaysPerMonth/Math.Max(.01,api.World.Config.GetDecimal("cropGrowthRateMul",1)),(float)p.ColdDamageBelow,(float)p.HeatDamageAbove,p.NutrientConsumption);
        }).Where(c=>c!=null).ToArray();

        // The coldest and the warmest hour of a day, by the climate of this place.
        readonly Dictionary<int,(float Low,float High)> weather=new();
        (float Low,float High) Weather(int day)
        {
            if (weather.TryGetValue(day,out var known)) return known;
            if (weather.Count>500) weather.Clear();
            var at=Block(Centre);
            float At(double hour) => api.World.BlockAccessor.GetClimateAt(at,EnumGetClimateMode.ForSuppliedDate_TemperatureOnly,day+hour/24)?.Temperature ?? 0;
            float early=At(5), noon=At(14);
            return weather[day]=(Math.Min(early,noon),Math.Max(early,noon));
        }
        double Today => api.World.Calendar.TotalDays;

        // A garden is worth its fence while something still gets ripe in it.
        Use Plot() => Garden.Brings(Crops,Today,Weather).Length>0 ? new(Garden.Name,("tilth",Garden.Beds)) : null;
        // The seeds that they have with them for it. What they have already counts.
        void BringSeeds(Register v,Dictionary<string,int> packs)
        {
            var chests=Rights(v) is { } self ? Kitchen(v).Append(Trunk).Where(p=>p!=null).Distinct().Select(p=>ChestAt(p,self)).Where(c=>c!=null).ToArray() : Array.Empty<IInventory>();
            foreach (var c in Garden.Brings(Crops,Today,Weather))
            {
                string code="seeds-"+c.Kind; int have=packs.GetValueOrDefault(code), more=Garden.Seeds-have-chests.Sum(chest=>chest.Where(s=>!s.Empty && Resident.Plain(s)==code).Sum(s=>s.StackSize));
                if (more>0) packs[code]=have+more;
            }
        }

        // The places above the beds, where something grows.
        (string Garden,BlockPos[] All) beds;
        BlockPos[] GardenBeds(Register v)
        {
            if (v.Buildings?.LastOrDefault(b=>b.Plan==Garden.Name && b.Done && !b.Quit) is not { } garden) return Array.Empty<BlockPos>();
            if (beds.Garden!=garden.Id) beds=(garden.Id,Standing(garden).Tilth.Select(c=>new BlockPos(c.X,c.Y+1,c.Z,garden.At.Dimension)).ToArray());
            return beds.All;
        }
        internal bool OurBed(BlockPos at) => Read() is { } v && GardenBeds(v).Any(p=>p.Equals(at));

        // A bed where nothing grows, and that somebody can dig. What died there does not count.
        bool Open(BlockPos bed,IPlayer owner)
        {
            var map=api.World.BlockAccessor; var above=map.GetBlock(bed); var soil=map.GetBlock(bed.DownCopy());
            return (Resident.Empty(above) || Resident.Withered(above)) && (Resident.Tilled(soil) || Resident.Tillable(soil)) && Resident.MayBreak(api.World,bed,owner) && Resident.MayBreak(api.World,bed.DownCopy(),owner);
        }
        float[] Soil(BlockPos bed) => (api.World.BlockAccessor.GetBlockEntity(bed.DownCopy()) as BlockEntityFarmland)?.Nutrients ?? new float[] {50,50,50};
        // For somebody who has these seeds: what comes into this bed, or null when it is too late for all of them.
        internal string Seed(BlockPos bed,IEnumerable<(string Kind,int Count)> seeds) =>
            Garden.Sow(new[] {Soil(bed)},seeds.Select(s=>(Crop:Crops.FirstOrDefault(c=>c.Kind==s.Kind),s.Count)).Where(s=>s.Crop!=null),RipensNow)[0]?.Kind;
        bool RipensNow(Garden.Crop crop,float soil) => Garden.Ripens(crop,Today,Weather,soil);
        internal BlockPos NextBed(BlockPos from,IPlayer owner) => Read() is { } v ? GardenBeds(v).Where(b=>Open(b,owner)).OrderBy(b=>b.ManhattenDistance(from)).ThenBy(b=>b.X).ThenBy(b=>b.Z).FirstOrDefault() : null;

        // Whoever has time. One at a time, because the path is narrow. True when they began.
        long tending;
        bool Tend(Register v,Resident who,string duty,IPlayer owner)
        {
            long now=api.World.ElapsedMilliseconds;
            if (!Alone || duty=="guard" || who.Careful || now<tending || who.FreePockets(duty)<2 || GardenBeds(v) is not { Length: >0 } beds || Shunned(beds[0].X,beds[0].Z)) return false;
            tending=now+15000;
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            bool There(Site s) => s!=null && beds.Any(b=>b.X==s.X && b.Z==s.Z);
            // Nor while somebody makes a hoe or brings it.
            if (people.Any(r=>r.OpenOrder is { } o && (o.Makes==Garden.Work || o.Makes?.StartsWith("hoe",StringComparison.Ordinal)==true || o.Carries?.Any(c=>c.Code.StartsWith("game:hoe",StringComparison.Ordinal))==true || There(o.Places.GetValueOrDefault("patch"))))) return false;
            var chests=Kitchen(v).Append(Trunk).Where(p=>p!=null).Distinct().Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null).ToArray();
            var soils=beds.Select(Soil).ToArray();
            var grows=Crops.Where(c=>RipensNow(c,soils.Max(s=>s[c.Feeds]))).ToArray();
            return Reap(v,who,duty,owner,beds,chests,grows.Length>0) || Sow(v,who,duty,owner,beds,chests,grows);
        }

        // What is ripe stays good in its bed. They bring it in when the bed is needed, when they want to eat it, or before the frost gets it.
        bool Reap(Register v,Resident who,string duty,IPlayer owner,BlockPos[] beds,(Site At,IInventory Chest)[] chests,bool again)
        {
            var map=api.World.BlockAccessor;
            var ripe=beds.Select(b=>(At:b,What:Gives(map.GetBlock(b)))).Where(b=>b.What.Find?.Grown==true).ToArray();
            if (ripe.Length==0) return false;
            bool frost=Crops.Any(c=>ripe.Any(r=>r.What.Goods=="vegetable-"+c.Kind) && Enumerable.Range(0,3).Any(d=>Weather((int)Today+d).Low<c.Cold+2));
            if (!again && !frost && Hunger.Lacks(Larder(v,owner),Eaters(v).Length)<=0) return false;
            foreach (var kind in ripe.GroupBy(r=>r.What.Goods).OrderByDescending(g=>g.Count()))
                if (Piles.Select(p=>(At:p,Chest:ChestAt(p,owner))).FirstOrDefault(c=>c.Chest?.Count(s=>s.Empty)>=2) is { Chest: { } } to && Reach(who,owner,v.Centre)(Place(kind.First().At)))
                {
                    nextFruits=0;
                    return who.Gather(duty,owner,to.At,Place(kind.First().At),kind.Key,kind.First().What.Find.Trip);
                }
            return false;
        }

        bool Sow(Register v,Resident who,string duty,IPlayer owner,BlockPos[] beds,(Site At,IInventory Chest)[] chests,Garden.Crop[] grows)
        {
            var map=api.World.BlockAccessor;
            var reach=Reach(who,owner,v.Centre);
            var open=beds.Where(b=>Open(b,owner) && reach(Place(b))).ToArray();
            if (open.Length==0 || grows.Length==0) return false;
            int Of(IInventory chest,string code) => chest.Where(s=>!s.Empty && Resident.Plain(s)==code).Sum(s=>s.StackSize);
            var from=chests.Select(c=>(c.At,c.Chest,Seeds:grows.Select(g=>(Crop:g,Seeds:Garden.Spares(Of(c.Chest,"seeds-"+g.Kind)))).Where(s=>s.Seeds>0).ToArray())).OrderByDescending(c=>c.Seeds.Sum(s=>s.Seeds)).FirstOrDefault();
            if (from.Seeds is not { Length: >0 } seeds) return false;
            ItemSlot Hoe(IInventory chest) => chest.FirstOrDefault(s=>!s.Empty && Resident.Hoe(s));
            var hoe=Hoe(from.Chest);
            if (hoe==null && open.Any(b=>!Resident.Tilled(map.GetBlock(b.DownCopy()))))
            {
                var other=chests.FirstOrDefault(c=>Hoe(c.Chest)!=null);
                if (other.Chest!=null && from.Chest.Any(s=>s.Empty))
                {
                    who.StartErrand(duty,owner,new(other.At,from.At,other.At==Trunk ? Shelf.House : Shelf.Common,new[] {new Parcel("game:"+Resident.Plain(Hoe(other.Chest)),1,"hoe")}));
                    return true;
                }
                if (other.Chest==null && Prepare(who,duty,owner,chests,Garden.Tool,v,1,from.At)) return true;
                open=open.Where(b=>Resident.Tilled(map.GetBlock(b.DownCopy()))).ToArray();
                if (open.Length==0) return false;
            }
            var goods=Garden.Sow(open.Select(Soil),seeds.Select(s=>(s.Crop,s.Seeds)),RipensNow).Where(c=>c!=null).GroupBy(c=>c.Kind).Select(g=>new Parcel("game:seeds-"+g.Key,g.Count(),g.Key+" seeds")).OrderByDescending(g=>g.Count).Take(who.FreePockets(duty)-1).ToList();
            if (goods.Count==0) return false;
            if (hoe!=null) goods.Add(new("game:"+Resident.Plain(hoe),1,"hoe"));
            who.Farm(duty,owner,from.At,Place(open[0]),goods.ToArray());
            return true;
        }
    }

    public partial class Resident
    {
        internal static bool Tilled(Block block) => block is BlockFarmland;
        internal static bool Tillable(Block block) => block.Code is { Domain: "game" } code && code.Path.StartsWith("soil-",StringComparison.Ordinal) && block.Fertility>0;
        internal static bool Withered(Block block) => block.Code?.Path=="deadcrop";
        internal static bool Hoe(ItemSlot s) => !s.Empty && s.Itemstack.Collectible.Code is { Domain: "game" } code && code.Path.StartsWith("hoe-",StringComparison.Ordinal);

        internal void Farm(string duty,IPlayer owner,Site chest,Site bed,Parcel[] goods) =>
            StartAside(Society.Actions.MakeJob(duty,NewTicket()),owner,new() {["goods"]=Block(chest),["tools"]=Block(bed),["store"]=Block(chest)},goods,null,Garden.Work);

        // One bed: what died comes out, the soil is turned, and a seed goes in. True when there is nothing more to do.
        bool Cultivate(Execution a,SideJob b,IPlayer owner)
        {
            var map=World.BlockAccessor; var village=OurVillage; BlockPos bed=a.Site, under=bed.DownCopy();
            var bag=Pockets(b.Pack,b.Job.Duty).ToArray();
            (string Kind,int Count)[] Seeds() => bag.Where(s=>Plain(s)?.StartsWith("seeds-",StringComparison.Ordinal)==true).GroupBy(Plain).Select(g=>(g.Key["seeds-".Length..],g.Sum(s=>s.StackSize))).ToArray();
            if (village?.NextBed(bed,owner)?.Equals(bed)==true && village.Seed(bed,Seeds()) is { } kind)
            {
                var soil=map.GetBlock(under);
                if (!Tilled(soil) && bag.FirstOrDefault(Hoe) is { } hoe && World.GetBlock(new AssetLocation("game","farmland-dry-"+soil.Variant["fertility"])) is { Id: >0 } field)
                {
                    WhatIsLeft(under,out var kept);
                    map.SetBlock(field.Id,under);
                    (map.GetBlockEntity(under) as BlockEntityFarmland)?.OnCreatedFromSoil(soil,kept);
                    map.MarkBlockDirty(under);
                    hoe.Itemstack.Collectible.DamageItem(World,this,hoe);
                    if (soil.Sounds!=null) World.PlaySoundAt(soil.Sounds.Place,under,.4);
                }
                if (map.GetBlockEntity(under) is BlockEntityFarmland land)
                {
                    if (Withered(map.GetBlock(bed)))
                        foreach (var gives in map.GetBlock(bed).GetDrops(World,bed,null) ?? Array.Empty<ItemStack>()) // Such as a seed.
                        {
                            var slot=new DummySlot(gives);
                            foreach (var to in bag.Where(s=>s.Empty || s.CanTakeFrom(slot)).OrderBy(s=>s.Empty).ToArray()) if (!slot.Empty) slot.TryPutInto(World,to,slot.StackSize);
                            if (!slot.Empty) World.SpawnItemEntity(slot.Itemstack,bed.ToVec3d().Add(.5,.3,.5));
                        }
                    if (map.GetBlock(bed).Id!=0) map.SetBlock(0,bed); // Grass, or what died there.
                    var seed=bag.First(s=>Plain(s)=="seeds-"+kind);
                    if (land.TryPlant(World.GetBlock(new AssetLocation("game","crop-"+kind+"-1")),seed,this,new BlockSelection {Position=under,Face=BlockFacing.UP}))
                    {
                        seed.TakeOut(1);
                        World.PlaySoundAt(new AssetLocation("game:sounds/block/plant"),bed.X+.5,bed.Y,bed.Z+.5);
                    }
                }
                foreach (var s in bag) s.MarkDirty();
                b.Goods=bag.Where(s=>!s.Empty).GroupBy(SmithCode).Select(g=>new Parcel(g.Key,g.Sum(s=>s.StackSize),Thing(g.First().Itemstack.GetName()))).ToArray();
                Carrier().storeInv();
            }
            if (Seeds() is not { Length: >0 } left || village?.NextBed(bed,owner) is not { } next || next.Equals(bed) || village.Seed(next,left)==null || !Tilled(map.GetBlock(next.DownCopy())) && !bag.Any(Hoe)) return true;
            MoveOn(a,next);
            return false;
        }

        // What the soil still has, when somebody has used it before.
        void WhatIsLeft(BlockPos under,out Vintagestory.API.Datastructures.TreeAttribute kept)
        {
            kept=null;
            if (World.BlockAccessor.GetBlockEntity(under) is not BlockEntitySoilNutrition soil) return;
            soil.ToTreeAttributes(kept=new());
        }
    }
}
