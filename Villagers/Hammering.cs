using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #429. One blow of the hammer. It pushes the piece of metal at this place by one to the side, or splits it off when it has no direction.
    internal readonly record struct Blow(int X,int Y,int Z,int East,int South)
    {
        internal bool Splits => East==0 && South==0;
    }

    // #429. How a smith gets from the metal on the anvil to a shape. The rules are those of the game: a piece slides over the metal below it,
    // falls down over the edge, or climbs onto what lies beside it when nothing lies behind it. No game types, so it can be checked offline.
    internal static class Hammering
    {
        internal const int Wide=16, High=6;
        static readonly (int X,int Z)[] sides={(0,-1),(1,0),(0,1),(-1,0)};
        static bool On(int x,int z) => x is >=0 and <Wide && z is >=0 and <Wide;

        // Where a piece goes that is pushed from there. Null when it stays, or when the blow would push something else.
        static (int X,int Y,int Z)? Push(byte[,,] metal,int x,int y,int z,int dx,int dz)
        {
            var (nx,nz)=(x+dx,z+dz);
            if (!On(nx,nz) || !On(x-dx,z-dz)) return null;
            if (metal[nx,y,nz]==0)
            {
                if (y==0) return null;
                if (metal[nx,y-1,nz]!=0) return (nx,y,nz);
                int low=0;
                while (metal[nx,low,nz]!=0) low++;
                return (nx,low,nz);
            }
            return y+1<High && metal[nx,y+1,nz]==0 && metal[x-dx,y,z-dz]==0 ? (nx,y+1,nz) : null;
        }
        static bool Top(byte[,,] metal,int x,int y,int z) => metal[x,y,z]==1 && (y==High-1 || metal[x,y+1,z]==0);

        // What the blow does to the metal. False when nothing happens.
        internal static bool Hit(byte[,,] metal,Blow b)
        {
            if (metal[b.X,b.Y,b.Z]==0) return false;
            if (b.Splits) { metal[b.X,b.Y,b.Z]=0; return true; }
            if (!Top(metal,b.X,b.Y,b.Z) || Push(metal,b.X,b.Y,b.Z,b.East,b.South) is not { } to) return false;
            metal[b.X,b.Y,b.Z]=0; metal[to.X,to.Y,to.Z]=1;
            return true;
        }

        // The blows from this metal to that shape, from the lowest layer to the highest. Null when it does not work out, for example with too little metal.
        internal static List<Blow> Plan(byte[,,] from,bool[,,] shape)
        {
            var metal=(byte[,,])from.Clone(); var blows=new List<Blow>();
            // Below what sticks out metal stays until the end.
            var whole=(bool[,,])shape.Clone();
            for (int y=High-2;y>=0;y--) for (int x=0;x<Wide;x++) for (int z=0;z<Wide;z++) whole[x,y,z]|=whole[x,y+1,z];
            for (int y=0;y<High;y++)
                while (Lacks(metal,whole,y))
                {
                    // First what lies above. What lies on the anvil itself carries the others.
                    var way=Way(metal,whole,y,y+1) ?? Way(metal,whole,y,0);
                    if (way==null) return null;
                    foreach (var b in way) { Hit(metal,b); blows.Add(b); }
                }
            for (int y=High-1;y>=0;y--) for (int x=0;x<Wide;x++) for (int z=0;z<Wide;z++)
                if (metal[x,y,z]!=0 && !shape[x,y,z]) { var b=new Blow(x,y,z,0,0); Hit(metal,b); blows.Add(b); }
            return blows;
        }
        static bool Lacks(byte[,,] metal,bool[,,] shape,int y)
        {
            for (int x=0;x<Wide;x++) for (int z=0;z<Wide;z++) if (shape[x,y,z] && metal[x,y,z]==0) return true;
            return false;
        }
        // The fewest blows that bring one piece that is too much to a place of this layer where one is missing.
        static List<Blow> Way(byte[,,] metal,bool[,,] shape,int layer,int lowest)
        {
            var came=new Dictionary<(int X,int Y,int Z),((int X,int Y,int Z) From,Blow By)>(); var next=new Queue<((int X,int Y,int Z) At,(int X,int Y,int Z) Began)>();
            var seen=new HashSet<(int,int,int)>();
            for (int y=High-1;y>=lowest;y--) for (int x=0;x<Wide;x++) for (int z=0;z<Wide;z++)
                if (Top(metal,x,y,z) && !shape[x,y,z]) { next.Enqueue(((x,y,z),(x,y,z))); seen.Add((x,y,z)); }
            while (next.Count>0)
            {
                var (at,began)=next.Dequeue();
                if (at.Y==layer && at!=began && shape[at.X,at.Y,at.Z])
                {
                    var way=new List<Blow>();
                    for (var p=at;p!=began;p=came[p].From) way.Add(came[p].By);
                    way.Reverse();
                    return way;
                }
                // It is not at the place where it began any more.
                byte was=metal[began.X,began.Y,began.Z]; metal[began.X,began.Y,began.Z]=0;
                foreach (var (dx,dz) in sides)
                    if (Push(metal,at.X,at.Y,at.Z,dx,dz) is { } to && seen.Add(to)) { came[to]=(at,new(at.X,at.Y,at.Z,dx,dz)); next.Enqueue((to,began)); }
                metal[began.X,began.Y,began.Z]=was;
            }
            return null;
        }
    }
}
