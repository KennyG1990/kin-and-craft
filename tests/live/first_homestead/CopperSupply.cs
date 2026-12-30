using System;
using System.Linq;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        static void CheckCopperTrips()
        {
            const string bits="game:metalbit-copper", nuggets="game:nugget-nativecopper";
            var yard=new Site(400,120,400,0);
            Shelf Store(int x,params Stock[] goods)=>new(yard with {X=400+x},x==1 ? Shelf.House : Shelf.Common,goods);
            Stock Stack(string code,int count)=>count==0 ? default : new(code,count,Room:64-count);
            int checks=0;
            void Expect(Stock[] here,Shelf[] stores,string code,int count,int from=1,int reserved=0,
                bool ready=false,int leaving=0,int leavingOre=0)
            {
                var plan=CopperTrip(yard,here,stores,(at,kind)=>at==yard ? (kind==bits ? leaving : leavingOre) :
                    kind==bits && at.X==401 ? reserved : 0);
                if (plan.Wait!=(leaving+leavingOre>0)) throw new Exception($"Copper trip {checks}: competing yard fetch");
                var trip=plan.Trip;
                bool match=code==null ? trip==null :
                    trip?.Goods is [var parcel] && parcel.Code==code && parcel.Count==count &&
                    trip.To==yard && trip.From==Store(from).At && trip.Owner==Store(from).Owner;
                if (!match || plan.Ready!=ready) throw new Exception($"Copper trip {checks}: expected {count} {code} from {from}, ready {ready}, got {trip?.List} from {trip?.From}, ready {plan.Ready}");
                checks++;
            }

            var ore=Stack(nuggets,40);
            var full=Stack(bits,20);
            var one=Store(1,full);
            var two=Store(2,ore);
            Expect([default],[two,one],bits,20);
            Expect([default],[Store(1,ore,full)],bits,20);
            Expect([ore,default],[one],bits,20);
            Expect([ore],[one],null,0,ready:true);
            Expect([full,default],[two,one],null,0,ready:true);
            Expect([Stack(bits,12),Stack(bits,7)],[Store(1,Stack(bits,8))],bits,8);
            Expect([Stack(bits,12),Stack(bits,7)],[Store(1,Stack(bits,7))],null,0);
            Expect([default],[Store(1,Stack(bits,10),Stack(nuggets,10))],null,0);
            Expect([default],[Store(1,Stack(bits,10),Stack(bits,10))],bits,20);
            Expect([default],[Store(0,full),two],nuggets,20,2);
            Expect([default],[Store(1,new Stock("other:metalbit-copper",20)),two],nuggets,20,2);
            Expect([default],[Store(1,new Stock(bits,20,Holds:"water")),two],nuggets,20,2);
            Expect([default],[one,two],nuggets,20,2,1);
            Expect([ore,default],[one],null,0,reserved:1,ready:true);
            Expect([Stack(nuggets,15),default],[Store(1,Stack(bits,19)),two],nuggets,5,2);
            Expect([Stack(bits,4),Stack(nuggets,15)],[Store(1,Stack(bits,16)),two],bits,16);
            Expect([new Stock(bits,15,Room:4)],[one],null,0);
            Expect([default],[],null,0);
            var twelve=Store(1,Stack(bits,12));
            var eight=Store(2,Stack(bits,8));
            Expect([ore,default],[eight,twelve],bits,12);
            Expect([ore,Stack(bits,12)],[eight],bits,8,2);
            Expect([ore,full],[one,two],null,0,ready:true);
            Expect([ore,default],[twelve,twelve],null,0,ready:true);
            Expect([ore,default],[eight,twelve],null,0,reserved:1,ready:true);
            Expect([Stack(bits,12),default],[eight],null,0,leaving:1);
            Expect([Stack(bits,12),ore],[eight],null,0,leaving:1);
            Expect([full,ore],[one],null,0,leaving:1);
            Expect([full,ore],[one],null,0,leavingOre:1);
            Expect([Stack(bits,19),ore],[one],bits,1);
            Expect([full],[],null,0,leaving:1);
            Expect([Stack(bits,10),Stack(nuggets,10),default],[],null,0);

            // For every possible top-up and source size on either side of a charge,
            // the planner must spend bits first or fall back without taking any.
            for (int have=0;have<=20;have++)
            for (int inStore=0;inStore<=24;inStore++)
            for (int reserved=0;reserved<=2;reserved++)
            {
                var store=Store(1,Stack(bits,inStore));
                bool enough=have+Math.Max(0,inStore-reserved)>=20;
                foreach(var order in new[]{new[]{store,two},new[]{two,store}})
                    Expect([Stack(bits,have),default],order,have==20 ? null : enough ? bits : nuggets,
                        enough ? 20-have : 20,enough ? 1 : 2,reserved,ready:have==20);
            }
            Console.WriteLine($"PASS {checks} copper supply choices and top-ups");
        }
    }
}
