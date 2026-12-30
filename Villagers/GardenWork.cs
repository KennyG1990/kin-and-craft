using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample.Library;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #486. A camp digs beds behind a fence, sows what still gets ripe, and brings it in. #620. Its farmer has a field, too.
    internal sealed partial class Membership
    {
        Garden.Crop[] crops;
        Garden.Crop[] Crops => crops ??= Garden.Known.Select(k=>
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
            if (weather.Count>2000) weather.Clear();
            var at=Block(Centre);
            float At(double hour) => api.World.BlockAccessor.GetClimateAt(at,EnumGetClimateMode.ForSuppliedDate_TemperatureOnly,day+hour/24)?.Temperature ?? 0;
            float early=At(5), noon=At(14);
            return weather[day]=(Math.Min(early,noon),Math.Max(early,noon));
        }
        double Today => api.World.Calendar.TotalDays;
        // #930. How many days the grain of a harvest has to last here. The length of a year can change in a world that goes on.
        (string Kind,int Year,int Days) lean;
        int Lean(Garden.Crop grain)
        {
            int year=api.World.Calendar.DaysPerYear;
            if (lean.Kind!=grain.Kind || lean.Year!=year) lean=(grain.Kind,year,Garden.Lean(grain,year,Weather));
            return lean.Days;
        }

        // A garden is worth its fence while something still gets ripe in it.
        Use Plot(string plan) => Sacks(plan).Length>0 ? new(plan,("tilth",plan==Garden.Field ? Garden.Acre : Garden.Beds)) : null;
        Garden.Crop[] Sacks(string plan) => plan==Garden.Field ? Garden.Sacks(Crops,Today,Weather,Centre is { } c ? unchecked(c.X*31+c.Z) : 0) : Garden.Brings(Crops.Where(c=>Garden.Fits(plan,c.Kind)),Today,Weather);
        // The seeds that they have with them for it. What they have already counts.
        void BringSeeds(Register v,Dictionary<string,int> packs,string plan)
        {
            var chests=Rights(v) is { } self ? Kitchen(v).Append(Trunk).Where(p=>p!=null).Distinct().Select(p=>ChestAt(p,self)).Where(c=>c!=null).ToArray() : Array.Empty<IInventory>();
            foreach (var c in Sacks(plan))
            {
                string code="seeds-"+c.Kind; int have=packs.GetValueOrDefault(code), more=(plan==Garden.Field ? Garden.Sack : Garden.Seeds)-have-chests.Sum(chest=>chest.Where(s=>!s.Empty && Resident.Plain(s)==code).Sum(s=>s.StackSize));
                if (more>0) packs[code]=have+more;
            }
        }

        // The places above the beds, where something grows.
        (string Of,long Until,Beds<BlockPos>[] All) allBeds=("",0,Array.Empty<Beds<BlockPos>>());
        const int Acres=12; // As far from the middle of their field a farmer looks after the beds of a player.
        Beds<BlockPos>[] BedsOf(Register v)
        {
            long now=api.World.ElapsedMilliseconds;
            var built=(v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Plan is Garden.Name or Garden.Field && b.Done && !b.Quit).ToArray();
            var fields=Alone ? Array.Empty<Site>() : (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>w.Duty=="farmer").Select(w=>w.Places.GetValueOrDefault("field")).Where(p=>p!=null).Distinct().ToArray();
            string of=string.Join(' ',built.Select(b=>b.Id).Concat(fields.Select(f=>f.ToString())));
            if (allBeds.Of==of && (fields.Length==0 || now<allBeds.Until)) return allBeds.All;
            var own=built.Select(b=>new Beds<BlockPos>(b.Plan,Standing(b).Tilth.Select(c=>new BlockPos(c.X,c.Y+1,c.Z,b.At.Dimension)).ToArray())).ToArray();
            if (fields.Length==0) return (allBeds=(of,0,own)).All;
            var ours=own.SelectMany(b=>b.All).ToHashSet(); // What they dug themselves is not a bed of the player's field.
            int Far(BlockPos p,Site f) => Math.Max(Math.Abs(p.X-f.X),Math.Abs(p.Z-f.Z))+4*Math.Abs(p.Y-f.Y);
            var dug=fields.Length==0 ? Array.Empty<BlockPos>() : SettlementScan.Stations(api,v.Estate).Where(s=>s.Entity is BlockEntityFarmland && !ours.Contains(s.At.UpCopy())).Select(s=>s.At).ToArray();
            // Between two fields each bed belongs to the closer one.
            return (allBeds=(of,now+5000,own.Concat(fields.Select(f=>new Beds<BlockPos>(Where(f),dug.Where(p=>Far(p,f)<=Acres && fields.All(o=>o==f || Far(p,o)>Far(p,f) || Far(p,o)==Far(p,f) && Array.IndexOf(fields,o)>Array.IndexOf(fields,f))).Select(p=>p.UpCopy()).ToArray()))).ToArray())).All;
        }
        static string Where(Site field) => $"{field.X},{field.Y},{field.Z}";
        Beds<BlockPos> PlotOf(BlockPos at) => Read() is { } v ? BedsOf(v).FirstOrDefault(p=>p.All.Any(b=>b.Equals(at))) : null;
        internal bool OurBed(BlockPos at) => PlotOf(at)!=null;
        // What grows there the farmer brings in, as long as one is up and about.
        (long Until,bool Fit) farmers;
        internal bool Harvests(Resident who)
        {
            if (Duties.Training(who.Read("trade"))=="farmer") return true;
            long now=api.World.ElapsedMilliseconds;
            if (now>=farmers.Until) farmers=(now+2000,api.World.LoadedEntities.Values.OfType<Resident>().Any(r=>r.Alive && Ours(r) && Farms(r)));
            return !farmers.Fit;
        }
        static bool Farms(Resident r) => Duties.Training(r.Read("trade"))=="farmer" && r.Fit && !r.Careful && r.Tends==null;

        // A bed where nothing grows, and that somebody can dig. What died there does not count.
        bool Open(BlockPos bed,IPlayer owner)
        {
            var map=api.World.BlockAccessor; var above=map.GetBlock(bed); var soil=map.GetBlock(bed.DownCopy());
            return (Resident.Empty(above) || Resident.Withered(above)) && (Resident.Tilled(soil) || Resident.Tillable(soil)) && Resident.MayBreak(api.World,bed,owner) && Resident.MayBreak(api.World,bed.DownCopy(),owner);
        }
        float[] Soil(BlockPos bed)
        {
            var under=bed.DownCopy();
            if (api.World.BlockAccessor.GetBlockEntity(under) is BlockEntityFarmland land) return land.Nutrients;
            int f=api.World.BlockAccessor.GetBlock(under).Fertility;
            return f>0 ? new float[] {f,f,f} : new float[] {0,0,0};
        }
        // For somebody who has these seeds: what comes into this bed, or null when it is too late for all of them.
        internal string Seed(BlockPos bed,IEnumerable<(string Kind,int Count)> seeds) =>
            PlotOf(bed) is not { } plot ? null : Garden.Sow(new[] {Soil(bed)},seeds.Select(s=>(Crop:Crops.FirstOrDefault(c=>c.Kind==s.Kind && Garden.Fits(plot.Plan,s.Kind)),s.Count)).Where(s=>s.Crop!=null),RipensNow)[0]?.Kind;
        bool RipensNow(Garden.Crop crop,float soil) => Garden.Ripens(crop,Today,Weather,soil);
        internal BlockPos NextBed(Resident who,BlockPos from,IPlayer owner,(string Kind,int Count)[] seeds)
        {
            if (Read() is not { } v || PlotOf(from) is not { } plot) return null;
            var reach=Reach(who,owner,v.Centre);
            return plot.All.Where(b=>Open(b,owner) && reach(Place(b))).OrderBy(b=>b.ManhattenDistance(from))
                .ThenBy(b=>b.X).ThenBy(b=>b.Z).FirstOrDefault(b=>Seed(b,seeds)!=null);
        }

        // Whoever has time. One at a time, because the path is narrow. True when they began. #620. Where a farmer is up and about it is their work.
        readonly Dictionary<string,long> tending=new();
        bool Tend(Register v,Resident who,string duty,IPlayer owner)
        {
            if (duty=="guard" || who.Careful || who.FreePockets(duty)<2 || BedsOf(v).Where(b=>b.Plan is Garden.Name or Garden.Field).ToArray() is not { Length: >0 } all) return false;
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            if (duty!="farmer" && people.Any(Farms)) return false;
            return all.Any(plot=>Tend(v,who,duty,owner,people,plot));
        }
        bool Tend(Register v,Resident who,string duty,IPlayer owner,Resident[] people,Beds<BlockPos> plot)
        {
            long now=api.World.ElapsedMilliseconds; var beds=plot.All;
            if (beds.Length==0) return false;
            string one=$"{plot.Plan} {beds[0].X},{beds[0].Z}"; // There can be two fields. (#529)
            if (now<tending.GetValueOrDefault(one) || Shunned(beds[0].X,beds[0].Z)) return false;
            tending[one]=now+15000;
            bool There(Site s) => s!=null && beds.Any(b=>b.X==s.X && b.Z==s.Z);
            // Nor while somebody makes a hoe or brings it.
            if (people.Any(r=>r.OpenOrder is { } o && (o.Makes==Garden.Work && There(o.Places.GetValueOrDefault("tools")) || o.Makes?.StartsWith("hoe",StringComparison.Ordinal)==true || o.Carries?.Any(c=>c.Code.StartsWith("game:hoe",StringComparison.Ordinal))==true || There(o.Places.GetValueOrDefault("patch"))))) return false;
            var chests=Kitchen(v).Append(Trunk).Where(p=>p!=null).Distinct().Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null).ToArray();
            var soils=beds.Select(Soil).ToArray();
            var grows=Crops.Where(c=>Garden.Fits(plot.Plan,c.Kind) && RipensNow(c,soils.Max(s=>s[c.Feeds]))).ToArray();
            return Reap(v,who,duty,owner,beds,chests,grows.Length>0 || duty=="farmer" && plot.Plan==Garden.Field) || Sow(v,who,duty,owner,beds,chests,grows);
        }

        // #620. In a village of a player the farmer brings the harvest into one chest. Seeds and a hoe they also take from the chests of all of them (#908). True when they began.
        bool Till(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            var trade=Trade.All[duty];
            // Without its chest or its bed they look for another one.
            bool Gone(string place,System.Func<BlockPos,bool> there) => home.Places.GetValueOrDefault(place) is { } p && !there(new(p.X,p.Y,p.Z,p.Dimension));
            if (home==null || !trade.Keeps.All(k=>home.Places.ContainsKey(k.Place)) || Gone("supply",p=>api.World.BlockAccessor.GetBlockEntity(p) is IBlockEntityContainer) || Gone("field",p=>Resident.Tilled(api.World.BlockAccessor.GetBlock(p))))
            {
                bool shared=Kitchen(v).Append(Trunk).Where(p=>p!=null).Distinct().Select(p=>ChestAt(p,owner)).Any(c=>c?.Any(s=>!s.Empty && Resident.Plain(s)?.StartsWith("seeds-",StringComparison.Ordinal)==true)==true);
                var (places,problem)=who.Settle(duty,owner,v.Centre,new Chosen(who.GetName(),home),shared);
                if (places==null || !trade.Keeps.All(k=>places.ContainsKey(k.Place))) throw new InvalidOperationException(problem ?? "I have no field here");
                if (Settle(who,duty,places) is { } news) Say(owner,news);
                home=Read().Home(who.Read("identity"));
            }
            var at=home.Places["supply"]; string where=Location(new BlockPos(at.X,at.Y,at.Z,at.Dimension)), lacks=null;
            if (Looking(home,"supply")) return false; // Somebody has it open just now.
            if (ChestAt(at,owner) is not { } chest) throw new InvalidOperationException($"I cannot open the chest at {where}");
            if (who.FreePockets(duty)<2 || BedsOf(Read()).FirstOrDefault(p=>p.Plan==Where(home.Places["field"])) is not { All.Length: >0 } plot) return false;
            var map=api.World.BlockAccessor; System.Func<Site,bool> can=null;
            foreach (var kind in plot.All.Select(b=>(At:b,What:Gives(map.GetBlock(b)))).Where(b=>b.What.Find?.Grown==true && Resident.MayBreak(api.World,b.At,owner)).GroupBy(b=>b.What.Goods).OrderByDescending(g=>g.Count()))
                if (chest.Count(s=>s.Empty)<2) lacks=$"I need two free slots for the harvest in the chest at {where}";
                else if (kind.OrderBy(b=>who.Pos.SquareDistanceTo(b.At.X+.5,b.At.Y,b.At.Z+.5)).FirstOrDefault(b=>(can??=Reach(who,owner,v.Centre))(Place(b.At))) is { At: { } first } one)
                    return who.Gather(duty,owner,at,Place(first),kind.Key,one.What.Find.Trip);
            var openBeds=plot.All.Where(b=>Open(b,owner)).ToArray();
            if (openBeds.Length==0) return lacks==null ? false : throw new InvalidOperationException(lacks);
            var soils=openBeds.Select(Soil).ToArray();
            var grows=Crops.Where(c=>RipensNow(c,soils.Max(s=>s[c.Feeds]))).ToArray();
            var chests=Kitchen(v).Append(Trunk).Where(p=>p!=null && p!=at).Distinct().Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null).Prepend((At:at,Chest:chest)).ToArray();
            if (Sow(v,who,duty,owner,openBeds,chests,grows)) return true;
            if (lacks==null)
            {
                bool weatherAllows=Crops.Any(c=>RipensNow(c,Garden.Medium));
                var seeds=CreativeConstruction ? Array.Empty<Garden.Crop>() : Crops.Where(c=>chests.Any(o=>o.Chest.Any(s=>!s.Empty && Resident.Plain(s)=="seeds-"+c.Kind))).ToArray();
                lacks=Garden.Refusal(CreativeConstruction,weatherAllows,grows.Length>0,seeds.Length>0,
                    seeds.Any(c=>RipensNow(c,Garden.Medium)),seeds.Any(grows.Contains),where);
            }
            return lacks==null ? false : throw new InvalidOperationException(lacks);
        }

        // What is ripe stays good in its bed. They bring it in when the bed is needed, when they want to eat it, or before the frost gets it.
        bool Reap(Register v,Resident who,string duty,IPlayer owner,BlockPos[] beds,(Site At,IInventory Chest)[] chests,bool again)
        {
            var map=api.World.BlockAccessor;
            var ripe=beds.Select(b=>(At:b,What:Gives(map.GetBlock(b)))).Where(b=>b.What.Find?.Grown==true).ToArray();
            if (ripe.Length==0) return false;
            bool frost=Crops.Any(c=>ripe.Any(r=>r.What.Goods.EndsWith("-"+c.Kind,StringComparison.Ordinal)) && Enumerable.Range(0,3).Any(d=>Weather((int)Today+d).Low<c.Cold+2));
            if (!again && !frost && Hunger.Lacks(Larder(v,owner),Eaters(v).Length)-Cooked(v,owner)<=0) return false;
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
            if (grows.Length==0 || beds.Where(b=>Open(b,owner)).ToArray() is not { Length: >0 } open) return false;
            int Of(IInventory chest,string code) => chest.Where(s=>!s.Empty && Resident.Plain(s)==code).Sum(s=>s.StackSize);
            var from=chests.Select(c=>(c.At,c.Chest,Seeds:grows.Select(g=>(Crop:g,Seeds:CreativeConstruction ? open.Length : Garden.Spares(Of(c.Chest,"seeds-"+g.Kind)))).Where(s=>s.Seeds>0).ToArray())).OrderByDescending(c=>c.Seeds.Sum(s=>s.Seeds)).FirstOrDefault();
            if (from.Seeds is not { Length: >0 } seeds) return false;
            var reach=Reach(who,owner,v.Centre);
            if ((open=open.Where(b=>reach(Place(b))).ToArray()).Length==0) return false;
            ItemSlot Hoe(IInventory chest) => chest.FirstOrDefault(s=>!s.Empty && Resident.Hoe(s));
            var hoe=CreativeConstruction ? null : Hoe(from.Chest);
            if (!CreativeConstruction && hoe==null && open.Any(b=>!Resident.Tilled(map.GetBlock(b.DownCopy()))))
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
            // #720. A depleted bed may have no viable crop even when its neighbours do.
            // Keep the destination paired with the seeds the farmer can actually carry.
            bool wantsHoe=CreativeConstruction ? open.Any(b=>!Resident.Tilled(map.GetBlock(b.DownCopy()))) : hoe!=null;
            int seedSlots=Math.Max(0,who.FreePockets(duty)-(wantsHoe ? 1 : 0));
            var sowing=Garden.Sow(open.Select(Soil),seeds.Select(s=>(s.Crop,s.Seeds)),RipensNow);
            var goods=Garden.PackSeeds(sowing,seedSlots,kind=>who.StackOf("seeds-"+kind))
                .Select(p=>new Parcel("game:seeds-"+p.Kind,p.Count,p.Kind+" seeds"))
                .ToList();
            if (goods.Count==0) return false;
            if (wantsHoe) goods.Add(new("game:"+(CreativeConstruction ? Garden.Tool : Resident.Plain(hoe)),1,"hoe"));
            int first=Array.FindIndex(sowing,c=>c!=null && goods.Any(g=>g.Code=="game:seeds-"+c.Kind));
            who.Farm(duty,owner,from.At,Place(open[first]),goods.ToArray());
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
            if (Seeds() is { Length: >0 } carried && village?.NextBed(this,bed,owner,carried)?.Equals(bed)==true && village.Seed(bed,carried) is { } kind)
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
            if (Seeds() is not { Length: >0 } left || village?.NextBed(this,bed,owner,left) is not { } next || next.Equals(bed) || !Tilled(map.GetBlock(next.DownCopy())) && !bag.Any(Hoe)) return true;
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
