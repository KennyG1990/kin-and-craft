using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #541. Every ground that a recipe can name and that is not in Land.cs: water to cross, and slopes for ways. Everywhere north is on the other side of the water or up the slope. The banks are at
    // the level of the plain, where people walk at 0, and the water stands one block lower.
    internal static class Waters
    {
        const int Surface=-2;
        // A bed so many blocks wide and deep that winds a little, with a north bank that is higher by so much.
        static Land River(string name,int wide,int deep,int higher=0) => new(name,(x,z)=>
        {
            int d=z+wide/2+(int)Math.Round(Land.Noise(x,0,9,wide)*2-1); // From the north bank: 0 is the first cell of water.
            return d<0 ? -1+higher : d>=wide ? -1 : Surface-Math.Min(deep,1+Math.Min(d,wide-1-d));
        },null,(_,_)=>Surface);
        // Land in the north, water in the south.
        static Land Shore(string name,int surface) => new(name,(x,z)=>
        {
            int d=z+(int)Math.Round(Land.Noise(x,0,9,3)*2-1);
            return d<0 ? -1 : Math.Max(surface-5,Math.Min(surface-1,surface+1-(d+1)/2));
        },null,(_,_)=>surface);
        // Two level pieces of ground, one so much higher than the other.
        static Land Bank(string name,int higher,int wide) => new(name,(x,z)=>-1+(int)Math.Round(higher*Math.Clamp(.5-(z+Land.Noise(x,0,8,5)*1.4-.7)/wide,0,1)));

        internal static readonly IReadOnlyList<Land> All=new[]
        {
            River("ditch",2,1), River("brook",3,2), River("stream",6,2), River("river",11,4), River("broad river",23,5),
            River("brook with a higher bank",4,2,1), River("brook with a high bank",4,2,2),
            // Reeds and mud stand out of the shallow water here and there, a block lower than the banks.
            new Land("marsh",(x,z)=>Math.Abs(z)>10 ? -1 : Land.Noise(x,z,4,11)>.68 ? -2 : -3,null,(_,_)=>Surface),
            new Land("pond",(x,z)=>x*x/170.0+z*z/120.0 is var r && r>1+Land.Noise(x,z,5,4)*.2 ? -1 : r>.6 ? -3 : -4,null,(_,_)=>Surface),
            Shore("lake",Surface), Shore("high shore",-5),
            // #568. A bay is like a lake, but its bed falls away at once, for people who work at the water. A lake stays shallow for five blocks.
            new Land("bay",(x,z)=>z+(int)Math.Round(Land.Noise(x,0,9,3)*2-1) is var d && d<0 ? -1 : Math.Max(-7,-3-d/2),null,(_,_)=>Surface),
            new Land("meadow",(_,_)=>-1), Bank("low bank",2,4), Bank("bank",3,6), Bank("high bank",4,5),
        };
        internal static Land Of(string name) => All.FirstOrDefault(l=>l.Name==name) ?? Land.Of(name);
    }
}
