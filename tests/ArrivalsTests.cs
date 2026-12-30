using System.Text.Json;
using VillageSample;

// #276. Who comes to a village to be hired, when, and where they come into sight.
static class ArrivalsTests
{
    // #918. How long nobody moves by themselves in a village from an earlier version, second by second.
    static void Earlier(Action<bool,string> check)
    {
        EarlierBeds Lived(params int?[] days) => days.Aggregate(new EarlierBeds(),(b,d)=>b.Next(d,false).Next(d,false));
        check(new EarlierBeds().Wait && Lived(7,8,9).Wait && !Lived(7,8,9,10).Wait,"they move on the fourth day of the founder");
        check(Lived(7,null,null,12,null,null,20).Wait && !Lived(7,null,12,20,null,31).Wait,"a day without the founder does not count");
        check(!Lived(7).Next(7,true).Wait && !new EarlierBeds().Next(null,true).Wait,"they move once the bed of the player is known");
        check(ReferenceEquals(EarlierBeds.None.Next(7,false),EarlierBeds.None) && !EarlierBeds.None.Wait,"nobody waits in a new village");
        var kept=JsonSerializer.Deserialize<EarlierBeds>(JsonSerializer.Serialize(Lived(7,8)));
        check(kept==Lived(7,8) && kept.Wait && !kept.Next(9,false).Next(10,false).Wait,"it goes on after a restart");
    }

