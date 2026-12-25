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
        check(TalkReplies.For("Animal breeder",false,true,true,"breeder",false,false,wolf: true).Contains("wolf") && !TalkReplies.For("Animal breeder",false,true,true,"breeder",false,false).Contains("wolf"),"somebody who has one to give can be asked for it");
        var note=new OrderNote("breeder",Guid.NewGuid().ToString("N"),"catch",new() {["patch"]=new(1,2,3,0),["store"]=new(9,2,3,0)},new())
            {Slots=Array.Empty<int>(),Carries=new[] {new Parcel("game:"+doe,1,"fallow deer fawn")},Whose=Shelf.Wild};
        check(OrderNote.Load(note.Save()) is { Catches: true, Mines: false } read && read.Job.Procedure=="catching" && read.Job.First=="catch","they go on after a restart");
        check(OrderNote.Load((note with {Whose=null,Stage="gather"}).Save()) is { Catches: false } cut && cut.Job.Procedure=="gathering","cutting grass is something else");
        check(OrderNote.Load((note with {Stage="deposit"}).Save()) is { Catches: true, Stage: "deposit" },"also with the animal in the crate");
    }
}
