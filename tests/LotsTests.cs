using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

// #911. What a player has begun to build counts as taken, and is let go again some day.
internal static class LotsTests
{
    internal static void Run(Action<bool,string> check)
    {
        const string ann="player-a", mia="player-b"; const double year=108;
        (int,int,int,int) land=(900,900,1100,1100);
        List<Lot> Of(Lots l,double day=1) => l.Begun(land,0,day,year);
        // The outline of a house, only the foundation, without a gap for a door.
        void Outline(Lots l,string who,int x,int z,int wide,int deep,double day=0)
        {
            for (int a=0;a<wide;a++) for (int b=0;b<deep;b++) if (a==0 || b==0 || a==wide-1 || b==deep-1) l.Put(who,x+a,z+b,0,day);
        }

        var none=new Lots();
        check(Of(none).Count==0 && Of(Lots.Read(null)).Count==0 && Of(Lots.Read(new byte[] {9,9,9})).Count==0,"where nobody has built nothing is taken");

        var house=new Lots(); Outline(house,ann,1000,1000,12,10);
        var lot=Of(house).Single();
        check(lot.Who==ann && lot.Blocks==40 && Enumerable.Range(1000,12).All(x=>Enumerable.Range(1000,10).All(z=>lot.Cells.Contains((x,z)))),"the ground inside an outline is taken before there is a door or a roof");
        check(!lot.Cells.Contains((996,1005)) && !lot.Cells.Contains((1016,1005)) && Lots.Around(lot.Cells).Contains((997,1005)) && !Lots.Around(lot.Cells).Contains((996,1005)),"with three blocks of room around it, and no more");

        var few=new Lots(); for (int n=0;n<Lots.Enough-1;n++) few.Put(ann,1000+n,1000,0,0);
        check(Of(few).Count==0,"seven blocks are no building"); few.Put(ann,1000,1000,0,0);
        check(Of(few).Count==1,"and eight are one"); few.Take(ann,1000,1000,0,0);
        check(Of(few).Count==0,"until one of them is gone again");
        var spread=new Lots(); for (int n=0;n<20;n++) spread.Put(ann,910+n*9,910+n*9,0,0);
        check(Of(spread).All(l=>l.Cells.Count<=20*16),"single blocks all over the land do not take what lies between them");
        var corner=new Lots(); for (int n=0;n<10;n++) { corner.Put(ann,1000+n,1000,0,0); corner.Put(ann,1000,1000+n,0,0); }
        check(Of(corner).Single().Cells.Contains((1004,1004)) && Lots.Around(Of(corner).Single().Cells).Contains((1007,1007)),"two walls show where the house will be");
        var posts=new Lots(); foreach (var (x,z) in new[] {(1000,1000),(1009,1000),(1000,1009),(1009,1009)}) { posts.Put(ann,x,z,0,0); posts.Put(ann,x,z,0,0); }
        check(Of(posts).Single() is var four && four.Blocks==8 && four.Cells.Contains((1005,1005)),"and so do four posts");

        // A wall around everything would stop the village otherwise.
        var wall=new Lots(); Outline(wall,ann,960,960,80,80);
        check(Of(wall).Single() is var ring && ring.Cells.Contains((960,1000)) && !ring.Cells.Contains((1000,1000)) && ring.Cells.Count<=80*4*4 && ring.Long && !lot.Long,"a wall around the whole village takes only its own ground");
        var road=new Lots(); for (int n=0;n<60;n++) road.Put(ann,960+n,1000+n,0,0);
        check(Of(road).Single().Cells.Contains((1000,1040)) && !Of(road).Single().Cells.Contains((1000,1010)),"and so does a road");
        var over=new Lots(); for (int n=0;n<60;n++) over.Put(ann,850+n,1000,0,0);
        check(Of(over).Single().Cells.All(c=>c.Z is >=1000 and <1004),"one that begins outside of the village is as wide as it is");

        var two=new Lots(); Outline(two,ann,1000,1000,8,8); Outline(two,mia,1040,1000,8,8);
        check(Of(two).Select(l=>l.Who).OrderBy(w=>w).SequenceEqual(new[] {ann,mia}),"each has their own");
        check(two.Begun(land,1,1,year).Count==0 && two.Begun((2000,2000,2100,2100),0,1,year).Count==0,"in their own dimension and place");

        // Ten days of the owner, or a year of everybody.
        var old=new Lots(); Outline(old,ann,1000,1000,8,8);
        check(Of(old,50).Count==1,"nobody loses their place because they are away for fifty days");
        old.Here(ann,9.9); check(Of(old,50).Count==1,"it stays while they are there for less than ten days");
        old.Here(mia,30); check(Of(old,50).Count==1,"and the days of others do not count");
        var worked=Lots.Read(old.Save()); worked.Put(ann,1000,1000,0,50); worked.Here(ann,9);
        check(Of(worked,60).Count==1,"one block more, and the ten days begin again");
        old.Here(ann,.2); check(Of(old,50).Count==0,"then it is free");
        int turn=old.Turn; old.Forget(50,year); check(old.Count==0 && old.Turn!=turn,"and nothing of it is kept");
        var gone=new Lots(); Outline(gone,ann,1000,1000,8,8);
        check(Of(gone,107).Count==1 && Of(gone,108).Count==0,"whoever never comes back keeps it for one year");
        var three=new Lots(); for (int n=0;n<3;n++) three.Put(ann,1000+n,1000,0,0);
        three.Forget(50,year); check(three.Count>0,"a few blocks are noted"); three.Forget(year,year); check(three.Count==0,"and forgotten too");

        var again=Lots.Read(house.Save());
        check(again.Count==house.Count && Of(again).Single().Cells.SetEquals(lot.Cells) && Of(again).Single().Who==ann && Of(again).Single().Blocks==40,"it is the same after a restart");
        var bytes=house.Save(); check(Of(Lots.Read(bytes[..^5])).Count==0,"half of a record counts as none");

        // It never grows beyond its limit, and the newest is what counts.
        var full=new Lots(64); for (int n=0;n<200;n++) full.Put(ann,n*4,0,0,n);
        check(full.Count<=64 && full.Has(199*4,0,0) && !full.Has(0,0,0),"the oldest goes when there are too many");
        check(house.Save().Length<=64+22*house.Count,"a square takes 22 bytes in the save");

        var watch=System.Diagnostics.Stopwatch.StartNew();
        var town=new Lots(); for (int n=0;n<Lots.Most;n++) town.Put(n%3==0 ? mia : ann,(n%128)*4,(n/128)*4,0,0);
        _=town.Begun((0,0,512,512),0,1,year); town.Forget(1,year); _=town.Save();
        check(town.Count==Lots.Most && watch.ElapsedMilliseconds<1500,$"a full map is read in {watch.ElapsedMilliseconds} ms");

        var field=new HashSet<(int,int)>(from x in Enumerable.Range(0,20) from z in Enumerable.Range(0,20) where x!=9 || z!=9 select (x,z));
        check(Lots.Around(field).Count==26*26 && Lots.Around(new[] {(5,5)}).Count==49 && Lots.Around(Array.Empty<(int,int)>()).Count==0,"the room goes around everything, and fills a hole");

        // What the villagers make of it.
        var wish=Zones.None.Draw(Zones.Homes,(990,990),(1020,1020),(_,_)=>true).Now; var kept=wish.With(Lots.Around(lot.Cells));
        check(!kept.Fits(Zones.Homes,1005,1005,true) && !kept.Fits(Zones.Homes,1005,1005,false) && kept.Kept(1005,1005) && kept.Whole(1005,1005) && kept.Fits(Zones.Homes,992,992,true),"no house comes there, also in a zone for houses");
        check(wish.Fits(Zones.Homes,1005,1005,true) && wish.All.Count==1 && ReferenceEquals(wish.With(Array.Empty<(int,int)>()),wish),"and what the player has drawn stays as it was");
        check(Zones.None.With(lot.Cells) is var bare && bare.Fits(Zones.Crafts,1050,1050,false) && !bare.Fits(Zones.Crafts,1005,1005,false),"without any zone the rest of the land stays free for everything");
    }
}
