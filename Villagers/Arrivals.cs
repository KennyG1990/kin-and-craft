using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // Somebody who came to be hired. Since: the hour in which they came. Sent: they lived here before, and were sent away.
    internal sealed record Guest(string Person,string Name,string Duty,double Since,bool Sent=false);

    // #276. When somebody comes to a village, and who. One waits at a time. Next: the hour from which the next one can come.
    internal sealed record Arrivals(double Next,Guest[] Waiting,bool Closed=false)
    {
        internal const int Few=4;          // A village with fewer people than this gets them faster.
        internal const double First=1, Soon=2, Days=3; // The hours until the first one and the next one, and how many days somebody waits.

        // Who can do what from the first day comes first. Each of them has work here.
        static readonly (string Duty,string Kind)[] trades=
            {("builder","thea"),("arborist","ivo"),("cook","pia"),("potter","tala"),("smith","bera"),("baker","otto"),("glass","enno")};

        internal static Arrivals Begin(double hour) => new(hour+First,Array.Empty<Guest>());
        internal static string Kind(string duty) => trades.FirstOrDefault(t=>t.Duty==duty).Kind;

        // What the village has the fewest of. KennyG1990/society-sim#309 will decide this one day.
        internal static string Lacks(IEnumerable<string> duties)
        {
            var there=duties.ToArray();
            return trades.OrderBy(t=>there.Count(d=>d==t.Duty)).First().Duty; // Of equal ones the first one in the list.
        }

        // Nobody travels at night.
        internal static bool Light(double hour,double day) => hour%day/day is >=.25 and <.8;

        // Who was sent away stays until they have put away what they hold. Nobody waits for that.
        internal bool Room(int people,int most) => !Closed && Waiting.All(g=>g.Sent) && people<most;
        internal bool Due(double hour,double day,int people,int most) => Room(people,most) && hour>=Next && Light(hour,day);

        internal Arrivals Come(Guest guest) => this with {Waiting=Waiting.Append(guest).ToArray()};

        // Somebody does not wait any more: they were hired, went on or died.
        internal Arrivals Without(string person,double hour,double day,int people) => Waiting.All(g=>g.Person!=person) ? this :
            this with {Waiting=Waiting.Where(g=>g.Person!=person).ToArray(),Next=hour+(people<Few ? Soon : day)};

        // Who was sent away gets one more day to change the founder's mind.
        internal static bool Leaves(Guest guest,double hour,double day) => hour-guest.Since>=(guest.Sent ? 1 : Days)*day;

        // Where they come from, as a player says it.
        internal static string From(int x,int z) => Math.Abs(x)>Math.Abs(z) ? x>0 ? "east" : "west" : z>0 ? "south" : "north";

        // The place where somebody comes into sight: out of a walk of these lengths, and as far from every player as can be.
        internal static Cell? Edge(IReadOnlyDictionary<Cell,int> ways,System.Func<Cell,bool> fits,IReadOnlyCollection<(int X,int Z)> players,int seed)
        {
            const int near=24, far=40, some=24;
            int longest=0;
            foreach (int steps in ways.Values) longest=Math.Max(longest,Math.Min(steps,far));
            if (longest<8) return null; // An island, or a hole.
            int least=Math.Min(near,longest*3/4);
            var draw=new Random(seed);
            var places=ways.Where(w=>w.Value>=least && w.Value<=far).Select(w=>w.Key).OrderBy(c=>c.X).ThenBy(c=>c.Z).ThenBy(c=>c.Y).ToArray();
            long Distance(Cell c) => players.Count==0 ? 0 : players.Min(p=>(long)(p.X-c.X)*(p.X-c.X)+(long)(p.Z-c.Z)*(p.Z-c.Z));
            Cell? best=null;
            for (int n=0,found=0;n<places.Length && found<some;n++)
            {
                int pick=draw.Next(n,places.Length);
                (places[n],places[pick])=(places[pick],places[n]);
                if (!fits(places[n])) continue;
                found++;
                if (best is not { } b || Distance(places[n])>Distance(b)) best=places[n];
            }
            return best;
        }
    }
}
