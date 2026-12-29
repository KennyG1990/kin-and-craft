using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #250. What somebody likes about a place to live. Everybody looks at the same land, and each of them sees another best
    // place. This only chooses between places that work. It never makes one out of a place that does not.
    internal sealed class Settling
    {
        // From 0 to 1: how close the water is, the next neighbours, the middle of the village and the path, how high it lies,
        // and how many trees stand around it.
        internal static readonly string[] Kinds={"water","neighbours","middle","path","high","trees"};
        const double Blocks=30; // What somebody would walk for the thing that they like best.
        readonly double[] likes; readonly int seed;
        internal int Patience {get;} // So many places they look at before they choose.
        internal double this[string kind] => likes[Array.IndexOf(Kinds,kind)];

        // Number is the taste of this person, and their traits say more. Nobody changes their mind from one day to the next.
        internal Settling(int number,IEnumerable<string> traits=null)
        {
            seed=number;
            var own=new Random(unchecked(number*7919+31));
            // Some things they do not care about, and some they want to be away from.
            likes=Kinds.Select(_=>own.Next(10)<4 ? 0 : own.NextDouble()*2-1).ToArray();
            // Nobody is without a wish.
            foreach (int k in new[] {own.Next(Kinds.Length),own.Next(Kinds.Length)}) if (Math.Abs(likes[k])<.4) likes[k]=(own.Next(3)==0 ? -1 : 1)*(.4+own.NextDouble()*.6);
            Patience=(int)Math.Round(4*Math.Pow(9,own.NextDouble())); // From 4 to 36. Nobody looks at the whole land.
            foreach (string trait in traits ?? Array.Empty<string>())
            {
                void Set(string kind,double to) => likes[Array.IndexOf(Kinds,kind)]=to;
                if (trait=="friendly") Set("neighbours",1.4);
                if (trait=="gruff") { Set("neighbours",-1.4); Set("middle",Math.Min(this["middle"],-.3)); }
                if (trait is "slow" or "easygoing") Set("middle",Math.Max(this["middle"],.5)); // They do not like to walk far.
                if (trait is "easygoing" or "slowstarter") Patience=Math.Max(4,Patience/4);
                if (trait is "friendly" or "gruff") Patience=Math.Max(16,Patience); // They know what they are looking for.
                if (trait=="hardworking") Patience=Math.Max(24,Patience);
            }
        }

        // The places in the order that this person likes them. Facts says for each place what Kinds say. The first of them is the
        // best one of those that they looked at.
        internal IEnumerable<(Plots.Plot Plot,string[] Why)> Order(IReadOnlyList<Plots.Plot> all,Func<Plots.Plot,double[]> facts)
        {
            if (all.Count==0) yield break;
            var dice=new Random(unchecked(seed*104729+7));
            // #311. First those where a house can grow and everybody gets to its door. Nobody likes a place so much that this does not matter.
            int Worse(Plots.Plot p) => (p.Reached ? 0 : 2)+(p.Roomy ? 0 : 1); int least=all.Min(Worse);
            var spots=new HashSet<(int X,int Z)>();
            var known=all.Select(p=>(Plot:p,Facts:facts(p),Turn:dice.Next())).OrderBy(p=>Worse(p.Plot)).ThenBy(p=>p.Turn)
                .Select((p,index)=>(p.Plot,p.Facts,Index:index,Dup:Worse(p.Plot)==least && !spots.Add((p.Plot.Corner.X,p.Plot.Corner.Z)) ? 1 : 0))
                .OrderBy(p=>Worse(p.Plot)).ThenBy(p=>p.Dup).ThenBy(p=>p.Index).ToArray();
            var usual=Kinds.Select((_,k)=>known.Average(p=>p.Facts[k])).ToArray();
            // A long way to the others counts for everybody, but less than what they like.
            double Score((Plots.Plot Plot,double[] Facts,int,int) p) => p.Plot.Same+(p.Plot.Cost-p.Plot.Same)/14-Blocks*likes.Select((l,k)=>l*p.Facts[k]).Sum()-Charm(p.Plot.Corner);
            // When none of these will do, they go on with the others.
            int seen=Math.Min(Patience,known.Count(p=>Worse(p.Plot)==least));
            foreach (var p in known.Take(seen).OrderBy(Score).Concat(known.Skip(seen).OrderBy(p=>Worse(p.Plot)).ThenBy(Score)))
                yield return (p.Plot,Why(p.Facts,usual));
        }

        // Sometimes a corner of the land just pleases somebody.
        double Charm(Cell at) => new Random(unchecked(seed*31+(int)Math.Floor(at.X/4.0)*73856093+(int)Math.Floor(at.Z/4.0)*19349663)).NextDouble()*Blocks*1.35;

        // The two things that speak most for this place, compared with the others around. Only what is true.
        string[] Why(double[] facts,double[] usual) => likes.Select((l,k)=>(Kind:(l>0 ? "" : "no")+Kinds[k],Worth:l*(facts[k]-usual[k]),Clear:l>0 ? facts[k]>=.5 : facts[k]<=.5))
            .Where(w=>w.Worth>.05 && w.Clear).OrderByDescending(w=>w.Worth).Take(2).Select(w=>w.Kind).ToArray();

        internal static string Told(IEnumerable<string> why) => string.Join(", and ",why.Select(w=>w switch
        {
            "water" => "the water is close", "nowater" => "it is away from the water",
            "neighbours" => "I have neighbours", "noneighbours" => "nobody lives right beside it",
            "middle" => "it is in the middle of the village", "nomiddle" => "it is at the edge of the village",
            "path" => "it is by the path", "nopath" => "it is away from the path",
            "high" => "it lies high", "nohigh" => "it lies low, out of the wind",
            "trees" => "there are trees around it", "notrees" => "it is open and bright there", _ => null
        }).Where(w=>w!=null));

        // What is true of a place, for the ground as somebody sees it. Everything further away than Far is just far.
        internal const int Far=24, Beside=7; // And within a few steps one place is as close as another. Else everybody wants the same corner.
        internal static double Middle(double off,double reach) => 1-Math.Clamp((off-Beside)/(reach-Beside),0,1);
        internal static Func<int,int,double> Near(IEnumerable<(int X,int Z)> of)
        {
            // From cell to cell, so that a large lake costs no more than a small one.
            var away=new Dictionary<(int,int),int>(); var next=new Queue<(int X,int Z)>();
            foreach (var c in of) if (away.TryAdd(c,0)) next.Enqueue(c);
            while (next.TryDequeue(out var c))
            {
                int far=away[c]; if (far>=Far) continue;
                foreach (var n in new[] {(X:c.X+1,Z:c.Z),(X:c.X-1,Z:c.Z),(X:c.X,Z:c.Z+1),(X:c.X,Z:c.Z-1)}) if (away.TryAdd(n,far+1)) next.Enqueue(n);
            }
            return (x,z)=>away.TryGetValue((x,z),out int far) ? Math.Min(1,(Far-far)/(double)(Far-Beside)) : 0;
        }
        internal static Func<int,int,double> Woods(IEnumerable<(int X,int Z)> trunks)
        {
            const int Side=8, Many=6;
            var count=trunks.Distinct().GroupBy(t=>((int)Math.Floor(t.X/(double)Side),(int)Math.Floor(t.Z/(double)Side))).ToDictionary(g=>g.Key,g=>g.Count());
            return (x,z)=>
            {
                int a=(int)Math.Floor(x/(double)Side), b=(int)Math.Floor(z/(double)Side), sum=0;
                for (int i=-1;i<2;i++) for (int k=-1;k<2;k++) sum+=count.GetValueOrDefault((a+i,b+k));
                return Math.Min(1,sum/(double)Many);
            };
        }
    }
}
