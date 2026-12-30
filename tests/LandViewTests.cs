using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using VillageSample;

// The map of the land in the window: what arrives, what is kept, and which part of it lies on the paper.
internal static class LandViewTests
{
    internal static void Run(Action<bool,string> check)
    {
        var middle=new Site(1000,110,1000,0); var land=Estate.New(middle); var v=new LandView();
        byte[] Packed(params (int X,int Z)[] plots)
        {
            using var to=new MemoryStream();
            using (var pack=new DeflateStream(to,CompressionLevel.Fastest,true)) foreach (var p in plots) for (int n=0;n<256;n++) pack.Write(new[] {(byte)(p.X%2==0 ? GroundLook.Grass : GroundLook.Water),(byte)(128+p.Z%4)});
            return to.ToArray();
        }
        LandReply Reply(int rest,int at,(int X,int Z)[] plots,int[] own=null,string id="a",LandPlace[] places=null,Zone[] zones=null,LandPerson[] people=null,bool more=false) =>
            JsonSerializer.Deserialize<LandReply>(JsonSerializer.Serialize(new LandReply(id,"Oak",1000,110,1000,plots.SelectMany((p,n)=>new[] {p.X,p.Z,at+n}).ToArray(),plots.Length==0 ? Array.Empty<byte>() : Packed(plots),more,people,rest,own,37,places,zones,true)));

        var house=new LandPlace("home","stands",new[] {1000,1000,5,1000,1001,5}); var ring=new LandPlace("wall","planned",new[] {1004,1000,3});
        v.Take(Reply(7,1,new[] {(62,62),(63,62)},land.Kept,places:new[] {ring,house},zones:new[] {new Zone(1,Zones.Homes,"Hill",new[] {990,990,4})},people:new[] {new LandPerson("Mira","Farmer",1001,1002)}));
        check(v.Id=="a" && v.Name=="Oak" && v.Estate.Plots.Count==36 && v.Due==37 && v.Inside && v.Draws && v.Zones.At(992,990)?.Name=="Hill" && v.People.Single().Name=="Mira","all of it arrives as it was sent");
        check(v.At(62*16+3,62*16+5) is { Look: GroundLook.Grass, Y: 112 } && v.At(63*16,62*16) is { Look: GroundLook.Water } && v.At(64*16,62*16)==null,"each block of the ground has its look and its height, and what never came is unknown");
        check(v.Place(1002,1001)==v.Places[1] && v.Place(1006,1000)==v.Places[0] && v.Place(1004,1000)==v.Places[1] && v.Place(1010,1000)==null,"what stands comes before what is only planned");
        var next=v.Next(); check(next.Of=="a" && next.Ground==2 && next.Rest==7,"and it asks only for what is newer");
        int turn=v.Turn; v.Take(Reply(7,9,Array.Empty<(int,int)>(),people:new[] {new LandPerson("Mira","Farmer",1010,1002)}));
        check(v.Turn==turn && v.People[0].X==1010 && v.Places.Length==2 && v.Zones.All.Count==1 && v.Next().Ground==2,"when only somebody has moved, everything else stays");
        v.Take(Reply(7,30,new[] {(63,62)})); check(v.Turn>turn && v.Next().Ground==30 && v.Estate!=null,"new ground is drawn anew");
        v.Take(Reply(7,31,new[] {(63,62)}) with {Ground=new byte[] {1,2,3}} is var broken ? broken with {Ground=Packed()} : null); check(v.Next().Ground==30 && v.At(63*16,62*16)!=null,"ground that did not arrive whole is asked for again");

        // On the paper.
        v.Fit(600,400); var (west,north,east,south)=land.Edge;
        var (l,t)=v.Paper(west,north,600,400); var (r,b)=v.Paper(east+1,south+1,600,400);
        check(l>=0 && t>=0 && r<=600 && b<=400 && Math.Max((r-l)/600,(b-t)/400)>.8,"at first all of the land is on the paper");
        var held=v.Block(450,90,600,400); v.Zoom(3,450,90,600,400); var still=v.Block(450,90,600,400);
        check(Math.Abs(held.X-still.X)<1e-6 && Math.Abs(held.Z-still.Z)<1e-6,"what lies below the mouse stays there when it gets larger");
        var (px,py)=v.Paper(still.X,still.Z,600,400); check(Math.Abs(px-450)<1e-6 && Math.Abs(py-90)<1e-6,"block and paper fit together");
        v.Grab(still.X,still.Z,200,300,600,400); var (qx,qz)=v.Block(200,300,600,400); check(Math.Abs(qx-still.X)<1e-6 && Math.Abs(qz-still.Z)<1e-6,"dragging puts it where the mouse goes");
        v.Grab(0,0,-1e6,1e6,600,400); check(v.X<=east+1+LandView.Around && v.X>=west-LandView.Around && v.Z>=north-LandView.Around && v.Z<=south+1+LandView.Around,"nobody loses the land out of sight");
        for (int n=0;n<60;n++) v.Zoom(1.25,300,200,600,400); check(v.Scale==LandView.Nearest,"it has an end when it gets larger"); for (int n=0;n<90;n++) v.Zoom(.8,300,200,600,400); check(v.Scale==LandView.Farthest,"and when it gets smaller");
        double before=v.Scale; v.Take(Reply(8,40,Array.Empty<(int,int)>(),land.With((66,62)).Kept)); check(v.Scale==before,"land that grows does not move the paper");

        // Outlines.
        int Long(System.Collections.Generic.List<(int X,int Z,int ToX,int ToZ)> rim) => rim.Sum(e=>e.ToX-e.X+e.ToZ-e.Z);
        var box=from x in Enumerable.Range(5,10) from z in Enumerable.Range(-3,4) select (x,z);
        check(LandView.Rim(box) is { Count: 4 } four && Long(four)==28,"a box has four lines around it");
        check(LandView.Rim(box.Where(c=>c.x is not (8 or 9) || c.z is not (-2 or -1))) is { Count: 8 } hole && Long(hole)==36,"a hole in it has four more");
        check(LandView.Rim(new[] {(0,0),(1,1)}) is var corner && Long(corner)==8 && LandView.Rim(Array.Empty<(int,int)>()).Count==0,"two that touch at a corner have an outline each");
        check(Long(LandView.Rim(land.Plots))==Long(LandView.Rim(land.Plots.Reverse())),"in any order it is the same");

        v.Take(Reply(1,1,new[] {(62,62)},land.Kept,"b")); check(v.Id=="b" && v.Places.Length==0 && v.People.Length==0 && !v.Inside && v.At(63*16,62*16)==null && !v.Shown,"in another village nothing of the first one is left");
        v.Take(new LandReply(null,null,0,0,0,null,null,false,null,0,Problem:"village")); check(v.Id==null && v.Estate==null && v.Problem=="village" && v.Next().Of==null,"and where there is none it says so");
    }
}
