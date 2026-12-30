using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Layout=VillageSample.FirstHomesteadPotterStorage.Layout;

namespace VillageSample
{
    // #874. Check an unbuilt proposal. Nothing is placed or claimed here.
    // Kiln is the flame position, as in Resident.Parts. The pit lies below.
    internal sealed record FirstHomesteadPotterYard(Layout Plan,Site AtSupply,Site AtOutlet,
        Site AtBench,Site Hub,Site Entry,Site Primary,Site Secondary)
    {
        internal static bool BeforeOrder(string duty,string agreement,string permit,bool assigned,bool delivering,
            bool unsettled,bool ordered) => duty=="potter" && !string.IsNullOrWhiteSpace(agreement) &&
            agreement==permit && !assigned && !delivering && !unsettled && !ordered;
        internal sealed record Result(FirstHomesteadPotterYard Yard,int Worst,int Total);
        static int Range(Site a,Site b) => Math.Abs(a.X-b.X)+Math.Abs(a.Z-b.Z);
        static bool Beside(Site a,Site b) => Range(a,b)==1 && a.Y==b.Y;

        // Require the actual pit and a usable floor in the same fresh search.
        // The authority must also check IsBench for this pit, not a nearby one.
        internal Result Check(Site worker,Part[] found,Site[] preserve,System.Func<Site,bool> fits,
            System.Func<Site,bool> walk, System.Func<Site,IEnumerable<Site>> around)
        {
            if(worker is not {Dimension:0} || Plan==null || found==null || found.Any(p=>p?.At==null) ||
                preserve==null || preserve.Length<4 || fits==null || walk==null || around==null)return null;
            var fire=Plan.Kiln;
            var work=new[]{Plan.Supply,Plan.Outlet,Plan.Bench};
            var stands=new[]{AtSupply,AtOutlet,AtBench};
            var original=new[]{Plan.Home,Plan.Ore,fire,Hub,Entry,Primary,Secondary}.Concat(preserve).ToArray();
            var all=original.Concat(work).Concat(stands).ToArray();
            if(all.Any(s=>s is not {Dimension:0} || s.X<64 || s.Z<64 || s.Y<9 || s.Y>4096 || s.X>int.MaxValue-64 || s.Z>int.MaxValue-64) ||
                all.Select(s=>(s.X,s.Z)).Distinct().Count()!=all.Length ||
                all.Any(s=>Math.Abs((long)s.X-fire.X)>96 || Math.Abs((long)s.Z-fire.Z)>96 ||
                    Math.Abs((long)s.Y-fire.Y)>48))return null;
            Site Rim(Site p) => p.Y==fire.Y && Range(p,fire)==2 && (p.X==fire.X || p.Z==fire.Z)
                ? p with {X=fire.X+(p.X-fire.X)/2,Z=fire.Z+(p.Z-fire.Z)/2} : null;
            var rim=new[]{Rim(Primary),Rim(Secondary)};
            if(rim.Any(s=>s==null || all.Any(p=>p.X==s.X && p.Z==s.Z)))return null;
            bool Open(Site site,string kind) => found.Where(p=>p.At==site).ToArray() is [var p] &&
                p.Kind==kind && p is {Busy:null,Barred:false,Theirs:false,Order:null,Goods:null} &&
                (site.Y<fire.Y ? p.Roof>=fire.Y : found.Single(q=>q.At==fire).Roof>=site.Y);
            if(!Open(fire,"pit") || !Open(Plan.Bench,"floor") ||
                work.Any(c=>!TradePlaces.Near(Trade.All["potter"],c,fire) || c.Y!=Plan.Bench.Y ||
                    Range(c,fire)<=2 || Range(c,fire)>6 || !fits(c)) ||
                stands.Any(c=>Range(c,fire)<=2 || !walk(c)) ||
                !stands.Zip(work).All(t=>Beside(t.First,t.Second)) ||
                !new[]{Hub,Entry,Primary,Secondary}.Concat(rim).All(walk))return null;
            // Use the host step rules. Never cross an occupied column even if
            // the sampled game floor was clear before a basket was built.
            Dictionary<Site,int> Reach(Site start,Site allow=null)
            {
                var closed=work.Concat(stands.Where(p=>p!=allow)).Append(fire)
                    .Concat(preserve).Append(Plan.Home).Append(Plan.Ore).Select(s=>(s.X,s.Z)).ToHashSet();
                var distance=new Dictionary<Site,int>();
                if(closed.Contains((start.X,start.Z)))return distance;
                var queue=new Queue<Site>();
                distance[start]=0;
                queue.Enqueue(start);
                while(queue.TryDequeue(out var at))
                {
                    foreach(var s in around(at))
                    {
                        if(s?.Dimension!=0 || closed.Contains((s.X,s.Z)) || distance.ContainsKey(s) ||
                            Math.Abs((long)s.Y-at.Y)>1 || Math.Abs((long)at.X-s.X)+Math.Abs((long)at.Z-s.Z)!=1 ||
                            Math.Abs(s.X-fire.X)>32 || Math.Abs(s.Z-fire.Z)>32 ||
                            Math.Abs(s.Y-fire.Y)>8 || !walk(s))continue;
                        distance[s]=distance[at]+1;
                        if(allow!=null && s==allow)return distance;
                        queue.Enqueue(s);
                    }
                }
                return distance;
            }
            var open=Reach(Hub);
            if(!open.ContainsKey(worker))return null;
            if(!new[]{Entry,Primary,Secondary}.Concat(rim).All(open.ContainsKey) ||
                preserve.Append(Plan.Home).Append(Plan.Ore).Any(p=>!open.Keys.Any(q=>Beside(q,p))))return null;
            var costs=new List<int>();
            foreach(var stand in stands)
            {
                if(!Reach(Primary,stand).TryGetValue(stand,out int steps))return null;
                costs.Add(steps);
            }
            return new(this,costs.Max(),costs.Sum());
        }
    }
}
namespace VillageSample
{
    internal sealed partial class Membership
    {
        // A one-shot survey. A failed fixed preview must never silently
        // switch to a different plot.
        internal FirstHomesteadPotterYard.Result PreviewYard(Resident potter,IPlayer owner,
            FirstHomesteadPotterYard yard,bool pin) =>
            yard?.Plan==null ? null : SurveyYard(potter,owner,yard,pin);
        internal FirstHomesteadPotterYard.Result FindYard(Resident potter,IPlayer owner) =>
            SurveyYard(potter,owner,null,false);

