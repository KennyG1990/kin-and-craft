using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

// #592. The notches of the draw gate, without the game.
static class DrawGateTests
{
    internal static void Run(Action<bool,string> check)
    {
        int looks=0;
        foreach (int wide in new[] {1,3,7}) foreach (int high in new[] {1,2,3,6}) foreach (bool along in new[] {true,false})
        {
            var gate=new DrawGate(10,5,20,along,wide,high);
            (int X,int Y,int Z)[] before=null;
            for (int raised=0;raised<=gate.Top;raised++)
            {
                var all=gate.Cells(raised).ToArray(); looks++;
                // Each column shows as many quarters as the gate has, without a hole, from where it hangs to where it ends.
                foreach (var column in all.GroupBy(c=>(c.X,c.Z)))
                {
                    var spans=column.OrderBy(c=>c.Y).Select(c=>(Low:(c.Y-5)*4+(c.State.StartsWith("foot") ? c.State[^1]-'0' : 0),High:(c.Y-5)*4+(c.State.StartsWith("head") ? c.State[^1]-'0' : 4))).ToArray();
                    if (spans[0].Low!=raised || spans[^1].High!=raised+gate.Top || spans.Zip(spans.Skip(1)).Any(p=>p.First.High!=p.Second.Low)) throw new Exception($"{gate} at {raised}: {string.Join(" ",spans)}");
                }
                if (all.GroupBy(c=>(c.X,c.Z)).Count()!=wide || all.Count(c=>c.State.StartsWith("foot"))!=wide) throw new Exception($"{gate} at {raised}: {string.Join(" ",all)}");
                if (all.Any(c=>along ? c.Z!=20 : c.X!=10)) throw new Exception($"{gate} at {raised} leaves its line");
                // From one notch to the next no place is skipped.
                var now=all.Select(c=>(c.X,c.Y,c.Z)).ToArray();
                if (before!=null && now.Except(before).Any(c=>!before.Contains((c.X,c.Y-1,c.Z)))) throw new Exception($"{gate} jumps at {raised}");
                before=now;
            }
        }
        check(looks>200,$"a draw gate is whole at each of {looks} notches, from one to seven wide and one to six high");
        var up=new DrawGate(0,0,0,true,3,3);
        check(up.Cells(12).Min(c=>c.Y)==3 && up.Cells(8).Min(c=>c.Y)==2 && up.Cells(7).Min(c=>c.Y)==1,"at the top the whole opening is free, and two blocks of it at notch eight");
        var bars=(from x in Enumerable.Range(4,3) from y in Enumerable.Range(1,4) select (x,y,7)).ToList();
        check(DrawGate.Of(bars,true)==new DrawGate(4,1,7,true,3,4),"three times four bars are a gate");
        check(DrawGate.Of(bars.Skip(1).ToArray(),true)==null && DrawGate.Of(bars.Append((9,1,7)).ToArray(),true)==null,"with a hole, or with one that stands apart, they are none");
        check(DrawGate.Of(bars.Select(b=>(b.x,b.y,b.x)).ToArray(),true)==null && DrawGate.Of(Array.Empty<(int,int,int)>(),true)==null,"nor around a corner, nor without any");
        // The same gate read from its bars as they hang, at every notch, also after its winch is gone.
        int read=0;
        foreach (int wide in new[] {1,3,7}) foreach (int high in new[] {1,2,3,6}) foreach (bool along in new[] {true,false})
        {
            var gate=new DrawGate(10,5,20,along,wide,high);
            for (int raised=0;raised<=gate.Top;raised++,read++)
                if (DrawGate.Read(gate.Cells(raised).ToArray(),along,(x,y,z)=>y>=5) is not { } found || found.Gate!=gate || found.Raised!=raised) throw new Exception($"{gate} at {raised} is read as {DrawGate.Read(gate.Cells(raised).ToArray(),along,(x,y,z)=>y>=5)}");
        }
        check(read>200,$"a gate is known again at each of {read} notches, with as many bars as before");
        check(DrawGate.Read(up.Cells(0).ToArray(),true,(_,y,_)=>true)==(up,0),"over an abyss it hangs where somebody built it");
        check(DrawGate.Read(up.Cells(0).ToArray(),true,(_,y,_)=>y>=-1) is { Gate.Y: -1, Raised: 4 },"over a ditch it comes down to the ground");
        check(DrawGate.Read(up.Cells(5).Skip(1).ToArray(),true,(_,y,_)=>y>=0)==null && DrawGate.Read(Array.Empty<(int,int,int,string)>(),true,(_,_,_)=>false)==null,"with a bar missing it is no gate");
        // #627. For whoever built it every bar is still there, wherever the gate hangs, and a missing one is missing.
        int hangs=0;
        foreach (int high in new[] {1,3,4}) for (int raised=0;raised<=high*DrawGate.Notches;raised++,hangs++)
        {
            var gate=new DrawGate(10,5,20,true,3,high); var now=gate.Cells(raised).Where(c=>c.X==11).ToDictionary(c=>c.Y,c=>c.State);
            if (!DrawGate.Hangs(5,high,y=>now.GetValueOrDefault(y))) throw new Exception($"at {raised} of {high} rows a bar seems to be gone");
            now.Remove(now.Where(c=>!c.Value.StartsWith("head")).Max(c=>c.Key));
            if (DrawGate.Hangs(5,high,y=>now.GetValueOrDefault(y))) throw new Exception($"at {raised} of {high} rows nobody misses a bar");
        }
        check(hangs>30,$"at each of {hangs} notches the builder finds all bars, and sees when one is gone");
        // #664. One bar is gone while it hangs. The others come down, and then exactly that one is missing.
        int holes=0;
        foreach (bool along in new[] {true,false}) foreach (int high in new[] {3,4})
        {
            var gate=new DrawGate(10,5,20,along,3,high);
            (int,int,int) Place(int i,int n) => along ? (10+i,5+n,20) : (10,5+n,20+i);
            for (int raised=1;raised<=gate.Top;raised++) for (int i=0;i<3;i++) for (int n=0;n<high;n++,holes++)
            {
                var hole=Place(i,n+raised/DrawGate.Notches); var there=gate.Cells(raised).Select(c=>(c.X,c.Y,c.Z)).Where(c=>c!=hole).ToHashSet();
                var gone=gate.Gone(raised,(x,y,z)=>there.Contains((x,y,z)));
                if (!gone.SetEquals(new[] {(i,n)})) throw new Exception($"{gate} at {raised} without {(i,n)} lacks {string.Join(" ",gone)}");
                var down=gate.Left(0,gone).Select(c=>(c.X,c.Y,c.Z)).ToHashSet();
                if (down.Count!=3*high-1 || down.Contains(Place(i,n)) || down.Any(c=>c.Item2<5 || c.Item2>=5+high)) throw new Exception($"{gate} without {(i,n)} came down wrong");
                // Until it is down nobody puts anything below what still hangs there.
                bool Row(int y) => there.Contains((Place(i,0).Item1,y,Place(i,0).Item3));
                if (raised>=2*DrawGate.Notches && !DrawGate.Partly(5,high,y=>Row(y) ? "full0" : null)) throw new Exception($"{gate} at {raised} without {(i,n)} looks as if it was shut");
            }
            if (DrawGate.Partly(5,high,y=>y is >=5 && y<5+high && y!=6 ? "full0" : null)) throw new Exception("a shut gate seems to hang");
        }
        check(holes>200,$"with one of its bars gone the rest of a gate comes down, and that one is missing then ({holes} times)");
        // #662. The winch comes last, and nobody takes it along without the bars.
        var frame=Enumerable.Range(0,3).Select(n=>new Piece(new(0,n,0),"bars","south")).Append(new Piece(new(3,0,1),"winch","south")).ToArray();
        string Takes(int bars,int winches) => string.Join(" ",Load.Of(frame,new Dictionary<string,string>(),new Dictionary<string,int> {[DrawGate.Bar]=bars,[DrawGate.Winch]=winches}.Where(g=>g.Value>0).ToDictionary(g=>g.Key,g=>g.Value),_=>64,kept:true).Goods.Select(g=>$"{g.Value} {(g.Key==DrawGate.Bar ? "bars" : "winch")}"));
        check(Takes(3,1)=="3 bars 1 winch" && Takes(2,1)=="2 bars" && Takes(0,1)=="","without its bars the winch stays in the chest");
        check(Load.Early(frame[3],frame[2..]) && !Load.Early(frame[3],frame[3..]) && !Load.Early(frame[2],frame),"and nobody puts it in before the last bar");
        // #667
        var pile=new Dictionary<string,int> {["plank-birch"]=12,["plank-maple"]=4,["log-placed-maple-ud"]=2,["rope"]=2};
        check(string.Join(" ",Handwork.With(DrawGate.Winch,pile).From.Select(f=>f.Code))=="plank-maple log-placed-maple-ud rope","a winch is made of the wood of which boards and a log are there");
        check(Material.Placed("bars",DrawGate.Bar,"south")=="kinandcraft:gatebars-full0-we" && Material.Placed("bars",DrawGate.Bar,"east")=="kinandcraft:gatebars-full0-ns" && Material.Placed("winch",DrawGate.Winch,"east")=="kinandcraft:gatewinch-0-east","bars lie across the way, and the winch faces where the plan says");
        check(Material.Stands("bars","kinandcraft:gatebars-foot2-we") && Material.Stands("winch",DrawGate.Winch) && !Material.Stands("bars",DrawGate.Winch) && !Material.Stands("bars","") && Material.Known("bars"),"the builder knows both parts");
        // Out of trees and what grows by the water. There is no smith in a young community.
        Handwork.Learn(Array.Empty<Craft>());
        var parts=new Dictionary<string,int> {[DrawGate.Bar]=9,[DrawGate.Winch]=1};
        var by=Handwork.Plan(parts,new Dictionary<string,int>(),lies:c=>c=="cattailtops").Raw;
        check(by.Count==2 && by["cattailtops"]==30 && by["log-placed-oak-ud"]==4,$"a gate of nine bars and its winch take {string.Join(", ",by.Select(b=>$"{b.Value} {b.Key}"))}");
        check(Handwork.Plan(parts,new Dictionary<string,int>(),lies:c=>c=="papyrustops").Raw.GetValueOrDefault("papyrustops")==30,"where papyrus grows they twist the rope out of that");
        var more=new Dictionary<string,int> {["cattailtops"]=4,["papyrustops"]=6};
        check(Handwork.Plan(new[] {KeyValuePair.Create("rope",1)},more).Now?.Work.From.Single()==("papyrustops",6) && Handwork.With("rope",more).From.Single()==("papyrustops",6),"they take the reeds that are enough for one");
        check(Handwork.For("bars",null,new Dictionary<string,string[]>(),"pine")==DrawGate.Bar && Handwork.For("winch",null,new Dictionary<string,string[]>(),"pine")==DrawGate.Winch,"whoever plans a gatehouse knows what both parts are");
        // #593. When it is open.
        const double none=double.MaxValue;
        check(Gatekeeping.Open(9,none,none) && !Gatekeeping.Open(21,none,none) && !Gatekeeping.Open(5.9,none,none) && Gatekeeping.Open(6,none,none),"it is open by day and shut by night");
        check(Gatekeeping.Open(23,none,60) && !Gatekeeping.Open(12,10,none) && !Gatekeeping.Open(12,10,30) && Gatekeeping.Open(12,30,none),"at night it opens for one of their own, and by day it is shut when something hunts close by");
        check(Gatekeeping.Open(23,10,4) && !Gatekeeping.Open(23,4,10),"whoever is closer than what hunts them gets in first");
        foreach (bool open in new[] {true,false}) foreach (int from in new[] {0,5,12}) foreach (bool bar in new[] {true,false})
        {
            int at=from; bool barred=bar && from==0; string wants=""; var did=new List<string>();
            while (Gatekeeping.Next(open,at==12,at==0,barred,wants) is { } next && did.Count<40)
            {
                did.Add(next);
                if (next=="unbar") barred=false; else if (next=="bar") { barred=true; if (at!=0) throw new Exception("barred at "+at); } else if (next is "up" or "down") wants=next;
                if (barred) continue;
                if (wants=="up") at=Math.Min(12,at+3); else if (wants=="down") at=Math.Max(0,at-3);
                if (at is 0 or 12) wants="";
            }
            if (did.Count>12 || at!=(open ? 12 : 0) || barred==open) throw new Exception($"{open} from {from}: {string.Join(" ",did)}");
        }
        check(true,"from wherever it hangs they bring it all the way up, or down and bar it");
        check(DrawGate.Of((from x in Enumerable.Range(0,8) from y in Enumerable.Range(0,3) select (x,y,0)).ToArray(),true)==null,"nor with eight of them side by side");
    }
}
