using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #701. What a storm does to the wall of a pond. It cracks the weakest place first, and only what is cracked all the way through breaks.
    internal static class PondStorm
    {
        // From 0 to 1. The game's strong breeze has .6, and its storm 1.
        internal static float Strength(double wind) => (float)Math.Clamp((wind-.75)/.35,0,1);

        // One way through the wall as it stands now, from the pond out to the sea. State of each block: 'w' whole, 'c' cracked, and anything else is not of the pond.
        internal readonly record struct Way((int X,int Y,int Z)[] Blocks,string States,float Hold);

        // What happens in one hour, if anything: which block, and whether it breaks. Luck and pick: from 0 to 1.
        internal static ((int X,int Y,int Z) At,bool Breaks)? Hit(IReadOnlyList<Way> ways,float strength,double luck,double pick)
        {
            // A wall with a block of somebody else in it holds there. Nothing of theirs ever breaks.
            var weak=ways.Where(w=>w.Blocks.Length>0 && w.States.All(s=>s is 'w' or 'c')).ToArray();
            if (strength<=0 || weak.Length==0 || luck>=strength*.4f/Math.Max(.8f,weak.Min(w=>w.Hold))) return null;
            double Turn(Way w) => 1/(.2+w.Hold*w.Hold);
            double at=pick*weak.Sum(Turn); var way=weak.First(w=>(at-=Turn(w))<0 || w==weak[^1]);
            int first=way.States.LastIndexOf('w'); // The sea comes from the far end.
            return first>=0 ? (way.Blocks[first],false) : (way.Blocks[^1],true);
        }
    }
}
