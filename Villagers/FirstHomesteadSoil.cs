using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // #802. The normal earth search samples a grid. Once a builder has
        // dug out those centers a dense stand can remain between them.
        Site CottageEarth(Lying land,Register v,Resident who,IPlayer owner,string code,Site basket,Resident[] people)
        {
            if (!Handwork.Earth(code) || !land.High.TryGetValue(code,out var dirt) ||
                Find.For(code) is not {Digs:true} soil || Beyond(who,code) || Barren(code)) return null;
            // A failed unbounded Patch records the entire resource as out of
            // reach. Finish both searches before recording that conclusion.
            // The basket and every surveyed site lie within this diameter.
            if (Patch(land,v,who,owner,code,basket,people,within:4*Wide) is { } sampled) return sampled.At;
            var busy=people.Where(r=>r.OpenOrder?.Gathers==true)
                .SelectMany(r=>new[]{r.OpenOrder.Places["patch"],r.Headed,Place(r.Pos.AsBlockPos)})
                .Where(p=>p!=null).ToArray();
            var spoken=Spoken(v);
            var walkable=Reach(who,owner,v.Centre);
            var map=api.World.BlockAccessor;
            bool Safe(Site at)
            {
                var pos=Block(at);
                return !spoken.Contains((at.X,at.Z)) && !Shunned(at.X,at.Z) &&
                    map.GetChunkAtBlockPos(pos)!=null && map.GetChunkAtBlockPos(pos.DownCopy())!=null &&
                    Gives(map.GetBlock(pos.DownCopy())).Goods==code && walkable(at) &&
                    who.MayTake(pos,soil,owner,spoken);
            }
            var hit=BetweenSamples(dirt,v.Centre,basket,busy,soil.Least,Safe);
            if (hit==null) return Patch(land,v,who,owner,code,basket,people)?.At;
            InReach(code,true);
            return hit;
        }

        static Site BetweenSamples(int[,] dirt,Site centre,Site basket,Site[] busy,int least,System.Func<Site,bool> canDig)
        {
            const int r=Resident.Swath;
            int w=dirt.GetLength(0),h=dirt.GetLength(1);
            var candidates=new List<(Site At,double Cost)>();
            for(int x=r;x<w-r;x++) for(int z=r;z<h-r;z++)
            {
                int y=dirt[x,z],dx=x-w/2,dz=z-h/2;
                if (y<=0 || (x%3==0 && z%3==0) || Math.Max(Math.Abs(dx),Math.Abs(dz))<Outlying) continue;
                int count=0;
                for(int i=-r;i<=r;i++) for(int j=-r;j<=r;j++)
                    if (i*i+j*j<=r*r && dirt[x+i,z+j]>0 && Math.Abs(dirt[x+i,z+j]-y)<=1) count++;
                if (count<least) continue;
                var at=new Site(centre.X+dx,y,centre.Z+dz,centre.Dimension);
                if (busy.Any(p=>Math.Abs(p.X-at.X)+Math.Abs(p.Z-at.Z)<=2*r+1)) continue;
                double distance=Math.Sqrt(Math.Pow(at.X-basket.X,2)+Math.Pow(at.Z-basket.Z,2));
                candidates.Add((at,(distance+12)/count));
            }
            return candidates.OrderBy(p=>p.Cost).Take(400).Select(p=>p.At).FirstOrDefault(canDig);
        }
    }
}
