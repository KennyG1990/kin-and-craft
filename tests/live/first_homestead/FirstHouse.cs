using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Vintagestory.GameContent;
namespace VillageSample
{
    internal sealed partial class Membership
    {
        static int CountChecks;
        static void Must(bool ok,string title)
        {
            if (!ok) throw new Exception(title);
            CountChecks++;
        }
        static int Main(string[] args)
        {
            if (args is ["native"]) return NativeSamples.Run().GetAwaiter().GetResult();
            if (args.Length!=0) return 2;
            CheckCosts();
            CheckChoices();
            CheckReedTrip();
            CheckStarterPlots();
            CheckCutter();
            CheckCopperTrips();
            return 0;
        }

        static void CheckReedTrip()
        {
            int before=CountChecks;
            var normal=Guid.NewGuid().ToString("N");
            var id=ReedWork.Ticket(normal);
            var order=new ReedWork.Trip(id,"world","founder","worker","permit","home",
                new Site(12,3,22,0),new Site(22,3,19,0));
            var saved=JsonSerializer.Serialize(order);
            Must(ReedWork.Trip.Load(saved)==order && order.Matches(saved),"specific return survives load");
            Must(ReedWork.Trip.Load(saved[..^1])==null && !order.Matches(null),"damaged or absent record");
            foreach (var other in new[]{normal,"",null,id[..31],CopperTicket(normal),PantryTicket(normal,true)})
                Must(!ReedWork.Order(other),"other order may not deliver to bare ground");
            foreach (var changed in new[]{order with {Ticket=ReedWork.Ticket(Guid.NewGuid().ToString("N"))},
                order with {World="different"},order with {Owner="different"},order with {Worker="different"},
                order with {Agreement="different"},order with {House="different"},order with {Patch=order.Store},
                order with {Store=order.Store with {Dimension=1}},order with {Store=order.Store with {Z=5}}})
                Must(!changed.Matches(saved),"reject changed agreement, site or order after interruption");
            for (int n=-1;n<=25;n++)
            for (int observed=-1;observed<=25;observed++)
            {
                Must(ReedWork.Pack(n,observed,false)==(n>=0 && n<=24 && observed==n),"retain exact partial stock");
                Must(ReedWork.Pack(n,observed,true)==(n==24 && observed==24),"place only with 24 real tops");
            }
            Console.WriteLine($"PASS {CountChecks-before} first-basket ticket, return site and stock checks");
        }

        static void CheckStarterPlots()
        {
            int before=CountChecks;
            var home=new Site(500,120,500,0);
            // Extend an arm east. The nearby plot to the south belongs to nobody here.
            var land=new Estate(home,Enumerable.Range(31,6).Select(x=>(x,31))
                .Concat(new[]{(31,32),(33,32),(31,33),(32,33),(33,33)}));
            var rules=new Zones(new[] {new Zone(1,Zones.Industry,"kilns",new[]{505,500,2}),
                new Zone(2,Zones.Homes,"homes",new[]{506,501,1,570,501,2}),
                new Zone(3,Zones.Free,"open",new[]{508,500,1})});
            foreach (var owned in new[]{land,Estate.Read(home,land.Kept)})
            {
                bool Accept(int x,int z)
                {
                    string key=$"house {x} 120 {z} 0";
                    var expected=new Site(x,120,z,0);
                    var food=FoodBasket("house",key,owned);
                    var sample=SampleStore("house",key,home,owned);
                    Must(food==sample,"both stores agree");
                    return food==expected;
                }
                Must(Accept(570,500),"owned extension");
                Must(Accept(500,512),"northern link");
                Must(!Accept(520,519),"missing plot surrounded by four owned neighbours");
                Must(!Accept(570,512),"bounding box is not ownership");
                Must(!Accept(592,500),"east edge");
                Must(CottageLand(owned,rules,570,500),"unassigned plot");
                Must(CottageLand(owned,rules,506,501),"home zone");
                Must(!CottageLand(owned,rules,505,500),"industrial zone");
                Must(!CottageLand(owned,rules,520,519),"unowned house");
                Must(!StarterStorage(owned,rules,0,520,120,519),"no basket inside a plot hole");
                Must(!StarterStorage(owned,rules,0,508,120,500),"reserved open ground");
                Must(StarterStorage(owned,rules,0,509,120,500),"unreserved beside it");
                Must(!StarterStorage(owned,rules,1,509,120,500),"foreign dimension");
                var first=CottageRounds(owned,rules).First(r=>
                    CottageLand(owned,rules,501,500,r.Own) ||
                    r.Far>=70 && CottageLand(owned,rules,570,501,r.Own));
                Must(first.Own && first.Far>=70,"a distant home zone precedes undesignated nearby land");
                Must(!CottageLand(owned,rules,508,500),"no house on land set aside");
                Must(CottageRounds(owned,Zones.None).All(r=>!r.Own),"without zoning no dedicated round");
                Must(!Accept(int.MinValue,500) && !Accept(500,int.MaxValue),"damaged marker");
            }
            var cell=new Cell(500,120,500);
            var target=new Cell(535,120,500);
            Must(!ReedReach(land,new Site(520,120,519,0)), "reed patch outside owned land");
            Must(!ReedReach(land,new Site(518,120,500,1)), "reed patch in another dimension");
            Must(ReedReach(land,new Site(536,120,504,0)), "harvest inside the eastern arm");
            Must(!ReedReach(land,new Site(520,120,511,0)), "reach across a border");
            // A nearer, denser cluster would otherwise win the next patch.
            var mixed=new int[2*Wide+1,2*Wide+1];
            for (int x=519;x<=522;x++) for (int z=510;z<=514;z++)
                mixed[x-home.X+Wide,z-home.Z+Wide]=120;
            mixed[536-home.X+Wide,504-home.Z+Wide]=120;
            KeepReedPatches(land,home,mixed);
            Must(mixed.Cast<int>().Count(h=>h>0)==1 && mixed[536-home.X+Wide,504-home.Z+Wide]==120,
                "rank only owned alternative on the return survey");
            KeepReedPatches(new Estate(home,new[]{(31,31)}),home,mixed);
            Must(!mixed.Cast<int>().Any(h=>h>0),"recheck when the remaining plot is lost");
            var ends=new Estate(home,new[]{(31,31),(33,31)});
            var diverted=new Estate(home,new[]{(31,31),(31,32),(32,32),(33,32),(33,31)});
            Fill Floor(Cell p)=>p.Y<120 ? new(false,1) : new(true,float.NaN);
            var detached=CottageRoutes(ends,cell,new Ground(Floor));
            Must(!detached.Contains(target) && detached.Contains(cell with {X=505}),"keep a local fallback without crossing the gap");
            Must(CottageRoutes(diverted,cell,new Ground(Floor)).Contains(target),"detour through owned plots");
            Must(!CottageRoutes(diverted,cell,new Ground(p=>p.X==522 ? new Fill(false,1) : Floor(p))).Contains(target),
                "owned but impassable");
            Must(CottageRoutes(diverted,cell with {X=520},new Ground(Floor)).Count==0,"start in gap");
            Must(CottageRoutes(ends,cell with {Y=160},new Ground(Floor)).Count==0,"wrong elevation");
            Console.WriteLine("PASS "+(CountChecks-before)+" estate checks for first homes and baskets");
        }

