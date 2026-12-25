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
        const int Enough=12; // Trees in each quarter that are looked at more closely.
        Task<(Site[] Trees,bool Whole)> grove;
        long groveUntil;
        (Site[] Trees,bool Whole)? known;

        // The trees outside that stand closest to the village, and whether all the land there was loaded. Null while nobody has looked yet.
        internal (Site[] Trees,bool Whole)? Groves() => Read() is { } v ? Groves(v) : (Array.Empty<Site>(),true);
        (Site[] Trees,bool Whole)? Groves(Register v)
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
                var others=all.Founded.Where(o=>o!=this && o.Centre.Dimension==c.Dimension).Select(o=>o.Centre).ToArray();
                grove=Task.Run(()=>Around(land,c,others));
            }
            return known;
        }

        (Site[] Trees,bool Whole) Around(System.Func<int,int,Look> land,Site c,Site[] others)
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            var map=api.World.BlockAccessor;
            // Of a wide tree only the trunk counts.
            var (trees,whole)=Wilds.Trees((x,z)=>map.GetMapChunkAtBlockPos(new BlockPos(x,c.Y,z,c.Dimension))==null ? null :
                land(x,z) is var there && there is { Tree: true, Ground: { } y } && !Resident.Stem(map,new BlockPos(x,y,z,c.Dimension)) ? there with { Tree=false } : there,
                (c.X,c.Y,c.Z),SettlementLogic.HorizontalRadius+1,Wilds.Afar,SettlementLogic.VerticalRadius,Enough);
            api.Logger.VerboseDebug("Village: {0} trees further away{1}, after {2} ms.",trees.Count,whole ? "" : ", and some land is not loaded",watch.ElapsedMilliseconds);
            return (trees.Select(t=>new Site(t.X,t.Y,t.Z,c.Dimension)).Where(t=>!others.Any(o=>SettlementLogic.InBounds(o,t.Dimension,t.X,t.Y,t.Z))).ToArray(),whole);
        }
    }

    public partial class Resident
    {
        // #410. Whoever fells a tree of a camp puts one of its seeds into the ground there, and another one a few steps on. The game does
        // the rest. True when something will grow there.
        bool Replant(BlockPos stump,IInventory pack,IPlayer owner)
        {
            const int room=24, most=2; // This close to the middle they would rather have houses.
            if (OurVillage is not { Alone: true, Centre: { } middle } village || Math.Max(Math.Abs(stump.X-middle.X),Math.Abs(stump.Z-middle.Z))<room) return false;
            var map=World.BlockAccessor; var reserved=village.Reserved(); int planted=0;
            foreach (var at in BlockFacing.HORIZONTALS.Select(f=>stump.AddCopy(f.Normali.X*3,0,f.Normali.Z*3)).Prepend(stump).Where(p=>!reserved.Contains((p.X,p.Z))))
            {
                if (planted==most || pack.FirstOrDefault(s=>Plain(s)?.StartsWith("treeseed-",StringComparison.Ordinal)==true) is not { } seeds) break;
                if (World.GetBlock(new AssetLocation("game","sapling-"+Plain(seeds)["treeseed-".Length..]+"-free")) is not { Id: >0 } sapling) break;
                var ground=map.GetBlock(at.DownCopy());
                if (!Empty(map.GetBlock(at)) || map.GetBlock(at,BlockLayersAccess.Fluid).Id!=0 || ground.Fertility<=0 || !ground.SideSolid[BlockFacing.UP.Index] || !MayHandle(World,at,owner)) continue;
                map.SetBlock(sapling.Id,at,seeds.Itemstack); // It knows from the seed that it is none that was dug up.
                map.TriggerNeighbourBlockUpdate(at);
                seeds.TakeOut(1);
                seeds.MarkDirty();
                planted++;
            }
            return planted>0;
        }

        internal const string Looking="I still look for trees outside the village.";
        // Up to three of them that somebody can walk to, the shortest way first.
        IEnumerable<BlockPos> Trees(IPlayer owner)
        {
            if (OurVillage is not { Alone: true } village) yield break;
            if (village.Groves() is not { } far) throw new InvalidOperationException(Looking);
            var map=World.BlockAccessor;
            var left=far.Trees.Select(Block).Where(p=>Stem(map,p) && !village.Shunned(p.X,p.Z)).ToDictionary(p=>p,Faces);
            if (left.Count==0) yield break;
            var ways=Look(owner,Pos.AsBlockPos,left.Keys).Ways;
            for (int n=0;n<3 && left.Count>0;n++)
            {
                if (ways.To(left.Values.SelectMany(f=>f).ToArray()) is not { } way) yield break;
                var tree=left.First(t=>t.Value.Contains(way[^1].At)).Key;
                left.Remove(tree);
                yield return tree;
            }
        }
    }
}
