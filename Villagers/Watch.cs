using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #207. What a guard decides. It knows nothing about the game.
    internal static class Watch
    {
        internal const int Sees=24, Leaves=40;     // From where they go for something, and from where they let it run.
        internal const int Close=8;                // Outside the village they let everything run, but not what is so close to one of them (#339).
        // #505. What has driven somebody away so often within a day lives where they have to go. Nobody fells a tree so close to it as long as
        // there are others, and by day the guards go out to it, so far beyond the village.
        internal const int Often=3, Lair=40, Out=64, Meets=34;
        // How many guards it takes for all of a pack together.
        internal static int Party(double foes) => Math.Max(1,(int)Math.Ceiling(foes/Each));
        internal const double Weak=.35, Each=26;   // With less of their own health they run too, and what one of them takes on.
        internal const double Ready=.6;            // #362. With less than this nobody begins a fight. A wolf bites twice before it is dead.
        internal static float Through(float bite) => Math.Max(0,bite-.6f)*.4f; // What sewn leather lets through in the game.
        internal const float Vain=30;              // #516. Seconds without getting any closer to it, and they leave it alone.
        internal const double Late=10;             // Hours. Who has the night goes to bed so much later than others.
        const int Corners=12, Beyond=4;
        const double Least=8, Most=42;

        internal static bool Fit(double health,double most,bool fights=true) => health>=most*(fights ? Weak : Ready);
        // Whether they kill it before it kills them, when it goes on as it did so far. Whoever turns round then is bitten from behind.
        internal static bool Wins(double own,double foe,double given,double taken) => given>0 && own*given>foe*taken*1.2;
        // Several of them take on what one alone runs from.
        internal static bool Dares(double foe,int guards) => foe<=Each*guards;
        // #359. An animal runs from the noise of two people, and a bear from that of three.
        internal static int Takes(double foe) => foe<=Each ? 2 : 3;
        internal static bool Scares(double foe,int people) => people>=Takes(foe);
        // #450. How many who are no guards go together for what no noise drives away, or 0 when it is too strong for them. They have an axe
        // or their fists, no spear and no leather.
        internal static int Joins(double foe) => foe>20 ? 0 : Math.Max(2,(int)Math.Ceiling(foe/6));
        // Whether those who are left go on. The more it has lost already, the fewer it takes.
        internal static bool Holds(double foe,int people) => people>0 && foe<=6*people;
        // ms that each of them waits, so that they get there together. The way of each of them in blocks, and how fast they are.
        internal static long[] Starts(IReadOnlyList<(double Off,double Pace)> people)
        {
            const double Steps=3.5; // Blocks a second.
            double Takes((double Off,double Pace) p) => p.Off/(Steps*p.Pace)*1000;
            double last=people.Count==0 ? 0 : people.Max(Takes);
            return people.Select(p=>(long)Math.Round(last-Takes(p))).ToArray();
        }
        // ms until they try again when they came home without having beaten it. It may stand where nobody gets to.
        internal static long Pause(int tries) => tries<=0 ? 0 : Math.Min(20,3<<Math.Min(tries-1,4))*60000L;
        // Which way it runs to get away from all of them, and not from one to the other. They are where it sees them.
        internal static (double X,double Z) Away(IReadOnlyCollection<(double X,double Z)> people)
        {
            const int far=24;
            double Near((double X,double Z) to,int at) => people.Count==0 ? 0 : people.Min(p=>Math.Sqrt(Math.Pow(p.X-to.X*at,2)+Math.Pow(p.Z-to.Z*at,2)));
            return Enumerable.Range(0,16).Select(n=>(X:Math.Sin(n*Math.PI/8),Z:Math.Cos(n*Math.PI/8))).MaxBy(d=>Near(d,far)+Near(d,far/2)/2);
        }

        // Half of them watch at night, and rather those who go to bed late anyway. A single one is woken when something comes.
        internal static HashSet<string> Nights(IEnumerable<(string Person,double Bedtime)> guards)
        {
            var all=guards.OrderByDescending(g=>g.Bedtime).ThenBy(g=>g.Person,StringComparer.Ordinal).ToArray();
            return all.Take(all.Length/2).Select(g=>g.Person).ToHashSet();
        }

        // #501. Who of those that are up stays up for the others: rather somebody who does not go to bed soon anyway, and then whoever has been up
        // for the shortest time. The same one again as long as nothing changes, so that never two go to bed at the same moment.
        internal const double Soon=2;
        internal static string Stays(IEnumerable<(string Person,double Awake,bool Due)> up) => up.OrderBy(g=>g.Due ? 0 : 1).ThenByDescending(g=>g.Awake)
            .ThenBy(g=>g.Person,StringComparer.Ordinal).Select(g=>g.Person).LastOrDefault();

        // #501. Hours. After something went for one of them, who is the only guard stays up at night until a night was quiet. What came since the
        // evening before counts, so many hours before they get up in the afternoon. Without sleep they are worn out after a while, and in the
        // end they go to bed whatever there is to do.
        internal const double Since=20, Worn=20, Drops=40;
        internal const double Rests=3; // How many hours awake one hour of sleep makes up for.
        // The number of the night that they stay up for, or -1. Such a watch goes on until they lie down in the morning, and they sleep while
        // the others are up. Kept is the last one they began.
        // Dropped is the one that was too much for them. They do not get up again for it after a short nap.
        internal static long Vigil(double hour,double attacked,Rest own,long kept,double awake,long dropped=long.MinValue)
        {
            double up=own.Bedtime+Late+own.Length;
            long night=NightOf(hour,own);
            if (awake>=Drops || night==dropped) return -1;
            if (night==kept) return night;
            return hour-up-24*night<24-own.Length && attacked<=hour && attacked>=up+24*night-Since ? night : -1;
        }
        internal static long NightOf(double hour,Rest own) => (long)Math.Floor((hour-(own.Bedtime+Late+own.Length))/24);
        // The hours that they have been awake, after so many more, awake or in bed. More than they can bear does not count.
        internal static double Awake(double before,double hours,bool sleeps) => Math.Clamp(sleeps ? before-Rests*hours : before+hours,0,Drops);
        // Hours that pass between two looks when the players sleep. The night is over then before anybody is in bed, and still they had it.
        internal const double Hurry=3;
        // The same when somebody turns the clock on. Only what falls into their time of sleep counts as sleep, also of a jump from one morning to the next.
        internal static double Jump(double before,double from,double to,Func<double,bool> sleeps)
        {
            const double step=.25;
            for (double h=Math.Max(from,to-3*24);h<to;h+=step) before=Awake(before,Math.Min(step,to-h),sleeps(h+Math.Min(step,to-h)/2));
            return before;
        }
        // Whether something that only frightens somebody counts as well. By day a wolf goes past every camp.
        internal static bool Dark(double hour) => hour is <6 or >=20;

        // A corner that lies in a house moves out from the middle, at most so far.
        internal const int Behind=14;
        internal static (int X,int Z) Outward((int X,int Z) middle,(int X,int Z) corner,int further)
        {
            double x=corner.X-middle.X, z=corner.Z-middle.Z, far=Math.Sqrt(x*x+z*z);
            return far<1 ? corner : (corner.X+(int)Math.Round(x/far*further),corner.Z+(int)Math.Round(z/far*further));
        }

        // The corners of a round that has every house, bed and fire inside.
        internal static (int X,int Z)[] Round((int X,int Z) middle,IReadOnlyCollection<(int X,int Z)> things) => Enumerable.Range(0,Corners).Select(n=>
        {
            double way=n*2*Math.PI/Corners, x=Math.Cos(way), z=Math.Sin(way);
            double far=things.Select(t=>(t.X-middle.X)*x+(t.Z-middle.Z)*z).DefaultIfEmpty(0).Max()+Beyond;
            far=Math.Clamp(far,Least,Most);
            return (middle.X+(int)Math.Round(x*far),middle.Z+(int)Math.Round(z*far));
        }).ToArray();

        // #446. Seconds before a guard looks for another way to a moving or unreachable foe.
        internal const float RouteClose=.8f, RouteFar=3.2f, RouteMax=6f;
        internal static float RouteWait(double distance,int missed)
        {
            double dist=double.IsFinite(distance) ? Math.Max(0,distance) : 64;
            float wait=dist<=16 ? RouteClose : (float)Math.Min(RouteFar,RouteClose+(dist-16)*0.06);
            return missed<=0 ? wait : Math.Min(RouteMax,wait*(1f+0.5f*Math.Min(missed,4)));
        }
    }
}
