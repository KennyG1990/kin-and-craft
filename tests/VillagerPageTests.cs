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
        // #193. What can be said about living and working here.
        string Says(string trade,bool village,bool mine,string duty=null,bool joining=false,bool test=true,bool building=false,bool grows=false) =>
            string.Join(" ",TalkReplies.For(trade,test,village,_=>mine,duty,joining,building,grows));
        Same(Says("Baker",false,false),"begin","without a village they can found one");
        Same(Says("Weaver",false,false),"beginhome","somebody whose trade cannot stay may still live there");
        Same(Says("Baker",true,true),"work home","a stranger can be asked for work or only to live here");
        Same(Says("Baker",true,true,test:false),"home","no work that is still being tried out");
        Same(Says("Baker",true,true,"baker"),"order leave","somebody who works here");
        Same(Says("Builder",true,true,"builder"),"house leave","a builder is asked for a house");
        Same(Says("Builder",true,true,"builder",building:true),"progress stophouse leave","one house at a time");
        Same(Says("Builder",true,true,"builder",grows:true),"house room leave","a builder can add a room to a house");
        Same(Says("Builder",true,true,"builder",building:true,grows:true),"progress stophouse leave","but not while they build");
        Same(Says("Baker",true,true,"baker",grows:true),"order leave","and nobody else can");
        Same(Says("Baker",true,true,"baker",building:true),"order leave","a baker knows nothing about houses");
        Same(Says("Builder",true,false,"builder",building:true),"","nobody else stops the house");
        Same(Says("Baker",true,true,"home"),"leave","somebody who only lives here");
        Same(string.Join(" ",TalkReplies.For("Baker",true,true,_=>true,"baker",false,false,moves:true)),"order workplace leave","somebody with a workplace can be asked to work somewhere else");
        Same(string.Join(" ",TalkReplies.For("Baker",true,true,_=>false,"baker",false,false,moves:true)),"","but not by a stranger");
        // #548. What a player can say follows from their rights, one by one.
        string With(string trade,string duty,params Right[] rights) => string.Join(" ",TalkReplies.For(trade,true,true,r=>rights.Contains(r),duty,false,false,true,true,true));
        Same(With("Baker","baker",Right.Orders)+"|"+With("Baker","baker",Right.Places)+"|"+With("Baker","baker",Right.Dismiss)+"|"+With("Baker",null,Right.Hire),"order|workplace|leave|work home","each right brings its own words");
        Same(With("Builder","builder",Right.Build)+"|"+With("Animal breeder","breeder",Right.Wolves)+"|"+With("Builder","builder")+"|"+With("Baker",null,Right.Orders),"house room|wolf||","and none where it is missing");
        Same(Says("Baker",true,false)+Says("Baker",true,false,"baker"),"","the village of somebody else");
        Same(Says("Baker",true,true,null,true),"","while they move in");
        Same(TalkReplies.Offered("begin","Baker")+TalkReplies.Offered("home","Baker")+TalkReplies.Offered("order","Baker"),"bakerhome","what is offered");
        foreach (string duty in new[] {"mill","garden","smith","carpentry","weave","arborist","potter","glass","cook","baker","builder","breeder","farmer","butcher"})
            check(Duties.Role(duty)!=null && TalkReplies.Terms(duty,"right here").Contains("your "+Duties.Role(duty)+"."),"the terms name the work of a "+Duties.Role(duty));
        check(!TalkReplies.Terms("home","right here").Contains("work"),"a home without work");
        Same(TalkReplies.Side(.5,1),"right here","a bed beside the player");
        Same(TalkReplies.Side(-4,1)+", "+TalkReplies.Side(0,-3)+", "+TalkReplies.Side(2,6),"4 blocks west of you, 3 blocks north of you, 6 blocks south of you","where a bed is");
        var names=Enumerable.Range(0,300).Select(n=>TalkReplies.Name("world "+n)).ToArray();
        check(names.All(n=>n.Length<=30 && n.All(char.IsLetter)) && names.Distinct().Count()>60 && TalkReplies.Name("a")==TalkReplies.Name("a"),"names of villages");

        Same(page.Answer("doing",50,24),"Resting.","they say what they are doing");
        Same(page.Answer("work",50,24),"I have finished 3 jobs here. The last one: I felled a birch. That was today at 01:30.","they tell about their last work and when it was");
        Same((page with {Work=page.Work[..1]}).Answer("work",50,24),"I have finished one job here. I felled a pine.","without a time when none is known");
        Same((page with {Work=page.Work[..0]}).Answer("work",50,24),"I have not finished anything here yet.","a newcomer has not finished anything");
        // #279 and #280.
        var known=page with {Able="I know my trade. I like pottery best.",Faith="Trees remember everything.",Goal="There is a free bed."};
        Same(known.Answer("able",50,24)+" "+known.Answer("goal",50,24),"I know my trade. I like pottery best. There is a free bed.","what they are good at, and what the village needs");
        var pageWithNeeds=known with {Trade="Baker",Needs=TradeNeeds.Serialize(TradeNeeds.Catalog("Baker"))};
        check(pageWithNeeds.Answer("needs",50,24).Contains("clay oven",StringComparison.OrdinalIgnoreCase) && pageWithNeeds.Answer("needs",50,24).Contains("1 flour",StringComparison.OrdinalIgnoreCase),"asking about work needs names exact missing baker requirements");
        var parent=page with {Family="Bram and I are a couple. My child is Linden.",Worn="I am worn out for today."};
        Same(parent.Answer("others",50,24)+" / "+(parent with {Opinion="I like Pia"}).Answer("others",50,24),"Bram and I are a couple. My child is Linden. / Bram and I are a couple. My child is Linden. I like Pia.","their family comes first when they speak about others");
        Same(parent.Answer("doing",50,24),"Resting. I am worn out for today.","somebody without strength says so");
        Same(known.Answer("self",50,24),"I grew up near the woods. I walk faster than most. Trees remember everything.","what they believe in belongs to them");
        check(VillagerPage.Topics.All(t=>known.Answer(t.Code,50,24)!=""),"they have an answer to every question");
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
