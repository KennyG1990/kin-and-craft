using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using VillageSample;

// #699. Years in a pond, without the game.
static class PondLifeTests
{
    internal static readonly FishKind[] Kinds=
    {
        new("saltwater-bream-sea",1.6f,-7,27), new("saltwater-herring-atlantic",.7f,-19,14), new("saltwater-mackerel-atlantic",1,-13,18), new("saltwater-perch-pacific",.9f,-10,15),
        new("saltwater-pollock-alaska",1.8f,-11,11), new("saltwater-hake-silver",1.8f,6,32), new("saltwater-gurnard-cape",1.2f,4,24), new("saltwater-haddock-common",1.8f,-18,11),
        new("saltwater-snapper-red",6,15,40), new("saltwater-salmon-pink",5,-11,5), new("saltwater-barracuda-great",12,4,40,true), new("saltwater-wolf-bering",10,-20,6,true)
    };
    const double Month=9*24, Year=12*Month;
    // A place with a mean warmth, and how far summer and winter are from it. The year begins in January.
    static PondWeather Weather(double h,float mean,float swing,bool tide=true)
    {
        double year=-Math.Cos((h/Year)*2*Math.PI), day=-Math.Cos((h/24-.12)*2*Math.PI), sun=Math.Sin((h%24-6)/12*Math.PI);
        return new(tide ? Tide.Flow(h,Month) : (Tide.Turn(h)&1)==0 ? .6f : -.6f,(float)(mean+swing*year+4*day),(float)(mean+swing*.45*year),(float)Math.Max(0,sun));
    }
    sealed class Year_ { internal PondLife Life=new() {At=0}; internal int Caught; internal double Kilos; internal float Low=1; internal double Most; }

    static Year_ Live(PondShape shape,float mean,float swing,double years,int harvestsPerTide=0,float step=1,Action<double,PondLife> each=null,PondRates rates=null,double from=.25)
    {
        var y=new Year_(); y.Life.At=from*Year; rates??=new(); var luck=new Random(7); int tries=0; long turn=-1;
        for (double h=from*Year;h<(from+years)*Year;h+=step)
        {
            var w=Weather(h,mean,swing); y.Life.Step(shape,w,Kinds,step,rates);
            y.Low=Math.Min(y.Low,y.Life.Oxygen); y.Most=Math.Max(y.Most,y.Life.Weight);
            if (Tide.Turn(h)!=turn) { turn=Tide.Turn(h); tries=0; }
            if (Tide.Gather(h) && h%24 is >6 and <20 && tries++<harvestsPerTide && y.Life.Harvest(h,true,luck.NextDouble(),rates,luck.NextDouble()) is { } got) { y.Caught++; y.Kilos+=got.Mass; }
            y.Life.Clog=Math.Min(y.Life.Clog,.4f); // Somebody clears the gate now and then.
            each?.Invoke(h,y.Life);
        }
        return y;
    }

    internal static void Run(Action<bool,string> check)
    {
        // The tide.
        var flows=Enumerable.Range(0,2400).Select(i=>Tide.Flow(i*.1,Month)).ToArray();
        check(flows.Max() is >.9f and <=1 && flows.Min() is <-.9f and >=-1 && Math.Abs(flows.Average())<.02,"the sea comes and goes the same");
        double strong=Enumerable.Range(0,2400).Count(i=>Tide.Gather(i*.1))/100.0; check(strong is >2 and <6,$"for {strong:0.0} hours of ten days the fish gather each day");

        var mid=new PondShape(675,225,3,3,13,1);
        bool table=Environment.GetEnvironmentVariable("POND_TABLE")=="1";
        void Table(string what,PondShape s,float mean,float swing,int harvest,double years=2)
        {
            Console.WriteLine($"-- {what}"); double next=0;
            var y=Live(s,mean,swing,years,harvest,1,(h,l)=>{ if (h<next) return; next=h+Month; Console.WriteLine($"   month {h/Month,4:0} {l.Count,6:0} fish {l.Weight,6:0.0} kg  oxygen {l.Oxygen:0.00} waste {l.Waste:0.00} algae {l.Algae,5:0.0} warm {l.Warmth,5:0.0} health {l.Shoals.Select(x=>x.Health).DefaultIfEmpty(0).Average():0.00} {string.Join(" ",l.Shoals.OrderByDescending(x=>x.Weight).Take(4).Select(x=>$"{x.Kind.Code.Split('-')[1]} {x.Count:0}x{x.Mass:0.00}"))} {string.Join(",",l.Troubles(s))}"); });
            Console.WriteLine($"   caught {y.Caught}, one every {years*108/Math.Max(1,y.Caught):0.0} days, {y.Kilos/Math.Max(1,y.Caught):0.0} kg each");
        }
        if (table)
        {
            Table("middle pond, temperate, nobody harvests",mid,10,12,0); Table("the same with a harvest",mid,10,12,2);
            Table("sealed, clogged gate",mid with {Seep=.2f,Slot=0},10,12,0,1);
            Table("small and shallow, cold winter",new(120,60,2,2,8,1),4,16,1); Table("deep, cold winter",new(900,225,4,6,13,1),4,16,1);
            Table("warm coast",mid,22,6,2); Table("wide slots",mid with {Slot=2},10,12,1); Table("narrow slots",mid with {Slot=0},10,12,1); Table("large",new(3000,750,4,5,40,1,3),12,10,4);
        }
        Rest(check,mid);
    }