        FirstHomesteadPotterYard.Result SurveyYard(Resident potter,IPlayer owner,
            FirstHomesteadPotterYard yard,bool pin)
        {
            if (potter==null || api.World.Side!=EnumAppSide.Server ||
                owner?.Entity?.Alive!=true || owner.WorldData?.CurrentGameMode!=EnumGameMode.Survival ||
                owner.Entity.Pos.Dimension!=0 || Alone || CreativeConstruction || !Current(potter) ||
                !Ours(potter) || potter.Pos.Dimension!=0 || potter.Guest || potter.Helpless || potter.Assigned ||
                potter.InBed || potter.OpenOrder!=null || potter.Settling || potter.Fights || potter.HasDelivery ||
                Read() is not { } v || v.Centre.Dimension!=0 || v.Owner!=owner.PlayerUID ||
                v.World!=api.World.SavegameIdentifier || !ReferenceEquals(Rights(v),owner) ||
                v.Active(potter.Read("identity"),Hour)?.Terms is not { } terms ||
                !FirstHomesteadPotterYard.BeforeOrder(terms.Duty,terms.Ticket,Permit(potter,v.Owner,"potter"),
                    potter.Assigned,potter.HasDelivery,potter.Read("unsettled")!="",potter.OpenOrder!=null) ||
                Hanging is not { } board ||
                v.Buildings?.Count(b=>!b.Quit)!=1 || v.Buildings.First(b=>!b.Quit) is not { } house ||
                !SuppliesCottage(house) ||
                v.Home(house.Person)?.Duty!="builder" || Loaded(house.Person) is not {Alive:true} builder ||
                !Current(builder) || !Ours(builder) ||
                FoodBasket(house.Id,builder.Read("firstBasket"),v.Estate) is not { } home ||
                SampleStore(house.Id,builder.Read("oreBasket"),home,v.Estate) is not { } bin ||
                yard!=null && (yard.Plan.Home!=home || yard.Plan.Ore!=bin) ||
                ChestAt(home,owner) is not {Count:8} box || ChestAt(bin,owner) is not {Count:8} ore ||
                ReferenceEquals(box,ore) || box.PutLocked || box.TakeLocked || ore.PutLocked || ore.TakeLocked ||
                Within(v)!=null || Mines.All.Any() || WallGround.Any())return null;
            var plan=Standing(house);
            if(plan.Name!="woodland cottage" || !OnlyCottage(Map,plan) ||
                !DoorWaiting(Resident.Missing(api.World,house,plan),Resident.Contents(box)) ||
                yard!=null && !plan.Front.Any(c=>new Site(c.X,c.Y,c.Z,0)==yard.Entry)) return null;
            var taken=plan.Front.Concat(plan.Space).Select(c=>(c.X,c.Z)).ToHashSet();
            var beds=SettlementScan.Stations(api,v.Estate).Where(s=>s.Entity is Vintagestory.GameContent.BlockEntityBed)
                .Select(s=>s.At.Copy()).Where(p=>!SealedCottageBed(v,owner,plan,p)).Select(Place).Append(board).ToArray();
            var entry=plan.Front.Select(c=>new Site(c.X,c.Y,c.Z,0)).ToArray();
            return potter.CheckYard(this,owner,v.Estate,yard,pin,taken,beds,home,bin,board,entry);
        }
    }

