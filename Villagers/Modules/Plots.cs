using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #197. Where a house can stand. Villagers look for level ground near the others, with room to walk around it.
    // #287. Where it is not quite level they take away what sticks out and fill up what is too low.
    internal static class Plots
    {
        // Same is the part of the cost that everybody minds as much: where the door looks, the work on the ground, and no room to grow.
        internal readonly record struct Plot(Cell Corner,int Turn,double Cost,double Same=0)
        {
            internal int Moved {get;init;} // Blocks of earth.
            internal bool Roomy {get;init;} // #311. The house can grow there, and no other house wants that ground.
            internal bool Reached {get;init;} // The others can walk to the door.
        }
        const int Around=2, Clear=3; // To walk around a house, and to the next one.
        const double Crowded=60; // #311. Rather at the far end of the village than where nobody can add a room any more.
        internal const int Deepest=2, Heaviest=60; // As far as they dig or fill up in one place, and how much for one house.

        // How many blocks from the top somebody can dig out, and whether what comes out fills a hollow. Sand does not.
        internal readonly record struct Digging(int Deep,bool Fills=true)
        {
            public static implicit operator Digging(int deep) => new(deep);
        }

        internal static IEnumerable<(int X,int Z)> Firm(Plan house) => Shape(house).Firm;
        // The columns under a building, and those around it.
        static ((int X,int Z)[] Firm,(int X,int Z)[] Rim,(int X,int Z)[] Door) Shape(Plan house)
        {
            var firm=house.Floor.Concat(house.Front).Select(c=>(c.X,c.Z)).Distinct().ToArray();
            var under=firm.ToHashSet();
            var rim=house.Space.Select(c=>(c.X,c.Z)).Distinct().SelectMany(c=>from a in Enumerable.Range(-Around,2*Around+1) from b in Enumerable.Range(-Around,2*Around+1) select (c.X+a,c.Z+b)).Distinct().Where(c=>!under.Contains(c)).ToArray();
            return (firm,rim,house.Front.Select(c=>(c.X,c.Z)).ToArray());
        }

        // Level is the height that somebody stands at there, or null where nobody can build. Taken are the places of other
        // buildings. The best places come first, and never two that are nearly the same. Where there are paths, a house stands
        // beside one of them. Soft says how many blocks from the top somebody can dig out there. Without it the ground has to
        // be level already. Reached says where the others can walk to: where nobody gets to the door is the last choice. Yards
        // is the ground that other houses need to grow. Tills says whether somebody can dig a bed there, when they stand at this height.
        internal static List<Plot> Find(Plan plan,(int X,int Z) middle,int reach,System.Func<int,int,int?> level,IEnumerable<(int X,int Z)> taken,int most=12,IReadOnlyCollection<(int X,int Z)> paths=null,System.Func<int,int,Digging> soft=null,System.Func<Cell,bool> reached=null,IEnumerable<(int X,int Z)> yards=null,System.Func<int,int,int,bool> tills=null,IReadOnlyList<Cell[]> pens=null) =>
            Apart(All(plan,middle,reach,level,taken,paths,soft,reached,yards,tills,pens).OrderBy(p=>p.Cost).ThenBy(p=>p.Corner.X).ThenBy(p=>p.Corner.Z).ThenBy(p=>p.Turn),p=>p,most);
        internal static List<T> Apart<T>(IEnumerable<T> places,System.Func<T,Plot> plot,int most)
        {
            var best=new List<T>();
            foreach (var p in places)
            {
                if (best.Any(b=>Math.Abs(plot(b).Corner.X-plot(p).Corner.X)<3 && Math.Abs(plot(b).Corner.Z-plot(p).Corner.Z)<3)) continue;
                best.Add(p);
                if (best.Count==most) break;
            }
            return best;
        }
        // Every place that works, in no order.
        internal static List<Plot> All(Plan plan,(int X,int Z) middle,int reach,System.Func<int,int,int?> level,IEnumerable<(int X,int Z)> taken,IReadOnlyCollection<(int X,int Z)> paths=null,System.Func<int,int,Digging> soft=null,System.Func<Cell,bool> reached=null,IEnumerable<(int X,int Z)> yards=null,System.Func<int,int,int,bool> tills=null,IReadOnlyList<Cell[]> pens=null)
        {
            var away=new Dictionary<(int,int),double>(); // How far it is to the nearest path.
            double Way(int x,int z) => away.TryGetValue((x,z),out double far) ? far : away[(x,z)]=Math.Sqrt(paths.Min(p=>(double)(p.X-x)*(p.X-x)+(double)(p.Z-z)*(p.Z-z)));
            // The land, once for every look at it.
            const int unseen=int.MaxValue, none=int.MinValue;
            int over=plan.Yard.Select(c=>Math.Max(Math.Max(-c.X,-c.Z),Math.Max(c.X-plan.Wide,c.Z-plan.Deep)+1)).DefaultIfEmpty(0).Max(); // As far as the yard goes beyond the house.
            int edge=Math.Max(Around,over)+1, size=2*reach+Math.Max(plan.Wide,plan.Deep)+2*edge+3, west=middle.X-reach-edge-1, north=middle.Z-reach-edge-1;
            var land=new int[size*size]; Array.Fill(land,unseen);
            var loose=new Digging?[size*size];
            int At(int x,int z)
            {
                int a=x-west, b=z-north;
                if (a<0 || b<0 || a>=size || b>=size) return none;
                ref int here=ref land[a+size*b];
                return here!=unseen ? here : here=level(x,z) ?? none;
            }
            Digging Loose(int x,int z) => loose[x-west+size*(z-north)] ??= soft(x,z);
            var near=new HashSet<(int,int)>();
            foreach (var (x,z) in taken) for (int a=-Clear;a<=Clear;a++) for (int b=-Clear;b<=Clear;b++) near.Add((x+a,z+b));
            // As far away from the next house and its yard as if everything stood there already.
            var beside=new HashSet<(int,int)>(); var gardens=new HashSet<(int,int)>();
            foreach (var (x,z) in taken) for (int a=-Clear;a<=Clear;a++) for (int b=-Clear;b<=Clear;b++) beside.Add((x+a,z+b));
            foreach (var (x,z) in yards ?? Array.Empty<(int,int)>()) for (int a=-Clear;a<=Clear;a++) for (int b=-Clear;b<=Clear;b++) { beside.Add((x+a,z+b)); gardens.Add((x+a,z+b)); }
            var found=new List<Plot>();
            var penBoxes=PenClearance.Index(pens);
            for (int turn=0;turn<4;turn++)
            {
                var house=plan.Turned(turn);
                var ledges=penBoxes.Length>0 ? PenClearance.Ledges(house) : null;
                var (firm,rim,front)=Shape(house);
                var pits=house.Pits.Select(c=>(c.X,c.Z)).ToHashSet(); // #326. One block lower.
                var tilth=tills==null ? Array.Empty<Cell>() : house.Tilth; // #486. Nothing grows in what they fill up with.
                var all=house.Space.Select(c=>(c.X,c.Z)).Distinct().ToArray();
                var (mx,mz)=(house.Wide/2,house.Deep/2);
                var yard=house.Yard.Select(c=>(c.X,c.Z)).ToArray();
                for (int x=middle.X-reach;x<=middle.X+reach;x++)
                    for (int z=middle.Z-reach;z<=middle.Z+reach;z++)
                    {
                        // They go in and out there from the first day.
                        int y=At(x+front[0].X,z+front[0].Z), moved=0, brought=0; // How much there is to move, and how much of the earth for the hollows somebody has to bring.
                        if (y==none || At(x+front[1].X,z+front[1].Z)!=y) continue;
                        bool good=true;
                        bool Dig(int a,int b,int high)
                        {
                            if (high>Deepest || Loose(a,b) is var there && there.Deep<high) return false;
                            if (there.Fills) brought-=high;
                            return (moved+=high)<=Heaviest;
                        }
                        bool Fill(int low) { brought+=low; return low<=Deepest && (moved+=low)<=Heaviest; }
                        for (int n=0;good && n<firm.Length;n++)
                        {
                            int a=x+firm[n].X, b=z+firm[n].Z, h=At(a,b), low=pits.Contains(firm[n]) ? y-1 : y;
                            if (h==low) continue;
                            if (h==none || soft==null) good=false;
                            else good=h>low ? Dig(a,b,h-low) : Fill(low-h);
                        }
                        if (good && tilth.Any(c=>At(x+c.X,z+c.Z)<y || !tills(x+c.X,z+c.Z,y))) continue;
                        for (int n=0;good && n<rim.Length;n++)
                        {
                            int a=x+rim[n].X, b=z+rim[n].Z, h=At(a,b);
                            if (h==y || h==y-1) continue;
                            if (h==none || soft==null) good=false;
                            // No water runs in, and no tree loses its ground.
                            else if (h>y) good=Dig(a,b,h-y) && At(a+1,b)!=none && At(a-1,b)!=none && At(a,b+1)!=none && At(a,b-1)!=none;
                            else good=Fill(y-1-h);
                        }
                        if (!good || all.Any(c=>near.Contains((x+c.X,z+c.Z)))) continue;
                        if (ledges!=null && PenClearance.TooClose(ledges,new(x,y,z),penBoxes)) continue;
                        double Off(double a,double b) => Math.Sqrt((a-middle.X)*(a-middle.X)+(b-middle.Z)*(b-middle.Z));
                        // The door looks to the path or to the middle of the village, rather than away from it.
                        var door=front[1];
                        // They level the yard when they need it.
                        bool own=yard.Length>0 && yard.All(c=>At(x+c.X,z+c.Z) is var h && h!=none && Math.Abs(h-y)<=Deepest && !beside.Contains((x+c.X,z+c.Z)));
                        bool theirs=gardens.Count>0 && all.Any(c=>gardens.Contains((x+c.X,z+c.Z))), way=reached?.Invoke(new(x+door.X,y,z+door.Z))!=false;
                        double same=(own ? 0 : Crowded)+(theirs ? Crowded : 0)+.4*moved+2*Math.Max(0,brought)+(way ? 0 : 100)+
                            2*(paths?.Count>0 ? Way(x+door.X,z+door.Z)-Way(x+mx,z+mz) : Off(x+door.X,z+door.Z)-Off(x+mx,z+mz));
                        found.Add(new(new(x,y,z),turn,same+(paths?.Count>0 ? Off(x+mx,z+mz)/2+Way(x+door.X,z+door.Z) : Off(x+mx,z+mz)),same) {Moved=moved,Roomy=own && !theirs,Reached=way});
                    }
            }
            return found;
        }

        // What has to be done to the ground before this building stands there, as Plan.Levelled reads it, or null.
        internal static int[] Ground(Plan there,System.Func<int,int,int?> level)
        {
            var (firm,rim,_)=Shape(there);
            int y=there.Corner.Y;
            var work=new List<int>();
            void Even((int X,int Z) c,int high,int low)
            {
                if (level(c.X,c.Z) is not { } h) return;
                for (int at=h-1;at>=high;at--) work.Add(-Footholds.Number(there,new(c.X,at,c.Z)));
                for (int at=h;at<low;at++) work.Add(Footholds.Number(there,new(c.X,at,c.Z)));
            }
            var pits=there.Pits.Select(c=>(c.X,c.Z)).ToHashSet();
            foreach (var c in firm) if (pits.Contains(c)) Even(c,y-1,y-1); else Even(c,y,y);
            foreach (var c in rim) Even(c,y,y-1);
            return work.Count==0 ? null : work.ToArray();
        }
    }
}
