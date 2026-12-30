using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #318. How they find it and take it home.
    internal sealed partial class Membership
    {
        const int Outlying=24; // #689. Earth is everywhere. So nobody digs it out between the houses.
        const int Wide=HomeReach, Hop=16; // How far around the middle they look for it, and how far they go on from one place to the next, also when home is closer.

        // For each block of the game what it is to them, and what it gives.
        (Find Find,string Goods)[] gives;
        internal (Find Find,string Goods) Gives(Block block)
        {
            if (gives==null)
            {
                var all=new (Find,string)[api.World.Blocks.Max(b=>b?.Id ?? 0)+1];
                foreach (var b in api.World.Blocks)
                {
                    // #472. The game keeps apart what a plant gives when it is picked and when it is torn out.
                    if (b?.Code is { Domain: "game" } plant && Find.All.FirstOrDefault(f=>f.Eaten && plant.Path.StartsWith(f.Blocks,StringComparison.Ordinal)) is { } eaten)
                    {
                        string fruit=eaten.Ripens ? "fruit-"+b.Variant["type"] : eaten.Grown ? b.CropProps is { } grows && b.LastCodePart()==grows.GrowthStages.ToString() ? b.Drops?.Select(d=>d.ResolvedItemstack?.Collectible.Code.Path).FirstOrDefault(p=>p!=null && Find.All.Any(f=>f.Grown && Material.Like(p,f.Goods))) : null : plant.Path.EndsWith("-normal",StringComparison.Ordinal) ? plant.Path : null;
                        if (fruit!=null && Resident.Wholesome(eaten.Ripens || eaten.Grown ? api.World.GetItem(new AssetLocation("game",fruit)) : b)) all[b.Id]=(eaten.Grown ? Find.All.First(f=>f.Grown && Material.Like(fruit,f.Goods)) : eaten,fruit);
                        continue;
                    }
                    if (b?.Code is { Domain: "game" } code && Find.All.Any(f=>code.Path.StartsWith(f.Blocks,StringComparison.Ordinal)))
                        foreach (var drop in b.Drops ?? Array.Empty<BlockDropItemStack>())
                            if (drop.Tool is null or EnumTool.Knife && drop.ResolvedItemstack?.Collectible.Code is { Domain: "game" } what && Find.Of(code.Path,what.Path) is { } find) { all[b.Id]=(find,what.Path); break; }
                }
                gives=all;
            }
            return block.Id<gives.Length ? gives[block.Id] : default;
        }

        // What lies in the land around the middle of the village, by the height of each column. 0 where there is nothing of it.
        sealed record Lying(Dictionary<string,int[,]> High)
        {
            internal Dictionary<string,int> Much {get;init;}=new(); // How many of it all of that gives. A boulder gives several stones. (#608)
            readonly Dictionary<string,int> counted=new();
            internal int Count(string goods)
            {
                if (!High.TryGetValue(goods,out var all)) return 0;
                if (counted.TryGetValue(goods,out int known)) return known;
                int count=0;
                foreach (int y in all) if (y!=0) count++;
                return counted[goods]=count;
            }
        }
        // How many places with it somebody finds who goes on from this one, as far as they go for more before they walk home.
        static int Around(Lying land,Register v,string goods,Site from,Site home)
        {
            var all=land.High[goods]; double far=OnTheWay(from,home); int count=0;
            for (int x=0;x<=2*Wide;x++) for (int z=0;z<=2*Wide;z++) if (all[x,z]!=0 && Math.Pow(v.Centre.X-Wide+x-from.X,2)+Math.Pow(v.Centre.Z-Wide+z-from.Z,2)<=far*far) count++;
            return count;
        }
        static int OnTheWay(Site from,Site home) => Math.Max(Hop,(int)Math.Sqrt(Math.Pow(home.X-from.X,2)+Math.Pow(home.Z-from.Z,2)));

        Lying Look(Register v)
        {
            var map=api.World.BlockAccessor; var at=new BlockPos(v.Centre.Dimension); var high=new Dictionary<string,int[,]>(); var much=new Dictionary<string,int>();
            for (int x=0;x<=2*Wide;x++) for (int z=0;z<=2*Wide;z++)
            {
                int y=Resident.Surface(map,v.Centre.X-Wide+x,v.Centre.Z-Wide+z,v.Centre.Dimension); // Clay and earth lie below the snow. (#929)
                for (int up=0;up<2;up++)
                {
                    if (Math.Abs(y+up-v.Centre.Y)>8 || Gives(map.GetBlock(at.Set(v.Centre.X-Wide+x,y+up,v.Centre.Z-Wide+z))) is not { Find: { } find } it) continue;
                    if (!high.TryGetValue(it.Goods,out var there)) high[it.Goods]=there=new int[2*Wide+1,2*Wide+1];
                    // Whoever digs stands beside the place above it.
                    there[x,z]=find.Digs ? y+up+1 : y+up; much[it.Goods]=much.GetValueOrDefault(it.Goods)+Math.Max(1,find.Gives);
                }
            }
            return new(high) {Much=much};
        }

        // Within one look around they ask many times where they can walk to, and the answer takes a while.
        (Resident Who,long At,System.Func<Site,bool> Can) strides;
        System.Func<Site,bool> Reach(Resident who,IPlayer owner,Site centre)
        {
            long now=api.World.ElapsedMilliseconds;
            if (strides.Who!=who || now-strides.At is <0 or >500) strides=(who,now,who.Walkable(owner,centre));
            return strides.Can;
        }
        // What somebody saw and could not get to. They do not look for a way there again and again.
        const int InVain=180000;
        readonly Dictionary<(string Who,string What),long> beyond=new();
        bool Beyond(Resident who,string what) => beyond.GetValueOrDefault((who.Read("identity"),what))>api.World.ElapsedMilliseconds;
        void Beyond(Resident who,string what,int until) => beyond[(who.Read("identity"),what)]=api.World.ElapsedMilliseconds+until;
        // #608. Stones or clay that lie there although nobody gets to them, since when, and when somebody looked last. After the second look nobody counts on them for a day.
        readonly Dictionary<string,(double First,double Last)> barren=new();
        bool Barren(string goods) => barren.TryGetValue(goods,out var b) && b.Last-b.First>=.5 && Hour-b.Last is >=0 and <24;
        void InReach(string goods,bool can)
        {
            if (!Stony(goods) && !Handwork.Earth(goods)) return;
            if (can) barren.Remove(goods);
            else barren[goods]=(barren.TryGetValue(goods,out var b) && Hour-b.Last is >=0 and <24 ? b.First : Hour,Hour);
        }

        // #663. In how many places with it somebody of them can take it. It counts no further than that many.
        int Fetchable(Register v,Lying land,string goods,int most)
        {
            if (!land.High.TryGetValue(goods,out var all) || Find.For(goods) is not { } find || Rights(v) is not { } owner ||
                api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive && Ours(r) && r is not Child && r.MountedOn==null).OrderBy(r=>r.EntityId).FirstOrDefault() is not { } who) return 0;
            var can=Reach(who,owner,v.Centre); int count=0;
            for (int x=0;x<=2*Wide;x++) for (int z=0;z<=2*Wide;z++)
                if (all[x,z] is > 0 and var y && new Site(v.Centre.X-Wide+x,y,v.Centre.Z-Wide+z,v.Centre.Dimension) is var at && !Shunned(at.X,at.Z) && can(at) && who.MayTake(Block(at),find,owner,null) && ++count>=most) return count;
            return count;
        }

        // The closest place with enough of it that they can walk to, and not where somebody else is at work. From: where they
        // go on from, and otherwise where they bring it.
        (Site At,int Count)? Patch(Lying land,Register v,Resident who,IPlayer owner,string goods,Site from,Resident[] people,int within=int.MaxValue)
        {
            if (!land.High.TryGetValue(goods,out var all) || Find.For(goods) is not { } find) return null;
            var (cx,cz)=(v.Centre.X,v.Centre.Z);
            const int wide=Wide, side=2*wide+1, near=Resident.Swath;
            var busy=people.Where(r=>r.OpenOrder?.Gathers==true).SelectMany(r=>new[] {r.OpenOrder.Places["patch"],r.Headed,Place(r.Pos.AsBlockPos)}).Where(p=>p!=null).ToArray();
            var spots=new List<(Site At,int Count,double Cost)>(); bool taken=false, earth=find.Digs && Handwork.Earth(goods);
            var spoken=find.Digs ? Spoken(v) : null;
            for (int x=near;x<side-near;x++) for (int z=near;z<side-near;z++)
            {
                if (all[x,z]==0 || earth && (x%3!=0 || z%3!=0 || Math.Max(Math.Abs(x-wide),Math.Abs(z-wide))<Outlying)) continue; // #689. It lies nearly everywhere, and all sides get a look.
                double far=Math.Sqrt(Math.Pow(cx-wide+x-from.X,2)+Math.Pow(cz-wide+z-from.Z,2));
                if (far>within || spoken?.Contains((cx-wide+x,cz-wide+z))==true) continue;
                int count=0;
                for (int i=-near;i<=near;i++) for (int j=-near;j<=near;j++) if (i*i+j*j<=near*near && all[x+i,z+j] is >0 and var y && Math.Abs(y-all[x,z])<=1) count++;
                if (count<find.Least) continue;
                var spot=new Site(cx-wide+x,all[x,z],cz-wide+z,v.Centre.Dimension);
                if (busy.Any(b=>Math.Abs(b.X-spot.X)+Math.Abs(b.Z-spot.Z)<=2*near+1)) { taken=true; continue; }
                if (Shunned(spot.X,spot.Z)) continue;
                spots.Add((spot,count,(far+12)/count));
            }
            if (spots.Count==0 && within==int.MaxValue && !taken) InReach(goods,false);
            if (spots.Count==0 || within==int.MaxValue && Beyond(who,goods)) return null;
            var walkable=Reach(who,owner,v.Centre);
            foreach (var s in spots.OrderBy(s=>s.Cost).Take(400))
                if (walkable(s.At) && who.MayTake(new BlockPos(s.At.X,s.At.Y,s.At.Z,s.At.Dimension),find,owner,spoken)) { InReach(goods,true); return (s.At,s.Count); }
            if (within==int.MaxValue) { Beyond(who,goods,InVain); if (!taken) InReach(goods,false); }
            return null;
        }
        // Somebody who has cleared one place goes on to the next one. Whoever comes too late for the first one looks everywhere.
        internal Site Onward(Resident who,IPlayer owner,string goods,Site from,Site home=null) => Read() is { } v ?
            Patch(Find.For(goods)?.Eaten==true ? Fruits(v) : Look(v),v,who,owner,goods,from,api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray(),home==null ? int.MaxValue : OnTheWay(from,home))?.At : null;

        internal HashSet<(int X,int Z)> Reserved() => Read() is { } v ? Spoken(v) : new();
        // #689. Whether the land around has what a house of this style takes. Not every land has earth that a roof of sod can be made of.
        const int Turfs=120, Mown=60;
        // In how many places it lies where they dig for it.
        static int Faraway(Lying land,string goods)
        {
            if (!land.High.TryGetValue(goods,out var all)) return 0;
            int count=0; for (int x=0;x<=2*Wide;x++) for (int z=0;z<=2*Wide;z++) if (all[x,z]!=0 && Math.Max(Math.Abs(x-Wide),Math.Abs(z-Wide))>=Outlying) count++;
            return count;
        }
        bool Dug(Lying land,string soil) => !Barren(soil) && Faraway(land,soil)>=Find.For(soil).Least;
        // Whether they still get earth and grass for more of this, out of the land or out of what lies there.
        bool Earthy(Lying land,string block,System.Func<string,int> has)
        {
            var soils=block==Handwork.Cob ? Handwork.Soils : new[] {Handwork.Turf};
            return soils.Any(s=>has(s)>=4 || Dug(land,s)) && (has(Handwork.Grass)>=5 || land.Count(Handwork.Grass)>=12);
        }
        System.Func<Library.Style,bool> Given(Register v)
        {
            var land=Look(v); int turf=Faraway(land,Handwork.Turf), earth=land.High.Keys.Where(Handwork.Earth).Sum(g=>Faraway(land,g)), grass=land.Count(Handwork.Grass)+(Rights(v) is { } self ? Stores(v,self).Sum(s=>s.Goods.Where(g=>g.Code==Codes.Full(Handwork.Grass)).Sum(g=>g.Count)) : 0);
            return s=>(!s.Takes(Handwork.Cob) || earth>=Turfs && grass>=Mown) && (!s.Takes("slantedroofing-sod-") || turf>=Turfs && grass>=Mown);
        }
        // Where nobody digs: houses and the ground that they keep for more rooms, paths, and around the fire.
        HashSet<(int X,int Z)> Spoken(Register v,bool digs=true)
        {
            var all=Map.Standing.SelectMany(s=>s.Room.Shape.Floor).Select(c=>(c.X,c.Z)).ToHashSet();
            foreach (var plan in (v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Room).Select(Standing)) all.UnionWith(plan.Space.Concat(plan.Yard).Select(c=>(c.X,c.Z)));
            var near=all.SelectMany(c=>from i in Enumerable.Range(-2,5) from j in Enumerable.Range(-2,5) select (c.X+i,c.Z+j)).ToHashSet();
            near.UnionWith(Paths.Keys);
            near.UnionWith(WallGround);
            var wish=Zoned; // A chest leaves the ground as it is, and a hole does not.
            foreach (var zone in wish.All) near.UnionWith(zone.Cells.Where(c=>digs ? wish.Whole(c.X,c.Z) : wish.Kept(c.X,c.Z)));
            int fire=digs ? 10 : 4; // A chest only leaves the fire and the seats around it free. With ten blocks no ground was left near the middle (#906).
            for (int i=-fire;i<=fire;i++) for (int j=-fire;j<=fire;j++) near.Add((v.Centre.X+i,v.Centre.Z+j));
            return near;
        }

        // What their trade needs and nobody here has. True when they went for it.
        bool FromTheLand(Register v,Resident who,string duty,Workshop home,IPlayer owner)
        {
            if (home==null || who.FreePockets(duty)==0) return false;
            if (ByHand(who,duty,home,owner)) return true;
            Lying land=null; Resident[] people=null;
            foreach (var (place,good,lack) in Errand.Missing(who.Needs(duty),Supplies(who.Needs(duty),home,owner)))
            {
                if (Find.For(good.Code) is not { } find || !Fits(ChestAt(home.Places[place],owner),good.Code)) continue;
                people??=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
                if (Patch(land??=Look(v),v,who,owner,good.Code,home.Places[place],people) is { } patch)
                    return who.Gather(duty,owner,home.Places[place],patch.At,good.Code,Math.Max(lack,Math.Min(find.Trip,good.Count*Errand.Orders)));
            }
            return false;
        }
        // #326. What somebody makes without a tool from what lies in the same chest, such as a firestarter from sticks and grass.
        bool ByHand(Resident who,string duty,Workshop home,IPlayer owner)
        {
            foreach (var (place,good,_) in Errand.Missing(who.Needs(duty),Supplies(who.Needs(duty),home,owner)))
                if (Handwork.Of(good.Code) is { Tool: null } work && home.Places[place] is var at && ChestAt(at,owner) is { } chest &&
                    work.From.All(f=>Resident.Contents(chest).Where(s=>s.Code==Codes.Full(f.Code)).Sum(s=>s.Count)>=f.Count) && who.Make(duty,owner,at,at,new(work,1))) return true;
            return false;
        }
        static bool Fits(IInventory chest,string goods) => chest?.Any(s=>s.Empty || s.Itemstack.Collectible.Code.Path==goods && s.StackSize<s.Itemstack.Collectible.MaxStackSize)==true;

        // Whoever has nothing else to do in a camp brings home what the land has. Each of them begins with something else.
        bool LayUp(Register v,Resident who,string duty,IPlayer owner)
        {
            if (who.FreePockets(duty)==0) return false;
            if (RoomForTrees(v,who,duty,null,owner)) return true; // #555. Clear non-timber out of wood cutter stores before foraging more.
            var trees=Timbers(v,owner).Select(t=>t.At).ToHashSet();
            var chests=Piles.Select(h=>(At:h,Chest:ChestAt(h,owner),Room:trees.Contains(h) ? Tight : 2)).Concat(Timbers(v,owner).Select(t=>(t.At,t.Chest,Room:Tight)))
                .Where(c=>c.Chest!=null).GroupBy(c=>c.At).Select(g=>g.MaxBy(c=>c.Room)).OrderBy(c=>trees.Contains(c.At)).ToArray();
            if (chests.Length==0) return false;
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            if (Glaze(v,who,duty,owner,people)) return true; // #661
            if (ClearLoose(v,who,duty,owner,people) || ClearShop(v,who,duty,owner,people) || TidyUp(v,who,duty,owner,people,false)) return true;
            var loose=Unneeded(v);
            var shelves=chests.ToDictionary(c=>c.At,c=>Shelved(c.At,c.Chest)); // Everything goes to where others of its kind lie.
            var land=Look(v); int plenty=Plenty;
            uint taste=Convert.ToUInt32(who.Read("identity")[..8],16);
            bool CanStore(Site at,IInventory chest,string goods,Find find,bool isTimber)
            {
                int incoming=people.Count(r=>r.OpenOrder?.Places.GetValueOrDefault("store")==at);
                int free=chest.Count(s=>s.Empty)-incoming;
                bool merges=chest.Any(s=>!s.Empty && s.Itemstack.Collectible.Code.Path==goods && s.StackSize+find.Trip<=s.Itemstack.Collectible.MaxStackSize);
                if (!isTimber && trees.Contains(at)) return CampStorage.AcceptsNonTimber(free,merges,true,Tight);
                return trees.Contains(at) ? free>Tight || merges : free>2 || merges;
            }
            foreach (string goods in land.High.Keys.Where(g=>Find.For(g).Lays>0).OrderBy(g=>g,StringComparer.Ordinal).ToArray() is { Length: >0 } all ? all.Skip((int)(taste%all.Length)).Concat(all.Take((int)(taste%all.Length))) : Array.Empty<string>())
            {
                var find=Find.For(goods); string code=Codes.Full(goods);
                int lack=find.Lays*plenty-chests.Sum(c=>Resident.Contents(c.Chest).Where(s=>s.Code==code).Sum(s=>s.Count)+Bringing(people,c.At,x=>x==code));
                bool timber=CampStorage.IsTimber(goods); string kind=KindOf(goods);
                if (!find.Worth(lack,land.Count(goods)*find.Gives) || Beyond(who,goods) || chests.OrderBy(c=>trees.Contains(c.At)).ThenBy(c=>loose.Contains(c.At)).ThenByDescending(c=>Sorting.Suits(shelves[c.At],kind)).FirstOrDefault(c=>CanStore(c.At,c.Chest,goods,find,timber)) is not { Chest: { } } to) continue;
                if (Patch(land,v,who,owner,goods,to.At,people) is not { } patch) continue;
                if (!find.Worth(lack,Around(land,v,goods,patch.At,to.At)*find.Gives)) { Beyond(who,goods,InVain); continue; } // Looking for a way there costs a lot.
                Noted(goods,patch.At);
                return who.Gather(duty,owner,to.At,patch.At,goods,Math.Min(lack,find.Trip));
            }
            return Dig(v,who,duty,owner,people) || Pave(v,who,duty,owner,people) || TidyUp(v,who,duty,owner,people,true);
        }
    }

    public partial class Resident
    {
        internal const int Swath=3; // How far they reach around the place where they stand.
        const int Hops=12; // Places that they go to one after the other before they walk home.
        internal static bool MayBreak(IWorldAccessor world,BlockPos at,IPlayer owner) => MayHandle(world,at,owner) && world.Claims.TestAccess(owner,at,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted;

        // At: where it lies, or the place above it when they have to dig.
        internal bool MayTake(BlockPos at,Find find,IPlayer owner,HashSet<(int X,int Z)> spoken)
        {
            // What grows in the field of a player is theirs.
            if (find.Grown && Tilled(World.BlockAccessor.GetBlock(at.DownCopy())) && OurVillage is var village && (village?.OurBed(at)!=true || !village.Harvests(this))) return false;
            if (!find.Digs) return MayBreak(World,at,owner);
            if (find.Goods=="soil-*-none" && !Empty(World.BlockAccessor.GetBlock(at))) return false; // #689. A bush or a mushroom does not outlive that.
            return spoken?.Contains((at.X,at.Z))!=true && MayBreak(World,at.DownCopy(),owner) && Diggable(World.BlockAccessor,at,b=>OurVillage?.Gives(b).Find);
        }
        // Nothing stands on it, and no water runs in.
        internal static bool Diggable(IBlockAccessor map,BlockPos at,System.Func<Block,Find> gives)
        {
            var around=(from x in new[] {0,-1,1} from z in new[] {0,-1,1} select at.AddCopy(x,0,z)).ToArray();
            return Find.Shallow(around.Select(p=>map.GetBlock(p) is var b && (Empty(b) || gives(b) is { Digs: false })),
                around.Select(p=>map.GetBlock(p.DownCopy(),BlockLayersAccess.Fluid).Id!=0 || map.GetBlock(p,BlockLayersAccess.Fluid).Id!=0));
        }

        internal bool Careful; // #459. They expect a child soon.
        internal bool Gather(string duty,IPlayer owner,Site chest,Site patch,string goods,int count)
        {
            if (Careful) return false;
            StartAside(Society.Actions.GatherJob(duty,NewTicket()),owner,new() {["patch"]=Block(patch),["store"]=Block(chest)},new[] {new Parcel(Codes.Full(goods),count,Find.Name(goods,NameOf(goods)))},null);
            return true;
        }
        // #419. What is still in their pack goes into this chest, and all that they have to do for it is to walk there.
        internal bool Unload(string duty,IPlayer owner,Site chest)
        {
            var left=Pockets(Carrier().Inventory,duty).Where(s=>!s.Empty).GroupBy(SmithCode).First();
            if (BlockFacing.HORIZONTALS.Select(f=>Pos.AsBlockPos.AddCopy(f)).FirstOrDefault(p=>MayHandle(World,p,owner)) is not { } here) return false;
            StartAside(Society.Actions.GatherJob(duty,NewTicket()),owner,new() {["patch"]=here,["store"]=Block(chest)},new[] {new Parcel(left.Key,left.Sum(s=>s.StackSize),Find.Name(Plain(left.First()) ?? left.Key,left.First().Itemstack.GetName().ToLowerInvariant()))},null,null,true);
            return true;
        }
        internal Site Headed => action?.Site is { } to && aside?.Places.ContainsKey("patch")==true ? Spot(to) : null; // Where they are on their way to.
        static Find Gathered(SideJob b) => b.Whose==VillageSample.Shelf.Loose ? spareChest : b.Whose==VillageSample.Shelf.Oven ? Find.Oven : b.Whose==VillageSample.Shelf.Furnace ? Find.Furnace : Find.For(Codes.Short(b.Goods[0].Code)) ?? Find.Straw;

        // For the simulation it is one and the same place, so the place in their order stays as it is.
        static void MoveOn(Execution a,BlockPos to)
        {
            a.Site=to;
            a.Gate=null;
            a.Surveyed=false;
            a.Crossings=0;
            a.Face=null;
            a.Returning=true;
            a.Time=0;
        }

        // What is in their pack because of this job. A smith has the tools of their trade in there as well.
        static IEnumerable<ItemSlot> Bag(SideJob b) => b.Pack.Where((s,n)=>s.Empty || !Trade.Stays(b.Job.Duty,n,SmithCode(s)));

        // One piece after the other, the closest one first. True when there is nothing left to take, or enough.
        bool Take(Execution a,SideJob b,IPlayer owner)
        {
            var map=World.BlockAccessor; var find=Gathered(b); string goods=Codes.Short(b.Goods[0].Code); var bag=Bag(b).ToArray();
            if (find==Find.Bed) return TakeBed(a,b,owner);
            var service=OurVillage; var feet=Pos.AsBlockPos;
            var spoken=find.Digs && service!=null ? b.Spoken??=service.Reserved() : null;
            // Whoever is out for loose things takes along what else lies there. A boulder gives up to eight stones.
            bool Loose(Find f) => f.Lays>0 && !f.Digs;
            bool Fits(string code) => bag.Any(s=>s.Empty || SmithCode(s)==Codes.Full(code) && s.StackSize+(find.Grown ? 16 : 8)<=s.Itemstack.Collectible.MaxStackSize);
            string Lies(BlockPos p) => map.GetChunkAtBlockPos(p)!=null && service?.Gives(map.GetBlock(p)) is { Find: { } } it && (it.Goods==goods || Loose(find) && Loose(it.Find)) && Fits(it.Goods) && (!it.Find.Grown || Fits("seeds-"+it.Goods[(it.Goods.IndexOf('-')+1)..])) && Ready(World,p,it.Find) ? it.Goods : null;
            var next=(from x in Enumerable.Range(-Swath,2*Swath+1) from z in Enumerable.Range(-Swath,2*Swath+1) from y in new[] {0,-1,1} where x*x+z*z<=Swath*Swath
                select a.Site.AddCopy(x,y,z)).Where(p=>Lies(find.Digs ? p.DownCopy() : p)!=null &&
                    !(find.Digs && p.X==feet.X && p.Z==feet.Z) && MayTake(p,find,owner,spoken)).OrderBy(p=>Pos.SquareDistanceTo(p.X+.5,p.Y,p.Z+.5)).FirstOrDefault();
            int has=bag.Where(s=>!s.Empty && SmithCode(s)==Codes.Full(goods)).Sum(s=>s.StackSize); bool some=bag.Any(s=>!s.Empty);
            if (next!=null && has<b.Goods[0].Count)
            {
                Pos.Yaw=(float)Math.Atan2(next.X+.5-Pos.X,next.Z+.5-Pos.Z);
                var from=find.Digs ? next.DownCopy() : next;
                if (find.Digs && map.GetBlock(next).BlockMaterial==EnumBlockMaterial.Snow) map.SetBlock(0,next); // They clear it away first.
                string what=Lies(from);
                // What a player gets for it.
                var plant=find.Eaten && !find.Ripens && !find.Grown ? new ItemStack(map.GetBlock(from)) : null;
                var all=find.Grown ? map.GetBlock(from).GetDrops(World,from,null)?.Where(s=>s is { StackSize: >0 }).OrderByDescending(s=>s.Collectible.Code.Path==what).ToArray() ?? Array.Empty<ItemStack>() : null;
                var gives=find.Grown ? all.FirstOrDefault() : find.Ripens ? Harvest(World,from) : plant ?? map.GetBlock(from).Drops?.FirstOrDefault(d=>d.Tool is null or EnumTool.Knife && d.ResolvedItemstack?.Collectible.Code.Path==what)?.GetNextItemStack();
                if (find.Again && map.GetBlock(from) is var reed && World.GetBlock(reed.CodeWithVariants(new[] {"habitat","state"},new[] {"land","harvested"})) is { } cut) map.SetBlock(cut.Id,from);
                else if (!find.Ripens) map.BreakBlock(from,null,0);
                if (find.Eaten) service?.Eaten(goods,from);
                if (gives is not { StackSize: >0 }) return false;
                var slots=(all ?? new[] {gives}).Select(g=>new DummySlot(g)).ToArray();
                foreach (var slot in slots) foreach (var to in bag.Where(s=>s.Empty || s.CanTakeFrom(slot)).OrderBy(s=>s.Empty).ToArray()) if (!slot.Empty) slot.TryPutInto(World,to,slot.StackSize);
                foreach (var s in bag) s.MarkDirty();
                Carrier().storeInv();
                VerifyCook(slots.All(s=>s.Empty),"My pack is full");
                return false;
            }
            // Further on lies more of it.
            if (has<b.Goods[0].Count && Fits(goods) && b.Hops<Hops && service?.Onward(this,owner,goods,Spot(a.Site),some ? Spot(b.Places["store"]) : null) is { } on && !Block(on).Equals(a.Site))
            {
                b.Hops++;
                MoveOn(a,Block(on));
                return false;
            }
            if (!some) return b.Lost=true; // #372. Somebody else was there before them.
            b.Goods=bag.Where(s=>!s.Empty).GroupBy(SmithCode).OrderByDescending(g=>g.Key==Codes.Full(goods))
                .Select(g=>new Parcel(g.Key,g.Sum(s=>s.StackSize),Find.Name(Codes.Short(g.Key),NameOf(Codes.Short(g.Key))))).ToArray();
            return true;
        }
    }
}