    public partial class Resident
    {
        internal FirstHomesteadPotterYard.Result CheckYard(Membership v,IPlayer owner,Estate land,
            FirstHomesteadPotterYard yard,bool pin,HashSet<(int,int)> taken,Site[] beds,
            Site home,Site bin,Site board,Site[] entries)
        {
            var centre=land?.Middle;
            bool Inside(Site p)=>p?.Dimension==0 && SettlementLogic.InBounds(land,0,p.X,p.Y,p.Z);
            if(Api is not Vintagestory.API.Server.ICoreServerAPI server ||
                centre==null || !ReferenceEquals(v,OurVillage))return null;
            var world=server.World;
            var map=world.BlockAccessor;
            var floor=SurveyFloor(owner,centre);
            bool Room(Site p)=>Inside(p) && v.Zoned.Fits(Zones.For("kiln"),p.X,p.Z,false) && !taken.Contains((p.X,p.Z)) && !v.KeptOut(p);
            Site Stand(Site fire)
            {
                if (!Room(fire))return null;
                var pit=Block(fire).DownCopy();
                return ValidKilnPit(world,pit,owner) && KilnBusy(pit,owner)==null &&
                    FindKilnStand(world,pit,floor.ContainsKey) is { } pair ? Spot(pair.Stand) : null;
            }
            if(yard!=null)
            {
                var layout=yard.Plan;
                if(!Inside(yard.Hub) || !Inside(yard.Entry) || !Room(layout.Bench) ||
                    !Room(layout.Supply) || !Room(layout.Outlet) || Stand(layout.Kiln)==null ||
                    !IsBench(Block(layout.Bench),layout.Kiln))return null;
            }
            var parts=Parts(Trade.All["potter"],owner,centre,pin ?
                new[]{yard.Plan.Kiln,yard.Plan.Bench} : Array.Empty<Site>());
            var used=world.LoadedEntities.Values.OfType<Resident>().Where(r=>r.Alive)
                .SelectMany(r=>r.HeldPlaces()).Select(Spot).ToHashSet();
            var other=v.Others(Read("identity"));
            bool Walk(Site p) => Inside(p) && floor.ContainsKey(Block(p));
            bool ClearForWork(Site p)
            {
                if(!Walk(p) || !Room(p) || used.Contains(p) || other.ContainsKey(p) || Shuns?.Contains(p)==true)return false;
                var at=Block(p);
                return map.GetChunkAtBlockPos(at)!=null && MayHandle(world,at,owner) &&
                    !world.GetEntitiesAround(at.ToVec3d().Add(.5,1,.5),1.5f,2.6f,e=>e.Alive)
                        .Any(e=>Math.Abs(e.Pos.X-p.X-.5)<.9 && Math.Abs(e.Pos.Z-p.Z-.5)<.9);
            }
            bool Fits(Site p)
            {
                var at=Block(p);
                var down=at.DownCopy();
                return ClearForWork(p) && MayBreak(world,at,owner) &&
                    world.Claims.TestAccess(owner,at,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted &&
                    map.GetChunkAtBlockPos(at)!=null && map.GetChunkAtBlockPos(down)!=null &&
                    map.GetBlock(at).Id==0 && map.GetBlock(at,BlockLayersAccess.Fluid).Id==0 &&
                    map.GetBlockEntity(at)==null && map.GetBlockEntity(down)==null &&
                    Earth(map.GetBlock(down)) && map.GetBlock(down).SideSolid[BlockFacing.UP.Index];
            }
            var ground=GroundOf(map,0);
            IEnumerable<Site> Steps(Site p)
            {
                var here=At(Block(p));
                var feet=ground.Feet(here);
                foreach(var d in BlockFacing.HORIZONTALS)
                    if(ground.Step(here,feet,d.Normali.X,d.Normali.Z) is { } c) yield return Spot(At(c));
            }
            var worker=Spot(Pos.AsBlockPos);
            if(yard!=null)
            {
                if (entries is not [var a,var b] || !Walk(a) || !Walk(b) ||
                    !Steps(a).Contains(b) || !Steps(b).Contains(a))return null;
                var fire=yard.Plan.Kiln;
                Site Rim(Site p)=>p with {X=fire.X+(p.X-fire.X)/2,Z=fire.Z+(p.Z-fire.Z)/2};
                var working=new[]{yard.Primary,yard.Secondary,yard.AtSupply,yard.AtOutlet,yard.AtBench};
                if (!working.All(ClearForWork) || !ClearForWork(Rim(yard.Primary)) ||
                    !ClearForWork(Rim(yard.Secondary)))return null;
                return yard.Check(worker,parts,beds,Fits,Walk,Steps);
            }
            return FirstHomesteadPotterSearch.Find(worker,home,bin,board,entries,beds,parts,Stand,
                (p,fire)=>IsBench(Block(p),fire),Fits,Walk,Steps,ClearForWork);
        }
    }
}
