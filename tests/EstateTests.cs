using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VillageSample;

// The land of a community: its shape, how it grows, and what a saved one still is.
internal static class EstateTests
{
    internal static void Run(Action<bool,string> check)
    {
        bool Whole(Estate land)
        {
            var seen=new HashSet<(int X,int Z)> {land.Plots.First()}; var todo=new Queue<(int X,int Z)>(seen);
            while (todo.TryDequeue(out var p)) foreach (var n in new[] {(X:p.X+1,Z:p.Z),(X:p.X-1,Z:p.Z),(X:p.X,Z:p.Z+1),(X:p.X,Z:p.Z-1)}) if (land.Plots.Contains(n) && seen.Add(n)) todo.Enqueue(n);
            return seen.Count==land.Plots.Count;
        }
        int least=int.MaxValue, most=0; bool good=true, old=true;
        for (int x=0;x<16;x+=3) for (int z=0;z<16;z+=3)
        {
            var at=new Site(512000+x,110,511400+z,0); var land=Estate.New(at);
            good&=land.Plots.Count==Estate.First && Whole(land); least=Math.Min(least,land.Clear); most=Math.Max(most,land.Reach);
            var before=Estate.Read(at,null);
            for (int a=-48;a<=48;a++) for (int b=-48;b<=48;b++) old&=before.Has(at.X+a,at.Z+b);
            old&=before.Plots.Count==49;
        }
        check(good && least>=32 && most<=64,$"a new community has {Estate.First} plots around its middle, at least {least} blocks to each side and {most} at most");
        check(old,"one from before has all that it had, and no more than the plots that this lies on");

        var middle=new Site(512005,110,511409,0); var start=Estate.New(middle);
        var random=new Random(7); bool same=true;
        for (int n=0;n<20000;n++)
        {
            int x=middle.X+random.Next(-110,111), z=middle.Z+random.Next(-110,111), more=random.Next(0,3)*random.Next(0,20);
            bool there=start.Plots.Any(p=>x+more>=p.X*16 && x-more<p.X*16+16 && z+more>=p.Z*16 && z-more<p.Z*16+16);
            same&=start.Has(x,z,more)==there;
        }
        check(same,"what lies inside, and how far outside, is the same as when somebody counts it");
        var below=new Site(-5,110,-20,0); var under=Estate.New(below);
        check(under.Has(-5,-20) && under.Has(-37,-20) && under.Has(20,8) && !under.Has(-90,-20),"west and north of zero as well");

        // It grows.
        var grown=start; for (int people=5;people<=54;people++) while (grown.Plots.Count<Estate.Due(people)) grown=grown.With(grown.Next(_=>0).Value);
        int holes=grown.Beside.Count(p=>grown.Plots.Contains((p.X+1,p.Z)) && grown.Plots.Contains((p.X-1,p.Z)) && grown.Plots.Contains((p.X,p.Z+1)) && grown.Plots.Contains((p.X,p.Z-1)));
        check(Estate.Due(1)==36 && Estate.Due(4)==36 && Estate.Due(5)==37 && Estate.Due(20)==52 && Estate.Due(20,3)==55,"one more plot for each person after the fourth, and those that were bought");
        check(grown.Plots.Count==86 && Whole(grown) && holes==0 && grown.Reach<=96 && start.Plots.All(grown.Plots.Contains),$"with 54 people it has 86 plots in one piece without a hole, {grown.Reach} blocks to the farthest edge");
        // A lake in the east and a neighbour in the north.
        var shore=start; for (int n=0;n<16;n++) shore=shore.With(shore.Next(p=>p.Z*16<middle.Z-56 ? null : p.X*16>middle.X+44 ? -40 : 0).Value);
        check(Whole(shore) && shore.Plots.Except(start.Plots).All(p=>p.Z*16>=middle.Z-56 && p.X*16<=middle.X+44),"it grows where the land is good, and never onto that of somebody else");
        check(start.Next(_=>null)==null,"where all around belongs to others there is no more");
        var other=Estate.New(middle with {X=middle.X+70},p=>start.Plots.Contains(p));
        check(other.Plots.Count==Estate.First && !other.Plots.Any(start.Plots.Contains),"two that begin next to each other share no plot");
        check(start.Beside.All(start.Touches) && !start.Touches(start.Plots.First()) && !start.Touches((0,0)),"what touches it");

        // The wall goes around what stands there, whatever shape the land has: lakes, neighbours, long tongues.
        const int beyond=Ringwork.Outskirts-Ringwork.Wide-3; int walls=0, open=0, tried=0, without=0, houses=0, outside=0; long slowest=0; var whys=new Dictionary<string,int>();
        for (int n=0;n<30;n++)
        {
            var luck=new Random(100+n); var at=new Site(512000+luck.Next(16),110,511400+luck.Next(16),0); var lake=(X:luck.Next(-70,71),Z:luck.Next(-70,71),R:luck.Next(0,30)); int north=at.Z-luck.Next(40,90), pull=luck.Next(3);
            bool Water(int x,int z) => Math.Pow(x-at.X-lake.X,2)+Math.Pow(z-at.Z-lake.Z,2)<lake.R*lake.R && Math.Max(Math.Abs(x-at.X),Math.Abs(z-at.Z))>12;
            var land=Estate.New(at); int people=luck.Next(4,55);
            while (land.Plots.Count<Estate.Due(people) && land.Next(p=>p.Z*16<north ? null : Water(p.X*16+8,p.Z*16+8) ? 40 : pull==0 ? 0 : pull==1 ? -Math.Abs(p.X*16-at.X) : Math.Abs(p.X*16-at.X)) is { } more) land=land.With(more);
            // A building of seven by seven on every third plot, where it is dry.
            var keep=new List<(int X,int Z)>();
            foreach (var p in land.Plots.OrderBy(p=>p)) if (luck.Next(3)==0)
            {
                int x=p.X*16+luck.Next(1,9), z=p.Z*16+luck.Next(1,9); var floor=(from a in Enumerable.Range(x,7) from b in Enumerable.Range(z,7) select (X:a,Z:b)).ToArray();
                if (!floor.Any(f=>Water(f.X,f.Z))) keep.AddRange(floor);
            }
            tried++; var built=keep.ToHashSet(); var watch=System.Diagnostics.Stopwatch.StartNew();
            var ring=Ringwork.Roomy((at.X,at.Z),keep,(x,z)=>land.Has(x,z,beyond) && !Water(x,z) ? 110 : null,(_,_)=>4,land.Reach+beyond,null,Math.Max(0,20-people),out string why,(x,z)=>built.Contains((x,z)));
            slowest=Math.Max(slowest,watch.ElapsedMilliseconds);
            if (ring==null) { without++; whys[why]=whys.GetValueOrDefault(why)+1; continue; }
            walls++;
            houses+=keep.Count/49; int left=keep.Chunk(49).Count(h=>!h.All(ring.Inside.Contains)); outside+=left;
            bool Shore((int X,int Z)[] h) => (from a in Enumerable.Range(-3,13) from b in Enumerable.Range(-3,13) select (X:h[0].X+a,Z:h[0].Z+b)).Any(c=>Water(c.X,c.Z) || !land.Has(c.X,c.Z,beyond));
            if (keep.Chunk(49).Any(h=>!h.All(ring.Inside.Contains) && !Shore(h)) || !ring.Line.All(c=>land.Has(c.X,c.Z,beyond) && !Water(c.X,c.Z)) || ring.Gate.Length==0 || !ring.Keeps((at.X,at.Z),land.Reach+beyond+20,(x,z)=>Water(x,z) ? null : 110,false)) open++;
        }
        check(open==0 && without==0,$"{walls} of {tried} communities on land of any shape get a wall, on their land and closed all around. {outside} of {houses} houses stay outside, all of them right at the water. {slowest} ms at most{string.Concat(whys.Select(w=>$"; {w.Value}: {w.Key}"))}, {open} open");

        // It is kept.
        check(Estate.Read(middle,shore.Kept).Plots.ToHashSet().SetEquals(shore.Plots) && Estate.Read(middle,new[] {1,2,3}).Plots.Count==49,"it is read as it was written, and something broken gives the land from before");
        var village=Register.Found("w","owner","Oak",middle);
        var again=Register.Decode(JsonSerializer.SerializeToUtf8Bytes(village with {Plots=grown.Kept}),"w");
        check(village.Estate.Plots.Count==36 && again.Estate.Plots.Count==86 && again.Estate.Reach==grown.Reach,"a community keeps its land over a restart");
        var from=JsonSerializer.SerializeToUtf8Bytes(village with {Plots=null});
        check(!System.Text.Encoding.UTF8.GetString(from).Contains("Plots") && Register.Decode(from,"w").Estate.Plots.Count==49,"and one from before keeps the old square");
        string id=Guid.NewGuid().ToString("N"), who=Guid.NewGuid().ToString("N");
        Building House((int X,int Z) plot) => new(id,"cottage",who,new(plot.X*16+8,110,plot.Z*16+8,0),0,new());
        var far=grown.Plots.Except(start.Plots).First(); int Stand(Register v,Building house) => v.Build(house).Buildings?.Length ?? 0;
        check(Stand(village,House(start.Plots.Last()))==1 && Stand(village,House(far))==0 && Stand(village with {Plots=grown.Kept},House(far))==1,"a house far out stands only on land that is theirs");
    }
}
