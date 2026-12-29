using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample.Library
{
    // #568. Whether a windmill would turn. The game joins two parts of a machine only where the end of one meets the end of the other, and
    // sails turn only where nothing stands in their way.
    internal static class Mills
    {
        const int Sails=4; // The game takes up to five on a wooden rotor. The last one needs a cell more than it is long.

        // The sides where a part can be joined. A quern takes the shaft from above.
        static string[] Ends(Put p) => p.Role switch
        {
            "sail"=>new[] {Dir.Back(p.Side)}, "axle"=>new[] {p.Side,Dir.Back(p.Side)}, "spindle"=>new[] {"up","down"}, "gear"=>new[] {p.Side,"down"}, "quern"=>new[] {"up"}, _=>Array.Empty<string>()
        };
        static string Other(string d) => d switch {"up"=>"down","down"=>"up",_=>Dir.Back(d)};

        internal static IEnumerable<(string What,Cell At)> Wrong(Building b,Shared shared)
        {
            foreach (var p in b.Parts.Values.Where(p=>shared.Roles[p.Role].Turns))
            {
                foreach (string d in Ends(p))
                    if (!b.Taken.TryGetValue(Dir.Step(p.At,d),out var next) || !Ends(next).Contains(Other(d))) yield return ($"the {p.Role} turns nothing on its side {d}",p.At);
                if (p.Role!="sail") continue;
                string along=p.Side is "north" or "south" ? "east" : "south"; int far=Sails+1;
                foreach (int i in Enumerable.Range(-far,2*far+1)) foreach (int h in Enumerable.Range(-far,2*far+1))
                {
                    var c=Dir.Step(Dir.Step(p.At,along,i),"up",h);
                    if (i==0 && h==0 || Math.Abs(i)==far && Math.Abs(h)==far) continue;
                    if (b.Taken.ContainsKey(c) || b.Natural(c)) { yield return ("the sails hit something",c); goto next; }
                }
                next:;
            }
        }
    }
}
