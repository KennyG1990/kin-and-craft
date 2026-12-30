using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // The land of a community grows with its people, one plot for each of them. Whoever leaves takes nothing away.
    internal sealed partial class Membership
    {
        internal Estate Estate => Read()?.Estate;
        long nextLand;

        // Each second.
        internal void GrowLand()
        {
            long now=api.World.ElapsedMilliseconds;
            if (now<nextLand || Read() is not { } v) return;
            nextLand=now+10000;
            int people=Living(v);
            if (v.Estate.Plots.Count>=Estate.Due(people,Sales.Length) || Villages.Of(api) is not { } all) return;
            var others=all.Lands(this);
            if (v.Estate.Next(p=>others.Any(o=>o.Plots.Contains(p)) ? null : Worth(v,p)) is not { } plot) return;
            Store(v,v with {Plots=v.Estate.With(plot).Kept});
            blocksChanged=true; // Something can stand there already.
            api.Logger.Notification("Village: {0} has more land now, {1} plots for {2} people. The new one is at {3}.",v.Name,v.Estate.Plots.Count+1,people,Location(new(plot.X*Estate.Size+Estate.Size/2,v.Centre.Y,plot.Z*Estate.Size+Estate.Size/2,v.Centre.Dimension)));
        }

        int Living(Register v) => Members(v).Select(g=>g.Terms.Person).Union(Families.Kids.Where(k=>LivesHere(k.Id)).Select(k=>k.Id)).Count();

        // Whether somebody else has a claim of the game there.
        bool Claimed(Register v,(int X,int Z) p)
        {
            var c=v.Centre; int x=p.X*Estate.Size, z=p.Z*Estate.Size;
            var box=new Cuboidi(x,c.Y-SettlementLogic.VerticalRadius,z,x+Estate.Size,c.Y+SettlementLogic.VerticalRadius,z+Estate.Size);
            return api.World.Claims.All?.Any(o=>o.OwnedByPlayerUid!=v.Owner && o.Areas?.Any(a=>a.Intersects(box))==true)==true;
        }

        // How good a plot is, in blocks that it may lie further away. Nothing when somebody else has claimed some of it, or while nobody can see it.
        double? Worth(Register v,(int X,int Z) p)
        {
            var map=api.World.BlockAccessor; var c=v.Centre; int x=p.X*Estate.Size, z=p.Z*Estate.Size;
            if (map.GetMapChunkAtBlockPos(new BlockPos(x,c.Y,z,c.Dimension))==null) return null;
            if (Claimed(v,p)) return null;
            var at=new BlockPos(c.Dimension); var heights=new List<int>();
            for (int a=2;a<Estate.Size;a+=4) for (int b=2;b<Estate.Size;b+=4)
            {
                int y=map.GetTerrainMapheightAt(at.Set(x+a,0,z+b));
                if (Math.Abs(y-c.Y)<=SettlementLogic.VerticalRadius-4 && !map.GetBlock(at.Set(x+a,y+1,z+b),BlockLayersAccess.Fluid).IsLiquid()) heights.Add(y);
            }
            if (heights.Count==0) return -40;
            double mean=heights.Average();
            return 24*heights.Count/16.0-24-3*Math.Min(8,heights.Average(y=>Math.Abs(y-mean)));
        }
    }

    internal sealed partial class Villages
    {
        // The land of all the others in the same dimension.
        internal Estate[] Lands(Membership but) => Founded.Where(v=>v!=but && (but.Centre==null || v.Centre.Dimension==but.Centre.Dimension)).Select(v=>v.Estate).ToArray();
    }
}
