using System;
using System.Linq;
using VillageSample;

// #386, #472. When somebody eats, what they take, and how much food a camp lays by.
static class HungerTests
{
    static readonly Site Chest=new(0,0,0,0);
    static Food Berries(int count,double fresh=60) => new(Chest,"game:fruit-blueberry",count,80,fresh);
    static Food Bread(int count,double fresh=300) => new(Chest,"game:bread-spelt-perfect",count,300,fresh);

    internal static void Run(Action<bool,string> check)
    {
        // A day of work and a night's sleep.
        double evening=Hunger.After(Hunger.After(100,8,true),16,false);
        check(evening is >30 and <50,$"after a day somebody is hungry, but not badly ({evening})");
        check(Math.Abs((100-evening)*Hunger.Meal/100-Hunger.Daily)<20,"what they lay by for a day is what a day takes");
        check(Hunger.After(3,10,false)==0 && Hunger.Fed(90,300)==100,"it ends at nothing, and at full");
        check(Hunger.Pace(100)==1 && Hunger.Pace(Hunger.Low)==1 && Math.Abs(Hunger.Pace(0)-.8)<1e-9 && Hunger.Pace(20) is >.8 and <1,"hunger makes slower by a fifth at most, and kills nobody");

        check(Hunger.Due(18,20,40) && !Hunger.Due(12,20,40) && !Hunger.Due(18,1,40) && !Hunger.Due(18,20,99),"they eat in the evening, once");
        check(Hunger.Due(12,20,20) && !Hunger.Due(12,2,20),"whoever is very hungry does not wait for the evening, and does not eat all the time either");

        check(Hunger.Pick(Array.Empty<Food>(),20,3)==null && Hunger.Pick(new[] {Berries(0)},20,3)==null,"nobody goes to an empty chest");
        check(Hunger.Pick(new[] {Bread(4),Berries(20)},40,1) is { } first && first.What.Code.Contains("fruit") && first.Count==2,"what spoils first is eaten first, and no more than they need");
        check(Hunger.Pick(new[] {Bread(4),Berries(20),new Food(new(0,0,0,0),"game:claypot-blue-cooked",5,Hunger.Meal,500)},40,5) is { } warm && warm.What.Code.Contains("claypot") && warm.Count==1,"a stew is eaten before bread and berries, however long it keeps");
        check(Hunger.Pick(new[] {Berries(6)},0,5) is { } share && share.Count==1,"with little in the chest everybody gets some of it");
        check(Hunger.Pick(new[] {Berries(50)},0,1) is { } much && much.Count==3,"three berries fill somebody who had nothing");
        check(Hunger.Pick(new[] {Bread(1)},90,1) is { } one && one.Count==1,"nobody eats a part of a loaf");

        // Six people sit down one after the other, and all get something.
        var store=new[] {Berries(9)}; int left=9; var got=Enumerable.Range(0,6).Select(n=>{ int c=Hunger.Pick(new[] {store[0] with {Count=left}},30,6-n)?.Count ?? 0; left-=c; return c; }).ToArray();
        check(got.All(n=>n>0) && left>=0,$"nine berries for six people: {string.Join(", ",got)}");

        check(Hunger.Lacks(Array.Empty<Food>(),5)==2400 && Hunger.Lacks(new[] {Bread(10)},5)<=0,"a camp of five lays by food for three days: thirty berries, or eight loaves");
        // #529. Up to twelve any land will do. After that they look into the larder first.
        check(Hunger.Enough(Array.Empty<Food>(),0,12) && !Hunger.Enough(Array.Empty<Food>(),0,14),"twelve may be hungry for a while, and nobody comes to fourteen who have nothing");
        int need=(int)Math.Ceiling(14*Hunger.Daily*Hunger.Secure/Bread(1).Satiety);
        check(!Hunger.Enough(new[] {Bread(need-1)},0,14) && Hunger.Enough(new[] {Bread(need)},0,14) && Hunger.Enough(new[] {Bread(need-1)},Bread(1).Satiety,14),$"{need} loaves, or one less and a meal in the pot, are enough for fourteen");
        check(new[] {1,12,13,24,25}.Select(Hunger.Beds).SequenceEqual(new[] {1,1,2,2,3}),"a second garden with the thirteenth of them, and a third one with the twenty-fifth");
        check(Hunger.Fields(4,60)==1 && Hunger.Fields(12,0)==1 && Hunger.Fields(20,0)==2,"nobody has fewer fields than before");
        check(Hunger.Fields(12,60)==3 && Hunger.Fields(12,400)==3 && Hunger.Fields(20,60)==5,"with a long winter there are more, and at most three times as many");
        check(Find.For("fruit-blueberry") is { Eaten: true,Ripens: true } && Find.For("mushroom-fieldmushroom-normal") is { Eaten: true,Ripens: false } && Find.All.Where(f=>f.Eaten).All(f=>f.Lays==0),"berries and mushrooms are food, and nobody lays them by like stones");
    }
}
