using VillageSample;

// #365, #366. Which young animals somebody brings home, and how much hay goes into a trough.
static class HerdTests
{
    internal static void Run(Action<bool,string> check)
    {
        const string doe="deer-fallow-baby-female", buck="deer-fallow-baby-male";
        check(Herd.Kind(doe)=="deer-fallow" && Herd.Kind("deer-fallow-adult-male")=="deer-fallow" && Herd.Kind("sheep-bighorn-adult-female")=="sheep-bighorn","young and old ones are one kind");
        check(Herd.Kind("deer-elk-baby-male")!=Herd.Kind(doe),"two kinds of deer have no young together");
        check(Herd.Female(doe)==true && Herd.Female(buck)==false && Herd.Female("strange-baby")==null,"female, male, or nobody knows");
        check(Herd.Wants(Array.Empty<string>(),doe) && Herd.Wants(Array.Empty<string>(),buck),"anything is welcome in an empty pen");
        check(Herd.Wants(new[] {doe},doe) && !Herd.Wants(new[] {doe,doe},doe) && Herd.Wants(new[] {doe,doe},buck),"two females, and then a male");
        check(!Herd.Wants(new[] {buck},buck) && Herd.Wants(new[] {buck,doe},doe),"one male is enough");
        check(!Herd.Wants(new[] {"deer-fallow-adult-female","deer-fallow-adult-female"},doe),"they count when they are grown up");
        check(!Herd.Wants(new[] {doe},"goat-angora-baby-female"),"another kind stays outside");
        check(!Herd.Wants(Array.Empty<string>(),"strange-baby"),"nobody brings what could never have young");
        // #205. What a butcher may take.
        Herd.Head Of(string sex,double weight=10,bool kept=false,string kind="sheep-bighorn-adult") => new($"{kind}-{sex}",kept,weight);
        Herd.Head[] pair={Of("female"),Of("male"),Of("female")};
        check(Herd.Spare(pair,true)==-1 && Herd.Spare(Array.Empty<Herd.Head>(),true)==-1,"a male and two females stay, even when everybody is hungry");
        check(Herd.Spare(pair.Append(Of("male",8)).ToArray(),true)==1 && Herd.Spare(pair.Append(Of("male",12)).ToArray(),true)==3,"of two males the heavier one goes");
        check(Herd.Spare(pair.Append(Of("male")).ToArray(),false)==-1,"with enough to eat nobody touches a herd that still grows");
        var full=pair.Concat(Enumerable.Range(0,Herd.Most-3).Select(n=>Of("female",n))).ToArray();
        check(Herd.Spare(full,false)==0 && Herd.Spare(full.Append(Of("male",1)).ToArray(),false)==1,"a full pen gives one away, and males go first");
        check(Herd.Spare(pair.Append(Of("male",20,true)).ToArray(),true)==1 && Herd.Spare(pair.Append(Of("female",20,true)).ToArray(),true)==0,"one with a name or with young to come stays, and counts");
        check(Herd.Spare(pair.Concat(new[] {Of("male",3,false,"sheep-bighorn-baby"),Of("female",3,false,"sheep-bighorn-baby")}).ToArray(),true)==-1,"young ones grow up first, and do not count yet");
        check(Herd.Spare(pair.Append(new("wolf-eurasian-adult-male",false,30)).Append(new("goat-angora-adult-male",false,30)).ToArray(),true)==-1,"nobody eats a wolf, and the only one of another kind stays too");
        var dice=new Random(7); int wrong=0,taken=0;
        for (int n=0;n<3000;n++)
        {
            var herd=Enumerable.Range(0,dice.Next(1,13)).Select(_=>new Herd.Head((dice.Next(2)==0 ? "sheep-bighorn" : "goat-angora")+(dice.Next(4)==0 ? "-baby-" : "-adult-")+(dice.Next(2)==0 ? "male" : "female"),dice.Next(5)==0,dice.Next(1,30))).ToList();
            var before=herd.Where(h=>h.Path.Contains("-adult")).GroupBy(h=>h.Path).ToDictionary(g=>g.Key,g=>g.Count());
            for (int one;(one=Herd.Spare(herd,true))>=0;taken++) { if (herd[one].Kept || herd[one].Path.Contains("-baby")) wrong++; herd.RemoveAt(one); }
            foreach (var (path,count) in before) if (herd.Count(h=>h.Path==path)<Math.Min(count,path.EndsWith("female") ? Herd.Females : Herd.Males)) wrong++;
        }
        check(wrong==0 && taken>2000,$"3,000 herds: {taken} animals go, and no breeding pair is ever touched");
        const string pup="wolf-eurasian-baby-male", bitch="wolf-eurasian-baby-female";
        check(Pack.Pup(pup) && !Pack.Pup("wolf-eurasian-adult-male") && !Pack.Pup(doe) && !Pack.Pup(null),"only a pup can be raised");
        check(Pack.Wants(1,Array.Empty<string>(),pup) && !Pack.Wants(0,Array.Empty<string>(),pup),"nobody takes in a wolf where there is no guard");
        check(Pack.Wants(1,new[] {"tamewolf-adult-male"},bitch) && !Pack.Wants(1,new[] {"tamewolf-adult-male"},pup),"the second one makes a pair");
        check(!Pack.Wants(5,new[] {"tamewolf-adult-male","tamewolf-baby-female"},pup) && !Pack.Wants(5,new[] {"tamewolf-adult-male","tamewolf-baby-female"},bitch),"a pair has young itself");
        check(!Pack.Hurt(.4,false) && Pack.Hurt(.3,false) && Pack.Hurt(.7,true) && !Pack.Hurt(.8,true),"a hurt wolf comes back when it is nearly well");
        check(Pack.Most(0)==0 && Pack.Most(1)==3 && Pack.Most(4)==5,"one for each guard, and one that grows up");
        check(Pack.Most(1,1)==3 && Pack.Most(2,3)==6 && Pack.Most(3,20)==8 && Pack.Most(12,20)==13 && Pack.Most(0,5)==0,"one for each home that would like one too, but no more than eight then");
        check(Pack.Leader(new[] {"b","a"},new[] {"h"},Array.Empty<string>())=="a" && Pack.Leader(new[] {"b","a"},new[] {"h"},new[] {"a"})=="b","each guard has one before anybody has one for company");
        check(Pack.Leader(new[] {"b","a"},new[] {"h","i"},new[] {"a","b"})=="h" && Pack.Leader(new[] {"b","a"},new[] {"h","i"},new[] {"a","b","h"})=="i" && Pack.Leader(new[] {"b","a"},new[] {"h"},new[] {"a","b","h"})=="a","then each home, and then a guard has two");
        check(Pack.Leader(Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())==null,"nobody is there");
        var homes=new[] {("p","m",false,false,2,0),("m","m",false,false,3,0),("q","n",false,false,2,2),("n","n",false,false,2,2),("s","s",false,false,2,0),("t","t",true,false,1,0),("u","u",false,false,4,0),("x","y",false,true,1,3),("y","y",true,false,4,3)};
        check(string.Join(",",Pack.Homes(homes))=="n,u,m,t","children first, one for each home, nobody who cannot bear animals, and alone only who likes them");
        check(Pack.Name(new[] {"Ash"},new Random(1)) is { Length: >1 } called && called!="Ash","no two of them have the same name");
        const string he="tamewolf-adult-male", she="tamewolf-adult-female";
        check(Pack.Spare(1,new[] {he,she})==-1 && Pack.Spare(3,new[] {he,she,he})==-1 && Pack.Spare(0,Array.Empty<string>())==-1,"they keep a pair, and one for each guard");
        check(Pack.Spare(1,new[] {he,she,he})==2 && Pack.Spare(1,new[] {she,he,she,he,she})==4,"of the kind that there is more of");
        check(TalkReplies.For("Animal breeder",false,true,_=>true,"breeder",false,false,wolf: true).Contains("wolf") && !TalkReplies.For("Animal breeder",false,true,_=>true,"breeder",false,false).Contains("wolf"),"somebody who has one to give can be asked for it");
        var note=new OrderNote("breeder",Guid.NewGuid().ToString("N"),"catch",new() {["patch"]=new(1,2,3,0),["store"]=new(9,2,3,0)},new())
            {Slots=Array.Empty<int>(),Carries=new[] {new Parcel("game:"+doe,1,"fallow deer fawn")},Whose=Shelf.Wild};
        check(OrderNote.Load(note.Save()) is { Catches: true, Mines: false } read && read.Job.Procedure=="catching" && read.Job.First=="catch","they go on after a restart");
        check(OrderNote.Load((note with {Whose=null,Stage="gather"}).Save()) is { Catches: false } cut && cut.Job.Procedure=="gathering","cutting grass is something else");
        check(OrderNote.Load((note with {Stage="deposit"}).Save()) is { Catches: true, Stage: "deposit" },"also with the animal in the crate");
    }
}
