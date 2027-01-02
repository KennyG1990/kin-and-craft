using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // One look at a column of the land. Ground: the height of the first free cell, or null where nobody could walk or build.
    internal readonly record struct Look(int? Ground,bool Water=false,bool Tree=false,bool Built=false);

    // #277. Where people would begin a village by themselves. It knows nothing of the game, only what the land looks like.
    internal static class Wilds
    {
        internal const int Near=300, Reach=48, Apart=320, Most=60; // Blocks from where players begin, how far they look, between two camps, and how often it is tried.

        // Where to look next. Each world looks somewhere else, and always in another direction than before.
        internal static (int X,int Z) Spot(int seed,int tried)
        {
            var draw=new Random(unchecked(seed*486187739+tried*16777619));
            double angle=new Random(seed).NextDouble()*2*Math.PI+tried*2.39996+(draw.NextDouble()-.5)*.8, far=Near+draw.Next(0,220)+8*tried;
            return ((int)Math.Round(Math.Cos(angle)*far),(int)Math.Round(Math.Sin(angle)*far));
        }

        internal const int Grove=12; // #682. So many trees are enough for the first houses.

        // How far from the middle the wood cutters of a camp go. So far they still know the way home when something hunts them.
        // #910. Where somebody can stand to fell a tree, from the lowest block of its trunk: beside it, up to two steps further down the slope, or one step further up.
        internal const int Below=2, Above=1;
        internal static bool Chops(int x,int y,int z) => Math.Abs(x)+Math.Abs(z)==1 && y>=-Below && y<=Above;
        internal const int Beyond=40, Afar=48+Beyond;
        // #410. New trees: this far from the middle at least, because closer they would rather have houses, inside the village, and so far apart.
        internal const int Groves=24, Edge=46, Between=3;
        // #413. The trees between two distances from a place, those of the nearest ring first. It looks no further once there are enough
        // in each quarter, because nobody may get to those on one side.
        // Look says null for a column that is not loaded, and Whole that there was none.
        // #604. Wood: of what wood a tree is. Then it looks at all of the land, and the nearest few of each wood are always among them, however many others stand before
        // them. Many is how many trees it saw.
        internal static (List<(int X,int Y,int Z)> Trees,bool Whole,int Many) Trees(System.Func<int,int,Look?> look,(int X,int Y,int Z) c,int from,int to,int climb,int enough,System.Func<int,int,int,string> wood=null,int each=0)
        {
            var trees=new List<(int X,int Y,int Z)>(); bool whole=true; var side=new int[4]; int many=0; var kinds=new Dictionary<(int,string),int>();
            void At(int x,int z)
            {
                if (look(x,z) is not { } there) { whole=false; return; }
                if (there is not { Tree: true, Ground: { } y } || Math.Abs(y-c.Y)>climb) return;
                int quarter=(x<c.X ? 0 : 1)+(z<c.Z ? 0 : 2); bool takes=side[quarter]++<enough; many++;
                if (wood?.Invoke(x,y,z) is { } kind) takes|=(kinds[(quarter,kind)]=kinds.GetValueOrDefault((quarter,kind))+1)<=each;
                if (takes) trees.Add((x,y,z));
            }
            for (int r=from;r<=to && (wood!=null || side.Any(n=>n<enough));r++)
                for (int n=-r;n<r;n++) { At(c.X+n,c.Z-r); At(c.X+r,c.Z+n); At(c.X-n,c.Z+r); At(c.X-r,c.Z-n); }
            return (trees,whole,many);
        }

        // The best middle for a camp close to a place, or null when nobody would live there. Look is asked for columns within Reach
        // of it. The longer nobody found anything, the less they ask for.
        internal static (int X,int Y,int Z)? Middle(System.Func<int,int,Look> look,int x,int z,int tried) => Middle(look,x,z,tried,_=>Village,out _);
        internal static (int X,int Y,int Z)? Middle(System.Func<int,int,Look> look,int x,int z,int tried,System.Func<(int X,int Y,int Z),int> room,out string why)
        {
            why=null;
            const int step=3, aside=12, camp=6;
            var seen=new Dictionary<(int X,int Z),Look>();
            Look At(int a,int b) => seen.TryGetValue((a,b),out var known) ? known : seen[(a,b)]=look(a,b);
            var land=(from a in Enumerable.Range(-Reach/step,2*(Reach/step)+1) from b in Enumerable.Range(-Reach/step,2*(Reach/step)+1) select (X:x+a*step,Z:z+b*step)).ToArray();
            // Somebody lives there already. A ruin that the world came with is no reason.
            if (land.Count(c=>At(c.X,c.Z).Built)>land.Length/40) { why="somebody has built there"; return null; }
            int water=land.Count(c=>At(c.X,c.Z).Water);
            if (water>land.Length/3) { why="too much water"; return null; }
            if (tried<Most/3 && water<4) { why="no water"; return null; }
            (int X,int Y,int Z)? best=null; double most=0;
            for (int a=-aside;a<=aside;a+=step)
                for (int b=-aside;b<=aside;b+=step)
                {
                    if (At(x+a,z+b).Ground is not { } y) continue;
                    // Level enough for beds around a fire.
                    int firm=0, all=0;
                    for (int i=-camp;i<=camp;i+=2) for (int j=-camp;j<=camp;j+=2) { all++; if (At(x+a+i,z+b+j) is { Ground: { } g, Tree: false } && Math.Abs(g-y)<=1) firm++; }
                    if (firm<all*4/5) continue;
                    // And land for houses.
                    double open=land.Count(c=>At(c.X,c.Z).Ground is { } g && Math.Abs(g-y)<=3)/(double)land.Length;
                    if (open>most) (best,most)=((x+a,y,z+b),open);
                }
            why=best==null ? "no level ground" : most<(tried<Most/2 ? .4 : .25) ? "too steep" : null;
            // #409. What they build after the first house is of wood from there, so there is no village without it. Wood cutters
            // work this far from the middle. One of nine columns is looked at, so two trunks stand for a small wood.
            if (best is { } mid && land.Count(c=>At(c.X-x+mid.X,c.Z-z+mid.Z).Tree)<(tried<Most/3 ? 4 : 2)) why="no trees";
            if (why==null && room(best.Value) is var houses && houses<Houses(tried)) why=houses==0 ? "no room for a house" : $"room for only {houses} of {Houses(tried)} houses";
            return why==null ? best : null;
        }

        // #281. What a village there can be named after: water, wood or a hill.
        internal static string[] Land(System.Func<int,int,Look> look,int x,int z)
        {
            const int step=3; // A brook is not much wider.
            var land=(from a in Enumerable.Range(-Reach/step,2*(Reach/step)+1) from b in Enumerable.Range(-Reach/step,2*(Reach/step)+1) select look(x+a*step,z+b*step)).ToArray();
            var high=land.Where(l=>l.Ground!=null).Select(l=>l.Ground.Value).OrderBy(y=>y).ToArray();
            var all=new List<string>();
            if (land.Count(l=>l.Water)>=land.Length/50) all.Add("water");
            if (land.Count(l=>l.Tree)>=land.Length/20) all.Add("wood");
            if (high.Length>=10 && high[high.Length*9/10]-high[high.Length/10]>=8) all.Add("hill");
            return all.ToArray();
        }

        // A house for the largest camp, as large as most of those that they think of. Only its outline matters.
        const int Homes=36; // So far from the middle the first houses stand.
        static readonly Plan box=Box(8,13);
        static Plan Box(int wide,int deep)
        {
            var all=(from x in Enumerable.Range(0,wide) from z in Enumerable.Range(0,deep) select new Cell(x,0,z)).ToArray();
            var exit=new Cell(wide/2,0,deep-1);
            return Plan.Read(Plan.Draw("box",all.Where(c=>c.X==0 || c.Z==0 || c.X==wide-1 || c.Z==deep-1).Select(c=>c==exit ? new Piece(c,"door","south") : new Piece(c,"wall")).ToArray(),
                all.Where(c=>c.X>0 && c.Z>0 && c.X<wide-1 && c.Z<deep-1).Append(exit),exit));
        }
        // #321. A village grows. How many houses have to find room, until nobody finds a place like that.
        internal const int Village=5;
        internal static int Houses(int tried) => Village-Math.Max(0,tried-Most/3)/8;

        // How many houses can stand near the camp, when they level the ground a little. More than a village needs do not count. Level
        // and soft are the land as their builder will see it.
        internal static int Room(System.Func<int,int,int?> level,System.Func<int,int,Plots.Digging> soft,(int X,int Y,int Z) middle)
        {
            var taken=(from x in Enumerable.Range(-9,19) from z in Enumerable.Range(-9,19) select (middle.X+x,middle.Z+z)).ToHashSet(); // The fire and their beds.
            for (int n=0;n<Village;n++)
            {
                var best=Plots.Find(box,(middle.X,middle.Z),Homes,(x,z)=>level(x,z) is { } y && Math.Abs(y-middle.Y)<=8 ? y : null,taken,1,soft: soft);
                if (best.Count==0) return n;
                var at=best[0];
                taken.UnionWith(box.Turned(at.Turn).Moved(at.Corner).Space.Select(c=>(c.X,c.Z)));
            }
            return Village;
        }

        // Where the things of a camp go: everything lies on ground of one height, with room to walk around it. Null when there is no room.
        // Ground says where the first free cell is, or null where nothing can stand.
        internal static (Cell[] Heads,string[] Feet,Cell[] Chests)? Lay(System.Func<int,int,int?> ground,Cell fire,int beds,int chests)
        {
            var taken=new HashSet<(int,int)>();
            void Take(Cell c) { for (int i=-1;i<=1;i++) for (int j=-1;j<=1;j++) taken.Add((c.X+i,c.Z+j)); }
            bool Good(Cell c) => ground(c.X,c.Z)==c.Y && !taken.Contains((c.X,c.Z)) && Enumerable.Range(-1,3).All(i=>Enumerable.Range(-1,3).All(j=>ground(c.X+i,c.Z+j) is { } y && Math.Abs(y-c.Y)<=1));
            Take(fire);
            var round=(from i in Enumerable.Range(-9,19) from j in Enumerable.Range(-9,19) let far=Math.Sqrt(i*i+j*j) where far is >=2.5 and <=9 orderby far,i,j
                       let y=ground(fire.X+i,fire.Z+j) where y!=null select new Cell(fire.X+i,y.Value,fire.Z+j)).ToArray();
            var heads=new List<Cell>(); var feet=new List<string>();
            foreach (var c in round)
            {
                if (heads.Count==beds) break;
                if (!Good(c)) continue;
                // Their feet are at the fire.
                foreach (var (side,x,z) in new[] {("north",0,-1),("east",1,0),("south",0,1),("west",-1,0)}.OrderBy(s=>Math.Abs(c.X+s.Item2-fire.X)+Math.Abs(c.Z+s.Item3-fire.Z)))
                {
                    var foot=c with {X=c.X+x,Z=c.Z+z};
                    if (!Good(foot)) continue;
                    heads.Add(c); feet.Add(side); Take(c); Take(foot);
                    break;
                }
            }
            var boxes=new List<Cell>();
            foreach (var c in round) if (boxes.Count<chests && Good(c)) { boxes.Add(c); Take(c); }
            return heads.Count==beds && boxes.Count==chests ? (heads.ToArray(),feet.ToArray(),boxes.ToArray()) : null;
        }

        // Who lives in a camp: somebody who can build, somebody who knows wood, and others with trades of their own.
        internal static (string Duty,string Sex)[] People(int count,IEnumerable<string> trades,System.Func<int,int> draw)
        {
            var rest=trades.Skip(2).ToList();
            return Enumerable.Range(0,count).Select(n=>
            {
                // Four people are enough to spare one who keeps watch.
                string duty=n<2 ? trades.ElementAt(n) : n==3 && rest.Contains("guard") ? "guard" : rest[draw(rest.Count)];
                rest.Remove(duty);
                return (duty,draw(2)==0 ? "woman" : "man");
            }).ToArray();
        }
    }
}
