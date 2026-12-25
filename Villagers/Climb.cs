using System;
using System.Collections.Generic;

namespace VillageSample
{
    // #294. The way out of a pit or a pond, or down from a wall: along whatever they can hold on to. It knows nothing about blocks.
    // Fits says whether a body has room there, holds whether hands and feet find something, and out whether they are free there.
    internal static class Climb
    {
        internal const int Wide=8, High=12, Most=4000;
        static readonly (int X,int Y,int Z)[] moves={(1,0,0),(-1,0,0),(0,0,1),(0,0,-1),(0,1,0),(0,-1,0)};

        // From the start up to and including the first cell that is out, or null.
        internal static IReadOnlyList<Cell> Find(Cell start,System.Func<Cell,bool> fits,System.Func<Cell,bool> holds,System.Func<Cell,bool> stands,System.Func<Cell,bool> outside,
            int wide=Wide,int high=High,int most=Most)
        {
            var from=new Dictionary<Cell,Cell> { [start]=start };
            var queue=new PriorityQueue<Cell,(int,int)>();
            var cost=new Dictionary<Cell,int> { [start]=0 };
            queue.Enqueue(start,(0,0));
            for (int n=0;n<most && queue.TryDequeue(out var c,out var rank);n++)
            {
                if (rank.Item1>cost[c]) continue;
                if (c!=start && stands(c) && outside(c))
                {
                    var way=new List<Cell>();
                    for (var at=c;;at=from[at]) { way.Add(at); if (at==start) break; }
                    way.Reverse();
                    return way;
                }
                foreach (var (x,y,z) in moves)
                {
                    var next=new Cell(c.X+x,c.Y+y,c.Z+z);
                    if (Math.Abs(next.X-start.X)>wide || Math.Abs(next.Z-start.Z)>wide || Math.Abs(next.Y-start.Y)>high || !fits(next)) continue;
                    // Nobody floats: on something, beside something, or one step over an edge.
                    if (!(y>0 ? holds(c) || holds(next) : stands(next) || holds(next) || y==0 && stands(c))) continue;
                    int far=cost[c]+(y==0 ? 1 : 2);
                    if (cost.TryGetValue(next,out int before) && before<=far) continue;
                    cost[next]=far;
                    from[next]=c;
                    queue.Enqueue(next,(far,n));
                }
            }
            return null;
        }
    }
}
