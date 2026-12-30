using System;
using System.Collections.Generic;
using System.Linq;
using VillageSample;

internal static class LandSaleTests
{
    internal static void Run(Action<bool,string> check)
    {
        var own=Estate.New(new(1000,110,1000,0)); var none=Array.Empty<Estate>();
        var beside=own.Beside.OrderBy(p=>Estate.Off(own.Middle,p)).First();
        check(LandSale.Price(0)==4 && LandSale.Price(1)==5 && LandSale.Price(10)==14,"the first plot costs four gears, and each further one costs one more");
        check(LandSale.Refuses(own,beside,none,0)==null,"land that touches the border is for sale");
        check(LandSale.Refuses(own,own.Plots.First(),none,0)=="ours" && LandSale.Refuses(own,(beside.X+9,beside.Z+9),none,0)=="apart","what is theirs is not, and neither is what lies apart");
        var other=new Estate(new(beside.X*16+8,110,beside.Z*16+8,0),new[] {beside});
        check(LandSale.Refuses(own,beside,new[] {other},0)=="theirs","nor what belongs to another community");
        check(LandSale.Refuses(own,beside,none,LandSale.Most)=="most","there is an end to it");
        // In one direction as far as it goes.
        var far=own; int n=0;
        for (;;n++) { var next=(far.Edge.East/16+1,own.Middle.Z>>4); if (LandSale.Refuses(far,next,none,n) is { } no) { check(no=="far" && n is >4 and <20 && far.Reach<=LandSale.Far+16,$"{n} plots in one direction, {far.Reach} blocks from the middle, and then it is too far"); break; } far=far.With(next); }
        check(Estate.Read(own.Middle,far.Kept).Plots.Count==own.Plots.Count+n && Estate.Due(6,n)==Estate.Due(6)+n,"what was bought comes on top of what the people bring");
        var all=new[] {new Deed(3,-4,4,"Ann",12.5),new Deed(3,-5,5,"Ben",13)};
        check(LandSale.Read(LandSale.Save(all)).SequenceEqual(all) && LandSale.Read(null).Length==0 && LandSale.Read(new byte[] {1,2}).Length==0,"who bought what is kept");
    }
}
