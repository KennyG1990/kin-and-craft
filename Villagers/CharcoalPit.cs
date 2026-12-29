using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #638. How the wood cutter of a camp burns charcoal, by the rules of the game.
    internal sealed partial class Membership
    {
        // The pit that they dug for it.
        internal Cell[] CoalPit => Read()?.Buildings?.LastOrDefault(b=>b.Plan==Coal.Name && b.Done && !b.Quit) is { } pit && Standing(pit).Pits is { Length: Coal.Pits } cells ? cells : null;
        internal Coal.Next? CoalNext => CoalPit is { } pit && Read() is { } v ? Resident.AtCoal(api.World,pit,v.Centre.Dimension) : null;

        // A smith lives here who has copper to forge, a glassmaker with quartz, or a potter calcining flint for firebricks, and there is little charcoal.
        bool WantsCoal(Register v,IPlayer self) => (Someone(v,"smith") && HasCopper(v,self) || Someone(v,"glass") && Placed(v,Glassworks) && WantsGlass(v,self) && InChests(v,self,Glazing.Quartz)>=Glazing.Melt || Someone(v,"potter") && NeedsGlassForFirebricks(v,self) && (InChests(v,self,Firebricks.BurnedBrick) ?? Firebricks.Threshold)<Firebricks.Threshold && (InChests(v,self,Firebricks.Flint) ?? 0)>=1) && Stores(v,self).Sum(s=>s.Goods.Where(g=>g.Code=="game:"+Coal.Good).Sum(g=>g.Count))<Coal.Least;

        bool Someone(Register v,string duty) => Members(v).Any(g=>g.Terms.Duty==duty && g.Current(Hour));

        string worked; double went; // What the pit was like when somebody last went there, and when. Nobody goes again for nothing.

        // True when the wood cutter went to do something for it.
        bool BurnCoal(Register v,Resident who,string duty,IPlayer owner)
        {
            if (duty!="arborist" || !Alone || who.FreePockets(duty)<4 || CoalPit is not { } pit) return false;
            int d=v.Centre.Dimension;
            var next=Resident.AtCoal(api.World,pit,d);
            if (next==Coal.Next.Wait) return false;
            // What lies in the builder's chest for a house that is not done stays there.
            bool builds=Rising(v)!=null; var wood=Resident.Piled(api.World,pit,d); bool unused=next==Coal.Next.Fill && wood.All(w=>w==0);
            if (unused && (builds || !WantsCoal(v,owner))) return false;
            var people=api.World.LoadedEntities.Values.OfType<Resident>().Where(r=>r!=who && r.Alive && Ours(r)).ToArray();
            if (people.Any(r=>r.OpenOrder is { } o && (o.Makes==Coal.Order || o.Gathers && o.Carries?.Any(c=>c.Code=="game:"+Coal.Good)==true))) return false;
            var front=Coal.Front(pit); var at=new Site(front.X,front.Y,front.Z,d);
            bool lit=Resident.Alight(api.World,pit,d); string state=Resident.LooksOf(api.World,pit,d);
            if (Shunned(at.X,at.Z) || state==worked && Hour-went is >=0 and var since && since<(lit ? .1 : 6) || !who.Workable(pit,d,owner)) return false;
            bool Went() { worked=state; went=Hour; return true; }
            var can=Reach(who,owner,v.Centre);
            // Not out of the chest of a house.
            var heaps=Piles.Concat(Timbers(v,owner).Select(t=>t.At)).Append(Trunk).Where(p=>p!=null).Distinct().Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null && can(c.At)).ToArray();
            var chests=builds ? heaps.Where(c=>c.At!=Trunk).ToArray() : heaps;
            if (chests.Length==0) return false;
            int Of(IInventory chest,string code) => chest.Where(s=>!s.Empty && Resident.Plain(s)==code).Sum(s=>s.StackSize);
            if (next==Coal.Next.Open)
            {
                // Nobody fetches anything out of the builder's chest for their own work.
                var home=chests.Where(c=>c.At!=Trunk).OrderByDescending(c=>c.Chest.Count(s=>s.Empty)).FirstOrDefault();
                return home.Chest?.Count(s=>s.Empty)>=2 && who.Unearth(duty,owner,home.At,at) && Went();
            }
            if (!lit && (!who.Tight(pit,d) || !who.Safe(pit,d,owner))) return false;
            // The earth for the cover, in as few kinds as there are, because each kind takes a pocket. Without it they do not begin.
            int open=Coal.Cover(pit).Count(c=>!Resident.Seals(api.World.BlockAccessor.GetBlock(new BlockPos(c.X,c.Y,c.Z,d)))), kinds=who.FreePockets(duty)-(lit ? 0 : 3);
            var soils=new List<(string Code,int Count)>();
            if (CreativeConstruction && open>0 && kinds>0) soils.Add(("soil-medium-none",open));
            foreach (var g in heaps.SelectMany(c=>c.Chest).Where(s=>!s.Empty && Resident.Plain(s)!=null && Resident.Seals(s.Itemstack.Block)).GroupBy(Resident.Plain).Select(g=>(Code:g.Key,Count:g.Sum(s=>s.StackSize))).OrderByDescending(g=>g.Count).Take(kinds))
                if (open-soils.Sum(s=>s.Count) is > 0 and var more) soils.Add((g.Code,Math.Min(more,g.Count)));
            if (soils.Sum(s=>s.Count)<open) return false;
            int lacks=next==Coal.Next.Fill ? wood.Sum(w=>Coal.Pile-w) : Coal.Kindling;
            if (!CreativeConstruction && unused && chests.Sum(c=>c.Chest.Where(s=>!s.Empty && Handwork.Star(Resident.Plain(s) ?? "",Handwork.Logs)!=null).Sum(s=>s.StackSize))<Coal.Timber) return false;
            // Everything for one way has to lie in the same chest.
            var (from,store)=lit ? heaps.OrderByDescending(c=>soils.Sum(s=>Math.Min(s.Count,Of(c.Chest,s.Code)))).First() :
                chests.OrderByDescending(c=>Math.Min(lacks,Of(c.Chest,"firewood"))).ThenByDescending(c=>c.Chest.Count(s=>s.Empty)).First();
            bool Bring(string code,int count,string called,(Site At,IInventory Chest)[] where)
            {
                if (!Fits(store,code)) return false;
                if (where.Where(c=>c.At!=from).OrderByDescending(c=>Of(c.Chest,code)).FirstOrDefault() is { Chest: { } other } there && Of(other,code) is > 0 and var some)
                {
                    who.StartErrand(duty,owner,new(there.At,from,there.At==Trunk ? Shelf.House : Shelf.Common,new[] {new Parcel("game:"+code,Math.Min(some,count-Of(store,code)),called)}));
                    return true;
                }
                return Handwork.Of(code)!=null && Prepare(who,duty,owner,chests.OrderBy(c=>c.At!=from).ToArray(),code,v,count-Of(store,code),from);
            }
            if (!lit)
            {
                int trip=Math.Min(lacks,Coal.Pile*2);
                if (!CreativeConstruction && Of(store,"firewood")<trip) return Bring("firewood",trip,"firewood",chests);
                if (next==Coal.Next.Fill) return who.Burn(duty,owner,from,at,new Parcel("game:firewood",Math.Min(CreativeConstruction ? lacks : Math.Min(lacks,Of(store,"firewood")),Coal.Pile*who.FreePockets(duty)),"firewood")) && Went();
                if (!CreativeConstruction && Of(store,Handwork.Grass)<1) return Bring(Handwork.Grass,1,"dry grass",chests);
                if (!CreativeConstruction && Of(store,"firestarter")<1) return Bring("firestarter",1,"firestarter",chests);
            }
            foreach (var (code,count) in soils) if (!CreativeConstruction && Of(store,code)<count) return Bring(code,count,"earth",heaps);
            var takes=soils.Select(s=>new Parcel("game:"+s.Code,s.Count,"earth"));
            if (!lit) takes=new[] {new Parcel("game:firewood",Coal.Kindling,"firewood"),new Parcel("game:"+Handwork.Grass,1,"dry grass"),new Parcel("game:firestarter",1,"firestarter")}.Concat(takes);
            return who.Burn(duty,owner,from,at,takes.ToArray()) && Went();
        }
    }

    public partial class Resident
    {
        static BlockPos In(Cell c,int dimension) => new(c.X,c.Y,c.Z,dimension);
        // Soil or packed dirt, and nothing that lets air through.
        internal static bool Seals(Block block) => block?.Code is { Domain: "game" } code && (code.Path.StartsWith("soil-",StringComparison.Ordinal) || code.Path=="packeddirt");
        static bool Charred(Block block) => block.Code?.Domain=="game" && block.Code.Path.StartsWith("charcoalpile-",StringComparison.Ordinal);
        internal static int[] Piled(IWorldAccessor world,Cell[] pits,int dimension) =>
            pits.Select(p=>In(p,dimension)).Select(p=>BlockFirepit.IsFirewoodPile(world,p) ? world.BlockAccessor.GetBlockEntity<BlockEntityGroundStorage>(p).Inventory[0].StackSize : 0).ToArray();
        // What has to be done there now, by what stands there.
        internal static Coal.Next AtCoal(IWorldAccessor world,Cell[] pits,int dimension)
        {
            var map=world.BlockAccessor; Block There(Cell c) => map.GetBlock(In(c,dimension));
            return Coal.After(Piled(world,pits,dimension),(map.GetBlockEntity(In(Coal.Fire(pits),dimension)) as BlockEntityCharcoalPit)?.Lit,Coal.Cover(pits).All(c=>Seals(There(c))),pits.Append(Coal.Fire(pits)).Any(p=>Charred(There(p))),Coal.Cover(pits).Any(c=>Seals(There(c))),Tight(world,pits,dimension));
        }
        internal static bool Alight(IWorldAccessor world,Cell[] pits,int dimension) => (world.BlockAccessor.GetBlockEntity(In(Coal.Fire(pits),dimension)) as BlockEntityCharcoalPit)?.Lit==true;
        internal static string LooksOf(IWorldAccessor world,Cell[] pits,int dimension) =>
            string.Join(",",pits.Append(Coal.Fire(pits)).Concat(Coal.Cover(pits)).Select(c=>world.BlockAccessor.GetBlock(In(c,dimension)).Id).Concat(Piled(world,pits,dimension)))+Alight(world,pits,dimension);
        static bool Burns(IWorldAccessor world,Block block,BlockPos at) => block.GetCombustibleProperties(world,null,at)?.BurnDuration>0;
        // As the fire of the game looks for holes. Peat burns, and with a cave below the air comes in from there.
        static bool Tight(IWorldAccessor world,Cell[] pits,int dimension) => Coal.Walls(pits).All(w=>In(w.At,dimension) is var p && world.BlockAccessor.GetBlock(p) is var b &&
            !Burns(world,b,p) && b.GetLiquidBarrierHeightOnSide(BlockFacing.FromNormal(new Vec3i(w.X,w.Y,w.Z)),p)==1);
        internal bool Tight(Cell[] pits,int dimension) => Tight(World,pits,dimension);
        // Whether they may work there, and nothing lies in the way that is none of theirs.
        internal bool Workable(Cell[] pits,int dimension,IPlayer owner)
        {
            var map=World.BlockAccessor;
            return pits.Append(Coal.Fire(pits)).Concat(Coal.Cover(pits)).Select(c=>In(c,dimension)).All(p=>MayBreak(World,p,owner) && map.GetBlock(p) is var b &&
                (b.Id==0 || Weed(b) && MayWeed(World,p,owner) || Seals(b) || Charred(b) || BlockFirepit.IsFirewoodPile(World,p) || map.GetBlockEntity(p) is BlockEntityCharcoalPit));
        }
        // Nothing around it can catch fire. Grass goes away before they light it.
        internal bool Safe(Cell[] pits,int dimension,IPlayer owner)
        {
            var map=World.BlockAccessor;
            return Beside(pits,dimension).All(p=>map.GetBlock(p) is var b && (b.Id==0 || map.GetBlockEntity(p) is BlockEntityCharcoalPit || !Burns(World,b,p) || Weed(b) && MayWeed(World,p,owner)));
        }
        static IEnumerable<BlockPos> Beside(Cell[] pits,int dimension) => from x in Enumerable.Range(-2,6) from z in Enumerable.Range(-2,6) from y in new[] {0,1,2} select In(new(pits.Min(p=>p.X)+x,Coal.Fire(pits).Y+y,pits.Min(p=>p.Z)+z),dimension);

        internal bool Burn(string duty,IPlayer owner,Site chest,Site front,params Parcel[] goods)
        {
            StartAside(Society.Actions.MakeJob(duty,NewTicket()),owner,new() {["goods"]=Block(chest),["tools"]=Block(front),["store"]=Block(chest)},goods,null,Coal.Order);
            return true;
        }
        internal bool Unearth(string duty,IPlayer owner,Site chest,Site front)
        {
            StartAside(Society.Actions.GatherJob(duty,NewTicket()),owner,new() {["patch"]=Block(front),["store"]=Block(chest)},new[] {new Parcel("game:"+Coal.Good,Coal.Pits*8,Coal.Good)},null);
            return true;
        }

        // One thing at a time: a pile of firewood, the fire on top, a block of earth. True when nothing is left to do with what they carry.
        bool Stoke(Execution a,SideJob b,IPlayer owner)
        {
            if (OurVillage?.CoalPit is not { } pits) return true;
            var map=World.BlockAccessor; int d=a.Site.dimension; var bag=Pockets(b.Pack,b.Job.Duty).ToArray(); var fire=In(Coal.Fire(pits),d);
            ItemSlot Of(System.Func<ItemSlot,bool> what) => bag.FirstOrDefault(s=>!s.Empty && what(s));
            bool Free(BlockPos p) => World.GetIntersectingEntities(p,new[] {new Cuboidf(.05f,0,.05f,.95f,1,.95f)},e=>e.Alive && e is not EntityItem).Length==0;
            bool Clear(BlockPos p)
            {
                if (map.GetBlock(p) is not { Id: > 0 } grows) return true;
                if (!Weed(grows) || !MayWeed(World,p,owner)) return false;
                map.SetBlock(0,p);
                return true;
            }
            void Used() { foreach (var s in bag) s.MarkDirty(); Carrier().storeInv(); }
            var wood=Of(s=>Plain(s)=="firewood"); var piled=Piled(World,pits,d);
            int low=Array.FindIndex(piled,n=>n<Coal.Pile); bool laid=map.GetBlockEntity(fire) is BlockEntityCharcoalPit;
            Write("unsettled",a.Intent.Token);
            if (low>=0 && !laid)
            {
                var at=In(pits[low],d);
                if (wood==null || Of(s=>Plain(s)=="firestarter")!=null || !MayBreak(World,at,owner)) return true;
                if (!Free(at)) return false; // Somebody has fallen in.
                if (piled[low]==0)
                {
                    VerifyCook(Clear(at),"Something lies in the pit");
                    map.SetBlock(World.GetBlock(new AssetLocation("game:groundstorage")).Id,at);
                }
                var pile=map.GetBlockEntity<BlockEntityGroundStorage>(at) ?? throw new InvalidOperationException("The firewood does not stay in the pit");
                int more=Math.Min(wood.StackSize,Coal.Pile-piled[low]);
                pile.DetermineStorageProperties(wood);
                if (pile.Inventory[0].Empty) { pile.Inventory[0].Itemstack=wood.TakeOut(more); } else { pile.Inventory[0].Itemstack.StackSize+=more; wood.TakeOut(more); }
                pile.Inventory[0].MarkDirty();
                pile.DetermineStorageProperties(null);
                pile.MarkDirty(true);
                World.PlaySoundAt(new AssetLocation("game:sounds/block/planks"),at.X+.5,at.Y+.5,at.Z+.5);
                Used();
                return false;
            }
            // From here on they came with what makes a fire, and with the earth for it.
            var earth=Of(s=>Seals(s.Itemstack.Block)); var starter=Of(s=>Plain(s)=="firestarter"); var grass=Of(s=>Plain(s)==Handwork.Grass);
            if (!laid)
            {
                if (starter==null || grass==null || wood is not { StackSize: >=Coal.Kindling } || !MayBreak(World,fire,owner) || !Safe(pits,d,owner)) return true;
                if (!Free(fire)) return false;
                foreach (var p in Beside(pits,d)) if (map.GetBlock(p) is { Id: > 0 } grows && Burns(World,grows,p)) Clear(p);
                VerifyCook(Clear(fire),"Something lies on the pit");
                map.SetBlock(World.GetBlock(new AssetLocation("game:charcoalpit")).Id,fire);
                (map.GetBlockEntity(fire) as BlockEntityCharcoalPit)?.Init(null);
                wood.TakeOut(Coal.Kindling); grass.TakeOut(1);
                Used();
                return false;
            }
            var heap=(BlockEntityCharcoalPit)map.GetBlockEntity(fire);
            var open=Coal.Cover(pits).Select(c=>In(c,d)).Where(p=>!Seals(map.GetBlock(p))).ToArray();
            // The top stays open until it burns, and then there is half an hour of the world to close it.
            if (!heap.Lit && open.Length<=1)
            {
                if (starter==null) return true;
                starter.Itemstack.Collectible.DamageItem(World,this,starter,1);
                heap.IgniteNow();
                Used();
                return false;
            }
            if (open.Length==0 || earth==null) return true;
            var next=open[0];
            if (!MayBreak(World,next,owner)) return true;
            if (!Free(next)) return false;
            VerifyCook(Clear(next),"Something lies on the pit");
            map.SetBlock(earth.Itemstack.Block.Id,next);
            map.TriggerNeighbourBlockUpdate(next);
            earth.TakeOut(1);
            World.PlaySoundAt(new AssetLocation("game:sounds/block/dirt"),next.X+.5,next.Y+.5,next.Z+.5);
            Used();
            return false;
        }

        // When it has burnt out: first the earth, and then the charcoal below it. True when nothing is left there, or the pack is full.
        bool DigOut(Execution a,SideJob b,IPlayer owner)
        {
            var map=World.BlockAccessor; int d=a.Site.dimension; var bag=Pockets(b.Pack,b.Job.Duty).ToArray();
            bool Done()
            {
                b.Lost=bag.All(s=>s.Empty);
                if (!b.Lost) b.Goods=bag.Where(s=>!s.Empty).GroupBy(SmithCode).Select(g=>new Parcel(g.Key,g.Sum(s=>s.StackSize),g.Key=="game:"+Coal.Good ? Coal.Good : "earth")).OrderBy(g=>g.Name!=Coal.Good).ToArray();
                return true;
            }
            if (OurVillage?.CoalPit is not { } pits || OurVillage.CoalNext!=Coal.Next.Open) return Done();
            var at=Coal.Cover(pits).Reverse().Select(c=>In(c,d)).FirstOrDefault(p=>Seals(map.GetBlock(p))) ?? pits.Append(Coal.Fire(pits)).Select(c=>In(c,d)).FirstOrDefault(p=>Charred(map.GetBlock(p)));
            // The fire itself goes last, when it cannot become charcoal any more.
            if (at==null && In(Coal.Fire(pits),d) is var fire && map.GetBlockEntity(fire) is BlockEntityCharcoalPit && MayBreak(World,fire,owner)) { map.SetBlock(0,fire); return false; }
            if (at==null || !MayBreak(World,at,owner)) return Done();
            var block=map.GetBlock(at);
            var gives=new DummySlot(Charred(block) ? new ItemStack(World.GetItem(new AssetLocation("game",Coal.Good)),int.Parse(block.LastCodePart())) :
                new ItemStack(block.Variant["grasscoverage"]!=null ? World.GetBlock(block.CodeWithVariant("grasscoverage","none")) : block)); // Grass grows on it.
            int Room() => bag.Sum(s=>s.Empty ? gives.Itemstack.Collectible.MaxStackSize : s.CanTakeFrom(gives) ? s.Itemstack.Collectible.MaxStackSize-s.StackSize : 0);
            if (Room()<gives.StackSize) return Done();
            Write("unsettled",a.Intent.Token);
            // The game takes such a pile away piece by piece, and drops each piece. They have all of it already.
            if (Charred(block)) { map.SetBlock(0,at); map.TriggerNeighbourBlockUpdate(at); } else map.BreakBlock(at,null,0);
            foreach (var to in bag.Where(s=>s.Empty || s.CanTakeFrom(gives)).OrderBy(s=>s.Empty).ToArray()) if (!gives.Empty) gives.TryPutInto(World,to,gives.StackSize);
            foreach (var s in bag) s.MarkDirty();
            Carrier().storeInv();
            return false;
        }
    }
}
