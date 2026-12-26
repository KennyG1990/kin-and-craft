using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using VillageSample;

namespace VillageSample.Library
{
    // The village looks at a house all the while that somebody builds it, so it must cope with every stage of it.
    static class Stages
    {
        internal static void Check(Action<bool,string,IEnumerable<string>> say,Plan plan)
        {
            Ways Around(Func<Cell,Fill> f,IEnumerable<Piece> d,Cell s) => Library.Check.Walk(f,d.Where(p=>p.Opens).Select(p=>(p.At,p.Side)),s,(-6,-6,plan.Wide+5,plan.Deep+5));
            var mind=new Rehearsal(c=>c.Y<0 ? new(false,1) : new(true,float.NaN),Around);
            if (mind.Build(plan,plan.Front[1],out _) is { } stuck) { say(false,"it can be built",new[] {stuck.ToString()}); return; }
            var blocks=new Dictionary<Cell,Stuff>(); var things=new HashSet<Cell>(); var doors=new HashSet<Cell>(); var bad=new List<string>();
            var steps=new HashSet<int>(); double longest=0; int worst=0, n=0; string rooms="";
            foreach (int number in mind.Order)
            {
                n++;
                if (number<0)
                {
                    var c=Footholds.Place(plan,number);
                    if (steps.Add(number)) blocks[c]=Stuff.Wall; else { steps.Remove(number); blocks.Remove(c); }
                }
                else
                {
                    var p=plan.Pieces[number];
                    foreach (var c in p.Takes()) blocks[c]=p.Role switch {"door"=>Stuff.Door,"gate"=>Stuff.Gate,"stairs"=>Stuff.Stairs,"fence"=>Stuff.Fence,_=>p.Stage>0 && !p.Floor ? Stuff.Thing : Stuff.Wall};
                    if (p.Opens) doors.Add(p.At); else if (p.Stage>0 && !p.Floor) things.Add(p.At);
                }
                var tops=blocks.GroupBy(b=>(b.Key.X,b.Key.Z)).ToDictionary(g=>g.Key,g=>g.Max(b=>b.Key.Y));
                bool Open(Cell c) => c.Y>tops.GetValueOrDefault((c.X,c.Z),-1);
                var view=new View(c=>blocks.TryGetValue(c,out var b) ? b : c.Y<0 ? Stuff.Wall : Stuff.Air,Open,Open,c=>false,c=>things.Contains(c) ? "thing" : null);
                var watch=Stopwatch.StartNew();
                var found=new RoomFinder(view).Find(doors,things);
                double took=watch.Elapsed.TotalMilliseconds;
                if (took>longest) (longest,worst)=(took,n);
                if (took>1500) bad.Add($"after {n} of {mind.Order.Length} it took {took:0} ms, {found.Count} buildings");
                rooms=string.Join(" ",found.Select(f=>f.Rooms.Count));
            }
            say(bad.Count==0,$"every one of {n} stages of the {plan.Name} can be looked at, the slowest in {longest:0} ms after {worst} of them. {rooms} rooms at the end",bad);
        }
    }
}
