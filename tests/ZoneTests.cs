using System;
using System.Linq;
using VillageSample;

// What a player draws on the map of the land, and what may stand there.
internal static class ZoneTests
{
    internal static void Run(Action<bool,string> check)
    {
        var land=Estate.New(new Site(1000,110,1000,0)); bool Ours(int x,int z) => land.Has(x,z);
        Zones Done((Zones Now,string Problem) said) => said.Now ?? throw new InvalidOperationException(said.Problem);
        var none=Zones.None;
        check(Zones.Kinds.All(k=>none.Fits(k,1000,1000,false) && !none.Fits(k,1000,1000,true)) && !none.Kept(1000,1000),"without a zone everything may stand everywhere");

        var one=Done(none.Draw(Zones.Homes,(990,990),(999,995),Ours));
        check(one.All.Count==1 && one.All[0].Size==60 && one.All[0].Cells.Count()==60 && one.At(990,990)?.Kind==Zones.Homes && one.At(989,990)==null && one.At(999,995)!=null,"a box of 10 by 6 is a zone of 60 blocks");
        check(Done(none.Draw(Zones.Homes,(999,995),(990,990),Ours)).All[0].Rows.SequenceEqual(one.All[0].Rows),"it does not matter where somebody begins to drag");
        var edge=Done(none.Draw(Zones.Fields,(land.Edge.West-20,1000),(land.Edge.West+4,1003),Ours));
        check(edge.All[0].Cells.All(c=>Ours(c.X,c.Z)) && edge.All[0].Size is >0 and <=20,"it ends at the border");
        check(none.Draw(Zones.Homes,(0,0),(5,5),Ours).Problem=="outside" && none.Draw("castle",(990,990),(991,991),Ours).Problem=="kind" && none.Draw(Zones.Homes,(990,990),(int.MaxValue,int.MinValue),Ours).Problem=="large","somewhere else, with an unknown kind or without an end it is refused");

        // Two that touch become one, two that do not stay two, and a new one takes over what is below it.
        var two=Done(one.Draw(Zones.Homes,(1000,990),(1004,992),Ours));
        check(two.All.Count==1 && two.All[0].Size==75 && two.All[0].Id==one.All[0].Id,"one of the same kind beside it joins it");
        var named=Done(two.Call(two.All[0].Id,"  Old town "));
        var apart=Done(named.Draw(Zones.Homes,(1000,1004),(1003,1007),Ours));
        check(apart.All.Count==2 && apart.All.Select(z=>z.Id).Distinct().Count()==2 && apart.At(990,990).Name=="Old town" && apart.At(1000,1004).Name==null,"one further away is a new one");
        var bridge=Done(apart.Draw(Zones.Homes,(1000,993),(1000,1003),Ours));
        check(bridge.All.Count==1 && bridge.All[0].Name=="Old town" && bridge.All[0].Size==75+16+11,"and what lies between them makes all of it one, with its name");
        var over=Done(named.Draw(Zones.Industry,(995,985),(1010,1000),Ours));
        check(over.All.Count==2 && over.At(996,991).Kind==Zones.Industry && over.At(994,991).Name=="Old town" && over.All.Sum(z=>z.Size)==over.All.SelectMany(z=>z.Cells).Distinct().Count(),"a box takes over what lay below it, and no block is in two zones");
        var swallowed=Done(named.Draw(Zones.Industry,(980,980),(1010,1000),Ours));
        check(swallowed.All.Count==1 && swallowed.All[0].Kind==Zones.Industry,"one that lies below it as a whole is gone");
        var again=Done(named.Draw(Zones.Homes,(980,980),(1010,1000),Ours));
        check(again.All.Count==1 && again.All[0].Name=="Old town" && again.All[0].Id==named.All[0].Id,"but the same kind over it makes it larger");
        var cut=Done(named.Draw("",(990,990),(994,995),Ours));
        check(cut.All.Count==1 && cut.At(992,992)==null && cut.At(996,992)?.Name=="Old town" && Done(cut.Draw("",(900,900),(1100,1100),Ours)).All.Count==0,"a rubber takes blocks out, or everything");

        var turned=Done(named.Turn(named.All[0].Id,Zones.Stores));
        check(turned.At(990,990).Kind==Zones.Stores && turned.At(990,990).Name=="Old town" && Done(turned.Drop(turned.All[0].Id)).All.Count==0,"it can become another kind, or go");
        check(named.Turn(99,Zones.Stores).Problem=="gone" && named.Drop(99).Problem=="gone" && named.Call(1,new string('a',33)).Problem=="name" && named.Call(1,"<b>").Problem=="name" && Done(named.Call(1," ")).All[0].Name==null,"what does not exist or is no name is refused");
        var many=none; for (int n=0;n<Zones.Most;n++) many=Done(many.Draw(Zones.Fields,(960+n%16*3,960+n/16*3),(961+n%16*3,961+n/16*3),Ours));
        check(many.All.Count==Zones.Most && many.Draw(Zones.Homes,(1020,1020),(1021,1021),Ours).Problem=="many" && many.Draw(Zones.Fields,(962,960),(962,960),Ours).Now?.All.Count==Zones.Most-1,"there are 64 at most, and joining two of them always works");

        // What may stand where.
        check(over.Fits(Zones.Homes,992,991,true) && !over.Fits(Zones.Homes,996,991,false) && over.Fits(Zones.Industry,996,991,true) && !over.Fits(Zones.Industry,992,991,false),"a house stands among the homes and never in the industry, and a smithy the other way round");
        check(over.Fits(Zones.Homes,1000,1010,false) && !over.Fits(Zones.Homes,1000,1010,true) && over.Fits(Zones.Stores,1000,1010,false),"where nobody has said anything there is room for all of them");
        var quiet=Done(over.Draw(Zones.Free,(1000,1010),(1004,1014),Ours));
        check(quiet.Kept(1002,1012) && !quiet.Kept(996,991) && Zones.Kinds.Where(k=>k!=Zones.Free).All(k=>!quiet.Fits(k,1002,1012,false)),"where it is to stay free nothing stands");
        check(new[] {(null,Zones.Homes),("home",Zones.Homes),("store",Zones.Stores),("pen",Zones.Animals),(Garden.Name,Zones.Fields),(Garden.Field,Zones.Fields),(Glasshouse.Plan,Zones.Fields),("smithy",Zones.Industry),("glassworks",Zones.Industry),("kiln",Zones.Industry),(Coal.Name,Zones.Industry),("bakehouse",Zones.Crafts),("weaver",Zones.Crafts)}
            .All(p=>Zones.For(p.Item1)==p.Item2),"every building knows which zone it belongs to");

        // Nobody digs a hole where something is to stand, only where nobody has said anything and among what is hot and dirty.
        check(over.Whole(992,991) && !over.Whole(996,991) && !over.Whole(1000,1010) && quiet.Whole(1002,1012) && !none.Whole(992,991),"nobody digs for clay among the homes");
        // The wall. It takes a longer way through a zone for it, and rather goes around one for homes.
        (int X,int Z)[] houses=(from x in Enumerable.Range(-6,13) from z in Enumerable.Range(-6,13) select (x,z)).ToArray();
        (int X,int Z)[] Wall(Zones wish) => Ringwork.Find((0,0),houses,(_,_)=>100,(_,_)=>4,58,null,out _,null,null,Ringwork.Room,wish.All.Count==0 ? null : wish.Wall)?.Line;
        var plain=Wall(none);
        int east=plain.Max(c=>c.X);
        var outer=Done(none.Draw(Zones.Defence,(east+4,-30),(east+7,30),(_,_)=>true));
        var line=Wall(outer);
        check(line.Count(c=>outer.At(c.X,c.Z)!=null)>=8 && line.Max(c=>c.X)>=east+4 && !plain.Any(c=>outer.At(c.X,c.Z)!=null),$"the wall goes along a zone for it: {line.Count(c=>outer.At(c.X,c.Z)!=null)} of {line.Length} blocks, and {plain.Length} without");
        var homes=Done(none.Draw(Zones.Homes,(east-1,-5),(east+1,5),(_,_)=>true));
        check(plain.Any(c=>homes.At(c.X,c.Z)!=null) && !Wall(homes).Any(c=>homes.At(c.X,c.Z)!=null),"and around a zone for homes");

        var kept=Zones.Read(quiet.Save());
        check(kept.All.Count==quiet.All.Count && kept.All.Zip(quiet.All).All(p=>p.First.Id==p.Second.Id && p.First.Kind==p.Second.Kind && p.First.Name==p.Second.Name && p.First.Rows.SequenceEqual(p.Second.Rows)),"they are read as they were written");
        check(Zones.Read(null).All.Count==0 && Zones.Read(new byte[] {1,2,3}).All.Count==0 && Zones.Read(System.Text.Encoding.UTF8.GetBytes("[null,{\"Id\":1,\"Kind\":\"moon\",\"Rows\":[1,1,1]},{\"Id\":2,\"Kind\":\"homes\",\"Rows\":[1,1]},{\"Id\":3,\"Kind\":\"homes\",\"Rows\":[1,1,2000000000]},{\"Id\":4,\"Kind\":\"homes\",\"Rows\":[1,1,3]}]")).All.Single().Id==4,"a broken one costs nothing but itself");
        var watch=System.Diagnostics.Stopwatch.StartNew(); var large=none; for (int n=0;n<20;n++) large=Done(large.Draw(Zones.Kinds[n%8],(950+n,950),(1050,1050-n),(_,_)=>true));
        check(watch.ElapsedMilliseconds<1500,$"twenty boxes over a large land take {watch.ElapsedMilliseconds} ms");
    }
}
