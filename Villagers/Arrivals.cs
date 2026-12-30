using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // Somebody who came to be hired. Since: the hour in which they came. Sent: they lived here before, and were sent away.
    // Noticed: they came because of a notice on the hiring board (#286).
    internal sealed record Guest(string Person,string Name,string Duty,double Since,bool Sent=false,bool Noticed=false,bool Moves=false);

    // #276. When somebody comes to a village, and who. One waits at a time. Next: the hour from which the next one can come.
    internal sealed record Arrivals(double Next,Guest[] Waiting,bool Closed=false)
    {
        internal const int Few=4;          // A village with fewer people than this gets them faster.
        internal const double First=1, Soon=2, Days=3; // The hours until the first one and the next one, and how many days somebody waits.

        // Who can do what from the first day comes first. Each of them has work here.
        static readonly (string Duty,string Woman,string Man)[] trades=
            {("builder","thea","arne"),("arborist","frida","ivo"),("cook","pia","bram"),("guard","sigrun","halvar"),("breeder","hilda","olaf"),("farmer","mira","anders"),("potter","tala","linus"),("smith","bera","viggo"),("baker","greta","otto"),("butcher","ylva","torben"),("glass","astrid","enno")};

        internal static Arrivals Begin(double hour) => new(hour+First,Array.Empty<Guest>());
        // #425. Those of other mods come last. Two people stand for all of them, and each is dressed and named on their own.
        static IEnumerable<(string Duty,string Woman,string Man)> All => trades.Concat(Crafters.All.Select(t=>(t.Trade,"elsa","nico")));
        internal static IEnumerable<string> Trades => All.Select(t=>t.Duty);
        internal static bool Works(string duty) => All.Any(t=>t.Duty==duty);
        internal static string Kind(string duty,string sex) => All.FirstOrDefault(t=>t.Duty==duty) is var trade && sex=="man" ? trade.Man : trade.Woman;

        // What the village has the fewest of. KennyG1990/society-sim#309 will decide this one day.
        // Camp: they began by themselves. A second builder and a second guard come before somebody who has no place to work there yet (#527, #528).
        internal static string Lacks(IEnumerable<string> duties,bool camp=false)
        {
            var there=duties.ToArray();
            if (camp) return All.OrderBy(t=>there.Count(d=>d==t.Duty) is var n && n==0 ? (t.Duty is "smith" or "baker" or "butcher" or "glass" ? 3 : 0) : t.Duty is "builder" or "guard" ? n*2 : n*4).First().Duty;
            return All.OrderBy(t=>there.Count(d=>d==t.Duty)).First().Duty; // Of equal ones the first one in the list.
        }

        // Nobody travels at night.
        internal static bool Light(double hour,double day) => hour%day/day is >=.25 and <.8;

        // Who was sent away stays until they have put away what they hold. Nobody waits for that, nor for whoever read a notice.
        internal bool Room(int people,int most) => !Closed && Waiting.All(g=>g.Sent || g.Noticed) && people<most;
        internal bool Due(double hour,double day,int people,int most) => Room(people,most) && hour>=Next && Light(hour,day);

        // #406. A bed in a camp is first for whoever lives there without a roof, and for a child to come. Without a builder or a wood
        // cutter nobody gets a roof at all, so a camp that has lost its only one takes somebody even then.
        internal static bool Spare(int free,int expected,int roofless,bool lost) => lost ? expected==0 || free>expected : free>expected+roofless;

        internal Arrivals Come(Guest guest) => this with {Waiting=Waiting.Append(guest).ToArray()};

        // #438. In a camp with several empty beds nobody waits a whole day for the next one.
        internal static double Within(int spare,double day) => day/Math.Clamp(spare,1,Few);

        // Somebody does not wait any more: they were hired, went on or died.
        internal Arrivals Without(string person,double hour,double day,int people) => Waiting.FirstOrDefault(g=>g.Person==person) is not { } gone ? this :
            this with {Waiting=Waiting.Where(g=>g.Person!=person).ToArray(),Next=gone.Noticed ? Math.Max(Next,hour+Soon) : hour+(people<Few ? Soon : day)};

        // Who was sent away gets one more day to change the founder's mind.
        internal static bool Leaves(Guest guest,double hour,double day) => !guest.Moves && hour-guest.Since>=(guest.Sent ? 1 : Days)*day;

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
