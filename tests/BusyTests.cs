using VillageSample;

// #184, #186. Days of work that nobody ordered, and nights without an order.
static class BusyTests
{
    static string Id() => Guid.NewGuid().ToString("N");
    internal static async Task Run(Action<bool,string> check)
    {
        void Same<T>(T found,T wanted,string message) => check(Equals(found,wanted),Equals(found,wanted) ? message : $"{message}. Expected {wanted}, found {found}");
        var sim=await SpecialistTests.Hire("baker",Id());
        var terms=sim.Survey.Grant.Terms;
        int effort=Society.Actions.Effort("baker"), energy=sim.ConfirmedEnergy ?? 82;
        double hour=17;
        WorkSurvey At(double h) => sim.Survey with {Hour=h};
        // Null, or where they stopped.
        async Task<string> Work(string order,double h,string until=null)
        {
            string stage="gather";
            using var work=new Society.Actions(terms.World,terms.Person,"baker-"+order) {Survey=At(h)};
            while (stage!=until)
            {
                Step s;
                try { s=await work.NextBaker(order,stage); }
                catch (InvalidDataException) { return stage; }
                if (await work.Settle(s,true,4)!="completed") return "receipt";
                energy=work.ConfirmedEnergy ?? energy;
                if (s.Offer.Verb=="walk") continue;
                if (s.Offer.Verb=="deposit") return null;
                stage=Society.Actions.BakerOutput(stage);
            }
            return stage;
        }
        WorkSurvey Night(int n,double entered) => At(entered) with {Night=n,WakeAt=entered+8,
            Sites=sim.Survey.Sites.Where(s=>s.Name=="bed").ToArray()};
        Task<int> Slept(int n,double entered) => Society.ResidentClock.Slept(terms.World,terms.Person,Night(n,entered));

        int orders=0;
        for (int before=energy;energy>=effort;before=energy)
        {
            Same(await Work(Id(),hour),null,$"order {++orders} is finished with {before} energy");
            check(before-energy<=effort,$"it took {before-energy} energy, and at most {effort} was expected");
        }
        check(energy<effort,$"after {orders} orders they are too tired for another");
        int tired=energy;
        energy=await Slept(3,22);
        Same(energy,Math.Min(100,tired+90),"a night without an order gives new energy");
        Same(await Slept(3,22.5),energy,"the same night counts once");
        Same(await Work(Id(),32),null,"the next morning they work again");

        string open=Id();
        Same(await Work(open,33,"mix_dough"),"mix_dough","an order is under way");
        int during=energy;
        Same(await Slept(4,34),during,"with an open order the simulation sends them to bed itself");
        using (var late=new Society.Actions(terms.World,terms.Person,"baker-"+open) {Survey=At(34) with {Night=4,WakeAt=39}})
        {
            var s=await late.NextBaker(open,"mix_dough");
            Same(s.Target,"bed","and it still does");
            await late.Settle(s,true,4);
            s=await late.NextBaker(open,"mix_dough");
            Same(s.Offer.Verb,"rest","they sleep there");
            await late.Settle(s,true,8);
            Same(late.ConfirmedEnergy,Math.Min(100,during+90),"that night gives energy too");
        }
    }