    static void Rest(Action<bool,string> check,PondShape mid)
    {
        // Whatever the pond and the place, nothing runs away over three years.
        string bad=null; int ponds=0;
        foreach (var shape in new[] {new PondShape(40,20,2,2,2,1),mid,mid with {Slot=2},mid with {Slot=0,Seep=0},new PondShape(6000,1000,6,8,60,1,3)}) foreach (var (mean,swing) in new[] {(-6f,14f),(8f,14f),(26f,4f)}) foreach (int harvest in new[] {0,3})
        {
            ponds++;
            Live(shape,mean,swing,3,harvest,2,(h,l)=>
            {
                if (bad==null && !(l.Oxygen is >=0 and <=1 && l.Waste is >=0 and <=3 && float.IsFinite(l.Algae) && l.Algae>=0 && double.IsFinite(l.Weight) && l.Weight<=shape.Volume*.7+3 && l.Shoals.Count<=60 && l.Shoals.All(s=>s.Count>0 && s.Mass>0 && s.Health is >=0 and <=1)))
                    bad=$"{shape} at {mean}: hour {h}, oxygen {l.Oxygen}, waste {l.Waste}, algae {l.Algae}, {l.Weight} kg in {l.Shoals.Count} shoals";
            });
        }
        check(bad==null,$"in {ponds} ponds everything stays within its bounds for three years {bad}");

        var normal=Live(mid,10,12,2,2); double days=216.0/Math.Max(1,normal.Caught);
        check(days is >.7 and <2.2 && normal.Kilos/normal.Caught>.6,$"a pond of 15 by 15 and depth 3 gives a grown fish every {days:0.0} days, {normal.Kilos/normal.Caught:0.0} kg each");
        double PerSize(PondShape s) { var y=Live(s,10,12,2,4); return y.Kilos/216/s.Floor; }
        double small=PerSize(new(300,100,3,3,9,1)), large=PerSize(new(2250,750,3,3,26,1,3)); check(small<large*4 && large<small*4,$"small and large ponds give about the same for their size ({small*1000:0.0} and {large*1000:0.0} g for each block a day)");

        // Fish come soon, and only when they can.
        var soon=new PondLife {At=Year*.3}; for (int h=0;h<5*24;h++) soon.Step(mid,Weather(Year*.3+h,10,12),Kinds,1,new());
        check(soon.Count>=5,$"after five days {soon.Count:0} young fish are in it");
        var ice=new PondLife {At=0,Warmth=-3}; for (int h=0;h<5*24;h++) ice.Step(mid,Weather(h,-12,6),Kinds,1,new());
        check(ice.Count==0 && ice.Iced && ice.Troubles(mid).First()=="ice","through ice nobody comes in");

        // Stale water, and what helps.
        PondLife Full(double count,double at=Year*.5) { var l=new PondLife {At=at,Warmth=18}; l.Shoals.Add(new() {Kind=Kinds[0],Count=count,Mass=1}); return l; }
        var stale=Full(120); stale.Clog=1; for (int h=0;h<12*24;h++) { stale.Step(mid with {Seep=.2f},Weather(stale.At,10,12),Kinds,1,new()); stale.Clog=1; }
        check(stale.Troubles(mid).Contains("stale") && stale.Troubles(mid).Contains("clogged"),$"a sealed pond with a clogged gate goes stale (oxygen {stale.Oxygen:0.00}, waste {stale.Waste:0.00}, {stale.Count:0} fish)");
        double left=stale.Count; stale.Clog=0; for (int h=0;h<6*24;h++) stale.Step(mid,Weather(stale.At,10,12),Kinds,1,new());
        check(!stale.Troubles(mid).Contains("stale") && left>5,$"cleared, it is fresh again after six days (oxygen {stale.Oxygen:0.00})");
        var leaky=Full(120); for (int h=0;h<12*24;h++) { leaky.Step(mid,Weather(leaky.At,10,12),Kinds,1,new()); leaky.Clog=1; }
        check(leaky.Oxygen>stale.Oxygen*.5 && !leaky.Troubles(mid).Contains("stale"),$"with the same clogged gate a wall that leaks keeps it alive (oxygen {leaky.Oxygen:0.00})");

        // Too many fish.
        var many=Full(400); bool said=false; for (int h=0;h<54*24;h++) { many.Step(mid,Weather(many.At,10,12),Kinds,1,new()); many.Clog=Math.Min(many.Clog,.3f); said|=many.Troubles(mid).Any(t=>t is "crowded" or "stale"); }
        check(said && many.Weight is >40 and <230,$"four hundred fish are too many, and the pond says so. After half a year there are {many.Weight:0} kg");

        // Winter: a deep middle is what counts.
        double After(PondShape s) { var l=Full(20,Year*.8); for (int h=0;h<(int)(Year*.4);h++) l.Step(s,Weather(l.At,2,18),Kinds,1,new()); return l.Shoals.Where(x=>x.Mass>.5).Sum(x=>x.Count); }
        double shallow=After(new(450,225,2,2,13,1)), deep=After(new(700,225,3,7,13,1));
        check(shallow<4 && deep>12,$"of 20 fish {shallow:0} live through a hard winter in shallow water, and {deep:0} with a deep middle");

        // One long absence and many short ones come to the same.
        PondLife Far(float step) { var l=new PondLife {At=Year*.25}; while (l.At<Year*.25+40*24-.001) l.Step(mid,Weather(l.At+step/2,10,12),Kinds,step,new()); return l; }
        var fine=Far(1/6f); var hour=Far(1); var two=Far(2);
        check(Math.Abs(hour.Weight/fine.Weight-1)<.12 && Math.Abs(two.Weight/fine.Weight-1)<.2,$"steps of ten minutes, one hour and two hours end alike ({fine.Weight:0.0}, {hour.Weight:0.0}, {two.Weight:0.0} kg)");

        // A storm.
        {
            PondStorm.Way W(int n,string states,float hold) => new(states.Select((_,k)=>(n,0,k)).ToArray(),states,hold);
            check(PondStorm.Strength(.6)==0 && PondStorm.Strength(1) is >.6f and <1 && PondStorm.Strength(2)==1,"a strong breeze does nothing, a storm does");
            check(PondStorm.Hit(new[] {W(0,"w",1),W(1,"o",.1f)},1,0,.999)?.At==(0,0,0) && PondStorm.Hit(new[] {W(1,"o",1)},1,0,.5)==null,"a block of somebody else never breaks");
            check(PondStorm.Hit(new[] {W(0,"www",4)},1,0,.5) is ((0,0,2),false) && PondStorm.Hit(new[] {W(0,"wcc",1)},1,0,.5) is ((0,0,0),false) && PondStorm.Hit(new[] {W(0,"cc",1)},1,0,.5) is ((0,0,1),true),"it cracks from the side of the sea, and breaks only what is cracked all through");
            (int Cracks,int Breaks,int Open) Weather_(string thick,float each,int storms,int seed)
            {
                var luck=new Random(seed); var states=Enumerable.Repeat(thick,30).ToArray(); int cracks=0, breaks=0;
                for (int h=0;h<storms*10;h++)
                {
                    var ways=states.Select((s,n)=>new PondStorm.Way(s.Select((_,k)=>(n,0,k)).ToArray(),s,s.Sum(c=>c=='w' ? each : each/3))).Where(w=>w.Blocks.Length>0).ToArray();
                    if (PondStorm.Hit(ways,.7f,luck.NextDouble(),luck.NextDouble()) is not { } hit) continue;
                    var s=states[hit.At.X].ToCharArray(); if (hit.Breaks) { breaks++; states[hit.At.X]=new string(s)[..^1]; } else { cracks++; s[hit.At.Z]='c'; states[hit.At.X]=new string(s); }
                }
                return (cracks,breaks,states.Count(s=>s==""));
            }
            var thin=Enumerable.Range(0,200).Select(n=>Weather_("w",1,1,n)).ToArray(); var thick=Enumerable.Range(0,200).Select(n=>Weather_("www",4/3f,1,n)).ToArray();
            double c1=thin.Average(t=>t.Cracks), b1=thin.Average(t=>t.Open), c3=thick.Average(t=>t.Cracks), b3=thick.Average(t=>t.Open);
            check(c1 is >1 and <6 && b1<1.2 && c3<c1/2 && b3==0,$"one storm of ten hours cracks {c1:0.0} blocks of a thin wall and leaves {b1:0.0} holes, and with a thick wall {c3:0.0} and {b3:0.0}");
            var hot=Full(20); for (int h=0;h<10*24;h++) hot.Step(mid,new(0,34,31,.3f),Kinds,1,new()); check(hot.Troubles(mid).Contains("warm"),"the pond says when it is too warm for them");
        }

        // Harvest.
        double gather=Enumerable.Range(0,200).Select(i=>i*.1).First(Tide.Gather); var rich=Full(60); int first=0, later=0;
        for (int run=0;run<200;run++) { var l=Full(60); var luck=new Random(run); for (int i=0;i<12;i++) if (l.Harvest(gather,true,luck.NextDouble(),new(),luck.NextDouble())!=null) { if (i<6) first++; else later++; } }
        check(first>later*2 && later>0,$"in one tide the first six tries bring {first/200.0:0.0} fish and the next six {later/200.0:0.0}");
        double slack=Enumerable.Range(0,200).Select(i=>i*.1).First(h=>!Tide.Gather(h)); check(rich.Chance(slack,true,60)<rich.Chance(gather,true,60)/4,"between the tides it is hard to catch one");
        var young=new PondLife(); young.Shoals.Add(new() {Kind=Kinds[0],Count=50,Mass=.2f}); check(young.Harvest(gather,true,0,new(),.5)==null && young.Count==50,"young fish stay in the pond");
        rich.Killed(Kinds[0].Code); check(rich.Count==59,"one that somebody kills is missing"); rich.Flush(.25); check(Math.Abs(rich.Count-44.25)<.01,"a breach costs a part of them");

        // Over a restart.
        var before=normal.Life; var after=PondLife.Read(before.Store(),Kinds);
        check(after.Store()==before.Store() && after.Shoals.Count==before.Shoals.Count,"a stored pond is the same pond");
        for (int h=0;h<48;h++) { var w=Weather(before.At,10,12); before.Step(mid,w,Kinds,1,new()); after.Step(mid,w,Kinds,1,new()); } check(after.Store()==before.Store(),"and lives on in the same way");
        check(PondLife.Read(before.Store(),Kinds.Take(1).ToArray()).Shoals.All(s=>s.Kind==Kinds[0]) && PondLife.Read("9 what",Kinds).Shoals.Count==0,"a kind of fish that is gone, or a text from another version, does no harm");

        var timed=Full(60); for (int i=0;i<1000;i++) timed.Step(mid,Weather(timed.At,10,12),Kinds,1,new()); var watch=Stopwatch.StartNew(); for (int i=0;i<2000;i++) timed.Step(mid,Weather(timed.At,10,12),Kinds,1,new()); double each=watch.Elapsed.TotalMilliseconds/2000;
        check(each<.1,$"one step of one pond takes {each:0.0000} ms");
    }
}
