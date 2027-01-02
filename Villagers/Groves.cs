using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #413. A camp fells the trees around it within a few days. Then its wood cutters go on to the next ones outside.
    internal sealed partial class Membership
    {
        const int Enough=12, Each=4; // Trees in each quarter that are looked at more closely, and of each wood at least.
        Task<(Site[] Trees,bool Whole,int Many)> grove;
        long groveUntil;
        (Site[] Trees,bool Whole,int Many)? known;

        // The trees outside that stand closest to the village, whether all the land there was loaded, and how many there are in all. Null while nobody has looked yet.
        internal (Site[] Trees,bool Whole,int Many)? Groves() => Read() is { } v ? Groves(v) : (Array.Empty<Site>(),true,0);
        (Site[] Trees,bool Whole,int Many)? Groves(Register v)
        {
            long now=api.World.ElapsedMilliseconds;
            if (grove?.IsCompleted==true)
            {
                if (grove.IsCompletedSuccessfully) known=grove.Result;
                else api.Logger.Warning("Nobody could look for trees further away: {0}",grove.Exception?.GetBaseException());
                grove=null;
                groveUntil=now+120000;
            }
            if (grove==null && now>=groveUntil && Villages.Of(api) is { } all)
            {
                var land=all.Looks(); var c=v.Centre;
                var others=all.Founded.Where(o=>o!=this && o.Centre.Dimension==c.Dimension).Select(o=>o.Estate).ToArray(); var own=v.Estate;
                grove=Task.Run(()=>Around(land,own,others));
            }
            return known;
        }

        (Site[] Trees,bool Whole,int Many) Around(System.Func<int,int,Look> land,Estate own,Estate[] others)
        {
            var c=own.Middle;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var map=api.World.BlockAccessor;
            // Of a wide tree only the trunk counts. What stands in another village is theirs.
            var (trees,whole,many)=Wilds.Trees((x,z)=>map.GetMapChunkAtBlockPos(new BlockPos(x,c.Y,z,c.Dimension))==null ? null :
                land(x,z) is var there && there is { Tree: true, Ground: { } y } && (!Resident.Stem(map,new BlockPos(x,y,z,c.Dimension)) || own.Has(x,z) || others.Any(o=>SettlementLogic.InBounds(o,c.Dimension,x,y,z))) ? there with { Tree=false } : there,
                (c.X,c.Y,c.Z),own.Clear+1,Math.Max(Wilds.Afar,own.Reach+Wilds.Beyond),SettlementLogic.VerticalRadius,Enough,(x,y,z)=>map.GetBlock(new BlockPos(x,y,z,c.Dimension)).Variant?["wood"],Each);
            api.Logger.VerboseDebug("Village: {0} trees further away{1}, after {2} ms.",many,whole ? "" : ", and some land is not loaded",watch.ElapsedMilliseconds);
            return (trees.Select(t=>new Site(t.X,t.Y,t.Z,c.Dimension)).ToArray(),whole,many);
        }

        // #410. Seeds that came home with the timber go back into the ground, away from the houses. Every five minutes at most.
        const int Few=3, Sows=300000;
        long sown;
        bool Plant(Register v,Resident who,string duty,IPlayer owner)
        {
            long now=api.World.ElapsedMilliseconds;
            if (duty!="arborist" || now<sown) return false;
            sown=now+30000;
            var seeds=(v.Workplaces ?? Array.Empty<Workshop>()).SelectMany(w=>w.Places.Values).Concat(Piles).Append(Trunk).Where(p=>p!=null).Distinct()
                .Select(p=>(At:p,Chest:ChestAt(p,owner))).Where(p=>p.Chest!=null)
                .SelectMany(p=>Resident.Contents(p.Chest).Where(s=>s.Code?.StartsWith("game:treeseed-",StringComparison.Ordinal)==true).GroupBy(s=>s.Code).Select(s=>(p.At,Code:s.Key,Count:s.Sum(x=>x.Count))))
                .OrderByDescending(s=>s.Count).FirstOrDefault();
            if (seeds.Count<Few || Clearing(v,who,owner) is not { } at) return false;
            who.PlantOut(duty,owner,seeds.At,at,seeds.Code,Math.Min(seeds.Count,5));
            sown=now+Sows;
            return true;
        }

        // Open ground inside the village where no tree stands yet, and that somebody can walk to.
        BlockPos Clearing(Register v,Resident who,IPlayer owner)
        {
            var map=api.World.BlockAccessor; var c=v.Centre; var reserved=Spoken(v); var draw=api.World.Rand; int asked=0;
            bool Wooded(BlockPos at)
            {
                bool any=false;
                map.WalkBlocks(at.AddCopy(-Wilds.Between,-1,-Wilds.Between),at.AddCopy(Wilds.Between,3,Wilds.Between),(b,_,_,_)=>any|=b.Code?.Path is { } code && (code.StartsWith("log-grown-",StringComparison.Ordinal) || code.StartsWith("sapling-",StringComparison.Ordinal)));
                return any;
            }
            for (int n=0;n<200 && asked<4;n++)
            {
                int x=c.X+draw.Next(-Wilds.Edge,Wilds.Edge+1), z=c.Z+draw.Next(-Wilds.Edge,Wilds.Edge+1);
                if (Math.Max(Math.Abs(x-c.X),Math.Abs(z-c.Z))<Wilds.Groves || reserved.Contains((x,z)) || Haunted(x,z) || Shunned(x,z) || map.GetMapChunkAtBlockPos(new BlockPos(x,c.Y,z,c.Dimension))==null) continue;
                var at=new BlockPos(x,Resident.Surface(map,x,z,c.Dimension)+1,z,c.Dimension);
                if (Math.Abs(at.Y-c.Y)>=SettlementLogic.VerticalRadius || !Resident.Grows(api.World,at,owner) || Wooded(at)) continue;
                asked++;
                if (Reach(who,owner,c)(Place(at))) return at;
            }
            return null;
        }
    }

    public partial class Resident
    {
        // #410. Whoever fells a tree of a camp puts one of its seeds into the ground there, and another one a few steps on.
        bool Replant(BlockPos stump,IInventory pack,IPlayer owner) =>
            OurVillage is { Centre: { } middle } && Math.Max(Math.Abs(stump.X-middle.X),Math.Abs(stump.Z-middle.Z))>=Wilds.Groves && Sow(stump,pack,owner,2)>0;

        internal const string Grove="sapling"; // What they make when they plant trees.
        internal void PlantOut(string duty,IPlayer owner,Site chest,BlockPos at,string seed,int count) =>
            StartAside(Society.Actions.MakeJob(duty,NewTicket()),owner,new() {["goods"]=Block(chest),["tools"]=at,["store"]=Block(chest)},new[] {new Parcel(seed,count,Thing(NameOf(seed["game:".Length..])))},null,Grove);

        void Plant(Execution a,SideJob b,IPlayer owner)
        {
            Write("unsettled",a.Intent.Token);
            VerifyCook(Sow(a.Site,b.Pack,owner,5)>0,"No tree can grow there any more");
            b.Goods=b.Goods.Select(g=>g with {Count=b.Pack.Where(s=>SmithCode(s)==g.Code).Sum(s=>s.StackSize)}).Where(g=>g.Count>0).ToArray();
            Carrier().storeInv();
        }

        // Whether a seed can grow in this place, and they may put it there.
        internal static bool Grows(IWorldAccessor world,BlockPos at,IPlayer owner)
        {
            var map=world.BlockAccessor; var ground=map.GetBlock(at.DownCopy());
            return Empty(map.GetBlock(at)) && map.GetBlock(at,BlockLayersAccess.Fluid).Id==0 && ground.Fertility>0 && ground.SideSolid[BlockFacing.UP.Index] && MayHandle(world,at,owner);
        }

        // Seeds out of the pack, into this place and around it. The game does the rest. Says how many.
        int Sow(BlockPos centre,IInventory pack,IPlayer owner,int most)
        {
            var map=World.BlockAccessor; var reserved=OurVillage?.Reserved() ?? new(); int planted=0;
            foreach (var at in BlockFacing.HORIZONTALS.Select(f=>centre.AddCopy(f.Normali.X*Wilds.Between,0,f.Normali.Z*Wilds.Between)).Prepend(centre).Where(p=>!reserved.Contains((p.X,p.Z))))
            {
                if (planted==most || pack.FirstOrDefault(s=>Plain(s)?.StartsWith("treeseed-",StringComparison.Ordinal)==true) is not { } seeds) break;
                if (World.GetBlock(new AssetLocation("game","sapling-"+Plain(seeds)["treeseed-".Length..]+"-free")) is not { Id: >0 } sapling) break;
                if (!Grows(World,at,owner)) continue;
                map.SetBlock(sapling.Id,at,seeds.Itemstack); // It knows from the seed that it is none that was dug up.
                map.TriggerNeighbourBlockUpdate(at);
                seeds.TakeOut(1);
                seeds.MarkDirty();
                planted++;
            }
            return planted;
        }

        internal const string Looking="I still look for trees outside the village.";
        // Up to three of them that somebody can walk to, the shortest way first.
        IEnumerable<BlockPos> Trees(IPlayer owner,string only)
        {
            if (OurVillage is not { } village) yield break;
            if (village.Groves() is not { } far) throw new InvalidOperationException(Looking);
            var map=World.BlockAccessor;
            var left=far.Trees.Select(Block).Where(p=>Stem(map,p) && Of(p,only) && !village.Shunned(p.X,p.Z) && (brave || !village.Haunted(p.X,p.Z))).ToDictionary(p=>p,Faces);
            if (left.Count==0) { if (far.Trees.Length>0) World.Logger.VerboseDebug("Village: of {0} trees outside {1} may go to none for {2}.",far.Trees.Length,GetName(),only ?? "any wood"); yield break; }
            var ways=Look(owner,Pos.AsBlockPos,left.Keys).Ways;
            for (int n=0;n<3 && left.Count>0;n++)
            {
                if (ways.To(left.Values.SelectMany(f=>f).ToArray()) is not { } way)
                {
                    if (n==0) World.Logger.VerboseDebug("Village: {0} finds no way to any of these trees outside: {1}",GetName(),string.Join(", ",left.Keys.Select(t=>Membership.DisplayLocation(World,t))));
                    yield break;
                }
                var tree=left.First(t=>t.Value.Contains(way[^1].At)).Key;
                left.Remove(tree);
                yield return tree;
            }
        }
    }
}
