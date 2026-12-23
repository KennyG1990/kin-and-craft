using VillageSample;

// #172. What the window of a villager says.
static class VillagerPageTests
{
    internal static void Run(Action<bool,string> check)
    {
        void Same(object found,object wanted,string message) => check(Equals(found,wanted),Equals(found,wanted) ? message : $"{message}. Expected {wanted}, found {found}");
        var page=new VillagerPage("Ivo","Forestry","Resting","I grew up near the woods.","","3, 4, 5","",
            new[] {("Quick","Walks faster than most.","I walk faster than most.")},new Rest(25,8),
            new (string,double?)[] {("I felled a pine",null),("I felled an oak.",30),("I felled a birch",49.5)});
        Same(page.Answer("doing",50,24),"Resting.","they say what they are doing");
        Same(page.Answer("work",50,24),"I have finished 3 jobs here. The last one: I felled a birch. That was today at 01:30.","they tell about their last work and when it was");
        Same((page with {Work=page.Work[..1]}).Answer("work",50,24),"I have finished one job here. I felled a pine.","without a time when none is known");
        Same((page with {Work=page.Work[..0]}).Answer("work",50,24),"I have not finished anything here yet.","a newcomer has not finished anything");
        Same(page.Answer("self",50,24),"I grew up near the woods. I walk faster than most.","they tell about themselves");
        Same(page.Answer("others",50,24),"I do not know anybody here well yet.","they do not make up an opinion");
        Same(page.Answer("sleep",50,24),"I go to bed at about 01:00 and get up at about 09:00.","they know their bedtime");
        Same(page.Answer("weather",50,24),"","an unknown question gets no answer");
        Same(string.Join(" | ",page.Memories(50,24).Select(m=>m.When+": "+m.Text)),
            "Today at 01:30: I felled a birch. | Yesterday at 06:00: I felled an oak. | Earlier: I felled a pine.","memories start with the latest");
        Same(VillagerPage.Ago(47.9,48.1,24),"yesterday at 23:54","a day ends at midnight");
        Same(VillagerPage.Ago(10,130,24),"5 days ago","older days are counted");
        Same(VillagerPage.Ago(50,60,48),"today at 01:00","a day of 48 hours still shows 24 on the clock");
        Same(VillagerPage.Clock(23.999),"00:00","a minute before midnight is not 24:00");
    }
}
