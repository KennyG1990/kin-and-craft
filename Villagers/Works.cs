using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #528, #602. What a community builds at the same time, and what of it comes first.
    internal static class Works
    {
        internal static bool Home(Building b) => b.Plan=="home" && !b.Razes;
        // What a player asked for comes first (#892). Nearly: a house that lacks only a few parts, and that nothing else shall take the wood from (#910). Cold: somebody has no roof. Then a house comes first, and a hole in the wall next. Everything else keeps the order in which they began it.
        internal const int Last=6; // Parts.
        static int Rank(Building b,bool cold,Func<Building,bool> nearly) => nearly?.Invoke(b)==true ? -1 : b.Asked ? 0 : cold && Home(b) && b.Was==null ? 1 : b.Mends ? 2 : 3;
        internal static Building[] InOrder(IEnumerable<Building> all,Func<bool> cold,Func<Building,bool> nearly=null)
        {
            var open=(all ?? Array.Empty<Building>()).Where(b=>!b.Done && !b.Room && !b.Quit).ToArray();
            return open.Length<2 ? open : cold() is var none ? open.OrderBy(b=>Rank(b,none,nearly)).ToArray() : open;
        }

        // What is left in the chest for whatever comes after a building: all but its next load, and nothing of what nobody can make again. When it waits for something the rest that it needs stays there too.
        // Meant: what somebody is going to make its parts of.
        internal static Dictionary<string,int> Rest(IReadOnlyDictionary<string,int> lies,Load first,Func<string,bool> makes,IReadOnlyDictionary<string,int> meant=null)
        {
            bool waits=first.Goods.Count==0 && first.Lacks.Count>0;
            return lies.ToDictionary(l=>l.Key,l=>
            {
                int left=l.Value-first.Goods.GetValueOrDefault(l.Key);
                if (waits || !makes(l.Key)) left=Math.Min(left,first.Left?.GetValueOrDefault(l.Key) ?? 0);
                return Math.Max(0,left-(meant?.GetValueOrDefault(l.Key) ?? 0));
            }).Where(l=>l.Value>0).ToDictionary(l=>l.Key,l=>l.Value);
        }
    }
}
