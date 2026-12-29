using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #592. A gate of bars that goes straight up, a quarter of a block at a time. The bars are blocks. With each notch every one of them turns into the next one,
    // so whoever walks, looks for a way or loads the world finds the gate as it stands.
    // X, Y, Z: the lowest corner of the shut gate. Along: whether it lies along x.
    internal sealed record DrawGate(int X,int Y,int Z,bool Along,int Wide,int High)
    {
        internal const int Notches=4, Widest=7, Highest=6, Reach=6; // Notches for one block, how large a gate can be, and how far the winch can be from any bar.
        internal const string Bars="kinandcraft:gatebars-", Winches="kinandcraft:gatewinch-", Bar=Bars+"full0-we", Winch=Winches+"0-north"; // The last two are how they lie in a chest.
        // #627. Whether the column of bars that begins here is all there, wherever it hangs. State: what of a bar is in that cell, or null.
        internal static bool Hangs(int low,int high,Func<int,string> state) => Enumerable.Range(low,2*high+1).Count(y=>state(y) is { } s && !s.StartsWith("head",StringComparison.Ordinal))>=high;
        // #664. The same while a bar of that column is gone: what is left hangs higher than the shut gate is.
        internal static bool Partly(int low,int high,Func<int,string> state) => Enumerable.Range(low+high,high+1).Any(y=>state(y)!=null);
        internal int Top => High*Notches;
        internal bool Sound => Wide is >0 and <=Widest && High is >0 and <=Highest;

        // What is in one row above the ground, or null for nothing. Foot: the lowest ones, with the points. Head: the highest ones, once only their upper part looks out of the row below.
        internal string Row(int row,int raised)
        {
            int low=Math.Max(0,raised-Notches*row), high=Math.Min(Notches,raised+Top-Notches*row), by=raised%Notches;
            return high<=0 || low>=Notches ? null : row==raised/Notches ? "foot"+by : high<Notches ? "head"+by : "full"+by;
        }

        // Every place that the gate is in now or gets into, and what is there.
        internal IEnumerable<(int X,int Y,int Z,string State)> Cells(int raised)
        {
            for (int row=0;row<=High+(raised+Notches-1)/Notches;row++) for (int i=0;i<Wide;i++)
                if (Row(row,raised) is { } state) yield return (X+(Along ? i : 0),Y+row,Z+(Along ? 0 : i),state);
        }

        // #664. Which bars are gone, counted along the gate and from the ground.
        internal HashSet<(int I,int N)> Gone(int raised,Func<int,int,int,bool> there) =>
            (from i in Enumerable.Range(0,Wide) from n in Enumerable.Range(0,High) where !there(X+(Along ? i : 0),Y+n+raised/Notches,Z+(Along ? 0 : i)) select (i,n)).ToHashSet();
        // Where the bars are that are left, when it hangs at a whole block.
        internal IEnumerable<(int X,int Y,int Z,string State)> Left(int raised,HashSet<(int I,int N)> gone) => Cells(raised).Where(c=>!gone.Contains((Along ? c.X-X : c.Z-Z,c.Y-Y-raised/Notches)));

        // The gate that these bars make, or null when they make no whole rectangle.
        internal static DrawGate Of(IReadOnlyCollection<(int X,int Y,int Z)> bars,bool along)
        {
            if (bars.Count==0) return null;
            int x=bars.Min(b=>b.X), y=bars.Min(b=>b.Y), z=bars.Min(b=>b.Z);
            var gate=new DrawGate(x,y,z,along,1+(along ? bars.Max(b=>b.X)-x : bars.Max(b=>b.Z)-z),1+bars.Max(b=>b.Y)-y);
            bool flat=along ? bars.All(b=>b.Z==z) : bars.All(b=>b.X==x);
            return flat && gate.Sound && bars.Distinct().Count()==gate.Wide*gate.High ? gate : null;
        }

        static int Quarters(string state) => state is { Length: >0 } && char.IsDigit(state[^1]) ? state[^1]-'0' : 0;
        // The same for bars as they hang, and at which notch: a gate whose winch is gone can be on its way up, or all the way up. Free: whether nothing is in its way there.
        internal static (DrawGate Gate,int Raised)? Read(IReadOnlyCollection<(int X,int Y,int Z,string State)> bars,bool along,Func<int,int,int,bool> free)
        {
            if (bars.Count==0) return null;
            int low=bars.Min(b=>b.Y), by=bars.Where(b=>b.Y==low).Max(b=>Quarters(b.State));
            // Halfway the upper ends of the highest bars look into one more row. They are no bars of their own.
            if (Of(bars.Where(b=>by==0 || !b.State.StartsWith("head",StringComparison.Ordinal)).Select(b=>(b.X,b.Y,b.Z)).ToArray(),along) is not { } gate) return null;
            int down=0;
            while (down<=gate.High && Enumerable.Range(0,gate.Wide).All(i=>free(gate.X+(along ? i : 0),low-1-down,gate.Z+(along ? 0 : i)))) down++;
            // With no ground below it as far as it could come down, it hangs where somebody built it.
            return down*Notches+by>gate.Top ? (gate,by) : (gate with {Y=low-down},down*Notches+by);
        }
    }
}
