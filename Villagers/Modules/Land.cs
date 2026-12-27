using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // The ground before anybody builds: how high it is in every column, what it is made of, and where water stands.
    // On the plain people walk at level 0, so its highest block is at -1.
    internal sealed class Land
    {
        internal readonly string Name;
        readonly Func<int,int,int> top; readonly Func<int,int,int> soil; readonly Func<int,int,int> water; readonly Func<Cell,bool> loose, built;
        readonly Dictionary<(int,int),(int Top,int Soil,int Water)> known=new();
        // Soil says how many blocks of earth lie on the rock. Water is the level of its surface, or very low. Loose is gravel or
        // sand, and built says where another building stands or lies.
        internal Land(string name,Func<int,int,int> top,Func<int,int,int> soil=null,Func<int,int,int> water=null,Func<Cell,bool> loose=null,Func<Cell,bool> built=null)
        { Name=name; this.top=top; this.soil=soil ?? ((_,_)=>3); this.water=water ?? ((_,_)=>-999); this.loose=loose ?? (_=>false); this.built=built ?? (_=>false); }

        internal static readonly Land Plain=new("plain",(_,_)=>-1);

        (int Top,int Soil,int Water) At(int x,int z)
        {
            if (this==Plain) return (-1,3,-999);
            lock (known) return known.TryGetValue((x,z),out var k) ? k : known[(x,z)]=(top(x,z),soil(x,z),water(x,z));
        }
        internal (int Top,int Soil,int Water) Look(int x,int z) => At(x,z);
        internal int Top(int x,int z) => At(x,z).Top;
        internal bool Solid(Cell c) => c.Y<=At(c.X,c.Z).Top;
        internal bool Wet(Cell c) => At(c.X,c.Z) is var a && c.Y>a.Top && c.Y<=a.Water;
        internal bool Built(Cell c) => built(c);
        internal string Kind(Cell c)
        {
            var a=At(c.X,c.Z);
            return c.Y>a.Top ? c.Y<=a.Water ? "water" : "air" : loose(c) ? "gravel" : c.Y>a.Top-a.Soil ? "earth" : "rock";
        }
        // What a module can ask for in a column, seen from the cell one above its floor. A bridge needs air or water under it.
        internal static readonly IReadOnlyDictionary<char,string> Needs=new Dictionary<char,string> {['r']="rock",['e']="earth or rock",['a']="open air",['h']="earth up to its roof",['d']="a drop",['w']="water",['s']="water within reach",['l']="level ground",['b']="a bank to step onto",['B']="a higher bank"};
        internal bool Suits(char need,Cell c) => need switch { 'a'=>!Solid(c), 'r'=>Rock(c), 'e'=>Solid(c), 'h'=>Solid(c with {Y=c.Y+2}), 'd'=>Top(c.X,c.Z)<c.Y-4, 'w'=>At(c.X,c.Z) is var a && a.Water>a.Top && a.Water<c.Y-1, 's'=>At(c.X,c.Z) is var a && a.Water>a.Top && c.Y-a.Water is 2 or 3, 'l'=>Top(c.X,c.Z)==c.Y-2,
            // #541. Where a bridge ends: ground at the level of its feet, give or take one, or one to two blocks above that.
            'b'=>At(c.X,c.Z) is var a && a.Water<=a.Top && a.Top-c.Y is >-4 and <0, 'B'=>At(c.X,c.Z) is var a && a.Water<=a.Top && a.Top-c.Y is -1 or 0, _=>true };
        internal bool Rock(Cell c) => Kind(c)=="rock";

        // The same land seen from a building that stands so far away, or that is turned the other way around.
        internal Land Moved(int dx,int dy,int dz) => new(Name,(x,z)=>At(x+dx,z+dz).Top-dy,(x,z)=>At(x+dx,z+dz).Soil,(x,z)=>At(x+dx,z+dz).Water-dy,c=>loose(new(c.X+dx,c.Y+dy,c.Z+dz)),c=>built(new(c.X+dx,c.Y+dy,c.Z+dz)));
        internal Land Turned(int quarters)
        {
            if (quarters==0) return this;
            (int X,int Z) Back(int x,int z) { for (int q=0;q<quarters;q++) (x,z)=(z,-x); return (x,z); }
            Cell C(Cell c) => Back(c.X,c.Z) is var b ? new(b.X,c.Y,b.Z) : c;
            return new(Name,(x,z)=>Back(x,z) is var b ? At(b.X,b.Z).Top : 0,(x,z)=>Back(x,z) is var b ? At(b.X,b.Z).Soil : 0,(x,z)=>Back(x,z) is var b ? At(b.X,b.Z).Water : 0,c=>loose(C(c)),c=>built(C(c)));
        }
        internal Land With(Func<Cell,bool> other) => new(Name,top,soil,water,loose,other);

        // ---- Ground to test on. South is downhill. A little noise keeps them from being ruled with a ruler.
        internal static double Noise(int x,int z,int size,int seed)
        {
            double At(int i,int k) { uint h=(uint)(i*374761393+k*668265263+seed*144665); h=(h^(h>>13))*1274126177; return ((h^(h>>16))&1023)/1023.0; }
            int x0=(int)Math.Floor((double)x/size), z0=(int)Math.Floor((double)z/size); double u=(double)x/size-x0, v=(double)z/size-z0;
            return (At(x0,z0)*(1-u)+At(x0+1,z0)*u)*(1-v)+(At(x0,z0+1)*(1-u)+At(x0+1,z0+1)*u)*v;
        }
        internal static int Down(double h) => (int)Math.Floor(h);
        internal static bool Lens(Cell c,int top) => c.Y<top && c.Y>top-6 && Noise(c.X,c.Z,7,5)>.78;

        internal static readonly IReadOnlyList<Land> Grounds=new Land[]
        {
            Plain,
            new("gentle slope",(x,z)=>Down(-z*.2+Noise(x,z,6,1)*1.4-1),(x,z)=>3+(int)(Noise(x,z,9,2)*2)),
            new("steep slope",(x,z)=>Down(-z*.6+Noise(x,z,6,3)*1.4-1),(x,z)=>2+(int)(Noise(x,z,9,4)*2)),
            // Steeper on its north side, a brook at the bottom, and level ground above both sides.
            new("gully",(x,z)=>Gully(x,z),(x,z)=>3,(x,z)=>-6),
            // Level ground, then a face of rock, and grass on the top of it.
            new("cliff",(x,z)=>Cliff(x,z),(x,z)=>z<1 && z>-4 ? 0 : z<=-4 ? 1+(int)(Noise(x,z,8,6)*2) : 3),
        }.Select(l=>l==Plain ? l : new Land(l.Name,l.top,l.soil,l.water,c=>Lens(c,l.top(c.X,c.Z)))).ToArray();
        static int Gully(int x,int z)
        {
            double d=z+Noise(x,0,9,7)*3-1.5; // From the middle of the brook.
            return Math.Abs(d)<1.6 ? -7 : Math.Min(Down(Noise(x,z,7,8)*1.3-1),d<0 ? Down(-7+(-d-1.6)*2.2+1) : Down(-7+(d-1.6)*.95+1));
        }
        static int Cliff(int x,int z)
        {
            double d=-z+Noise(x,0,7,9)*2-1; // Into the mountain.
            return d<0 ? Down(Noise(x,z,7,8)*1.3-1) : d<3 ? Down(5+d*3+Noise(x,z,3,10)*2) : Down(13+Math.Min(9,(d-3)*.3)+Noise(x,z,5,11)*1.5);
        }
        // "gully back" is the gully from its other side, which is not as steep.
        internal static Land Of(string name) => name.EndsWith(" back") ? Of(name[..^5]).Turned(2) : Grounds.FirstOrDefault(g=>g.Name==name) ?? throw new Misfit($"there is no ground called {name}");
    }
}
