using VillageSample;

// #546. A day of 24 hours that whoever manages a village paints for somebody.
static class TimetableTests
{
    internal static void Run(Action<bool,string> check)
    {
        const string worker="sssssswwwwwwlwwwwwllllss";
        var day=Timetable.Read(worker);
        check(day.Rest==new Rest(22,8) && day.Text==worker,"a painted day says when they go to bed and how long they sleep");
        check(day.At(5.99)==TimeFor.Sleep && day.At(6)==TimeFor.Work && day.At(12.5)==TimeFor.Leisure && day.At(24*70+18.2)==TimeFor.Leisure,"every hour has its use, on every day");
        check(day.At(6*2+.1,48)==TimeFor.Work && day.At(5.9*2,48)==TimeFor.Sleep,"a world with longer days keeps the same parts of the day");
        check(Enumerable.Range(0,96).All(n=>day.At(n/4.0)==TimeFor.Sleep==day.Rest.Night(240+n/4.0,24,out _)>=0),"the hours of sleep are the ones in which they are in bed");

        // Nobody can paint what is no day.
        check(new[] {null,"","ssss",worker+"s",worker.Replace('l','x'),new string('w',24),"ssswwwwwwwwwwwwwwwwwwwww","SSSSSSwwwwwwlwwwwwllllss"}.All(t=>Timetable.Read(t)==null),"half a day, unknown letters and a day without four hours of sleep do not count");
        check(Timetable.Read(new string('s',24)) is { } bed && bed.Rest==new Rest(24,24),"somebody can be sent to bed for the whole day");
        var twice=Timetable.Read("sssssswwwwwwssswwwllllss");
        check(twice.Text=="sssssswwwwwwlllwwwllllss" && twice.Rest==new Rest(22,8),"people sleep once a day, and a nap becomes free time");

        // Nobody begins what they cannot finish.
        check(day.Begins(6,24,1) && day.Begins(10.9,24,1) && !day.Begins(11.6,24,1) && day.Begins(11.4,24,1),"with half an hour more it still has to fit");
        check(!day.Begins(12.5,24,.25) && !day.Begins(20,24,.25) && !day.Begins(3,24,.25),"not in free hours and not at night");
        check(day.Begins(13.1,24,9) && !day.Begins(13.3,24,9),"whoever has less time than their work takes begins when the hour does");
        check(Timetable.Read("sssslllllllllllwllllllll") is { } one && one.Begins(15.1,24,4) && !one.Begins(15.6,24,4) && !one.Begins(16.1,24,4),"a single hour of work is used");
        check(Timetable.Read("aaaaaaaaaassssaaaaaaaaaa") is { } free && free.Begins(5,24,4) && free.Begins(23.9,24,4) && !free.Begins(8.6,24,4),"midnight does not end a stretch");

        // The buttons in the talk.
        check(day.Shift(1).Rest==new Rest(23,8) && day.Shift(-1).Rest==new Rest(21,8) && day.Shift(1).At(22.5)==TimeFor.Anything && day.Shift(1).At(6.5)==TimeFor.Sleep,"the night moves by an hour, and what it leaves is free");
        check(Enumerable.Range(0,24).Aggregate(day,(d,_)=>d.Shift(1)).Rest==day.Rest,"once around the clock it is the same night again");

        check(Timetable.Ready.All(r=>Timetable.Read(r.Day)?.Text==r.Day),"the days to choose from are days");
        check(Timetable.Read(Timetable.Ready.First(r=>r.Code=="night").Day).Rest==new Rest(31,8) && Timetable.Read(Timetable.Ready.First(r=>r.Code=="late").Day).Rest==new Rest(25,8),"the night watch sleeps in the morning");
        foreach (var own in new[] {new Rest(22,8),new Rest(25.4,6.5),new Rest(19.6,10),new Rest(35.5,9)})
            check(Timetable.Of(own) is var d && Math.Abs(Math.IEEERemainder(d.Rest.Bedtime-own.Bedtime,24))<=.5 && Math.Abs(d.Rest.Length-own.Length)<=.5 && Timetable.Read(d.Text)?.Text==d.Text && d.At(own.Bedtime-1.5)==TimeFor.Leisure,$"somebody who sleeps from {own.Bedtime} for {own.Length} hours sees that as their day");

        // The window marks whoever does something else than their hour is for.
        check(day.Strays(3,24,"Eating",false) && !day.Strays(3,24,"Sleeping",false) && !day.Strays(3,24,"Walking to bed",false) && !day.Strays(22.3,24,"Strolling",false) && day.Strays(22.6,24,"Strolling",false),"somebody who is up at night is marked, after half an hour");
        check(day.Strays(19,24,"Firing the pots",true) && !day.Strays(18.4,24,"Building the house",true) && !day.Strays(19,24,"Sitting by the fire",false),"work in free hours is marked, but not what was nearly done");
        check(day.Strays(9,24,"Sleeping",false) && !day.Strays(9,24,"Resting",false) && !day.Strays(3*2,48,"Sleeping",false) && day.Strays(3*2,48,"Eating",false),"whoever sleeps in working hours is marked, on a day of any length");

        // Days of one's own, and the one for newcomers.
        var none=SavedDays.None; var kept=none.Keep("  Market   day ",worker);
        check(kept?.All.Length==1 && kept.All[0]==new NamedDay("Market day",worker) && none.All.Length==0,"a day is saved under a tidy name");
        check(new[] {"","   ","<b>",new string('a',17),null}.All(n=>none.Keep(n,worker)==null) && none.Keep("Market","ssss")==null,"no name, a wrong one or half a day is not saved");
        var full=Enumerable.Range(1,SavedDays.Most).Aggregate(none,(d,n)=>d.Keep("Day "+n,worker)); string late=Timetable.Ready.First(r=>r.Code=="late").Day;
        check(full.All.Length==SavedDays.Most && full.Keep("One more",worker)==null,"a village keeps six of them");
        check(full.Keep("DAY 2",late) is { } other && other.All.Length==SavedDays.Most && other.All[1]==new NamedDay("DAY 2",late) && other.All[0].Day==worker,"the same name again changes the day in its place");
        check(full.Drop("day 3")?.All.Length==SavedDays.Most-1 && full.Drop("Nothing")==null,"a saved day can go again");
        check(none.Welcome(late).New==late && none.Welcome(late).Welcome("").New==null && none.Welcome("ssss")==null,"newcomers get a day or none, and never half of one");
        var again=SavedDays.Read(full.Welcome(late).Save());
        check(again.New==late && again.All.SequenceEqual(full.All) && SavedDays.Read(null)==none && SavedDays.Read(new byte[] {1,2,3})==none,"they are there after a restart, and rubbish is no day");
        check(SavedDays.Read(new SavedDays(new[] {new NamedDay("Good",worker),new NamedDay("Bad","xyz"),null},"xyz").Save()) is { New: null } part && part.All.Single().Name=="Good","what is spoilt is left out");

        check(Lasting.After(0,1)==1 && Lasting.After(1,3)>1.7 && Lasting.After(1,3)<2 && Lasting.After(2,100)<=4 && Lasting.After(.25,0)>=.25,"how long their work takes is learned from the last orders");
    }
}
