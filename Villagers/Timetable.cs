using System;
using System.Linq;

namespace VillageSample
{
    internal enum TimeFor { Anything, Work, Leisure, Sleep }

    // #546. What each of the 24 hours of somebody's day is for, as whoever manages the village painted it. One letter for each hour from
    // midnight on. Whoever has none lives by their own character, as they always did.
    internal sealed class Timetable
    {
        internal const int Hours=24, Shortest=4; // Hours of sleep that nobody can do without.
        internal const string Letters="awls"; // In the order of TimeFor.
        internal const double Late=.5; // So much longer they may take for something that is nearly done.
        readonly string day;
        Timetable(string day) => this.day=day;
        internal string Text => day;

        // Nothing for a text that is no day. Nobody lives by half a day, or by one without sleep.
        internal static Timetable Read(string text)
        {
            if (text is not { Length: Hours } || text.Any(c=>!Letters.Contains(c))) return null;
            var (from,length)=Longest(text);
            return length<Shortest ? null : new(Tidy(text,from,length));
        }

        // People sleep once a day. The longest stretch is their night, and in the others they rest without going to bed.
        static string Tidy(string text,int from,int length) =>
            string.Concat(text.Select((c,n)=>c=='s' && (n-from+Hours)%Hours>=length ? 'l' : c));

        static (int From,int Length) Longest(string text)
        {
            if (text.All(c=>c=='s')) return (0,Hours);
            (int From,int Length) best=(0,0);
            for (int n=0;n<Hours;n++)
            {
                if (text[n]!='s' || text[(n+Hours-1)%Hours]=='s') continue;
                int length=0;
                while (text[(n+length)%Hours]=='s') length++;
                if (length>best.Length) best=(n,length);
            }
            return best;
        }

        // Hours of the world, on a day of any length.
        static double Of(double hour,double day) => ((hour*24/day)%Hours+Hours)%Hours;
        internal TimeFor At(double hour,double day=24) => (TimeFor)Letters.IndexOf(this.day[(int)Of(hour,day)%Hours]);

        // Their night. It begins between noon and noon, as for everybody.
        internal Rest Rest => Longest(day) is var (from,length) ? new Rest(from<12 ? from+24 : from,length) : null;

        static bool Works(TimeFor what) => what is TimeFor.Work or TimeFor.Anything;

        // Whether somebody begins something now that takes so many hours of a day of 24. Nobody begins what they cannot finish in time. But who
        // has only an hour for work uses it, and begins when it does.
        internal bool Begins(double hour,double day,double takes)
        {
            double now=Of(hour,day);
            int at=(int)now%Hours;
            if (!Works((TimeFor)Letters.IndexOf(this.day[at]))) return false;
            int left=0, been=0;
            while (left<Hours && Works((TimeFor)Letters.IndexOf(this.day[(at+left)%Hours]))) left++;
            if (left==Hours) return true;
            while (been<Hours && Works((TimeFor)Letters.IndexOf(this.day[(at-been-1+2*Hours)%Hours]))) been++;
            double rest=left-(now-at);
            return rest+Late>=takes || been+(now-at)<.25;
        }

        // Whether somebody does something else than this hour is for, because something is stronger than their day. What is nearly done and the way to bed are no such thing.
        internal bool Strays(double hour,double day,string activity,bool works)
        {
            double now=Of(hour,day);
            int at=(int)now%Hours, been=0;
            char what=this.day[at];
            while (been<Hours && this.day[(at-been-1+2*Hours)%Hours]==what) been++;
            if (been<Hours && been+(now-at)<Late) return false;
            bool sleeps=activity=="Sleeping";
            return (TimeFor)Letters.IndexOf(what) switch { TimeFor.Sleep => !sleeps && activity!="Walking to bed", TimeFor.Leisure => works, TimeFor.Work => sleeps, _ => false };
        }

        // The night an hour or more earlier or later, as with the buttons in the talk. What was there before is free for anything.
        internal Timetable Shift(int hours)
        {
            var (from,length)=Longest(day);
            if (length==Hours) return this;
            var to=day.Select(c=>c=='s' ? 'a' : c).ToArray();
            for (int n=0;n<length;n++) to[((from+n+hours)%Hours+Hours)%Hours]='s';
            return Read(new string(to));
        }

        // How somebody lives by themselves, in whole hours: their own night, and the two hours before it are free.
        internal static Timetable Of(Rest own)
        {
            int from=(int)Math.Round(own.Bedtime), length=Math.Clamp((int)Math.Round(own.Length),Shortest,Hours-Evening);
            var to=Enumerable.Repeat('a',Hours).ToArray();
            for (int n=1;n<=Evening;n++) to[(from-n+Hours)%Hours]='l';
            for (int n=0;n<length;n++) to[(from+n)%Hours]='s';
            return new(new string(to));
        }
        const int Evening=2;

        // Days to choose from. Midnight to midnight.
        internal static readonly (string Code,string Day)[] Ready=
        {
            ("day",  "ssssss"+"wwwwww"+"lwwwww"+"llllss"),
            ("early","ssss"+"wwwwwww"+"l"+"wwww"+"llll"+"ssss"),
            ("late", "l"+"ssssssss"+"wwwww"+"l"+"wwwww"+"llll"),
            ("night","wwwwww"+"l"+"ssssssss"+"aaa"+"ll"+"wwww"),
            ("parent","ssssss"+"aaa"+"www"+"ll"+"www"+"lllll"+"ss"),
            ("off",  "sssssss"+"lllllllllllllll"+"ss"),
        };
    }

    // How long the orders of somebody take, in hours of a day of 24, so that they know whether one still fits.
    internal static class Lasting
    {
        internal const double Usual=1, Least=.25, Most=4;
        // The last few count, and a single long one does not change everything.
        internal static double After(double before,double took) => .6*Math.Clamp(before<=0 ? Usual : before,Least,Most)+.4*Math.Clamp(took,Least,Most);
    }
}
