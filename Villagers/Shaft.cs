using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #320. What one block is to somebody who digs.
    internal enum Vein { Open, Rock, Ore, Firm }

    // A stairway down into the rock and a gallery at its end, one block wide and high enough to walk there in both directions. Place 0
    // is the ground in front of it. How far they are can be seen in the world, so nobody has to remember that.
    internal sealed record Shaft(Cell Mouth,int Dx,int Dz,int Deep,int Long)
    {
        internal const int High=3, Arm=4, Lamps=5;
        internal const string Done="worked out";
        internal int Places => Deep+Long;
        internal Cell At(int n) => new(Mouth.X+Dx*n,Mouth.Y-Math.Min(n,Deep),Mouth.Z+Dz*n);
        static Cell Up(Cell c,int up) => c with {Y=c.Y+up};
        internal Cell[] Room(int n) => Enumerable.Range(0,High).Reverse().Select(up=>Up(At(n),up)).ToArray();
        // The free cell in front of somebody who stands at place n and digs there.
        internal Cell Front(int n) => At(n) is var c ? c with {X=c.X+Dx,Z=c.Z+Dz} : default;
        // Where they hang a torch: high up at the side, and nowhere in the way.
        internal static bool Lit(int n) => n>=Lamps-1 && (n+1)%Lamps==0;
        internal Cell Lamp(int n) => Up(At(n),High-1);
        internal IEnumerable<(int X,int Z)> Ground => Enumerable.Range(0,Places+1).Select(n=>(Mouth.X+Dx*n,Mouth.Z+Dz*n));

        // #524. Whether something that stands in this place, or is dug out down to it, is too close above the way. With so many blocks between them it does not matter.
        internal const int Roof=4;
        internal bool Below(Cell c) => Enumerable.Range(0,Places+1).Select(At).Any(p=>p.X==c.X && p.Z==c.Z && c.Y-(p.Y+High)<Roof);

        internal readonly record struct Cut(int From,Cell What);

        // What comes next: the ore that somebody on the stairway sees and can reach, and otherwise the next piece of the way. Null when
        // it ends there, and why.
        internal Cut? Next(Func<Cell,Vein> there,Func<Cell,bool> may,Func<Cell,bool> floor,out string end)
        {
            end=null;
            var under=Enumerable.Range(0,Places+1).Select(n=>Up(At(n),-1)).ToHashSet(); // Nobody digs away what they walk on.
            // #353. Nor the last thing that holds it. In this game a block with nothing around it breaks.
            bool Holds(Cell gone) => Beside(gone).Where(under.Contains).All(step=>!floor(step) || Beside(step).Any(c=>c!=gone && floor(c)));
            for (int n=0;;n++)
            {
                foreach (var ore in Seen(n,there)) if (!under.Contains(ore) && may(ore) && Holds(ore)) return new(n,ore);
                if (n==Places) { end=Done; return null; }
                if (!floor(Up(At(n+1),-1))) { end="a cave"; return null; }
                foreach (var c in Room(n+1))
                {
                    if (there(c)==Vein.Open) continue;
                    if (there(c)==Vein.Firm || !may(c)) { end="no way on"; return null; }
                    if (!Holds(c)) { end="a cave"; return null; }
                    return new(n,c);
                }
            }
        }

        static Cell[] Beside(Cell c) => new[] {c with {X=c.X+1},c with {X=c.X-1},c with {Z=c.Z+1},c with {Z=c.Z-1},Up(c,1),Up(c,-1)};

        // Ore that borders on something open, as far as an arm reaches from there. The closest comes first.
        internal IEnumerable<Cell> Seen(int n,Func<Cell,Vein> there)
        {
            var eye=Up(At(n),1); var known=new HashSet<Cell> {eye}; var open=new Queue<Cell>(known); var ore=new List<Cell>();
            double Far(Cell c) => (c.X-eye.X)*(c.X-eye.X)+(c.Y-eye.Y)*(c.Y-eye.Y)+(c.Z-eye.Z)*(c.Z-eye.Z);
            while (open.Count>0)
            {
                var c=open.Dequeue();
                foreach (var to in Beside(c))
                {
                    if (Far(to)>Arm*Arm || !known.Add(to)) continue;
                    var it=there(to);
                    if (it==Vein.Open) open.Enqueue(to); else if (it==Vein.Ore) ore.Add(to);
                }
            }
            return ore.OrderBy(Far);
        }

        // A way down to what lies under this place, from any side. Level: where somebody stands on the ground there, or null. Top: how
        // high the ground is, also under trees, or null. Free: nobody has another use for that ground. The land must not fall away in
        // front of them, or the stairway would come out of the hill again. Clear: nothing stops them there, such as gravel that would
        // come down on them. Floor: they can stand on it, and there is no cave below (#352). That counts as far as the stairway goes,
        // and what they meet in the gallery ends it (#340).
        internal static Shaft Find((int X,int Z) under,int aim,int deep,int length,Func<int,int,int?> level,Func<int,int,int?> top,Func<int,int,bool> free,Func<Cell,bool> clear=null,Func<Cell,bool> floor=null)
        {
            // What lies below is wider than one block, so a little beside it does as well where a house or a tree is in the way.
            foreach (int to in aim==0 ? new[] {0} : new[] {aim,aim+2,aim-2,aim+4,aim+6,aim+8}) foreach (int side in aim==0 ? new[] {0} : new[] {0,1,-1,2,-2})
            {
                Shaft best=null; int least=int.MaxValue;
                foreach (var (dx,dz) in new[] {(1,0),(0,1),(-1,0),(0,-1)})
                {
                    int x=under.X-dx*to+dz*side, z=under.Z-dz*to+dx*side;
                    if (level(x,z) is not { } y || level(x-dx,z-dz) is not { } before || Math.Abs(before-y)>1) continue;
                    var mine=new Shaft(new(x,y,z),dx,dz,deep,length);
                    int bad=0; bool fits=mine.Ground.All(c=>free(c.X,c.Z));
                    for (int n=1;fits && n<=mine.Places;n++)
                    {
                        // Where the way in is open to the sky, nothing may stand on it.
                        if ((n<=High ? level(x+dx*n,z+dz*n) : top(x+dx*n,z+dz*n)) is not { } up || up<mine.At(n).Y || n<=High && up>y+1) { fits=false; break; }
                        bad+=Math.Abs(up-y);
                    }
                    if (fits && bad<least && Enumerable.Range(1,Math.Min(deep+1,mine.Places)).All(n=>(clear==null || mine.Room(n).All(clear)) && (floor==null || floor(Up(mine.At(n),-1))))) (best,least)=(mine,bad);
                }
                if (best!=null) return best;
            }
            return null;
        }
    }

    // #320. One stairway of a village. Ore: it was meant for what lies under this place. End: why nobody goes on with it. Down: how far
    // they had come then.
    internal sealed record Pit(Site Mouth,int Dx,int Dz,int Deep,int Long,Site Ore=null,string End=null,int Down=0)
    {
        internal Shaft Way => new(new(Mouth.X,Mouth.Y,Mouth.Z),Dx,Dz,Deep,Long);
    }
    // Ore: where somebody of the village has seen pieces of it on the ground.
    internal sealed record Pits(Site[] Ore,Pit[] All)
    {
        internal const int Apiece=10, Tries=3; // Pieces of ore closer than this come from the same place below, and they look for it from so many sides.
        internal static bool Near(Site a,Site b) => Math.Abs(a.X-b.X)<=Apiece && Math.Abs(a.Z-b.Z)<=Apiece;
        // Where nobody has got to the ore yet. When something was in the way there, they come from another side.
        internal IEnumerable<Site> Untried => Ore.Where(o=>All.Where(p=>p.Ore!=null && Near(p.Ore,o)).ToArray() is var been && been.Length<Tries && been.All(p=>p.End is not (null or Shaft.Done)));
        // Away from every other stairway, as far as that one has been dug. Those to the same ore may meet, but not where somebody goes in.
        internal bool Free(int x,int z,Site ore=null) => !All.Any(p=>p.Way.Ground.Take(p.End==null ? int.MaxValue : ore!=null && p.Ore!=null && Near(p.Ore,ore) ? 2 : p.Down+2).Any(g=>Math.Abs(g.X-x)<=2 && Math.Abs(g.Z-z)<=2));
    }
}
