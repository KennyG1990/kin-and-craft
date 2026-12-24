using VillageSample;

// #286. What can be asked for on a hiring board, who comes for it, and how long that takes.
static class HiringBoardTests
{
    internal static void Run(Action<bool,string> check,string json)
    {
        var list=TraitList.Read(json);
        var crowd=new Crowd(list);
        Posting Ask(string duty="",string sex="",string must="",string never="",int count=1) =>
            Posting.Read(new(null,duty,sex,must.Split(',',StringSplitOptions.RemoveEmptyEntries),never.Split(',',StringSplitOptions.RemoveEmptyEntries),count),list);

        var owl=Ask("smith","woman","nightowl");
        check(owl is { Duty: "smith", Sex: "woman", Count: 1, Ready: 0, Applicant: null } && owl.Id.Length==32,"a woman who is a smith and a night owl");
        check(Ask() is { Duty: "", Sex: "" },"anybody at all");
        check(Ask(must:"nightowl,quick").Must.SequenceEqual(Ask(must:"quick,nightowl").Must),"the order in which somebody picks does not matter");
        check(Ask("soldier")==null && Ask("mill")==null && Ask(sex:"cat")==null && Ask(must:"rich")==null && Ask(count:0)==null && Ask(count:6)==null && Ask(never:"quick,slow,gruff,friendly,nightowl")==null,"only what is on the lists");
        check(Ask(must:"quick",never:"quick")==null && Ask(must:"quick,quick")==null && Posting.Read(null,list)==null && Posting.Read(new(null,null,"",null,null,1),list)==null,"nothing that makes no sense, whoever sent it");
        var sly=Posting.Read(new("mine","cook","",Array.Empty<string>(),Array.Empty<string>(),2,-5,"somebody"),list);
        check(sly.Id!="mine" && sly.Ready==0 && sly.Applicant==null,"a window cannot say when somebody comes, or who");

        // Every trait can be asked for and ruled out, also those that a later list adds.
        foreach (var t in list.All)
        {
            check(crowd.Hours(Ask(must:t.Code)) is >2 and <=48,$"somebody is {t.Code}, in {crowd.Hours(Ask(must:t.Code)):0.0} hours");
            check(crowd.Hours(Ask(never:t.Code)) is >2 and <12,$"somebody is not {t.Code}");
        }
        check(crowd.Hours(Ask())==2 && crowd.Hours(Ask("smith"))==2,"a trade alone is quick");
        check(crowd.Hours(Ask("smith"))<crowd.Hours(Ask("smith","man")) && crowd.Hours(Ask("smith","man"))<crowd.Hours(Ask("smith","man","nightowl")) &&
            crowd.Hours(Ask("smith","man","nightowl"))<crowd.Hours(Ask("smith","man","nightowl,quick")),"the more a notice asks for, the longer it takes");
        check(double.IsInfinity(crowd.Hours(Ask(must:"quick,slow"))) && double.IsInfinity(crowd.Hours(Ask(never:string.Join(",",list.All.Where(t=>t.Kind=="good").Select(t=>t.Code).Take(4))))),"nobody is quick and slow, and nobody is without a good side");

        check(crowd.Knows(owl) && !crowd.Knows(Ask(must:"quick,slow")) && !crowd.Knows(owl with {Must=new[] {"singer"}}),"a notice for a trait that nobody has any more can be told apart");

        // Whoever comes is as the notice says, and drawn like everybody else.
        int drawn=0;
        foreach (var p in new[] {Ask(),Ask(must:"nightowl"),Ask(must:"quick,nightowl",never:"gruff"),Ask(must:"hardworking,gruff,nightowl")})
            for (int n=0;n<20;n++)
            {
                string who=crowd.Somebody(p,()=>"person-"+drawn++);
                check(who!=null && p.Fits(list.Choose(who).Split(',')),"whoever comes is as the notice says");
            }
        check(drawn<80*400,$"{drawn} drawn for 80");
        check(crowd.Somebody(Ask(must:"quick,slow"),()=>Guid.NewGuid().ToString("N"))==null,"nobody is made up for a notice that nobody fits");
        var waits=Enumerable.Range(0,300).Select(n=>crowd.Wait(owl,n)/crowd.Hours(owl)).ToArray();
        check(waits.All(w=>w is >=.7 and <=1.3) && waits.Distinct().Count()>250 && crowd.Wait(owl,4)==crowd.Wait(owl,4),"about as long as the board says");
    }
}
