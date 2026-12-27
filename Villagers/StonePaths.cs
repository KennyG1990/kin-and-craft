using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #439. A camp with enough of everything lays stones on the paths that its people use most.
    internal sealed partial class Membership
    {
        long paving; const long Paves=30000;
        readonly Dictionary<(int X,int Z),long> begun=new(); const long Rested=600000; // Where somebody wanted to lay stones. When nothing came of it, they leave it for a while.

        // Whoever has nothing else to do. One at a time, so that nobody plans the same piece. True when they began.
        bool Pave(Register v,Resident who,string duty,IPlayer owner,Resident[] people)
        {
            long now=api.World.ElapsedMilliseconds;
            if (!Alone || now<paving || people.Any(r=>r.OpenOrder?.Makes==Resident.StonePath)) return false;
            paving=now+Paves;
            int pockets=who.FreePockets(duty);
            if (NextStone(owner,null,Reach(who,owner,v.Centre)) is not { } at) return false;
            int cells=StonesFrom(at,owner);
            // The earth that comes out needs a place, too. So does a flat piece that makes room for a stair, and they may come to one further on.
            // #669. The wood cutter of a camp from before moves the stones into another chest when the store is full. Everybody shares those too.
            var from=Kitchen(v).Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(c=>c.Chest!=null && Fits(c.Chest,"packeddirt-trampledearth") && c.Chest.Count(s=>s.Empty)>1)
                .Select(c=>(c.At,Goods:Paving.Goods(Resident.Contents(c.Chest).Where(s=>s.Code?.StartsWith("game:",StringComparison.Ordinal)==true).Select(s=>(s.Code["game:".Length..],s.Count)),pockets,cells))).OrderByDescending(c=>c.Goods.Sum(g=>g.Count)).FirstOrDefault();
            if (from.Goods is not { Length: >0 } goods) return FetchEarth(v,who,duty,owner);
            if (!who.Pave(duty,owner,from.At,at,goods)) return false;
            begun[(at.X,at.Z)]=now+Rested;
            return true;
        }

        // The earth that they dug out for a house lies in another chest than the stones. They carry some over, when no house needs it. As
        // much as the ground of the next one may take stays there.
        bool FetchEarth(Register v,Resident who,string duty,IPlayer owner)
        {
            if (Trunk is not { } trunk || ChestAt(trunk,owner) is not { } chest || v.Buildings?.Any(b=>!b.Done && !b.Quit)==true) return false;
            int Of(IInventory c,string kind) => Resident.Contents(c).Where(s=>s.Code?.StartsWith("game:"+kind,StringComparison.Ordinal)==true).Sum(s=>s.Count);
            int Most(IInventory c,string kind) => Resident.Contents(c).Where(s=>s.Code?.StartsWith("game:"+kind,StringComparison.Ordinal)==true).GroupBy(s=>s.Code).Select(g=>g.Sum(s=>s.Count)).DefaultIfEmpty().Max();
            int spare=Of(chest,"soil-")-(int)Plots.Heaviest;
            var to=Kitchen(v).FirstOrDefault(p=>p!=trunk && ChestAt(p,owner) is { } heap && heap.Any(s=>s.Empty) && Of(heap,"stone-")>=Paving.Left+4*Paving.Stones && Most(heap,"soil-")<4);
            if (to==null || spare<4 || Resident.Contents(chest).Where(s=>s.Code?.StartsWith("game:soil-",StringComparison.Ordinal)==true).GroupBy(s=>s.Code).Select(g=>(g.Key,Count:g.Sum(s=>s.Count))).OrderByDescending(g=>g.Count).FirstOrDefault() is not (var soil,>=4 and var many)) return false;
            who.StartErrand(duty,owner,new(trunk,to,Shelf.House,new[] {new Parcel(soil,Math.Min(Math.Min(many,spare),4*Paving.Load),who.NameOf(soil["game:".Length..]).ToLowerInvariant())}));
            return true;
        }

        // The next cell that is worth stones, as the place where somebody stands on it. From: the one that they have just laid. Can: whether
        // they get to it.
        internal Site NextStone(IPlayer owner,Site from=null,System.Func<Site,bool> can=null)
        {
            if (Read() is not { } v) return null;
            var (bare,stone,at)=PathCells(v,owner,from,can);
            var doors=(v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Done && !b.Room && !b.Quit).Select(b=>Standing(b).Front[0]).Select(c=>(c.X,c.Z));
            if (Paving.Next(Paths,bare,stone,doors,from==null ? null : (from.X,from.Z),c=>Paving.Rise(Paths,o=>at(o)?.Y,c)!=null) is not { } next || at(next) is not { } to) return null;
            if (from!=null) { begun.Remove((from.X,from.Z)); begun[next]=api.World.ElapsedMilliseconds+Rested; }
            return to;
        }
        int StonesFrom(Site first,IPlayer owner) { var (bare,stone,_)=PathCells(Read(),owner,first,null); return Paving.Run(Paths,bare,stone,(first.X,first.Z)); }

        (System.Func<(int X,int Z),bool> Bare,System.Func<(int X,int Z),bool> Stone,System.Func<(int X,int Z),Site> At) PathCells(Register v,IPlayer owner,Site from,System.Func<Site,bool> can)
        {
            var map=api.World.BlockAccessor; var land=new Land(map,v.Centre,new()); var at=new BlockPos(v.Centre.Dimension); long now=api.World.ElapsedMilliseconds;
            Site To((int X,int Z) c) => land.At(c.X,c.Z) is { } y ? new(c.X,y,c.Z,v.Centre.Dimension) : null;
            // Somebody has to stand beside it, on firm ground. And a chest or a fire keeps the last place where people can use it.
            bool Beside(Site c) => BlockFacing.HORIZONTALS.Any(f=>Resident.Footing(map,new BlockPos(c.X+f.Normali.X,c.Y,c.Z+f.Normali.Z,c.Dimension)));
            bool Needed(Site c) => BlockFacing.HORIZONTALS.Select(f=>new BlockPos(c.X+f.Normali.X,c.Y,c.Z+f.Normali.Z,c.Dimension))
                .Any(p=>map.GetBlockEntity(p)!=null && BlockFacing.HORIZONTALS.Count(f=>Resident.Footing(map,p.AddCopy(f)))<=1);
            return (c=>To(c) is { } to && (from==null || Math.Abs(to.Y-from.Y)<=2) && !Shunned(c.X,c.Z) && Lacks(c,to,map.GetBlock(at.Set(c.X,to.Y-1,c.Z)),To) && Mine(at,owner) && Resident.MayBreak(api.World,at,owner) &&
                    begun.GetValueOrDefault(c)<=now && Beside(to) && !Needed(to) && can?.Invoke(to)!=false,
                c=>To(c) is { } to && Resident.PathWay(map.GetBlock(at.Set(c.X,to.Y-1,c.Z)),out _),To);
        }
        // Bare earth, or #629 a flat piece where the path goes up, or a stair that nobody comes up any more.
        bool Lacks((int X,int Z) c,Site to,Block lies,System.Func<(int X,int Z),Site> on) => Trampled(lies) ||
            Resident.PathWay(lies,out var faces) && Rise(c,faces,o=>o==c ? to.Y : on(o)?.Y)!=faces;
        // A stair that somebody else laid stays as it is.
        (int X,int Z)? Rise((int X,int Z) c,(int X,int Z)? faces,System.Func<(int X,int Z),int?> level) => faces!=null && !Stairs.Contains(c) ? faces : Paving.Rise(Paths,level,c,faces);
        HashSet<(int X,int Z)> stairs; string StairKey => Kept("stairs");
        HashSet<(int X,int Z)> Stairs => stairs ??= (save.GetData<int[]>(StairKey) ?? Array.Empty<int>()).Chunk(2).Select(c=>(c[0],c[1])).ToHashSet();
        internal void NoteStair(BlockPos cell,bool stair) { if (stair ? Stairs.Add((cell.X,cell.Z)) : Stairs.Remove((cell.X,cell.Z))) save.StoreData(StairKey,Stairs.SelectMany(c=>new[] {c.X,c.Z}).ToArray()); }
        // Which way a stair has to face there. Null for a flat piece.
        internal (int X,int Z)? RiseAt(BlockPos cell)
        {
            if (Read() is not { } v) return null;
            var map=api.World.BlockAccessor; var land=new Land(map,v.Centre,new());
            return Rise((cell.X,cell.Z),Resident.PathWay(map.GetBlock(cell.DownCopy()),out var faces) ? faces : null,o=>o==(cell.X,cell.Z) ? cell.Y : land.At(o.X,o.Z));
        }
        // Only what their own feet made of the grass.
        internal static bool Trampled(Block block) => block.Code?.Domain=="game" && block.Code.Path=="packeddirt-trampledearth";
    }

    public partial class Resident
    {
        internal const string StonePath="stonepath", PathStair="stonepathstairs"; // What they make when they lay stones, and #629 where the path goes up.
        const string Stair=PathStair+"-up-north-free";
        static readonly (string Name,(int X,int Z) Way)[] facings={("north",(0,-1)),("east",(1,0)),("south",(0,1)),("west",(-1,0))};
        // True for a flat piece of a stone path or a stair of it. Faces: which way somebody goes up over it.
        internal static bool PathWay(Block block,out (int X,int Z)? faces)
        {
            faces=null;
            if (block.Code?.Domain!="game" || block.FirstCodePart() is not (StonePath or PathStair)) return false;
            if (block.FirstCodePart()==PathStair) faces=facings.Where(f=>f.Name==block.Variant["horizontalorientation"]).Select(f=>((int,int)?)f.Way).FirstOrDefault();
            return true;
        }

        internal bool Pave(string duty,IPlayer owner,Site chest,Site first,(string Code,int Count)[] goods)
        {
            // By the recipe of the game, for each kind of stone. In a world that has another one they leave it.
            var soil=goods[^1].Code;
            if (goods[..^1].Any(g=>Try(owner,Slab(g.Code,soil),Array.Empty<ItemStack>())==null || Try(owner,Slab(g.Code,soil) with {Makes=Stair},Array.Empty<ItemStack>())==null)) return false;
            StartAside(Society.Actions.MakeJob(duty,NewTicket()),owner,new() {["goods"]=Block(chest),["tools"]=Block(first),["store"]=Block(chest)},
                goods.Select(g=>new Parcel("game:"+g.Code,g.Count,Thing(NameOf(g.Code)))).ToArray(),null,StonePath);
            return true;
        }
        static Handwork.Work Slab(string stone,string soil) => new("stonepath-free",1,null,(stone,Paving.Stones),(soil,1));

        // #490. Whoever goes through a door counts on the ground on both sides of it, and a path is a little lower. They let them pass first.
        bool Passes(BlockPos at) => new[] {dayRoute?.Gate,action?.Gate,ambientRoute?.Gate}.Any(g=>g?.Reserved==true && new[] {g.Entry,g.Exit}.Any(c=>c.X==at.X && c.Z==at.Z));

        // One cell: the earth comes out, and the stones go in. True when there is nothing more to lay, or no place for it close by.
        bool Lay(Execution a,SideJob b,IPlayer owner)
        {
            var map=World.BlockAccessor; var under=a.Site.DownCopy(); var here=a.Site;
            if (((Vintagestory.API.Server.ICoreServerAPI)Api).World.LoadedEntities.Values.OfType<Resident>().Any(r=>r!=this && r.Passes(here))) return false;
            var bag=Pockets(b.Pack,b.Job.Duty).ToArray();
            ItemSlot Stones() => bag.FirstOrDefault(s=>Plain(s)?.StartsWith("stone-",StringComparison.Ordinal)==true && s.StackSize>=Paving.Stones);
            ItemSlot Soil() => bag.FirstOrDefault(s=>Plain(s)?.StartsWith("soil-",StringComparison.Ordinal)==true);
            var lies=map.GetBlock(under); bool paved=PathWay(lies,out var faced); var rise=OurVillage?.RiseAt(here);
            if (Stones() is { } stones && Soil() is { } soil && (Membership.Trampled(lies) || paved && rise!=faced) && MayBreak(World,under,owner) &&
                World.GetBlock(new AssetLocation("game",rise is { } up ? $"{PathStair}-up-{facings.First(f=>f.Way==up).Name}-free" : "stonepath-free")) is { Id: >0 } path)
            {
                var earth=new ItemStack(!paved ? lies : World.GetBlock(new AssetLocation("game",faced==null ? "stonepath-free" : Stair)));
                var room=bag.FirstOrDefault(s=>!s.Empty && SmithCode(s)=="game:"+earth.Collectible.Code.Path && s.StackSize<earth.Collectible.MaxStackSize) ?? bag.FirstOrDefault(s=>s.Empty);
                if (room==null) return true; // They come back for it with an emptier pack.
                map.SetBlock(path.Id,under);
                OurVillage?.NoteStair(here,rise!=null);
                map.TriggerNeighbourBlockUpdate(under);
                stones.TakeOut(Paving.Stones); soil.TakeOut(1);
                if (room.Empty) room.Itemstack=earth; else room.Itemstack.StackSize++;
                foreach (var s in bag) s.MarkDirty();
                World.PlaySoundAt(new AssetLocation("game:sounds/block/gravel"),under.X+.5,under.Y+1,under.Z+.5);
                b.Goods=bag.Where(s=>!s.Empty).GroupBy(SmithCode).Select(g=>new Parcel(g.Key,g.Sum(s=>s.StackSize),Thing(g.First().Itemstack.GetName()))).ToArray();
                Carrier().storeInv();
            }
            if (Stones()==null || Soil()==null || OurVillage?.NextStone(owner,Spot(a.Site)) is not { } next || Block(next).Equals(a.Site)) return true;
            MoveOn(a,Block(next));
            return false;
        }
    }
}
