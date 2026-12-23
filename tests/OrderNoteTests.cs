using VillageSample;

// #155. The villager's own note of a running order, and how long they keep trying.
static class OrderNoteTests
{
    internal static void Run(Action<bool,string> check)
    {
        string[] trades={"smith","arborist","potter","glass","cook","baker"};
        var here=new Site(-3,64,900,0);
        OrderNote Note(string duty) => new(duty,Guid.NewGuid().ToString("N"),"gather",
            new() {["supply"]=here,["store"]=new(1,2,3,0)},new() {["part"]=2,["strokes"]=17});

        var note=Note("glass") with {More=true,Wood="game:log-grown-pine-ud",Tree=new[]{here},Drops=new[]{new Fallen(77,"game:glass-plain",2)}};
        var read=OrderNote.Load(note.Save());
        check(read.Save()==note.Save() && read.Places["supply"]==here && read.Drops.Single()==note.Drops[0] && read.Tree.Single()==here &&
            read.More && !read.Done && read.Wood==note.Wood && read.Step=="gather/2/17","everything in the note survives");
        check(OrderNote.Load((note with {Done=true}).Save()).Done,"a delivery is remembered");
        check(read.Count("recipe")==0,"an unknown number is zero");
        foreach (var (text,what) in new[] {("","empty"),((string)null,"none"),("{}","no fields"),("{\"Duty\":\"smith\"","cut off"),("[1]","something else"),
            (note.Save().Replace("\"glass\"","\"miller\""),"unknown trade"),(note.Save().Replace(note.Ticket,"x"),"no order number"),
            ((note with {Stage=null}).Save(),"no stage"),((note with {Places=null}).Save(),"no places")})
            check(OrderNote.Load(text)==null,"no order in a note that is "+what);

        foreach (var duty in trades)
        {
            var job=Society.Actions.JobOf(duty,note.Ticket);
            var n=Note(duty);
            var sites=job.Operations.Select(o=>o.site).ToHashSet();
            var goods=duty switch {
                "smith"=>"firewood charcoal nugget-nativecopper firestarter tongs crucible-blue-fired", "arborist"=>"axe-felling-copper",
                "potter"=>"clay-blue drygrass stick firewood firestarter", "glass"=>"ore-quartz charcoal firestarter pickaxe-copper burnedbrick-fire",
                "cook"=>"claypot-blue-fired bowl-blue-fired grain-spelt firewood firestarter", _=>"flour-spelt woodbucket firewood firestarter" };
            var at=goods.Split(' ').Select((g,i)=>(Home:n.Home(1,"game:"+g),i)).ToArray();
            check(at.All(x=>x.Home is { } h && h.Slot==x.i && sites.Contains(h.Site)),duty+" knows where each supply came from");
            string made=duty switch {"smith"=>"hammer-copper","arborist"=>"log-placed-pine-ud","potter"=>"bowl-blue-fired","glass"=>"glass-plain",
                "cook"=>"bowl-blue-meal",_=>"bread-spelt-perfect"};
            check(n.Home(2,"game:"+made)==null,duty+" has no old place for what they made");
        }
        check(Note("smith").Home(0,"game:hammer-copper")==("bench",0),"the workshop's own hammer goes back to the bench");

        string[] Pack(params string[] codes) => codes.Select(c=>c=="" ? null : "game:"+c).ToArray();
        string[] tools={"firestarter","tongs","crucible-blue-fired"};
        var smith=Note("smith");
        check(smith.NextToPutAway(Pack(new[]{"","","ingot-copper"}.Concat(tools).ToArray()))==2,"a smith puts the copper away");
        check(smith.NextToPutAway(Pack(new[]{"","",""}.Concat(tools).ToArray()))==-1,"a smith keeps a complete set of tools");
        check(smith.NextToPutAway(Pack("","","","firestarter","tongs",""))==3,"a smith puts an incomplete set away");
        check(smith.NextToPutAway(Pack("","","","firestarter","tongs","crucible-blue-smelted"))==3,"a full crucible is not a tool");
        check(smith.NextToPutAway(Pack("","","","","",""))==-1,"nothing left");
        check(Note("cook").NextToPutAway(Pack("","","","","firestarter",""))==4,"other trades keep nothing");

        static int Seconds(Patience p)
        {
            for (int s=1;s<1000;s++) if (p.Ready(1)) return s;
            return -1;
        }
        var patience=new Patience();
        foreach (int expected in new[]{5,10,20,40,60})
        {
            patience.Failed("form/0/3");
            check(!patience.Exhausted && Seconds(patience)==expected,"waits "+expected+" seconds");
        }
        patience.Failed("form/0/3");
        check(patience.Exhausted && Seconds(patience)==5,"five tries without getting further are enough");
        patience.Stuck();
        check(!patience.Exhausted && Seconds(patience)==60,"nowhere to put the goods, so one more try after a minute");
        patience.Failed("form/0/3");
        check(patience.Exhausted,"and then the same again");
        patience.Failed("form/0/4");
        check(!patience.Exhausted && Seconds(patience)==5,"getting further starts it over");
        patience.Hold();
        check(!patience.Exhausted && Seconds(patience)==60,"waiting for an answer is not a failure");
        patience.Failed("form/0/4");
        check(Seconds(patience)==10,"and changes nothing about the next wait");
    }
}
