using System;
using System.Collections.Generic;
using System.Linq;

namespace VillageSample
{
    // #286. One notice on the hiring board: who the village looks for. Duty and Sex are empty where anybody will do.
    // Ready: the hour in which somebody who fits has read it. Applicant: who came because of it, and is not hired yet.
    internal sealed record Posting(string Id,string Duty,string Sex,string[] Must,string[] Never,int Count,double Ready=0,string Applicant=null)
    {
        internal const int Most=6, People=5, AtOnce=2; // How many notices a village can have, how many people one of them can ask for, and how many wait to be hired because of them.
        internal static readonly string[] Sexes={"woman","man"};

        // Everything that somebody can be asked for: their traits, and what stands on their character sheet (#280).
        internal static string[] All(TraitList list) => list.All.Select(t=>t.Code).Concat(Sheet.Marks).ToArray();
        internal static string[] Of(TraitList list,string identity) => list.Choose(identity).Split(',').Concat(Sheet.Shows(identity)).ToArray();

        internal bool Fits(ICollection<string> traits) => Must.All(traits.Contains) && !Never.Any(traits.Contains);

        // What a window sent, in the order of the list. Null if it makes no sense, whoever sent it.
        internal static Posting Read(Posting asked,TraitList list)
        {
            if (asked is not { Must: { } must, Never: { } never } || asked.Count is < 1 or > People || asked.Sex is not ("" or "woman" or "man") ||
                asked.Duty is not { } duty || duty!="" && !Arrivals.Works(duty)) return null;
            var all=All(list);
            if (must.Length>TraitList.Most || never.Length>TraitList.Most) return null;
            if (must.Concat(never).Any(t=>!all.Contains(t)) || must.Concat(never).Distinct().Count()!=must.Length+never.Length) return null;
            return new(Guid.NewGuid().ToString("N"),duty,asked.Sex,all.Where(must.Contains).ToArray(),all.Where(never.Contains).ToArray(),asked.Count);
        }
    }

    // Many people as the world makes them. From them the board knows how rare somebody is.
    internal sealed class Crowd
    {
        const int Size=4000;
        readonly TraitList list;
        readonly string[][] people;
        internal Crowd(TraitList list)
        {
            this.list=list;
            people=Enumerable.Range(0,Size).Select(n=>Posting.Of(list,"crowd-"+n)).ToArray();
        }

        // The part of all people who would do. A man or a woman is every second one.
        internal double Share(Posting p) => people.Count(p.Fits)/(double)Size*(p.Sex=="" ? 1 : .5);

        const double Soonest=2, Longest=48;
        // How long it takes until somebody like that has read it. Who is hard to find takes longer.
        internal bool Knows(Posting p) => Share(p)>0;
        internal double Hours(Posting p) => Share(p) is > 0 and var share ? Math.Min(Longest,Soonest+2*(1/share-1)) : double.PositiveInfinity;
        // The same, but nobody can count on it. The same notice always has the same luck.
        internal double Wait(Posting p,int time) => Math.Min(Longest,Hours(p)*(.7+.6*TraitList.Draw(p.Id+"/"+time,"notice").NextDouble()));

        // Somebody new whom the notice fits. They are drawn again and again, so they are as real as everybody else.
        internal string Somebody(Posting p,System.Func<string> draw)
        {
            for (int n=0;n<200000;n++)
                if (draw() is var id && p.Fits(Posting.Of(list,id))) return id;
            return null;
        }
    }
}