        // Check shape independently of Cottage and ExactCottage. The ridge runs
        // north/south. Every lower roof tile rises toward it by exactly one cell.
        static bool RoofFits(Plan plan)
        {
            var tiles=plan.Pieces.Where(p=>p.Role is "roof" or "ridge").ToArray();
            if (tiles.Length!=25) return false;
            int[] levels={2,3,4,3,2};
            string[] sides={"east","east","north","west","west"};
            for (int z=0;z<5;z++)
            for (int x=0;x<5;x++)
                if (tiles.Count(t=>t.At==new Cell(x,levels[x],z) && t.Side==sides[x] &&
                    t.Role==(x==2 ? "ridge" : "roof"))!=1) return false;
            return true;
        }

        static void CheckCutter()
        {
            int checks=0;
            var site=new Site(500,120,500,0);
            var v=Register.Found("world","founder","Oakwood",site);
            Grant Hire(string job,int x) => new(new(v.World,v.Id,1,v.Owner,Guid.NewGuid().ToString("N"),
                job,site with {X=site.X+x},Guid.NewGuid().ToString("N"),900,1,Proposal.Never),"",false);
            Grant builder=Hire("builder",1), wood=Hire("arborist",2), cook=Hire("cook",3);
            void Expect(bool offered,params Grant[] roster)
            {
                var test=v with {History=roster};
                var answer=CottageCutter(test,10);
                if (offered ? answer!=wood.Terms : answer!=null) throw new Exception("cutter case "+checks);
                checks++;
            }
            Expect(true,builder,wood);
            Expect(true,wood,builder);
            Expect(true,builder,cook,wood);
            Expect(true,cook,wood,builder);
            Expect(true,builder,wood,cook);
            Expect(true,builder,wood,Hire("arborist",4) with {Released=true});
            Expect(false,builder,cook);
            Expect(false,builder,wood,Hire("arborist",4));
            Expect(false,builder,wood,Hire("cook",2));
            Expect(false,builder,wood,cook with {AwaitingReceipt=true});
            Expect(false,builder,wood with {Released=true});
            Expect(false,builder,wood with {AwaitingReceipt=true});
            Expect(false,builder,wood,cook with {Terms=cook.Terms with {Person=wood.Terms.Person}});
            var terms=wood.Terms;
            foreach (var bad in new[]{
                terms with {World="another"}, terms with {Owner="other"}, terms with {VillageId="another"},
                terms with {Starts=11}, terms with {Ends=9}, terms with {Ends=12}, terms with {Bed=null},
                terms with {Bed=site with {Dimension=2}}, terms with {Bed=site with {X=9000}}})
                Expect(false,builder,wood with {Terms=bad});
            Console.WriteLine("PASS "+checks+" woodcutter agreements and bed assignments");
        }

