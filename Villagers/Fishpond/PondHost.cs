using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #703. The pond of a community, as a building. First: what comes first in it, for each piece of the drawing. Gate: where the gate is.
    // Tries: how often they could not close a hole in its shore (#844).
    internal sealed record PondSite(Site At,string Drawing,int[] First,Site Gate,int Volume,int Tries=0)
    {
        internal System.Func<Piece,int> Rows()
        {
            var first=Building.Drawn(Drawing).Moved(new(At.X,At.Y,At.Z)).Pieces.Zip(First).ToDictionary(p=>p.First.At,p=>p.Second);
            return p=>first.GetValueOrDefault(p.At,p.Stage);
        }
    }

    // People at the sea who live by themselves close off a bay, once everybody has a roof. They look for the one that gives the most water for the fewest
    // stones, and begin when there are stones and reeds enough for all of it. One builder is at it, because nobody gets past somebody else on the wall.
    internal sealed partial class Membership
    {
        internal static int Fishers=4; // So many people live there at least.
        const int Reeds=18; // For the two ropes of the gate, and the one of the net.
        string PondKey => Kept("pond");
        PondSite pond; bool pondRead; double nextPond;
        (string Person,string Rock,bool Hole,Task<(PondSite Pond,int[] Order,string Why)> Work)? ponding;

        internal PondSite ThePond
        {
            get
            {
                if (pondRead) return pond;
                pondRead=true;
                try { if (save.GetData(PondKey) is { Length: >0 } raw) pond=JsonSerializer.Deserialize<PondSite>(raw); }
                catch (Exception e) { api.Logger.Warning("The fishpond of the village cannot be read, so they think of it anew: {0}",e.Message); }
                if (pond is { } p && (p.At==null || p.Gate==null || p.First==null || Building.Drawn(p.Drawing ?? "")==null)) pond=null;
                return pond;
            }
            private set { save.StoreData(PondKey,value==null ? Array.Empty<byte>() : JsonSerializer.SerializeToUtf8Bytes(value)); (pond,pondRead)=(value,true); }
        }
        static Building Of(Register v,PondSite p) => v.Buildings?.FirstOrDefault(b=>!b.Quit && b.At==p.At && b.Drawing==p.Drawing);

        // How deep the sea is in this column. 0 is firm land at the height of the water. Null is anything else, such as a hollow where the water would run in, or fresh water.
        internal static int? Sea(IBlockAccessor map,int top,int x,int z,int dimension)
        {
            var p=new BlockPos(x,top,z,dimension);
            if (map.GetChunkAtBlockPos(p)==null) return null;
            if (map.GetBlock(p,BlockLayersAccess.Fluid).LiquidCode is not { } liquid) return map.GetBlock(p).SideSolid.All ? 0 : null;
            int deep=0;
            if (liquid=="saltwater") for (;deep<30 && map.GetBlock(p,BlockLayersAccess.Fluid).LiquidCode=="saltwater";p.Y--) deep++;
            return deep>0 ? deep : null;
        }

        // True when they think about it.
        bool WantPond(Register v,Grant[] members,Resident builder,IPlayer self)
        {
            if (!Settings.Now.Fishponds.Villages || Hour<nextPond && nextPond-Hour<=Day*4 || members.Length<Fishers) return false;
            // Somebody has to fetch the stones. There are few trees by the sea, and the gate and the plank over it take hardly any wood.
            if (members.All(g=>g.Terms.Duty!="arborist") || ToolChest(v,"saw",self)==null || !Gatherers(v,self) && Trunks(v,self)<GateLogs)
            {
                nextPond=Hour+.5;
                api.Logger.VerboseDebug("Village: {0} has nobody who gathers, no saw, or no wood for the gate of a fishpond.",v.Name);
                return false;
            }
            if (ponding!=null) return true;
            if (ThePond is { } known) { if (Of(v,known)!=null) return false; ThePond=null; }
            nextPond=Hour+Day*2;
            // Of which rock the most lies there, and how many blocks that gives. Not every stone is where somebody gets to.
            var stones=Untold(v);
            string rock=stones.Select(s=>(Rock:Handwork.Star(s.Key,"stone-*"),s.Value)).Where(s=>!string.IsNullOrEmpty(s.Rock)).OrderByDescending(s=>s.Value).ThenBy(s=>s.Rock,StringComparer.Ordinal).Select(s=>s.Rock).FirstOrDefault();
            int blocks=rock==null ? 0 : (stones["stone-"+rock]-Rough)/9*2; var lying=Look(v);
            int ropes=Held(self,Handwork.Rope), reeds=Handwork.Reeds.Max(r=>Fetchable(v,lying,r,Reeds)+Held(self,r));
            if (blocks<BaySearch.Shortest*2 || ropes*Reeds/2+reeds<Reeds) { api.Logger.VerboseDebug("Village: {0} has stones for {1} blocks, {2} reeds and {3} ropes. That is too little for a fishpond.",v.Name,blocks,reeds,ropes); return false; }
            int dimension=v.Centre.Dimension, top=api.World.SeaLevel-1; var c=v.Centre;
            if (Math.Abs(top-c.Y)>SettlementLogic.VerticalRadius-4) return false;
            KeepLandOpen(c,v.Estate.Reach); var ours=v.Estate;
            var map=api.World.GetLockFreeBlockAccessor(); var can=Reach(builder,self,c); var fill=Resident.FillOf(map,dimension,true);
            var others=taken;
            ponding=(builder.Read("identity"),rock,false,Task.Run(()=>ThinkOfPond(map,ours,top,blocks,p=>can(p),fill,others)));
            return true;
        }
        const int Rough=16; // Stones that they do not count on.
        const int GateLogs=4;
        // How much of it lies in the chests of the builder and of those who gather.
        int Held(IPlayer owner,string code) => Piles.Append(Trunk).Where(p=>p!=null).Distinct().Select(p=>ChestAt(p,owner)).Where(c=>c!=null).SelectMany(Resident.Contents).Where(g=>g.Code!=null && Codes.Short(g.Code)==code).Sum(g=>g.Count);

        (PondSite Pond,int[] Order,string Why) ThinkOfPond(IBlockAccessor map,Estate ours,int top,int blocks,System.Func<Site,bool> can,System.Func<Cell,Fill> fill,HashSet<(int X,int Z)> others)
        {
            var known=new Dictionary<(int,int),int?>(); var c=ours.Middle;
            int? Depth(int x,int z) => known.TryGetValue((x,z),out var d) ? d : known[(x,z)]=Sea(map,top,x,z,c.Dimension);
            var bays=BaySearch.Find((c.X,c.Z),ours.Reach-2,Depth,32,PondPlan.Down).Where(b=>b.Wall.All(w=>ours.Has(w.X,w.Z))).Take(8).ToArray(); // The whole wall stands on their own land.
            string why=bays.Length==0 ? "there is no bay that a wall can close" : null;
            foreach (var found in bays)
            {
                if (api.Server.IsShuttingDown) throw new OperationCanceledException();
                if (PondPlan.Fit(found,top,Depth) is not { } bay) { why??="the gate has no place"; continue; }
                var pieces=PondPlan.Pieces(bay,top).Concat(PondPlan.Bridge(bay,top,Depth)).ToArray(); int stones=pieces.Count(p=>p.Role==PondPlan.Wall);
                if (others.Count>0 && pieces.Any(p=>others.Contains((p.At.X,p.At.Z)))) { why??="somebody builds there or has claimed it"; continue; } // #911
                if (stones>blocks) { why??=$"it takes {stones} blocks, and the stones are enough for {blocks}"; continue; }
                foreach (bool first in new[] {true,false})
                    foreach (var shore in PondPlan.Shores(bay,top,first,(x,y,z)=>Resident.Footing(map,new(x,y,z,c.Dimension))))
                    {
                        if (!can(new(shore.X,shore.Y,shore.Z,c.Dimension))) { why??="nobody gets to its shore"; continue; }
                        var (drawing,plan)=PondPlan.Draw(pieces,shore); var rows=PondPlan.Rows(bay,first);
                        var mind=new Rehearsal(fill,(p,f,more,from)=>Resident.SiteWays(p,f,more,from),_=>false) {Rank=rows};
                        if (mind.Build(plan,plan.Front[1],out _) is { } stuck) { why??=$"nobody gets to a {Material.Name(stuck.Role,1)} at {stuck.At}"; continue; }
                        var gate=bay.Wall[bay.Gate];
                        return (new(new(plan.Corner.X,plan.Corner.Y,plan.Corner.Z,c.Dimension),drawing,plan.Pieces.Select(rows).ToArray(),new(gate.X,top,gate.Z,c.Dimension),bay.Volume),mind.Order,null);
                    }
                why??="nobody can stand at the end of the wall";
            }
            return (null,null,why);
        }

        // Each second, as for the wall.
        void WatchPond()
        {
            if (ponding!=null && Read() is { } land) KeepLandOpen(land.Centre,land.Estate.Reach); // While they think. Otherwise the sea looks like air after a while.
            if (ponding is not { Work.IsCompleted: true } thought) return;
            ponding=null;
            if (Read() is not { } v || Rights(v) is not { } owner) return;
            if (thought.Hole) { BeginToClose(v,owner,thought.Person,thought.Rock,thought.Work); return; }
            if (!thought.Work.IsCompletedSuccessfully) { nextPond=Hour+Day*3; api.Logger.Warning("Nobody could think of a fishpond: {0}",thought.Work.Exception?.GetBaseException()); return; }
            var (site,order,why)=thought.Work.Result;
            if (site==null) { nextPond=Hour+Day*3; api.Logger.Notification("Village: {0} has no place for a fishpond, because {1}.",v.Name,why); return; }
            if (v.Active(thought.Person,Hour)?.Terms.Duty!="builder" || v.Buildings?.Any(b=>b.Person==thought.Person && !b.Done && !b.Room)==true) { nextPond=Hour+.5; return; }
            var piece=new Building(Guid.NewGuid().ToString("N"),PondPlan.Name,thought.Person,site.At,0,new()) {Drawing=site.Drawing,Order=order,Land=true,
                Used=new() {[PondPlan.Wall]=PondPlan.Stone.Replace("*",thought.Rock)}};
            if (Hindrance(v,owner,Standing(piece),ref order) is { } problem) { nextPond=Hour+Day*3; api.Logger.Notification("Village: {0} cannot build its fishpond: {1}",v.Name,problem); return; }
            ThePond=site;
            Store(v,v.Build(piece));
            api.Logger.Notification("Village: {0} begins a fishpond of {1} blocks of water at {2}. It takes {3} blocks of stone.",v.Name,site.Volume,Location(Block(site.Gate)),Standing(piece).Pieces.Count(p=>p.Role==PondPlan.Wall));
        }

        // They get no further with it. What stands of it stays there, and they look for another bay later. One that was finished once stays theirs, with the hole in it, and they try
        // again after a day (#841).
        bool GiveUpPond(Register v,Building house,string reason)
        {
            if (house.Plan!=PondPlan.Name) return false;
            if (ThePond is { } site && (site.At!=house.At || site.Drawing!=house.Drawing)) // #844. A hole in the shore. What stands of it stays there, and they think again.
            {
                GiveUp(v,house); NotClosed(site,reason);
                return true;
            }
            if (house.Mends)
            {
                api.Logger.Notification("Village: {0} leaves its fishpond open for now: {1}.",v.Name,reason);
                still.Remove(house.Id); shutOut.Remove(house.Id);
                Keep(house with {Done=true}); nextPondLook=Hour+Day;
                return true;
            }
            api.Logger.Notification("Village: {0} gives up its fishpond: {1}.",v.Name,reason);
            GiveUp(v,house); ThePond=null; nextPond=Hour+Day*4;
            return true;
        }

        // A storm or somebody else has taken a block out of it. They put that right before they begin anything new.
        double nextPondLook;
        bool MendPond(Register v,Resident builder)
        {
            if (ThePond is not { } site || Hour<nextPondLook && nextPondLook-Hour<=Day) return false;
            nextPondLook=Hour+1;
            if (Of(v,site)==null) return false;
            var all=v.Buildings.Where(b=>!b.Quit && b.Plan==PondPlan.Name).ToArray(); var map=api.World.BlockAccessor; var at=new BlockPos(v.Centre.Dimension);
            if (all.Any(b=>!b.Done || Standing(b).Pieces.Any(p=>map.GetChunkAtBlockPos(at.Set(p.At.X,p.At.Y,p.At.Z))==null))) return false;
            var (piece,gone)=all.Select(b=>(Piece:b,Gone:Resident.Missing(api.World,b,Standing(b)).Count(p=>!Resident.Built(map,at.Set(p.At.X,p.At.Y,p.At.Z))))).FirstOrDefault(b=>b.Gone>0);
            if (piece==null) return CloseHole(v,site,builder);
            nextHouse=Hour+.25; still.Remove(piece.Id);
            Keep(piece with {Done=false,Mends=true,Person=builder.Read("identity"),Used=RockFor(v,piece)});
            api.Logger.Notification("Village: {0} mends its fishpond, where {1} parts are gone.",v.Name,gone);
            return true;
        }

        // #844. Somebody has dug through the natural shore, or the land there has changed. The pond runs together with the sea, and their wall is whole. They close the hole with more blocks
        // of wall, from wherever somebody can stand. After three times without success the fish are gone, and they look for another bay.
        const int Hole=12, Tries=3;
        bool CloseHole(Register v,PondSite site,Resident builder)
        {
            if (ponding!=null) return true;
            var map=api.World.BlockAccessor; var c=v.Centre; var at=new BlockPos(c.Dimension);
            if (map.GetBlockEntity(Block(site.Gate)) is not FishGate gate || Rights(v) is not { } owner) return false;
            if (gate.Whole && site.Tries>0) ThePond=site with {Tries=0};
            if (gate.Leak is not { } hole || hole.Any(p=>Resident.Built(map,at.Set(p.X,p.Y,p.Z)))) return false; // Closed, and the gate has not looked again yet.
            if (hole.Length is 0 or >Hole) { NotClosed(site,"the opening is too wide"); return false; }
            string rock=RockFor(v,Of(v,site)).GetValueOrDefault(PondPlan.Wall) is { } used ? Handwork.Star(used,PondPlan.Stone) : null;
            if (string.IsNullOrEmpty(rock)) return false;
            KeepLandOpen(c,v.Estate.Reach);
            var sea=api.World.GetLockFreeBlockAccessor(); var can=Reach(builder,owner,c); var fill=Resident.FillOf(sea,c.Dimension,true);
            ponding=(builder.Read("identity"),rock,true,Task.Run(()=>ThinkOfHole(sea,hole,site,p=>can(p),fill)));
            return true;
        }

        static (PondSite Pond,int[] Order,string Why) ThinkOfHole(IBlockAccessor map,(int X,int Y,int Z)[] hole,PondSite site,System.Func<Site,bool> can,System.Func<Cell,Fill> fill)
        {
            int dimension=site.Gate.Dimension; var pieces=hole.Select(p=>new Piece(new(p.X,p.Y,p.Z),PondPlan.Wall)).ToArray();
            foreach (var from in PondPlan.Beside(hole,site.Gate.Y,(x,y,z)=>Resident.Footing(map,new(x,y,z,dimension))).Where(c=>can(new(c.X,c.Y,c.Z,dimension))).Take(12))
            {
                var (drawing,plan)=PondPlan.Draw(pieces,from); var rows=PondPlan.Outward(plan);
                var mind=new Rehearsal(fill,(p,f,more,start)=>Resident.SiteWays(p,f,more,start),_=>false) {Rank=rows};
                if (mind.Build(plan,plan.Front[1],out _)==null) return (site with {At=new(plan.Corner.X,plan.Corner.Y,plan.Corner.Z,dimension),Drawing=drawing},mind.Order,null);
            }
            return (null,null,"nobody gets to the hole from the shore");
        }

        void BeginToClose(Register v,IPlayer owner,string person,string rock,Task<(PondSite Pond,int[] Order,string Why)> work)
        {
            if (ThePond is not { } site) return;
            if (!work.IsCompletedSuccessfully) { api.Logger.Warning("Nobody could think of how to close a hole at the fishpond: {0}",work.Exception?.GetBaseException()); NotClosed(site,"nobody knows how"); return; }
            var (hole,order,why)=work.Result;
            if (hole==null) { NotClosed(site,why); return; }
            if (v.Active(person,Hour)?.Terms.Duty!="builder") { nextPondLook=Hour+.5; return; }
            var piece=new Building(Guid.NewGuid().ToString("N"),PondPlan.Name,person,hole.At,0,new()) {Drawing=hole.Drawing,Order=order,Land=true,Mends=true,
                Used=new() {[PondPlan.Wall]=PondPlan.Stone.Replace("*",rock)}};
            if (Hindrance(v,owner,Standing(piece),ref order) is { } problem) { NotClosed(site,problem); return; }
            nextHouse=Hour+.25;
            Store(v,v.Build(piece));
            api.Logger.Notification("Village: {0} closes a hole in the shore of its fishpond at {1}. It takes {2} blocks of stone.",v.Name,Location(Block(hole.At)),Standing(piece).Pieces.Length);
        }

        void NotClosed(PondSite site,string why)
        {
            if (Read() is not { } v) return;
            nextPondLook=Hour+Day;
            if (site.Tries+1<Tries)
            {
                ThePond=site with {Tries=site.Tries+1};
                api.Logger.Notification("Village: {0} cannot close the hole at its fishpond now: {1}.",v.Name,why.TrimEnd('.'));
                return;
            }
            api.Logger.Notification("Village: {0} gives up its fishpond, because the sea comes in and they cannot close it: {1}.",v.Name,why.TrimEnd('.'));
            foreach (var b in v.Buildings.Where(b=>!b.Quit && b.Plan==PondPlan.Name).ToArray()) GiveUp(Read(),b);
            ThePond=null; nextPond=Hour+Day*4;
        }

        // The kind of rock that they began with may be used up. A block of another one closes the hole just as well.
        Dictionary<string,string> RockFor(Register v,Building piece)
        {
            const int one=9; // Stones for two blocks.
            var used=piece.Used ?? new();
            if (Rights(v) is not { } owner || !used.TryGetValue(PondPlan.Wall,out var block)) return used;
            var lie=Untold(v); int Of(string rock) => lie.GetValueOrDefault("stone-"+rock)+Held(owner,"stone-"+rock);
            string now=Handwork.Star(block,PondPlan.Stone);
            if (Of(now)>=one) return used;
            var other=lie.Keys.Select(k=>Handwork.Star(k,"stone-*")).Where(r=>!string.IsNullOrEmpty(r)).OrderByDescending(Of).ThenBy(r=>r,StringComparer.Ordinal).FirstOrDefault();
            return other==null || Of(other)<one ? used : new(used) {[PondPlan.Wall]=PondPlan.Stone.Replace("*",other)};
        }

        // What comes first in a building of rows, and whether they may stand on something else while they build it.
        internal (System.Func<Piece,int>[] Rows,bool Steps) RowsOf(Building house,Plan plan) => house.Plan==PondPlan.Name ? (new[] {ThePond is { } site && site.At==house.At && site.Drawing==house.Drawing ? site.Rows() : PondPlan.Outward(plan)},false) :
            Ringwork.OfWall(house.Plan) ? WallRows(house,plan) : (new System.Func<Piece,int>[] {p=>p.Stage},true);
    }
}
