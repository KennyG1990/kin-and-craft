using VillageSample;

// #170 and #171. Good and bad traits, and sleep that suits the person.
static class TraitTests
{
    internal static void Run(Action<bool,string> check,string list)
    {
        void Reject(string json,string message)
        {
            bool ok=false;
            try { TraitList.Read(json); } catch (InvalidDataException) { ok=true; }
            check(ok,message);
        }
        var traits=TraitList.Read(list);
        check(new Rest(22,8).At(23.5)==new Rest(23.5,8) && new Rest(22,6).At(24.5)==new Rest(24.5,6),"a bedtime can be changed, and the length of sleep stays");
        check(new Rest(22,8).At(.5)==new Rest(24.5,8) && new Rest(22,8).At(36)==new Rest(12,8) && new Rest(22,8).At(11.5)==new Rest(35.5,8),"every hour of the day can be a bedtime");
        check(new Rest(22,8).At(20.1)==new Rest(20,8) && new Rest(22,8).At(-1.5)==new Rest(22.5,8) && new Rest(22,8).At(double.NaN)==new Rest(22,8),"a bedtime is a quarter of an hour, and never nonsense");
        var apart=new[] {("quick","slow"),("hardworking","easygoing"),("shortsleeper","longsleeper"),("friendly","gruff"),("nightowl","earlyriser"),("earlyriser","slowstarter")};
        var people=Enumerable.Range(0,10000).Select(n=>"person-"+n).ToArray();
        var drawn=people.Select(p=>traits.Of(traits.Choose(p)).Traits).ToArray();
        check(drawn.All(d=>d.Length is >=2 and <=TraitList.Most && d.Distinct().Count()==d.Length),"10,000 villagers have two to four different traits");
        check(drawn.All(d=>d.Any(t=>t.Kind=="good") && d.Any(t=>t.Kind=="bad")),"each has a good and a bad trait");
        check(!drawn.Any(d=>apart.Any(a=>d.Any(t=>t.Code==a.Item1) && d.Any(t=>t.Code==a.Item2))),"no villager has traits that contradict each other");
        var often=traits.All.ToDictionary(t=>t.Code,t=>drawn.Count(d=>d.Contains(t)));
        check(often.Values.All(n=>n is >500 and <6000),"every trait turns up: "+string.Join(", ",often.Select(o=>o.Key+" "+o.Value)));
        check(drawn.Select(d=>d.Length).Distinct().Count()==3,"villagers have two, three or four traits");
        check(people.All(p=>traits.Choose(p)==traits.Choose(p)),"the same villager always draws the same traits");
        check(traits.All.All(t=>t.Walk!=1 || t.Work!=1 || t.Morning!=1 || t.Greet!=1 || t.Sleep!=null || t.Bedtime!=null),"every trait does something");

        check(traits.Of("").Traits.Length==0 && traits.Of(null).Walk==1 && traits.Of("quick,gone").Traits.Length==1,"an unknown or missing trait does no harm");
        check(Math.Abs(traits.Of("quick,hardworking").Walk-1.2)<1e-9 && Math.Abs(traits.Of("quick,hardworking").Work(5)-1.2)<1e-9,"a quick hard worker walks and works faster");
        var slow=traits.Of("slowstarter,easygoing");
        check(Math.Abs(slow.Work(.5)-.4)<1e-9 && Math.Abs(slow.Work(1)-.8)<1e-9 && Math.Abs(slow.Work(-1)-.8)<1e-9,"a slow starter is slow only in the first hour after waking");

        // Bedtimes, on a day of 24 hours and on a longer one.
        (long Night,double Wake) At(Rest r,double hour,double day=24) { long n=r.Night(hour,day,out var w); return (n,w); }
        var usual=new Rest(22,8);
        check(At(usual,21.9).Night==-1 && At(usual,22)==(0,30) && At(usual,29.9)==(0,30) && At(usual,30).Night==-1 && At(usual,46)==(1,54),"bed at ten, up at six");
        var owl=new Rest(25,8);
        check(At(owl,24.5).Night==-1 && At(owl,25)==(0,33) && At(owl,32.9)==(0,33) && At(owl,33).Night==-1 && At(owl,49)==(1,57),"a night owl goes to bed at one, and it is still the same night");
        check(At(owl,.5).Night==-1 && At(owl,1)==(-1,9),"the night before the first day has no number");
        check(At(usual,44,48)==(0,60) && At(usual,59,48)==(0,60) && At(usual,60,48).Night==-1,"a day of 48 hours keeps the same parts of the day");
        // Somebody has to be up at a certain hour.
        (long Night,double Wake) Up(Rest r,double hour,double up,double day=24) { long n=r.Night(hour,day,up,out var w); return (n,w); }
        check(Up(usual,23,30)==(0,30) && Up(usual,23,99)==(0,30) && Up(usual,29.9,30)==(0,30),"nobody gets up earlier than they have to");
        check(Up(usual,23,28)==(0,28) && Up(usual,27.9,28)==(0,28) && Up(usual,28,28).Night==-1 && Up(usual,29,28).Night==-1,"a night can be shorter");
        check(Up(usual,23,26)==(0,26) && Up(usual,23,25.9).Night==-1 && Up(usual,23,20).Night==-1,"for less than half a night they stay up");
        check(Up(usual,46,56,48)==(0,56) && Up(usual,46,51,48).Night==-1,"also on a day of 48 hours");
        var hours=people.Take(400).Select(p=>traits.Of("").Rest(p)).ToArray();
        check(hours.All(r=>r.Length==8 && r.Bedtime is >=21.5 and <=22.5) && hours.Select(r=>r.Bedtime).Distinct().Count()>50,"bedtimes differ a little between villagers");
        check(traits.Of("shortsleeper").Rest("a").Length==6 && traits.Of("longsleeper,nightowl").Rest("a") is {Length:10,Bedtime:>=24.5 and <=25.5},"sleep need and bedtime follow from traits");

        Reject("""{"traits":[{"code":"x","kind":"odd"}]}""","an unknown kind of trait is refused");
        Reject("""{"traits":[{"code":"x","kind":"good","walk":9}]}""","an impossible speed is refused");
        Reject("""{"traits":[{"code":"x","kind":"good","sleep":1}]}""","an hour of sleep is refused");
        Reject("""{"traits":[{"code":"x","kind":"good"}],"exclude":[["x","y"]]}""","an unknown excluded trait is refused");
    }
}
