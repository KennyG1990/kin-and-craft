using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using VillageSample.Library;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #199. A family that needs another bed gets one more room at the house where it lives. A villager thinks of it as of a new
    // house: which room, at which doorway, and whether somebody can build it while the old house stands.
    internal sealed partial class Membership
    {
        const int MostBeds=8; // In one house.
        readonly Dictionary<string,double> narrow=new(); // Houses where nobody found a way to add a room, and when. The next day they look again.

        // The plan of this building by itself, where it stands.
        Plan Drawn(Building house) => house.Room ? Plan.Of(Furnishing.Rooms[house.Plan],house.Things,house.Corner) : (house.Drawing==null ? Plans.GetValueOrDefault(house.Plan) : Building.Drawn(house.Drawing)) is { } plan ? plan.Turned(house.Turn).Moved(house.Corner).Levelled(house.Ground) :
            throw new InvalidOperationException($"The plan {house.Plan} is not here any more.");
        internal Plan Before(Building house) => Drawn(house); // As it was built.
        // What there is to do for it. For a new room that is also what has to go of the old house.
        Plan Standing(Building house) => house.Razes ? Drawn(house).Razed("old house",!house.Floored) : house.Was is { } was ? Drawn(house).Over(Drawn(was),"new room") : Drawn(house);

        static IEnumerable<Site> Beds(Plan plan,int dimension) => plan.Pieces.Where(p=>p.Role=="bed").Select(p=>new Site(p.At.X,p.At.Y,p.At.Z,dimension));
        // While somebody works on the roof, those who sleep there still have a house.
        bool Grows(Site bed) => Read()?.Buildings?.Any(b=>b.Was is { } was && !b.Done && Beds(Drawn(was),was.At.Dimension).Contains(bed))==true;

        // A house that villagers thought of, and that can have another room (or pantry / workshop extension).
        bool Extends(Building b) => Extends(b,(Library.Use)null);
        bool Extends(Building b,Library.Use use)
        {
            System.Func<string,bool> styleIsStraw=moduleBooks is { IsCompletedSuccessfully: true, Result: var books }
                ? head =>
                {
                    var w=head.Split(' ');
                    if (books.Styles.FirstOrDefault(s=>s.Name==w[0]) is not { } st) return false;
                    var look=w.Length>3 ? Library.Look.Of(st,int.Parse(w[2]),int.Parse(w[3])) : null;
                    return Architect.IsStrawStyle(books.Shared,look?.Style ?? st);
                }
                : null;
            return b.Done && !b.Quit && !b.Room && b.Was==null && b.Pattern==null && // #875. A design of the pattern book is whole as it is.
                !((use==null || use.Of("bed")>0) && narrow.TryGetValue(b.Id,out double since) && Hour-since is >=0 and <24) &&
                b.Drawing!=null && Building.Drawn(b.Drawing) is { Rooms: { Length: >=3 } } plan &&
                RoomExpansion.CanExtendFor(plan,b.Used,use,MostBeds,styleIsStraw);
        }
        // The house of this couple.
        Building HouseOf(Register v,Couple c)
        {
            var beds=new[] {c.Mother,c.Father}.Select(p=>v.Active(p,Hour)?.Terms.Bed).Where(b=>b!=null).ToArray();
            return v.Buildings?.FirstOrDefault(b=>Extends(b) && Beds(Drawn(b),b.At.Dimension).Any(beds.Contains));
        }
        // Whose house it is.
        string Living(Register v,Building house)
        {
            var beds=Beds(Drawn(house),house.At.Dimension).ToHashSet();
            return Load.List(Members(v).Where(g=>beds.Contains(g.Terms.Bed)).Select(g=>PersonName(v,g.Terms.Person)).Where(n=>n!=null));
        }

        string Called(Register v,Building house) => (Living(v,house) is {Length: >0} names ? $"the house of {names}" : "the house")+$" at {Location(Front(house,Drawn(house)))}";

        void ThinkOfRoom(Register v,Resident builder,Building house,Library.Use use=null,bool asked=false)
        {
            if (asked) Listen();
            Require(homeThinking==null,"Somebody is thinking about a house already.");
            bool land=Alone || Runs && house.Land; // What a player had brought for it before is not what the land gives.
            use??=Library.Wish.Bedroom(2,land);
            bool needsBed=use.Of("bed")>0;
            Require(Extends(house,use),"Nobody can add a room to that house.");
            string told=use.Stores ? "a "+use.Name : use.IsWorkshop ? "a "+use.Name : "one more bedroom";
            string person=builder.Read("identity"); var owner=Rights(v);
            int taste=(int)(Convert.ToUInt32(person[..8],16)%1000), dimension=v.Centre.Dimension, height=v.Centre.Y;
            var drawn=Building.Drawn(house.Drawing); var was=Drawn(house);
            var gone=Resident.Missing(api.World,house,was).Select(p=>(p.At,p.Role)).ToHashSet();
            var have=was.Pieces.Select(p=>(p.At,p.Role)).Where(p=>!gone.Contains(p)).ToHashSet();
            var pens=GoatPens(v);
            var oldCells=was.Pieces.Where(p=>!p.Floor && !p.Ground && !p.Clears).SelectMany(p=>p.Takes()).ToArray();
            var map=api.World.GetLockFreeBlockAccessor();
            KeepLandOpen(v.Centre); var wish=Zoned;
            InSight(dimension,was.Pieces.Select(p=>p.At));
            var library=ModuleBooks();
            builder.Lacking("Thinking about "+told+" for a house");
            homeThinking=new(person,use.Of("bed"),Task.Run(async ()=>
            {
                var books=await library;
                if (Architect.Remember(drawn,books.Shared,books.Modules,books.Styles) is not { } now) return Array.Empty<Thought>();
                var ground=new Plain(map,dimension) {Camp=Runs};
                Ways Around(Plan p,System.Func<Cell,Fill> f,IEnumerable<Piece> more,Cell from) => api.Server.IsShuttingDown ? throw new OperationCanceledException() : Resident.SiteWays(p,f,more,from);
                var mind=new Architect(books.Shared,books.Modules,books.Styles.First(s=>s.Name==now.House.Style.Name),land ? Handwork.Can : Material.Known,taste,Buildable,homePairs.GetOrAdd(now.House.Style.Name,_=>new()),(plan,old)=>Growth.Can(plan,old,Around),now.House.Look);
                // The house is level already. Below its eaves the ground may not be.
                var inside=was.Floor.Concat(was.Front).Concat(was.Pieces.Where(p=>!p.Floor && !p.Ground && !Material.Roof(p.Role)).Select(p=>p.At)).Select(c=>(c.X,c.Z)).ToHashSet();
                var over=was.Space.Select(c=>(c.X,c.Z)).ToHashSet();
                int base_=was.Front[0].Y;
                int? Level(int x,int z) => inside.Contains((x,z)) ? base_ : over.Contains((x,z)) ? ground.Under(x,z,base_) : wish.Fits(Zones.Homes,x,z,false) && ground.At(x,z) is { } y && Math.Abs(y-height)<=8 ? y : null;
                var fill=Resident.FillOf(map,dimension);
                var free=Resident.Clear(api.World,map,v.Centre,owner,v.Estate.Reach);
                var thoughts=new List<Thought>(); int tries=0;
                foreach (var idea in mind.Grow(now,use))
                {
                    var there=idea.Plan.Onto(house.Turn,was);
                    if (!Plots.Firm(there).All(c=>Level(c.X,c.Z) is { } y && Math.Abs(y-there.Corner.Y)<=Plots.Deepest)) continue;
                    if (++tries>Rooms) break;
                    var level=Plots.Ground(there,Level);
                    var whole=there.Levelled(level).Over(was,"new room");
                    if (pens.Length>0 && PenClearance.TooClose(whole,pens,oldCells)) continue;
                    if (Growth.Order(whole,whole.Pieces.Where(p=>have.Contains((p.At,p.Role))).ToArray(),whole.Front[1],fill,Around,free) is not { } order) continue;
                    var at=there.Corner;
                    thoughts.Add(new(mind.WithYard(idea,land).Drawing,told,new[] {(new Plots.Plot(at,house.Turn,0),order,level,(string[])null)}));
                    if (thoughts.Count==3) break;
                }
                if (thoughts.Count==0) api.Logger.Notification("No way to add a room to the house at {0},{1},{2}. {3} ways fit on the ground.",was.Front[0].X,was.Front[0].Y,was.Front[0].Z,tries);
                return thoughts.ToArray();
            }),land) {Old=house,AddNeedsBed=needsBed,AddUse=use,Zoned=zoned,Asked=asked};
        }
        const int Rooms=24; // Ways to add one that they think through on this ground.

        // Which of the houses the builder means, as the window reads it: its number, who lives there and how far away it is.
        string Homes(IPlayer who,Register v) => string.Join(";",(v.Buildings ?? Array.Empty<Building>()).Where(Extends)
            .Select(b=>(House:b,Far:Math.Sqrt(who.Entity.Pos.SquareDistanceTo(Front(b,Drawn(b)).ToVec3d().Add(.5,0,.5))))).OrderBy(b=>b.Far).Take(8).Select(b=>$"{b.House.Id}={Living(v,b.House)}|{Math.Round(b.Far)}"));

        // Some of the old roof or wall is gone. Whoever began that finishes it, or it would rain in.
        bool Opened(Building house) => house.Was!=null && Standing(house) is var plan && plan.Pieces.Count(p=>p.Goes)>Resident.Missing(api.World,house,plan).Count(p=>p.Goes);

        // Without an order nobody goes on with it. The house stays what it was.
        static Register Without(Register v,Building house) => house.Was is { } was ? v.Build(was with {Done=true}) :
            v with {Buildings=Building.Usable(v.Buildings.Where(b=>b.Id!=house.Id).ToArray(),v.Estate)};
    }
}
