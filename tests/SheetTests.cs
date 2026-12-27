using VillageSample;

// #280. The character sheet that everybody brings along.
static class SheetTests
{
    internal static void Run(Action<bool,string> check)
    {
        var people=Enumerable.Range(0,10000).Select(n=>"person-"+n).ToArray();
        var duties=new[] {"builder","arborist","cook","potter","smith","baker","glass","breeder","farmer","butcher","mill","garden","weave","carpentry"};
        var drawn=people.Select((p,n)=>(Id:p,Duty:duties[n%duties.Length],Of:Sheet.Draw(p,duties[n%duties.Length]))).ToArray();
        string Own((string Id,string Duty,Sheet Of) d) => Sheet.Field(d.Duty);
        check(drawn.All(d=>Own(d)!=null && d.Of.Gift(Own(d))>=Sheet.Average),"10,000 people: nobody lacks a gift for their own trade");
        check(drawn.All(d=>d.Of.Gifts.Count==Sheet.Fields.Length && d.Of.Gifts.Values.Any(g=>g>=Sheet.Good) && d.Of.Gifts.Values.Any(g=>g<=Sheet.Poor)),"everybody is good at something and bad at something");
        int[] never=drawn.GroupBy(d=>d.Of.Gifts.Values.Count(g=>g==Sheet.Never)).OrderBy(g=>g.Key).Select(g=>g.Count()).ToArray();
        check(never.Length==3 && never[0]>5000 && never[2] is >500 and <1500,$"some can never learn one or two kinds of work: nothing {never[0]}, one {never[1]}, two {never[2]}");
        check(drawn.All(d=>d.Of.Likes!=d.Of.Hates && d.Of.Gift(d.Of.Likes)>=Sheet.Average),"what they like is something they can do, and nobody likes and hates the same");
        double hate=drawn.Count(d=>d.Of.Hates==Own(d))/10000d, like=drawn.Count(d=>d.Of.Likes==Own(d))/10000d;
        check(hate is >.03 and <.15 && like is >.6 and <.8,$"{like:P0} like their own trade best, and {hate:P0} hate it");
        foreach (var (name,of,count) in new (string,Func<Sheet,int>,int)[] {("wits",s=>s.Wits,3),("experience",s=>s.Hand,4),("beliefs",s=>Array.IndexOf(Sheet.Faiths,s.Faith),7)})
        {
            var often=Enumerable.Range(0,count).Select(v=>drawn.Count(d=>of(d.Of)==v)).ToArray();
            check(often.All(n=>n>500) && often.Sum()==10000,$"all kinds of {name} turn up: {string.Join(", ",often)}");
        }
        check(drawn.All(d=>Sheet.Draw(d.Id,d.Duty).Save()==d.Of.Save()),"the same person always draws the same sheet");
        check(drawn.All(d=>Sheet.Of(d.Of.Save())?.Save()==d.Of.Save()),"a kept sheet reads the same again");
        check(drawn.All(d=>Sheet.Shows(d.Id).SequenceEqual(d.Of.Shows())),"the hiring board knows what somebody will be like before they come");
        check(Sheet.Of("")==null && Sheet.Of(null)==null && Sheet.Of("9;1;;;;")==null && Sheet.Of("1;x;;;;")==null,"nonsense is no sheet");
        check(Sheet.Of("1;2;clay=4,gone=3,wood=9;clay;gone;gone") is {Wits:1,Hand:2,Likes:"clay",Hates:null,Faith:"none"} old && old.Gift("clay")==4 && old.Gift("wood")==Sheet.Average && old.Gift(null)==Sheet.Average,"a field or a belief that is gone does no harm");
        // How it shows in their work.
        var master=Sheet.Of("1;3;clay=4,animals=0;clay;;none"); var beginner=Sheet.Of("1;0;clay=2;clay;;none");
        check(Math.Abs(master.Trade("clay")-1.265)<1e-9 && Math.Abs(beginner.Trade("clay")-.85)<1e-9 && beginner.Trade(null)==.85,"a gifted master is half as fast again as a beginner");
        check(master.Help("animals")==.7 && master.Help("clay")==1.2 && master.Help(null)==1,"help with something else goes by the gift alone");
        check(drawn.All(d=>d.Of.Trade(Own(d)) is >=.8 and <=1.3 && Sheet.Fields.All(f=>d.Of.Help(f) is >=.7 and <=1.2)),"nobody is hopelessly slow, or impossibly fast");
        check(master.Shows().SequenceEqual(new[] {"hand-master","hand-skilled","faith-none"}),"who looks for somebody skilled takes a master too");
        check(Sheet.Marks.Distinct().Count()==Sheet.Marks.Length && Sheet.Marks.All(m=>drawn.Any(d=>d.Of.Shows().Contains(m))),"everything that a notice can ask for exists");
    }
}
