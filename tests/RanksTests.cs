using VillageSample;

// #548, #549. Who may do what in a community, and who may change that.
static class RanksTests
{
    internal static void Run(Action<bool,string> check)
    {
        const string owner="o", dep="d", help="h", mem="m", guest="g"; double hour=0;
        var all=Charter.All; var c=Charter.From(new[] {(help,"Hanna"),(help,"Hanna again")});
        Charter Must((Charter New,string Problem) did) => did.New ?? throw new Exception("refused: "+did.Problem);

        // What was there before.
        var before=new[] {Right.See,Right.Days,Right.Jobs,Right.Hire,Right.Dismiss,Right.Places,Right.Orders,Right.Stock,Right.Build,Right.Raze,Right.Names,Right.Land,Right.PutIn,Right.TakeOut,Right.Trade,Right.Gates,Right.Alarm,Right.Enemies,Right.Wolves};
        check(c.Everybody.Length==1 && all.All(r=>c.May(help,r,owner)==before.Contains(r)),"whoever helped before there were ranks may do the same as before");
        check(all.All(r=>c.May(owner,r,owner)) && all.Where(r=>c.May(guest,r,owner)).SequenceEqual(new[] {Right.PutIn}) && all.Where(r=>Charter.First.May("anybody",r,owner)).SequenceEqual(new[] {Right.PutIn}),"the owner may do everything, and a guest can only bring something");
        check(all.Select(r=>(int)r).Distinct().Count()==all.Length && all.Max(r=>(int)r)<63,"each right has a number of its own");

        c=Must(c.Give(owner,owner,dep,"Dora",Charter.Deputy,hour)); c=Must(c.Give(owner,owner,mem,"Mia",Charter.Member,hour));
        check(all.All(r=>c.May(dep,r,owner)) && c.May(mem,Right.TakeOut,owner) && !c.May(mem,Right.Build,owner),"a rank gives its rights");

        // Every right alone: whoever has only this one can do this one, and whoever lacks only this one can do all others.
        bool alone=true;
        foreach (var r in all)
        {
            var only=Must(c.Add(owner,owner,"only","Only",0,hour)); only=Must(only.Tick(owner,owner,"only",r,true,hour)); only=Must(only.Give(owner,owner,"x","Xaver","only",hour));
            var less=Must(c.Give(owner,owner,"x","Xaver",Charter.Deputy,hour)); less=Must(less.Single(owner,owner,"x",r,false,hour));
            alone&=all.All(q=>only.May("x",q,owner)==(q==r) && less.May("x",q,owner)==(q!=r));
        }
        check(alone,"for each right: with this one alone they can do only this, and without it everything else");

        // Every order needs one right that something shows, and one that nobody knows is refused.
        var orders="roster scan map helper newcomer keep workplace room building bed offer review confirm end house home build wolf hammer timber potter glass cook baker supply store quern kiln clear startat linen boards plant check-seedling deliver retry recover day".Split(' ');
        check(orders.All(o=>Charter.For(new[] {o,"x"}) is { } r && Charter.Asked.Contains(r)) && Charter.For(new[] {"dance"})==null && Charter.For(Array.Empty<string>())==Right.See,"every order asks for one right, and an unknown one for none that anybody has");
        check(new[] {"helper","newcomer","keep","workplace","room"}.All(o=>Charter.For(new[] {o})==Right.See && Charter.For(new[] {o,"x"})!=Right.See),"whoever may look can ask how things are, but change nothing");

        // Nobody reaches up.
        check(c.Give(help,owner,"x","Xaver",Charter.Member,hour).Problem=="mayNot" && c.Give(guest,owner,"x","Xaver",Charter.Member,hour).Problem=="mayNot","whoever may not give ranks gives none");
        check(c.Give(dep,owner,"x","Xaver",Charter.Deputy,hour).Problem=="above" && c.Give(dep,owner,owner,"Otto",Charter.Guest,hour).Problem=="owner" && c.Give(dep,owner,dep,"Dora",Charter.Helper,hour).Problem=="above","nobody gives their own rank or a higher one, and nobody touches the owner");
        var two=Must(c.Give(owner,owner,"d2","Dirk",Charter.Deputy,hour));
        check(two.Give(dep,owner,"d2","Dirk",Charter.Guest,hour).Problem=="above" && two.Single(dep,owner,"d2",Right.Build,false,hour).Problem=="above","two of the same rank leave each other alone");
        check(Must(c.Give(dep,owner,help,"Hanna",Charter.Member,hour)).Of(help).Id==Charter.Member,"whoever stands higher gives ranks below their own");
        check(c.Tick(dep,owner,Charter.Deputy,Right.Build,false,hour).Problem=="above" && c.Tick(dep,owner,Charter.Helper,Right.Rename,true,hour).New?.May(help,Right.Rename,owner)==true,"and changes what the ranks below may do");
        var poor=Must(c.Single(owner,owner,dep,Right.Raze,false,hour));
        check(poor.Tick(dep,owner,Charter.Member,Right.Raze,true,hour).Problem=="lacks" && poor.Single(dep,owner,mem,Right.Raze,true,hour).Problem=="lacks" && poor.Tick(dep,owner,Charter.Helper,Right.Raze,false,hour).New!=null,"nobody gives a right that they do not have, but they can take it away");

        // Ranks of one's own.
        var w=Must(c.Add(owner,owner,"w1"," Watch   captain ",0x123456,hour)); w=Must(w.Tick(owner,owner,"w1",Right.Alarm,true,hour)); w=Must(w.Tick(owner,owner,"w1",Right.Gates,true,hour)); w=Must(w.Tick(owner,owner,"w1",Right.Wolves,true,hour)); w=Must(w.Give(owner,owner,"x","Xaver","w1",hour));
        check(w.Ranks[^2] is { Name: "Watch captain", Colour: 0x123456 } && w.Ranks[^1].Id==Charter.Guest && all.Count(r=>w.May("x",r,owner))==3,"a new rank stands above the guests and may do what it is given");
        w=Must(w.Move(owner,owner,"w1",-1,hour)); w=Must(w.Move(owner,owner,"w1",-1,hour));
        check(string.Join(",",w.Ranks.Select(r=>r.Id))=="deputy,w1,helper,member,guest" && w.Height("x",owner)==1,"it can move up between two others");
        check(w.Move(dep,owner,"w1",-1,hour).Problem=="above" && w.Move(owner,owner,Charter.Member,1,hour).Problem=="above" && w.Move(owner,owner,Charter.Guest,-1,hour).Problem=="above","but never above whoever moves it, and never below the guests");
        var gone=Must(w.Drop(owner,owner,"w1",hour));
        check(gone.Person("x")==null && !all.Any(r=>r!=Right.PutIn && gone.May("x",r,owner)) && gone.Ranks.Length==4,"when a rank goes, its people are guests, not something higher");
        check(w.Drop(owner,owner,Charter.Guest,hour).Problem=="guest" && w.Drop(help,owner,"member",hour).Problem=="mayNot" && w.Drop(dep,owner,Charter.Deputy,hour).Problem=="above","guests always exist, and nobody removes their own rank");
        check(new[] {"","<b>",new string('a',21),"watch CAPTAIN"}.All(n=>w.Add(owner,owner,"w2",n,0,hour).Problem=="name") && w.Add(owner,owner,"w1","Other",0,hour).Problem=="name","a rank needs a name that nobody else has");
        check(Enumerable.Range(0,20).Aggregate(c,(d,n)=>d.Add(owner,owner,"r"+n,"Rank "+n,0,hour).New ?? d).Ranks.Length==Charter.MostRanks,"there are twelve at most");
        check(Must(w.Call(owner,owner,Charter.Helper,"Steward",1,hour)).Ranks.Any(r=>r is { Id: Charter.Helper, Name: "Steward" }) && w.Call(dep,owner,Charter.Deputy,"King",1,hour).Problem=="above","ranks can have other names");

        // Single rights.
        var one=Must(c.Single(owner,owner,mem,Right.Build,true,hour));
        check(one.May(mem,Right.Build,owner) && !one.May("m2",Right.Build,owner) && !Must(one.Single(owner,owner,mem,Right.Build,null,hour)).May(mem,Right.Build,owner),"somebody gets one right on top, and loses it again");
        check(one.Single(owner,owner,guest,Right.Build,true,hour).Problem=="guest","a guest gets a rank first");
        check(Must(one.Give(owner,owner,mem,"Mia",Charter.Helper,hour)).Person(mem) is { More: 0, Less: 0 },"with a new rank the single rights end");

        // #849. A rank is many rights at once.
        var shy=Must(c.Single(owner,owner,dep,Right.TakeOut,false,hour));
        check(shy.Give(dep,owner,"n","Nils",Charter.Helper,hour).Problem=="lacks" && shy.Give(dep,owner,"n","Nils",Charter.Member,hour).Problem=="lacks" && shy.Give(owner,owner,"n","Nils",Charter.Helper,hour).New!=null,"nobody gives a rank with a right that the owner has taken from them");
        check(shy.Give(dep,owner,mem,"Mia",Charter.Helper,hour).New!=null && shy.Give(dep,owner,mem,"Mia",Charter.Guest,hour).New!=null,"somebody who had that right before can still get another rank");
        var strict=Must(shy.Single(owner,owner,mem,Right.TakeOut,false,hour));
        check(strict.Single(dep,owner,mem,Right.TakeOut,null,hour).Problem=="lacks" && strict.Give(dep,owner,mem,"Mia",Charter.Helper,hour).Problem=="lacks" && strict.Single(owner,owner,mem,Right.TakeOut,null,hour).New!=null,"and undoes no exception of the owner for a right that they lack");
        check(c.Tick(owner,owner,Charter.Guest,Right.Ranks,true,hour).Problem=="guests" && c.Tick(owner,owner,Charter.Guest,Right.Ticks,true,hour).Problem=="guests" && c.Tick(owner,owner,Charter.Guest,Right.See,true,hour).New!=null,"guests can be allowed much, but not to decide about ranks");
        check(one.Tick(owner,owner,Charter.Member,Right.TakeOut,false,hour).New?.May(mem,Right.TakeOut,owner)==false,"what is taken from a rank is gone at once for all who have it");

        // #549. Help counts, but it gives nothing by itself.
        Deeds Days(Deeds d,int from,int many) => Enumerable.Range(from,many).Aggregate(d,(e,n)=>e.There(n).There(n));
        var nils=Days(new("n","Nils"),1,3);
        check(nils.Days==3 && nils.Earned(c)==null && (nils with {Loads=8}).Earned(c)==Charter.Member && (nils with {Loads=7.9}).Earned(c)==null,"three days and eight stacks are enough for the first rank, and only standing around is not");
        check((new Deeds("n","Nils",1,500)).Earned(c)==null && (nils with {Beaten=2}).Earned(c)==Charter.Member,"nobody buys it in one evening, and beaten attackers count as well");
        check((nils with {Uid=mem,Loads=99}).Earned(c)==null && (nils with {Uid=mem,Loads=30,Beaten=3,Days=12}).Earned(c)==Charter.Helper && (nils with {Uid=dep,Loads=999,Days=99}).Earned(c)==null && (nils with {Uid=help,Loads=999,Days=99}).Earned(c)==null,"the next one takes longer, and nobody is proposed for more than a helper");
        check((nils with {Loads=50}).Earned(Must(c.Drop(owner,owner,Charter.Member,hour)))==null && !all.Any(r=>r!=Right.PutIn && c.May("n",r,owner)),"a rank that is gone is not proposed, and a word gives no right");
        Dictionary<string,int> D(params (string,int)[] of) => of.ToDictionary(o=>o.Item1,o=>o.Item2); Func<string,int> stack=code=>code=="axe" ? 1 : 64;
        check(Deeds.Brought(D(("stone",64),("axe",1)),D(),D(),D(("stone",64),("axe",1)),stack)==2 && Deeds.Brought(D(),D(("stone",32)),D(("stone",40)),D(("stone",8)),stack)==-.5,"what somebody puts in counts, and what they take is taken off");
        check(Deeds.Brought(D(("stone",64)),D(),D(),D(),stack)==0 && Deeds.Brought(D(),D(),D(),D(("stone",64)),stack)==0 && Deeds.Brought(D(("stone",64)),D(),D(),D(("stone",16)),stack)==.25,"what they drop elsewhere, and what a villager puts in meanwhile, does not");
        var many2=Deeds.Read(Deeds.Save(Enumerable.Range(0,80).Select(n=>new Deeds("p"+n,"P"+n,n,n))));
        check(many2.Count==Deeds.Most && many2.ContainsKey("p79") && !many2.ContainsKey("p0") && Deeds.Read(null).Count==0 && Deeds.Read(new byte[] {7}).Count==0,"the ones who helped most stay known, and rubbish is nobody");

        // #532. What somebody remembers of a village.
        var saw=new Seen("v1","Holm",12,100,"s","Holm (12)");
        check(saw.Title=="Holm (12)" && (saw with {People=0}).Title=="Holm" && saw.Tells(null) && !saw.Tells(saw with {Hour=99}) && saw.Tells(saw with {Hour=88}) && saw.Tells(saw with {People=11}) && saw.Tells(saw with {Name="Dale"}),"a visit is written down when something is new, or half a day later");
        var lots=Enumerable.Range(0,250).Select(n=>new Seen("v"+n,"Village "+n,n,n)).ToArray();
        var kept=Seen.Read(Seen.Write(lots));
        check(kept.Count==Seen.Most && kept.ContainsKey("v249") && !kept.ContainsKey("v0") && kept["v249"]==lots[249],"the two hundred villages that they saw last stay known");
        check(new[] {null,"","[]","{","7","[null,{}]","[{\"Village\":\"\"}]"}.All(r=>Seen.Read(r).Count==0) && Seen.Read("[{\"Village\":\"a\"},{\"Village\":\"a\"}]").Count==1,"rubbish is forgotten");

        // What happened, and a restart.
        var many=Enumerable.Range(0,150).Aggregate(c,(d,n)=>Must(d.Tick(owner,owner,Charter.Member,Right.Build,n%2==0,n)));
        check(many.Log.Length==Charter.Kept && many.Log[^1] is { Hour: 149, By: owner, What: "untick", To: "Build" },"the last hundred changes can be read");
        check(c.Tick(owner,owner,Charter.Helper,Right.Build,true,hour) is { Problem: null } same && ReferenceEquals(same.New,c),"what changes nothing is not written down");
        var again=Charter.Read(w.Save());
        check(again!=null && again.Ranks.SequenceEqual(w.Ranks) && again.Everybody.SequenceEqual(w.Everybody) && again.Log.SequenceEqual(w.Log),"everything is there after a restart");
        check(Charter.Read(null)==null && Charter.Read(new byte[] {7})==null && Charter.Read(new Charter(new[] {new Rank("x","X",0,-1)}).Save())==null,"rubbish gives nobody a right");
        check(Charter.Read((c with {People=new[] {new Ranked("q","Quin","nothing",-1),new Ranked("",null,"helper"),null}}).Save()) is { } part && part.Everybody.Length==0,"whoever has a rank that does not exist is a guest");
    }
}
