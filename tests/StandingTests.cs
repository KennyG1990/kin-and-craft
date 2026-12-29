using System;
using System.Linq;

namespace VillageSample
{
    internal static class StandingTests
    {
        internal static void Run(Action<bool,string> check)
        {
            Merit M(string id,double days,int jobs=0,int homes=0,int foes=0,int saved=0,int raised=0) => new(id,id,days,jobs,homes,foes,saved,raised);
            check(Esteem.Of(M("a",0))=="new" && Esteem.Of(M("a",0,500,9,9,9,9))=="new","nobody is somebody on their first day, whatever they did");
            check(Esteem.Of(M("a",200))=="new","and only being there does nothing either");
            check(Esteem.Of(M("a",4,6))=="settled" && Esteem.Of(M("a",3.9,99))=="new" && Esteem.Of(M("a",4,5))=="new","after four days with some work they belong there");
            var life=Enumerable.Range(0,109).Select(d=>Esteem.Step(M("a",d,d*3))).ToArray();
            check(life.Zip(life.Skip(1)).All(p=>p.Second>=p.First) && life.Distinct().Count()==5 && life[27]==2 && life[108]==4,"somebody who works every day goes through all five steps in a year, and never falls");
            check(Esteem.Points(M("a",10,400))==30 && Esteem.Points(M("b",10,30))==30,"many small jobs count no more than three good ones a day");
            // Two who came on the same day.
            var pair=Esteem.Order(new[] {M("a",20,50),M("b",20,50,saved:1,foes:1)});
            check(pair[0].Person=="b","whoever saved somebody is ahead of those who came on the same day");
            check(Esteem.Order(new[] {M("late",27,81),M("early",108,324)})[0].Person=="early" && Esteem.Step(M("early",108,324))>Esteem.Step(M("late",27,81)),"the first ones stand higher than those who came a season ago");
            check(Esteem.Step(M("mother",16,24,raised:1))==2 && Esteem.Step(M("a",16,24))==1,"bringing up a child counts as much as work");
            check(Esteem.First(Array.Empty<Merit>())==null && Esteem.First(new[] {M("a",1,3)})==null && Esteem.First(new[] {M("a",1,3),M("b",5,9)}).Person=="b","in the first days there is nobody to ask");
            check(Esteem.Order(new[] {M("b",5,9),M("a",5,9)})[0].Person=="a" && Esteem.Order(new[] {M("a",5,9),M("b",5,9)})[0].Person=="a","two who are level always come in the same order");
            check(Esteem.Step(M("a",-3,5))==0 && Esteem.Points(M("a",-3,5))==0,"a calendar that was set back harms nobody");
        }
    }
}