    // A night that is interrupted, and what comes after it.
    internal static async Task Disturbed(Action<bool,string> check,int energy,string world=null)
    {
        void Same<T>(T found,T wanted,string message) => check(Equals(found,wanted),Equals(found,wanted) ? message : $"{message}. Expected {wanted}, found {found}");
        string order=Id();
        var sim=await SpecialistTests.Hire("baker",order,energy,world,world==null ? null : new Site(20,4,20,0));
        var terms=sim.Survey.Grant.Terms with {Ends=Proposal.Never};
        var bed=sim.Survey.Sites.Where(s=>s.Name=="bed").ToArray();
        WorkSurvey At(double h,int night=-1) => sim.Survey with {Grant=sim.Survey.Grant with {Terms=terms},Hour=h,Night=night,WakeAt=night<0 ? 0 : 24*night+30};
        // They walk to bed at night and are disturbed there.
        async Task Disturb(int night)
        {
            using var work=new Society.Actions(terms.World,terms.Person,"baker-"+order) {Survey=At(22,night)};
            var s=await work.NextBaker(order,"gather");
            Same(s.Target,"bed","at night they go to bed");
            if (s.Offer.Verb=="walk") { await work.Settle(s,true,4); s=await work.NextBaker(order,"gather"); }
            Same(s.Offer.Verb,"rest","and lie down");
            // The server ends while they sleep, and after that they do not.
            Same(await Society.ResidentClock.Reconcile(terms.World,terms.Person,Society.Actions.JobOf("baker",order),"gather",false,terms.Bed),Reconciled.Open,"their order is still open");
        }
        // Everybody shares one timeline. What somebody else does lets the simulation plan another sleep meanwhile (#307).
        int guests=0;
        async Task Neighbour()
        {
            string job=Id(), stage="gather";
            using var work=await SpecialistTests.Hire("baker",job,world:terms.World,bed:new Site(30+3*guests++,4,9,0));
            while (stage!=null)
            {
                var s=await work.NextBaker(job,stage);
                await work.Settle(s,true,40);
                if (s.Offer.Verb!="walk") stage=s.Offer.Verb=="deposit" ? null : Society.Actions.BakerOutput(stage);
            }
        }
        await Disturb(0);
        await Neighbour();
        using (var work=new Society.Actions(terms.World,terms.Person,"baker-"+order) {Survey=At(31)})
        {
            var s=await work.NextBaker(order,"gather");
            check(s.Target!="bed" && s.Offer.Verb!="rest","by day they go on with their work, and not to bed");
            await work.Settle(s,true,4);
        }
        await Disturb(1);
        await Neighbour();
        await Society.ResidentClock.Return(terms.World,terms.Person,Society.Actions.JobOf("baker","baker-"+order));
        int rested=await Society.ResidentClock.Slept(terms.World,terms.Person,At(46.5,1) with {Sites=bed});
        Same(rested,Math.Min(100,energy-8+90),"when the order is brought back they can still sleep that night");

        order=Id();
        await Disturb(2);
        await Neighbour();
        await Society.ResidentClock.Return(terms.World,terms.Person,Society.Actions.JobOf("baker","baker-"+order));
        var again=terms with {Ticket=Id(),Bed=new Site(20,4,9,0),Ends=Proposal.Never};
        var offer=await again.Consider("baker",80);
        Same(offer.Answer,"endorse","after a disturbed night they can agree to live here again");
    }

    // #497. Since Society Sim ab33c7f a promise to sleep that was taken back no longer keeps anybody from sleeping by themselves.
    // Whoever has little strength left after a disturbed night must still not lie down in the middle of the day.
    internal static async Task Weary(Action<bool,string> check)
    {
        foreach (int energy in new[] {30,24,20,18,14,11,9,8})
        {
            string order=Id();
            var sim=await SpecialistTests.Hire("baker",order,energy);
            var terms=sim.Survey.Grant.Terms with {Ends=Proposal.Never};
            WorkSurvey At(double h,int night=-1) => sim.Survey with {Grant=sim.Survey.Grant with {Terms=terms},Hour=h,Night=night,WakeAt=night<0 ? 0 : 24*night+30};
            using (var work=new Society.Actions(terms.World,terms.Person,"baker-"+order) {Survey=At(22,0)})
            {
                var s=await work.NextBaker(order,"gather");
                if (s.Offer.Verb=="walk") { await work.Settle(s,true,4); s=await work.NextBaker(order,"gather"); }
                await Society.ResidentClock.Reconcile(terms.World,terms.Person,Society.Actions.JobOf("baker",order),"gather",false,terms.Bed);
            }
            using (var work=new Society.Actions(terms.World,terms.Person,"baker-"+order) {Survey=At(31)})
            {
                string found; int n=0;
                try
                {
                    Step s;
                    do { s=await work.NextBaker(order,"gather"); if (s.Offer.Verb=="walk" && s.Target!="bed") await work.Settle(s,true,4); } while (s.Offer.Verb=="walk" && s.Target!="bed" && ++n<4);
                    found=s.Target=="bed" || s.Offer.Verb=="rest" ? "bed" : "work: "+s.Offer.Verb;
                }
                catch (System.IO.InvalidDataException e) { found="nothing: "+e.Message; }
                check(found.StartsWith("work"),$"with {energy} energy after a disturbed night they do not go to bed by day, but {found}");
            }
        }
    }

