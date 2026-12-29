using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace VillageSample
{
    // #699. No water ever moves in the world. The tide is only worked out from the hour: about two a day, stronger and weaker twice a month. That is an invention for the game.
    internal static class Tide
    {
        internal const double Length=12.4; // Hours from one high water to the next.
        // For an hour and a quarter in the middle of each coming and each going the fish stand at the gate.
        internal static bool Gather(double hours) => Math.Abs(Math.Sin(hours/Length*2*Math.PI))>=.95;
        // Flow: from -1 to 1, above zero the sea comes in. Even: without tide it is always the same, and always a little of everything.
        internal static float Flow(double hours,double month) => (float)(-Math.Sin(hours/Length*2*Math.PI)*(.92+.08*Math.Cos(hours/month*4*Math.PI)));
        internal static long Turn(double hours) => (long)Math.Floor(hours/(Length/2)); // Counts each coming and each going.
    }

    // What is known of one kind of fish. Full: the weight of a grown one in kg. Cold, Warm: where it lives. Hunts: it eats other fish.
    internal sealed record FishKind(string Code,float Full,float Cold,float Warm,bool Hunts=false);

    // Fish of one kind and about the same age. Nobody counts them one by one.
    internal sealed class Shoal
    {
        internal FishKind Kind; internal double Count; internal float Mass, Health=1, Born; // Born: how many generations of theirs were born in the pond.
        internal string Stage => Mass<Kind.Full*.06f ? "fry" : Mass<Kind.Full*Adult ? "young" : Mass<Kind.Full*.9f ? "grown" : "large";
        internal double Weight => Count*Mass;
        internal const float Adult=.6f;
        internal bool Catchable => Mass>=Kind.Full*Adult && Count>=.5; // Whoever harvests lets the small ones go.
    }

    // What a pond is like, and what the weather does to it. Slot: 0 narrow, 1 standard, 2 wide.
    internal readonly record struct PondShape(int Volume,int Floor,float Mean,int Deepest,float Seep,int Slot=1,int Gates=1);
    internal readonly record struct PondWeather(float Flow,float Air,float Sea,float Light); // Light: 0 to 1 at this hour. Sea: how warm the sea is.
    internal sealed record PondRates(float Fry=1,float Growth=1,float Algae=1,float Harvest=1,float Clogging=1);

    // #699. The life in one pond. The same hours always give the same result, whether they are worked out one by one or after a long time.
    internal sealed class PondLife
    {
        internal const int Schema=1, Untended=90; // After more days than this without anybody it does not go on any further.
        static readonly float[] Open={.5f,1,1.7f}, Through={.04f,.12f,.5f}; // How much water a gate lets through, and the weight of the largest fish that gets out, for each width of the slots.
        internal const float PerGate=40, PerLeak=.5f; // Cubic metres in an hour.

        internal float Oxygen=.9f, Waste=.3f, Algae=-1, Clog, Warmth=float.NaN; // Algae in kg. Waste: 1 is a pond that begins to smell.
        internal float Felt { get; private set; }=float.NaN; // How warm it is where they stand.
        internal double At=double.NaN; internal List<Shoal> Shoals=new();
        internal double Coming; internal int Came; internal long Turn; internal int Taken; internal double Catches;
        internal bool Iced => Warmth<-.5f;
        internal double Weight => Shoals.Sum(s=>s.Weight);
        internal double Count => Shoals.Sum(s=>s.Count);

        internal static float Exchange(PondShape p,float flow,float clog,bool iced) =>
            Math.Min(.3f,(iced ? 0 : PerGate*Open[p.Slot]*p.Gates*Math.Abs(flow)*(1-clog)+PerLeak*p.Seep*(.3f+.7f*Math.Abs(flow)))/Math.Max(1,p.Volume)+(iced ? PerLeak*p.Seep*.3f/Math.Max(1,p.Volume) : 0));
        // How well a kind of fish lives at this warmth: 1 where it is at home, 0 eight degrees beyond.
        static float Suits(FishKind k,float warmth) => Math.Clamp(1-Math.Max(k.Cold-warmth,warmth-k.Warm)/8,0,1);
        // A deep place stays closer to the warmth of the sea. That is an invention for the game, too: the old ponds had none.
        internal float Refuge(PondShape p,float sea) { float deep=Math.Clamp((p.Deepest-2)/4f,0,.8f); return Warmth*(1-deep)+Math.Max(sea,2)*deep; }

        internal void Step(PondShape p,PondWeather w,IReadOnlyList<FishKind> kinds,float hours,PondRates rates)
        {
            float day=hours/24;
            if (float.IsNaN(Warmth)) Warmth=(w.Air+w.Sea)/2;
            if (Algae<0) Algae=p.Floor*.05f;
            bool iced=Iced; float fresh=Exchange(p,w.Flow,Clog,iced), much=1-MathF.Exp(-fresh*hours);
            // Shallow water follows the air, deep water takes its time, and the sea evens it out.
            Warmth+=(w.Air-Warmth)*(1-MathF.Exp(-day/(.4f+.5f*p.Mean))); Warmth+=(w.Sea-Warmth)*much*.6f;
            float felt=Felt=Refuge(p,w.Sea);

            double weight=Weight; float crowd=(float)(weight/Math.Max(1,p.Volume));
            float live=Math.Clamp((Warmth+2)/14,.05f,1), light=w.Light*MathF.Exp(-.15f*p.Mean)*(iced ? .5f : 1);
            float most=Math.Max(1,p.Floor*.5f*rates.Algae*MathF.Exp(-.15f*p.Mean)*Waste/(Waste+.3f));

            // Who eats what. The less there is, the harder it is to find.
            float awake=Math.Clamp((felt+2)/14,.08f,1); // In the cold they hardly move, and hardly need anything.
            float Wants(Shoal s) => awake*(.37f*MathF.Pow(s.Mass,2/3f)*Math.Clamp(1.2f-s.Mass/s.Kind.Full,0,1)*rates.Growth+.02f*s.Mass)*Suits(s.Kind,felt);
            double wanted=Shoals.Where(s=>!s.Kind.Hunts).Sum(s=>s.Count*Wants(s)), there=Algae*(1-MathF.Exp(-.6f*Algae/(Algae+most*.5f)*day)), eaten=Math.Min(there,wanted*day);
            float share=wanted<=0 ? 1 : (float)Math.Min(1,there/(wanted*day));
            Algae=Math.Clamp(Algae-(float)eaten,0,most*2);
            // Two thirds of the light of a whole day fall into its middle. So a step in full light grows more than one at dusk, and none at night.
            Algae+=Algae*(1-MathF.Exp(-2.6f*light*live*day))*Math.Max(-1,1-Algae/most)+p.Floor*.004f*much;
            if (Algae>most) Algae-=(Algae-most)*(1-MathF.Exp(-.5f*day));

            float air=Oxygen; // One value after the other would favour whatever comes first.
            float gives=.8f*light*live*Math.Min(1,Algae/most), takes=1.75f*crowd*live+.12f*Waste*live;
            float back=fresh*24+(iced ? .02f : .15f);
            Oxygen=Math.Clamp(Toward(air,back,back+gives-takes,day),0,1);
            Waste=Math.Clamp(Toward(Waste,fresh*24+.05f,(fresh*24)*.3f+.8f*crowd*live+.01f,day),0,3);
            if (!iced) Clog=Math.Min(1,Clog+.03f*Math.Abs(w.Flow)*day*rates.Clogging*Open[p.Slot]);

            foreach (var s in Shoals)
            {
                float suits=Suits(s.Kind,felt), breath=Math.Clamp((Oxygen-.15f)/.35f,0,1), room=Math.Clamp(1.6f-crowd/.4f,.1f,1), want=Wants(s), got=(s.Kind.Hunts ? Hunted(s,want*.5f*day)*2 : want*day*share);
                float keep=.02f*s.Mass*suits*awake*day, gain=.35f*(got-keep)*(got>keep ? suits*breath*room*(1+.02f*Math.Min(5,s.Born)) : 1);
                s.Mass=Math.Clamp(s.Mass+gain,s.Kind.Full*.004f,s.Kind.Full*1.2f);
                float worse=(got<keep ? .06f*(1-got/keep) : 0)+(1-breath)*.5f+(suits<.4f ? (.4f-suits)*.4f : 0)+(p.Deepest<=2 && Warmth<-3 ? .35f : 0);
                s.Health=Math.Clamp(s.Health+(worse>0 ? -worse : .08f)*day,0,1);
                double lost=s.Count*(1-Math.Exp(-(.002+(s.Stage=="fry" ? .01 : 0)+Math.Max(0,.35-s.Health)*.6)*day));
                s.Count-=lost; Waste=Math.Min(3,Waste+(float)(lost*s.Mass/Math.Max(1,p.Volume))*.5f);
                // What fits through the slots goes out with the water.
                if (w.Flow<-.4f && !iced && s.Mass<Through[p.Slot]) s.Count*=Math.Exp(-.02*Open[p.Slot]*-w.Flow*(1-Clog)*hours);
                // Once in a while the grown ones have young of their own.
                if (s.Stage=="large" && s.Health>.6f && s.Count>=2 && Warmth>s.Kind.Cold+3 && crowd<.25f) Join(new Shoal {Kind=s.Kind,Count=s.Count*.02*day,Mass=s.Kind.Full*.01f,Born=s.Born+1},true);
            }
            // The young ones of the sea come in with the water, as long as there is room.
            if (w.Flow>.3f && !iced)
            {
                Coming+=6*rates.Fry*Open[p.Slot]*Math.Sqrt(p.Gates)*(w.Flow-.3f)/.7f*(1-Clog)*Math.Clamp(1-crowd/.3f,0,1)*Math.Clamp((Warmth+1)/8,0,1)*Math.Clamp(Oxygen*1.5f-.3f,0,1)*day*3;
                while (Coming>=1)
                {
                    Coming--; Came++;
                    var here=kinds.Where(k=>w.Sea>=k.Cold && w.Sea<=k.Warm && (!k.Hunts || p.Slot==2 && Came%80==0)).OrderBy(k=>k.Code,StringComparer.Ordinal).ToArray();
                    if (here.Length==0) break;
                    var kind=here[(int)((uint)(Came*2654435761)%(uint)here.Length)];
                    float size=(float)(Came*.618034%1); // Wide slots let larger ones in, too.
                    Join(new Shoal {Kind=kind,Count=1,Mass=Math.Min(kind.Full*.01f+Through[p.Slot]*.6f*size*size,kind.Full*.4f)},true);
                }
            }
            if (joined.Count>0) { foreach (var s in joined) Merge(s); joined.Clear(); }
            Shoals.RemoveAll(s=>s.Count<.05);
            At+=hours;
        }

        // Over a step the value goes to where gain and loss are even, however long the step is.
        static float Toward(float now,float loss,float gain,float days) { float even=gain/loss; return even+(now-even)*MathF.Exp(-loss*days); }

        // A hunter eats the smallest that it finds.
        float Hunted(Shoal hunter,float wants)
        {
            double need=wants*hunter.Count, got=0;
            foreach (var prey in Shoals.Where(s=>s!=hunter && s.Mass<hunter.Mass*.4f).OrderBy(s=>s.Mass))
            {
                double take=Math.Min(prey.Count*.5,(need-got)/prey.Mass); prey.Count-=take; got+=take*prey.Mass;
                if (got>=need) break;
            }
            return hunter.Count<=0 ? 0 : (float)(got/hunter.Count);
        }

        readonly List<Shoal> joined=new();
        void Join(Shoal s,bool later) { if (later) joined.Add(s); else Merge(s); }
        // Those of the same kind and nearly the same size swim together. A pond never has more than four shoals of one kind.
        void Merge(Shoal s)
        {
            var same=Shoals.Where(o=>o.Kind==s.Kind).OrderBy(o=>Math.Abs(MathF.Log(o.Mass/s.Mass))).ToArray();
            if (same.FirstOrDefault() is { } near && (same.Length>=4 || Math.Abs(MathF.Log(near.Mass/s.Mass))<.7f)) Mix(near,s); else Shoals.Add(s);
        }
        static void Mix(Shoal into,Shoal s)
        {
            double all=into.Count+s.Count; if (all<=0) return;
            into.Mass=(float)((into.Weight+s.Weight)/all); into.Health=(float)((into.Health*into.Count+s.Health*s.Count)/all); into.Born=(float)((into.Born*into.Count+s.Born*s.Count)/all); into.Count=all;
        }

        // #699. One catch at the gate. Luck: from 0 to 1. Every catch in the same tide makes the next one harder. Null when they get nothing.
        internal (FishKind Kind,float Mass)? Harvest(double hours,bool tide,double luck,PondRates rates,double pick)
        {
            if (Tide.Turn(hours)!=Turn) { Turn=Tide.Turn(hours); Taken=0; }
            var there=Shoals.Where(s=>s.Catchable).ToArray(); double all=there.Sum(s=>s.Count);
            if (all<1 || luck>Chance(hours,tide,all)*rates.Harvest) return null;
            double at=pick*there.Sum(s=>s.Count*s.Mass/s.Kind.Full); var got=there.First(s=>(at-=s.Count*s.Mass/s.Kind.Full)<0 || s==there[^1]); // The large ones are the easiest to hit.
            got.Count=Math.Max(0,got.Count-1); Taken++; Catches++;
            if (got.Count<.05) Shoals.Remove(got);
            return (got.Kind,got.Mass);
        }
        // While the water runs strongly they stand at the gate, whether it comes or goes.
        internal double Chance(double hours,bool tide,double grown) => Math.Min(1,grown/12)*(!tide ? .3 : Tide.Gather(hours) ? .9 : .12)*Math.Pow(.7,Tide.Turn(hours)==Turn ? Taken : 0);
        internal double Grown => Shoals.Where(s=>s.Catchable).Sum(s=>s.Count);
        // The best chance from now on until so many hours later, for somebody who thinks of going there.
        internal double Hope(double hours,double ahead,bool tide,PondRates rates) => Enumerable.Range(0,(int)(ahead*4)+1).Max(n=>Chance(hours+n/4.0,tide,Grown))*rates.Harvest;
        // Somebody has killed one of those that can be seen.
        internal void Killed(string kind)
        {
            var one=Shoals.Where(s=>s.Kind.Code==kind && s.Count>=.5).OrderByDescending(s=>s.Mass).FirstOrDefault(); if (one==null) return;
            one.Count=Math.Max(0,one.Count-1); Catches++; if (one.Count<.05) Shoals.Remove(one);
        }
        // #701. Part of the fish go out through a hole.
        internal void Flush(double part) { foreach (var s in Shoals) s.Count*=1-Math.Clamp(part,0,1); Shoals.RemoveAll(s=>s.Count<.05); }

        // What is wrong right now, the worst first.
        internal IEnumerable<string> Troubles(PondShape p)
        {
            if (Iced) yield return "ice";
            if (Oxygen<.35f || Waste>1.2f) yield return "stale";
            if (Clog>.6f) yield return "clogged";
            var most=Shoals.Where(s=>s.Count>=.5).ToArray(); double all=most.Sum(s=>s.Count);
            if (all>0 && !float.IsNaN(Felt))
            {
                if (most.Where(s=>Felt>s.Kind.Warm-1).Sum(s=>s.Count)>all/2) yield return "warm";
                else if (most.Where(s=>Felt<s.Kind.Cold+1).Sum(s=>s.Count)>all/2 && !Iced) yield return "cold";
            }
            if (Shoals.Count>0 && Shoals.Where(s=>s.Count>=.5).Select(s=>s.Health).DefaultIfEmpty(1).Average()<.5f) yield return Weight/Math.Max(1,p.Volume)>.3 ? "crowded" : "thin";
        }

        static string N(double v) => v.ToString("R",CultureInfo.InvariantCulture);
        internal string Store() => string.Join('|',new[] {string.Join(' ',Schema,N(At),N(Oxygen),N(Waste),N(Algae),N(Clog),N(Warmth),N(Coming),Came,Turn,Taken,N(Catches))}.Concat(Shoals.Select(s=>string.Join(' ',s.Kind.Code,N(s.Count),N(s.Mass),N(s.Health),N(s.Born)))));
        internal static PondLife Read(string text,IReadOnlyList<FishKind> kinds)
        {
            var life=new PondLife(); if (string.IsNullOrEmpty(text)) return life;
            var parts=text.Split('|'); var h=parts[0].Split(' '); double D(string s) => double.Parse(s,CultureInfo.InvariantCulture); float F(string s) => (float)D(s);
            if (h.Length<12 || h[0]!=Schema.ToString(CultureInfo.InvariantCulture)) return life;
            (life.At,life.Oxygen,life.Waste,life.Algae,life.Clog,life.Warmth)=(D(h[1]),F(h[2]),F(h[3]),F(h[4]),F(h[5]),F(h[6]));
            (life.Coming,life.Came,life.Turn,life.Taken,life.Catches)=(D(h[7]),int.Parse(h[8],CultureInfo.InvariantCulture),long.Parse(h[9],CultureInfo.InvariantCulture),int.Parse(h[10],CultureInfo.InvariantCulture),D(h[11]));
            // A kind that no longer exists, because its mod is gone, is left out.
            foreach (var s in parts.Skip(1).Select(x=>x.Split(' '))) if (s.Length==5 && kinds.FirstOrDefault(k=>k.Code==s[0]) is { } kind) life.Shoals.Add(new() {Kind=kind,Count=D(s[1]),Mass=F(s[2]),Health=F(s[3]),Born=F(s[4])});
            return life;
        }
    }
}
