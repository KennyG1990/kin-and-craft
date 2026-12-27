using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #454. A camp decides what becomes of a house in which nobody lives any more. In a village of a player the player decides.
    internal sealed partial class Membership
    {
        // Since when a house is empty, and when a family last found no place for a larger one. Saved, because a server may end every day.
        sealed record Vacancies(Dictionary<string,double> Since,double Asked);
        string VacantKey => Kept("empty");
        Vacancies vacant;
        Vacancies Empties
        {
            get
            {
                if (vacant!=null) return vacant;
                try { if (save.GetData(VacantKey) is { } raw) vacant=JsonSerializer.Deserialize<Vacancies>(raw); }
                catch (JsonException e) { api.Logger.Warning("Nobody knows any more since when a house is empty: {0}",e.Message); }
                return vacant=vacant is { Since: not null } ? vacant : new(new(),Never);
            }
            set { save.StoreData(VacantKey,JsonSerializer.SerializeToUtf8Bytes(value)); vacant=value; }
        }
        const double Never=-1e6;
        double NoGround { get => Empties.Asked; set => Empties=Empties with {Asked=value}; }
        double nextOld;
        (Building House,bool Floored,string Person,Task<int[]> Order)? razing;
        (string House,int Left,double Since,double Next) falling; // How far they are with one, and since when.

        // True while they think about it, or when somebody begins.
        bool Retire(Register v)
        {
            if (razing is { } thinks) return Raze(v,thinks);
            if (Hour<nextOld && nextOld-Hour<1) return false;
            nextOld=Hour+.25;
            if (homeThinking!=null || v.Buildings?.Any(b=>!b.Done && !b.Room && !b.Quit)==true || Rights(v) is not { } self) return false;
            var members=Members(v); var houses=HouseOfBed(v);
            if (houses.Count==0 || !AtHome(v,members)) return false;
            var lived=members.Select(g=>houses.GetValueOrDefault(g.Terms.Bed)).ToHashSet();
            var since=new Dictionary<string,double>(); var empty=new List<Moved.Vacant>();
            foreach (var beds in houses.GroupBy(h=>h.Value))
            {
                var house=v.Buildings[beds.Key-1];
                if (lived.Contains(beds.Key) || !Bare(v,house,self)) continue;
                since[house.Id]=Empties.Since.TryGetValue(house.Id,out double was) && was<=Hour ? was : Hour;
                empty.Add(new(house.Id,beds.Count(),(Hour-since[house.Id])/Day));
            }
            if (since.Count!=Empties.Since.Count || since.Any(s=>Empties.Since.GetValueOrDefault(s.Key,-1)!=s.Value)) Empties=Empties with {Since=since};
            if (empty.Count==0) return false;
            bool expects=RoomForMore(v,members,self) || Expected>0;
            if (Moved.Down(empty,FreeBeds(v,self)-Expected,expects,Hour-NoGround is >=0 and var ago && ago<Day*4) is not { } id) return false;
            if (members.FirstOrDefault(g=>g.Terms.Duty=="builder") is not { } builds || Loaded(builds.Terms.Person) is not { } builder || Founder.Beside(builder,v.Owner) is not { } founder || BuilderFor(v,founder) is not { } ready) return false;
            var old=v.Buildings.Single(b=>b.Id==id); var before=Drawn(old);
            if (!Stores(before,old.At.Dimension,self)) return false;
            // Where there is not enough earth for all of it the floor stays. A hole is worse than a few boards in the grass.
            var goes=old with {Razes=true,Floored=old.Land || Soils(v,self)<before.Pieces.Count(p=>Growth.Boards(p.Role))}; var plan=Standing(goes);
            InSight(old.At.Dimension,plan.Pieces.Select(p=>p.At));
            var fill=Resident.FillOf(api.World.GetLockFreeBlockAccessor(),old.At.Dimension); var front=Front(goes,plan); var exit=new Cell(front.X,front.Y,front.Z);
            var free=Resident.Clear(api.World,api.World.GetLockFreeBlockAccessor(),v.Centre,self);
            var gone=plan.Pieces.Except(Resident.Missing(api.World,goes,plan)).ToArray();
            razing=(old,goes.Floored,ready.Read("identity"),Task.Run(()=>Growth.Raze(plan,before,gone,exit,fill,(f,more,from)=>api.Server.IsShuttingDown ? throw new OperationCanceledException() : Resident.SiteWays(plan,f,more,from),free)));
            return true;
        }

        // Everybody has a bed in a house, and nobody is on the way to one.
        bool AtHome(Register v,Grant[] members) => members.Length>0 && promised.Count==0 && !members.Any(g=>Unsure(g.Terms.Bed) || !Indoors(g.Terms.Bed)) && !Coming.Waiting.Any(g=>v.Active(g.Person,Hour)==null);

        // Nothing lies in there, nobody works, lies or stands there, and everything in it belongs to the house. What somebody has put there keeps it.
        bool Bare(Register v,Building house,IPlayer self)
        {
            var plan=Drawn(house); var map=api.World.BlockAccessor; var floor=plan.Floor.ToHashSet(); var inside=floor.Select(c=>(c.X,c.Z)).ToHashSet();
            if ((v.Workplaces ?? Array.Empty<Workshop>()).Any(w=>w.Places.Values.Any(p=>inside.Contains((p.X,p.Z))))) return false;
            var own=plan.Pieces.SelectMany(p=>p.Takes()).ToHashSet(); var at=new BlockPos(house.At.Dimension);
            foreach (var c in floor.SelectMany(c=>new[] {c,c with {Y=c.Y+1},c with {Y=c.Y+2}}).Concat(own).Distinct())
            {
                if (map.GetChunkAtBlockPos(at.Set(c.X,c.Y,c.Z))==null) return false;
                if (!own.Contains(c) && Resident.Built(map,at)) return false;
                var there=map.GetBlockEntity(at);
                if (there is BlockEntityBed { MountedBy: not null } || there is IBlockEntityContainer { Inventory: { } keeps } && keeps.Any(s=>!s.Empty)) return false;
            }
            // Nor while somebody looks into the chest there.
            return plan.Pieces.Where(p=>p.Role=="chest").All(p=>ChestAt(new(p.At.X,p.At.Y,p.At.Z,house.At.Dimension),self)!=null) &&
                !api.World.LoadedEntities.Values.OfType<EntityPlayer>().Any(e=>e.Pos.Dimension==house.At.Dimension && floor.Contains(new(e.Pos.AsBlockPos.X,e.Pos.AsBlockPos.Y,e.Pos.AsBlockPos.Z)));
        }

        // Whether their chests have room for all that comes out of it.
        bool Stores(Plan plan,int dimension,IPlayer self)
        {
            var map=api.World.BlockAccessor; var at=new BlockPos(dimension);
            int needs=plan.Pieces.Where(p=>!p.Ground).Select(p=>map.GetBlock(at.Set(p.At.X,p.At.Y,p.At.Z))).Where(b=>b.Id!=0).GroupBy(b=>b.Code).Sum(g=>(g.Count()+g.First().MaxStackSize-1)/Math.Max(1,g.First().MaxStackSize));
            int free=Piles.Append(Trunk).Where(p=>p!=null).Distinct().Sum(p=>ChestAt(p,self)?.Count(s=>s.Empty) ?? 0);
            if (free>needs+1) return true;
            api.Logger.VerboseDebug("Village: an old house stays, because the chests have {0} free slots and it takes {1}.",free,needs);
            return false;
        }
        int Soils(Register v,IPlayer self) => Trunk is { } trunk && ChestAt(trunk,self) is { } chest ? chest.Where(s=>!s.Empty && Resident.Plain(s) is { } code && Material.Fits("earth",code)).Sum(s=>s.StackSize) : 0;

        bool Raze(Register v,(Building House,bool Floored,string Person,Task<int[]> Order) thinks)
        {
            if (!thinks.Order.IsCompleted) return true;
            razing=null;
            if (thinks.Order.Exception is { } failed) { api.Logger.Warning("Nobody could think of a way to take down a house: {0}",failed.GetBaseException()); nextOld=Hour+Day; return false; }
            var at=Location(Front(thinks.House,Drawn(thinks.House)));
            if (thinks.Order.Result is not { } order) { api.Logger.Notification("Village: {0} found no way to take down the old house at {1}.",v.Name,at); nextOld=Hour+Day; return false; }
            // Somebody may have moved in meanwhile, or put something there.
            var members=Members(v); var houses=HouseOfBed(v);
            if (v.Buildings?.FirstOrDefault(b=>b.Id==thinks.House.Id && b.Done && b.Was==null) is not { } old || v.Active(thinks.Person,Hour)==null || !AtHome(v,members) || Rights(v) is not { } self ||
                members.Any(g=>houses.TryGetValue(g.Terms.Bed,out int n) && v.Buildings[n-1].Id==old.Id) || !Bare(v,old,self)) return false;
            Store(v,v.Build(old with {Done=false,Razes=true,Floored=thinks.Floored,Person=thinks.Person,Order=order,Steps=null}));
            Empties=new(Empties.Since.Where(s=>s.Key!=old.Id).ToDictionary(s=>s.Key,s=>s.Value),Never);
            api.Logger.Notification("Village: {0} takes down the old house at {1}. Nobody lives there any more.",v.Name,at);
            return true;
        }

        // Whether this place is part of a house that comes down.
        bool ComesDown(Register v,Site p) => v.Buildings?.Any(b=>b.Razes && b.At.Dimension==p.Dimension && Drawn(b).Pieces.Any(q=>q.At.X==p.X && q.At.Y==p.Y && q.At.Z==p.Z))==true;

        // Before the first part is gone somebody may still change it. Then the house stays as it is.
        bool Spared(Building house,Plan plan,IPlayer self)
        {
            int all=plan.Pieces.Count(p=>p.Goes);
            if (Resident.Missing(api.World,house,plan).Count(p=>p.Goes)<all || Read() is not { } v || Bare(v,house,self)) return false;
            Store(v,v.Build(house with {Done=true,Razes=false,Floored=false,Order=null,Steps=null}));
            api.Logger.Notification("Village: the old house at {0} stays, because somebody needs it.",Location(Front(house,plan)));
            return true;
        }

        // #466. Nobody gets to the place, and nothing of the house stands. So they think of another one.
        (string House,double Since) shutOut;
        bool CutOff(Register v,Building house)
        {
            bool says=Loaded(house.Person)?.Read("lacking") is { } lacks && lacks.Contains("building site") && lacks.Contains("out of reach");
            if (!says) { shutOut=default; return false; }
            if (shutOut.House!=house.Id || Hour<shutOut.Since) shutOut=(house.Id,Hour);
            if (Hour-shutOut.Since<Day/4) return false;
            var plan=Standing(house);
            shutOut=(house.Id,Hour);
            if (Resident.Missing(api.World,house,plan).Length<plan.Pieces.Length) return false;
            if (Ringwork.OfWall(house.Plan)) { Leave(v,house,"nobody gets there"); return true; }
            api.Logger.Notification("Village: {0} gives up a house at {1}, because nobody gets there.",v.Name,Location(Front(house,plan)));
            GiveUp(v,house);
            nextHouse=Hour;
            return true;
        }

        // They cannot finish it, for more than a day. What is left of it stays there, so that they can build again. True when they gave up.
        bool Stuck(Register v,Building house)
        {
            if (falling.House==house.Id && Hour<falling.Next && falling.Next-Hour<1) return false;
            int left=Resident.Missing(api.World,house,Standing(house)).Length;
            if (falling.House!=house.Id || left!=falling.Left || Hour<falling.Since) falling=(house.Id,left,Hour,0);
            falling.Next=Hour+.25;
            if (Hour-falling.Since<Day*1.5) return false;
            api.Logger.Notification("Village: {0} leaves an old house as it is. {1} parts of it still stand.",v.Name,left);
            GiveUp(v,house);
            return true;
        }
    }
}