    // #502. Since Society Sim ab33c7f somebody whose order rests for a moment looks at places they have not seen for long. Between two
    // steps nobody knows whether the next station is free, so that moment comes whenever somebody else does something.
    internal static async Task Straight(Action<bool,string> check)
    {
        string order=Id(), stage="gather";
        using var work=await SpecialistTests.Hire("baker",order);
        var usual=work.Survey;
        int guests=0, walks=0; var astray=new List<string>();
        async Task Neighbour()
        {
            string job=Id();
            using var other=await SpecialistTests.Hire("baker",job,world:usual.Grant.Terms.World,bed:new Site(30+3*guests++,4,9,0));
            await other.Settle(await other.NextBaker(job,"gather"),true,4);
        }
        while (stage!="deposit")
        {
            string site=Society.Actions.JobOf("baker","baker-"+order).Operations.Single(o=>o.verb==stage).site;
            var s=await work.NextBaker(order,stage);
            bool walk=s.Offer.Verb=="walk";
            if (walk) { walks++; if (s.Target!=site) astray.Add($"to the {s.Target} and not the {site} for {stage}"); }
            await work.Settle(s,true,4);
            if (!walk) stage=Society.Actions.BakerOutput(stage);
            await Neighbour();
        }
        check(astray.Count==0,$"with others at work around them they walk {walks} times, each time to where the next step is: {string.Join(", ",astray)}");
        // The chest is full. They say so at once, and do not look at everything first.
        work.Survey=usual with {Full="The chest is full.",Sites=usual.Sites.Select(s=>s.Name=="store" ? s with {Accepting=false} : s).ToArray()};
        string said;
        try { var s=await work.NextBaker(order,"deposit"); said=s.Offer.Verb+" to the "+s.Target; }
        catch (InvalidDataException e) { said=e.Message; }
        check(said=="The chest is full.","when the chest is full they say so at once: "+said);
        using var later=new Society.Actions(usual.Grant.Terms.World,usual.Grant.Terms.Person,order) {Survey=usual};
        for (int n=0;n<3 && stage!=null;n++)
        {
            var s=await later.NextBaker(order,"deposit");
            await later.Settle(s,true,4);
            if (s.Offer.Verb=="deposit") stage=null;
        }
        check(stage==null,"and once there is room they deliver");
    }

    // The simulation keeps 32 promises for each person. Whoever comes back to a bed after more beds than that sleeps in it again.
    internal static async Task Beds(Action<bool,string> check)
    {
        var sim=await SpecialistTests.Hire("cook",Id());
        async Task<string> Sleeps(int bed,int night)
        {
            var at=new Site(20+3*bed,4,9,0);
            var grant=sim.Survey.Grant with {Terms=sim.Survey.Grant.Terms with {Bed=at,Ends=Proposal.Never}};
            var view=new WorkSurvey(grant,new[] {new WorkSite("bed",at,2,true,false)},24*night+22,night,24*night+30);
            try { await Society.ResidentClock.Slept(grant.Terms.World,grant.Terms.Person,view); return null; }
            catch (InvalidDataException e) { return $"bed {bed}: {e.Message}"; }
        }
        string wrong=null;
        for (int n=0;n<36 && wrong==null;n++) wrong=await Sleeps(n,n);
        check(wrong==null,"somebody sleeps in 36 beds, one after the other: "+wrong);
        foreach (int bed in new[] {0,1,35}) wrong??=await Sleeps(bed,40+bed);
        check(wrong==null,"and then in the first ones again: "+wrong);
    }

    // Somebody who worked until nothing was left still finds a new home.
    internal static async Task Exhausted(Action<bool,string> check)
    {
        foreach (int energy in new[] {0,7,8})
        {
            var terms=new Proposal(Id(),Id(),1,"owner",Id(),"cook",new Site(9,4,9,0),Id(),100,16,Proposal.Never);
            var offer=await terms.Consider("cook",energy);
            check(offer.Answer=="endorse",$"with {energy} energy they agree to work: {offer.Answer}");
            int left=await Society.ResidentClock.Confirm(offer);
            check(left==(energy<8 ? energy : 0),$"and have {left} left");
        }
        var shift=new Proposal(Id(),Id(),1,"owner",Id(),"cook",new Site(9,4,9,0),Id(),100,16,24);
        var answer=await shift.Consider("cook",7);
        check(answer.Answer=="decline",$"a shift without a night is too much for them: {answer.Answer}");
    }

    // Somebody who lives here for good and never gets an order.
    internal static async Task Nights(Action<bool,string> check)
    {
        const int nights=300;
        var terms=new Proposal(Id(),Id(),1,"owner",Id(),"cook",new Site(9,4,9,0),Id(),100,16,Proposal.Never);
        var offer=await terms.Consider("cook",30);
        int energy=await Society.ResidentClock.Confirm(offer);
        var view=new WorkSurvey(new Grant(terms,offer.Evidence,false),new[] {new WorkSite("bed",terms.Bed,1,true,false)},17,-1,0);
        for (int n=0;n<nights;n++)
            try { energy=await Society.ResidentClock.Slept(terms.World,terms.Person,view with {Hour=24*n+22,Night=n,WakeAt=24*n+30}); }
            catch (Exception e) { throw new Exception($"Night {n}: {e.Message} {e.InnerException?.Message}"); }
        check(energy==100,$"{nights} nights without an order, and rested with {energy}");
    }
}
