using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

// #486. What a camp sows, and when. The numbers of the plants are those of the game, for months of nine days.
static class VegetableTests
{
    internal static void Run(Action<bool,string> require)
    {
        const double month=9; const int year=108;
        Garden.Crop turnip=new("turnip",0,.8*month,-5,27,24), carrot=new("carrot",2,1.03*month,-10,32,34.3f), onion=new("onion",1,1.54*month,-1,40,30), parsnip=new("parsnip",1,1.75*month,-10,32,17.5f), cabbage=new("cabbage",0,1.375*month,-5,35,36.67f);
        var all=new[] {cabbage,parsnip,turnip,onion,carrot};
        // Around this middle, coldest at the turn of the year, and eight degrees between night and noon.
        Func<int,(float,float)> Place(double middle,double swing) => d=>{ double m=middle-swing*Math.Cos(2*Math.PI*(d%year)/year); return ((float)(m-4),(float)(m+4)); };
        var mild=Place(9,12); var hot=Place(33,4); var north=Place(-14,12);

        string[] When(Garden.Crop c,Func<int,(float,float)> w) => Enumerable.Range(0,year).Where(d=>Garden.Ripens(c,d,w)).Select(d=>$"{d}").ToArray();
        foreach (var c in all)
        {
            var days=When(c,mild).Select(int.Parse).ToArray();
            require(days.Length>20 && days.All(d=>mild(d).Item2>=Garden.Mild),$"{c.Kind} gets ripe where the summer is warm, from day {days.FirstOrDefault()} to {days.LastOrDefault()}");
            require(days.All(d=>Enumerable.Range(d,(int)(c.Days*Garden.Slowed(c,Garden.Medium)/Garden.Wet)).All(n=>mild(n).Item1>c.Cold && mild(n).Item2<c.Heat)),$"no frost or heat gets at {c.Kind} before it is ripe");
            require(!Garden.Ripens(c,0,mild) && !Garden.Ripens(c,year-3,mild),$"nobody sows {c.Kind} in winter");
        }
        require(When(turnip,mild).Length>When(cabbage,mild).Length,"what is ripe soon can be sown for longer");
        require(When(turnip,hot).Length==0,"turnips do not grow in the heat");
        require(all.All(c=>When(c,north).Length==0),"nothing grows where it hardly thaws");

        // The game goes on by hours: less with each degree below ten, and slower the less the soil has.
        double Real(Garden.Crop c,int day,double soil,double wet)
        {
            double done=0; int hours=0;
            for (;done<1 && hours<24*200;hours++)
            {
                var (low,high)=mild(day+hours/24); double warm=low+(high-low)*(1-Math.Cos(2*Math.PI*(hours%24-3)/24))/2;
                done+=Math.Clamp(warm/10,0,1)*Garden.Pace(soil-c.Takes*done)*wet/(c.Days*24);
            }
            return hours/24.0;
        }
        double Until(Garden.Crop c,int day) { int d=day; while (mild(d).Item1>=c.Cold && d<day+300) d++; return d-day; }
        foreach (double soil in new[] {25,50,65.0}) foreach (var c in all)
        {
            var late=Enumerable.Range(0,year).Where(d=>Garden.Ripens(c,d,mild,soil) && Real(c,d,soil,.78)>Until(c,d)).ToArray();
            require(late.Length==0,$"in soil with {soil} of everything {c.Kind} is ripe before the frost on each day that they sow it: {string.Join(", ",late)}");
        }
        require(Enumerable.Range(0,year).Count(d=>Garden.Ripens(cabbage,d,mild,25))<Enumerable.Range(0,year).Count(d=>Garden.Ripens(cabbage,d,mild,65)),"in poor soil they have to begin earlier");
        require(Garden.Spares(9)==7 && Garden.Spares(2)==2 && Garden.Spares(3)==2 && Garden.Spares(0)==0,"some seeds stay in the chest, unless there are only a few");
        require(Garden.Sow(new[] {new float[] {5,50,50}},new[] {(turnip,9)},(c,has)=>has>20)[0]==null,"a bed that is worn out stays empty for a while");

        var brings=Garden.Brings(all,40,mild);
        require(brings.Length==2 && brings[0]==turnip && brings[1]==carrot,"they bring two kinds that are ripe soon and want something else from the soil: "+string.Join(", ",brings.Select(b=>b.Kind)));
        require(Garden.Brings(all,0,mild).Length==0 && Garden.Brings(all,40,north).Length==0,"nobody begins a garden in winter, or where nothing gets ripe");
        require(Garden.Brings(new[] {turnip,cabbage},40,mild) is { Length: 1 },"one kind is enough where there is no other");

        float[] fresh={50,50,50};
        var first=Garden.Sow(Enumerable.Repeat(fresh,14),new[] {(turnip,8),(carrot,8)});
        require(first.Count(c=>c==turnip)==7 && first.Count(c=>c==carrot)==7,"on fresh soil they sow as many of one as of the other");
        require(Garden.Sow(new[] {new float[] {10,50,50},new float[] {50,50,10}},new[] {(turnip,1),(carrot,9)}) is [var a,var b] && a==carrot && b==turnip,"what grew in a bed last does not come there again");
        require(Garden.Sow(Enumerable.Repeat(fresh,3),new[] {(turnip,1),(carrot,1)}) is [not null,not null,null],"without a seed the bed stays empty");
        require(Garden.Sow(Enumerable.Repeat(fresh,2),Array.Empty<(Garden.Crop,int)>()).All(c=>c==null),"no seeds at all");
        var draw=new Random(486); bool fair=true;
        for (int n=0;n<2000;n++)
        {
            var seeds=all.Select(c=>(Crop:c,Seeds:draw.Next(5))).ToArray(); int beds=draw.Next(1,15);
            var sown=Garden.Sow(Enumerable.Range(0,beds).Select(_=>new[] {draw.Next(60)*1f,draw.Next(60),draw.Next(60)}),seeds);
            fair&=sown.Length==beds && sown.Count(c=>c!=null)==Math.Min(beds,seeds.Sum(s=>s.Seeds)) && seeds.All(s=>sown.Count(c=>c==s.Crop)<=s.Seeds);
        }
        require(fair,"of 2,000 gardens every one gets as many seeds as there are, and not one more");
        require(Handwork.Of(Garden.Tool) is { Tool: null } hoe && hoe.From.Any(f=>f.Code=="stick") && Handwork.Of("hoehead-flint") is { Knaps: true },"a hoe is made by hand, out of flint and a stick");
    }
}