        static void CheckChoices()
        {
            Thought[] regular={new("other","normal",null)};
            Thought[] first={new(Cottage(1),"one",null)};
            Must(FirstChoices(false,regular,()=>throw new Exception("unnecessary search"))==regular,"regular wins if stocked");
            Must(FirstChoices(true,regular,()=>first).SequenceEqual(first.Concat(regular)),"prefer viable small cottage, preserve normal fallback");
            Must(FirstChoices(true,regular,()=>Array.Empty<Thought>())==regular,"keep valid normal work");
            Must(FirstChoices(true,Array.Empty<Thought>(),()=>first).SequenceEqual(first),"hillside");
            Must(FirstChoices(false,Array.Empty<Thought>(),()=>first).SequenceEqual(first),"original fallback");
            Must(FirstChoices(true,Array.Empty<Thought>(),()=>Array.Empty<Thought>()).Length==0,"no site");
            Must(!SuppliesCottage(null),"missing");
            Must(StarterDrawings.Known.Count==4,"four real designs");
            var centre=new Site(500,120,500,0);
            foreach (int n in new[]{1,2})
            foreach (bool legacy in new[]{true,false})
            for(int turn=0;turn<4;turn++)
            {
                string drawing=Cottage(n,legacy);
                var original=Plan.Read(drawing);
                Must(RoofFits(original),"all roof blocks rise to ridge");
                var wrong=original.Pieces.Select(p=>p.Role=="roof" ?
                    p with {Side=p.Side=="east" ? "west" : "east"} : p).ToArray();
                var flipped=Plan.Draw(original.Name,wrong,original.Floor,
                    wrong.Single(p=>p.Role=="door").At,original.Style);
                Must(!RoofFits(Plan.Read(flipped)) && !StarterDrawings.Known.Contains(flipped),
                    "reversed slopes with unchanged bill");
                var plan=original.Turned(turn).Moved(new(505,120,502));
                var step=Footholds.Number(plan,new(505,119,502));
                var h=new Building(Guid.NewGuid().ToString("N"),"home",Guid.NewGuid().ToString("N"),new(505,120,502,0),turn,new()) {Drawing=drawing, Ground=new[]{step}};
                var copy=JsonSerializer.Deserialize<Building>(JsonSerializer.Serialize(h));
                var approved=Building.Usable(new[]{copy},Estate.New(centre));
                Must(approved is [var saved] && SuppliesCottage(saved) && saved.Turn==turn && saved.Ground.SequenceEqual(h.Ground),"original drawing on reload");
                Must(ExactCottage(plan.Levelled(copy.Ground),legacy),"same turned and graded geometry");
                Must(!SuppliesCottage(h with {Drawing=null}),"blank drawing");
                Must(!SuppliesCottage(h with {Done=true}),"finished house");
                Must(!SuppliesCottage(h with {Land=true}),"camp");
                Must(!SuppliesCottage(h with {Quit=true}),"cancelled");
                Must(!SuppliesCottage(h with {Razes=true}),"demolition");
                Must(!SuppliesCottage(h with {Was=h}),"addition");
                Must(!SuppliesCottage(h with {Things=Array.Empty<Piece>()}),"room");
                Must(!SuppliesCottage(h with {Plan="workshop"}),"wrong assignment");
                var fake=drawing.Replace("cob-none","planks-oak-ud");
                Must(fake!=drawing && Plan.Read(fake).Name==plan.Name && !SuppliesCottage(h with {Drawing=fake}),"same label, different bill");
                Must(!SuppliesCottage(h with {Drawing=drawing.Replace("woodland cottage","house")}),"different label");
            }
            foreach (string side in new[]{"east","west","north","south"})
            foreach (bool personal in new[]{true,false})
            foreach (bool loot in new[]{true,false})
            foreach (string type in new[]{"reed","ruin"})
            {
                var b=new BlockEntityGenericTypedContainer { type=type,isPerPlayer=personal,retrieveOnly=loot };
                bool shared=!personal && !loot;
                Must(Resident.FirstStoreKind("game:stationarybasket-"+side,b)==(shared && type=="reed"),"reed station");
                Must(Resident.FirstStoreKind("game:chest-"+side,b)==shared,"shared chest");
                Must(!Resident.FirstStoreKind("mod:chest-"+side,b),"foreign block");
                Must(!Resident.FirstStoreKind("game:stationarybasket-oops",b),"unrecognised basket");
                Must(!Resident.FirstStoreKind(null,b),"unknown block");
            }
            Must(!Resident.FirstStoreKind("game:chest-east",null),"absent entity");
            Console.WriteLine("PASS "+CountChecks+" first-house site, storage kind and building round-trip checks");
        }
    }
}