    internal static void Run(Action<bool,string> check)
    {
        Earlier(check);
        const double day=24;
        // Hour by hour, as the village looks. Everybody who comes is hired after so many hours, or never.
        static (List<(double At,string Duty)> Came,Arrivals Now) Live(double from,double hours,int most,double hired,List<string> people)
        {
            var now=Arrivals.Begin(from);
            var came=new List<(double,string)>();
            for (double hour=from;hour<from+hours;hour+=.05)
            {
                foreach (var g in now.Waiting)
                    if (hour-g.Since>=hired) { people.Add(g.Duty); now=now.Without(g.Person,hour,day,people.Count); }
                    else if (Arrivals.Leaves(g,hour,day)) now=now.Without(g.Person,hour,day,people.Count);
                if (!now.Due(hour,day,people.Count+now.Waiting.Length,most)) continue;
                string duty=Arrivals.Lacks(people);
                now=now.Come(new(came.Count.ToString(),"Somebody",duty,hour));
                came.Add((hour,duty));
            }
            return (came,now);
        }

        var village=new List<string>();
        var (first,_)=Live(100*day+9,10*day,20,.5,village);
        check(first[0].At is >=100*day+10 and <100*day+10.2 && first[0].Duty=="builder","a builder comes an hour after the founding");
        check(string.Join(" ",first.Take(11).Select(c=>c.Duty))=="builder arborist cook guard breeder farmer potter smith baker butcher glass","every trade comes once before one comes again");
        check(first[3].At<100*day+20,"the first four come on the first day");
        check(first.Skip(4).Zip(first.Skip(5)).All(p=>p.Second.At-p.First.At is >=day and <1.7*day),"after that somebody comes about every day");
        check(first.All(c=>Arrivals.Light(c.At,day)),"nobody comes at night");
        check(first.Count is >=9 and <=14,$"{first.Count} came in ten days");

        var (evening,_)=Live(100*day+18.9,day,20,1e9,new());
        check(evening[0].At is >=101*day+6 and <101*day+6.2,"whoever would come in the dark comes in the morning");
        var (lone,left)=Live(100*day+9,20*day,20,1e9,new());
        check(lone.Count is >=5 and <=7 && lone.All(c=>c.Duty=="builder") && left.Waiting.Length<=1,"one waits at a time, for three days, and then somebody else comes");
        var small=new List<string>();
        Live(100*day+9,30*day,5,.5,small);
        check(small.Count==5,"nobody comes when there are as many as the server allows");
        check(!(Arrivals.Begin(0) with {Closed=true}).Due(5000,day,0,20) && Arrivals.Begin(0).Due(10,day,0,20),"nobody comes to a village that takes nobody");

        check(Arrivals.Begin(0).Come(new("a","Ada","cook",9,true)).Due(10,day,1,20) && !Arrivals.Begin(0).Come(new("a","Ada","cook",9)).Due(10,day,1,20),"whoever was sent away and cannot go yet keeps nobody else away");
        check(Arrivals.Lacks(new[] {"builder","cook","home","mill"})=="arborist" && Arrivals.Lacks(Arrivals.Trades.Append("builder"))=="arborist" && Arrivals.Lacks(Array.Empty<string>())=="builder","the trade that is missing comes first");
        check(new[] {"builder","arborist","cook","guard","potter","smith","baker","glass","breeder","farmer","butcher"}.All(d=>Posting.Sexes.All(sex=>Arrivals.Kind(d,sex)!=null) && Duties.Role(d)!=null && Duties.Stay(d) && Duties.CanOffer(char.ToUpper(d[0])+d[1..] is "Glass" ? "Glassmaker" : char.ToUpper(d[0])+d[1..],d,true) && (Duties.Specialist(d) || d=="guard")) && Arrivals.Kind("mill","man")==null,"everybody who comes has work here");
        // #528. In a camp the second builder and the second guard come before whoever has no place to work there yet.
        var camp=new List<string>();
        for (int i=0;i<13;i++) camp.Add(Arrivals.Lacks(camp,true));
        check(string.Join(" ",camp)=="builder arborist cook guard breeder farmer potter builder guard smith baker butcher glass","who comes to a camp: "+string.Join(" ",camp));
        var waits=Arrivals.Begin(0).Come(new("a","Ada","cook",10));
        check(ReferenceEquals(waits.Without("b",20,day,3),waits) && waits.Without("a",20,day,3).Next==22 && waits.Without("a",20,day,4).Next==44,"a small village gets the next one sooner");
        // #286. Whoever came because of a notice keeps nobody else away, and puts nobody off when they go.
        var noticed=(Arrivals.Begin(0) with {Next=30}).Come(new("n","Nora","smith",10,Noticed:true));
        // #438. The more beds stand empty, the sooner. One bed is worth what it was, and nobody comes every few minutes.
        check(new[] {(-2,24.0),(0,24),(1,24),(2,12),(3,8),(4,6),(9,6)}.All(c=>Arrivals.Within(c.Item1,day)==c.Item2),"how soon somebody comes to a camp with empty beds");
        check(noticed.Due(31,day,5,20) && noticed.Without("n",12,day,5).Next==30 && noticed.Without("n",40,day,5).Next==42,"a notice that nobody is hired for keeps nobody else away");
        // #406
        check(!Arrivals.Spare(1,0,1,false) && !Arrivals.Spare(3,0,3,false) && Arrivals.Spare(2,0,1,false) && Arrivals.Spare(1,0,0,false) && !Arrivals.Spare(0,0,0,false) && !Arrivals.Spare(2,1,1,false) && !Arrivals.Spare(1,1,0,false),"nobody new gets the bed that somebody of the camp waits for");
        check(Arrivals.Spare(0,0,2,true) && Arrivals.Spare(2,1,3,true) && !Arrivals.Spare(1,1,3,true),"a camp without a builder takes one, whoever still sleeps outside");
        check(!Arrivals.Leaves(new("a","Ada","cook",10),81,day) && Arrivals.Leaves(new("a","Ada","cook",10),82,day) && Arrivals.Leaves(new("a","Ada","cook",10,true),34,day),"whoever was sent away waits one day only");
        var again=JsonSerializer.Deserialize<Arrivals>(JsonSerializer.SerializeToUtf8Bytes(waits with {Closed=true}));
        check(again.Next==waits.Next && again.Closed && again.Waiting.SequenceEqual(waits.Waiting),"who waits is kept with the world");
        check((Arrivals.From(5,-2),Arrivals.From(-5,2),Arrivals.From(1,-9),Arrivals.From(1,9))==("east","west","north","south"),"they come from where a player would say");

        // A field of 101 x 101 with the village in the middle.
        var field=(from x in Enumerable.Range(-50,101) from z in Enumerable.Range(-50,101) select (Cell:new Cell(x,4,z),Steps:Math.Abs(x)+Math.Abs(z))).ToDictionary(c=>c.Cell,c=>c.Steps);
        var spots=Enumerable.Range(0,200).Select(seed=>Arrivals.Edge(field,_=>true,new[] {(0,-20)},seed).Value).ToArray();
        check(spots.All(c=>field[c] is >=24 and <=40),"somebody comes into sight at the edge");
        check(spots.All(c=>Math.Max(Math.Abs(c.X),Math.Abs(c.Z+20))>16),"not beside a player");
        check(spots.Distinct().Count()>60,"not always at the same place");
        check(Arrivals.Edge(field,c=>c.X==30 && c.Z==5,Array.Empty<(int,int)>(),7)==new Cell(30,4,5) && Arrivals.Edge(field,_=>false,Array.Empty<(int,int)>(),7)==null,"only where it is open and nobody else's land");
        var island=field.Where(c=>c.Value<=12).ToDictionary(c=>c.Key,c=>c.Value);
        check(Arrivals.Edge(island,_=>true,Array.Empty<(int,int)>(),7) is { } shore && island[shore]>=9 && Arrivals.Edge(field.Where(c=>c.Value<7).ToDictionary(c=>c.Key,c=>c.Value),_=>true,Array.Empty<(int,int)>(),7)==null,"on a small island at its shore, and in a hole nowhere");
    }
}
