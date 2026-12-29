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
    internal sealed record PondSite(Site At,string Drawing,int[] First,Site Gate,int Volume)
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
        (string Person,string Rock,Task<(PondSite Pond,int[] Order,string Why)> Work)? ponding;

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
            if (!Alone || !Settings.Now.Fishponds.Villages || Hour<nextPond && nextPond-Hour<=Day*4 || members.Length<Fishers) return false;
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
            KeepLandOpen(c,SettlementLogic.HorizontalRadius);
            var map=api.World.GetLockFreeBlockAccessor(); var can=Reach(builder,self,c); var fill=Resident.FillOf(map,dimension,true);
            ponding=(builder.Read("identity"),rock,Task.Run(()=>ThinkOfPond(map,c,top,blocks,p=>can(p),fill)));
            return true;
        }
        const int Rough=16; // Stones that they do not count on.
        const int GateLogs=4;
        // How much of it lies in the chests of the builder and of those who gather.
        int Held(IPlayer owner,string code) => Piles.Append(Trunk).Where(p=>p!=null).Distinct().Select(p=>ChestAt(p,owner)).Where(c=>c!=null).SelectMany(Resident.Contents).Where(g=>g.Code!=null && Codes.Short(g.Code)==code).Sum(g=>g.Count);

        (PondSite Pond,int[] Order,string Why) ThinkOfPond(IBlockAccessor map,Site c,int top,int blocks,System.Func<Site,bool> can,System.Func<Cell,Fill> fill)
        {
            var known=new Dictionary<(int,int),int?>();
            int? Depth(int x,int z) => known.TryGetValue((x,z),out var d) ? d : known[(x,z)]=Sea(map,top,x,z,c.Dimension);
            var bays=BaySearch.Find((c.X,c.Z),SettlementLogic.HorizontalRadius-2,Depth,8,PondPlan.Down);
            string why=bays.Length==0 ? "there is no bay that a wall can close" : null;
            foreach (var found in bays)
            {
                if (api.Server.IsShuttingDown) throw new OperationCanceledException();
                if (PondPlan.Fit(found,top,Depth) is not { } bay) { why??="the gate has no place"; continue; }
                var pieces=PondPlan.Pieces(bay,top).Concat(PondPlan.Bridge(bay,top,Depth)).ToArray(); int stones=pieces.Count(p=>p.Role==PondPlan.Wall);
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
            if (ponding!=null && Read() is { } land) KeepLandOpen(land.Centre,SettlementLogic.HorizontalRadius); // While they think. Otherwise the sea looks like air after a while.
            if (ponding is not { Work.IsCompleted: true } thought) return;
            ponding=null;
            if (Read() is not { } v || Rights(v) is not { } owner) return;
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
            if (Of(v,site) is not { Done: true } piece) return false;
            var plan=Standing(piece); var map=api.World.BlockAccessor; var at=new BlockPos(v.Centre.Dimension);
            if (plan.Pieces.Any(p=>map.GetChunkAtBlockPos(at.Set(p.At.X,p.At.Y,p.At.Z))==null)) return false;
            int gone=Resident.Missing(api.World,piece,plan).Count(p=>!Resident.Built(map,at.Set(p.At.X,p.At.Y,p.At.Z)));
            if (gone==0) return false;
            nextHouse=Hour+.25; still.Remove(piece.Id);
            Keep(piece with {Done=false,Mends=true,Person=builder.Read("identity"),Used=RockFor(v,piece)});
            api.Logger.Notification("Village: {0} mends its fishpond, where {1} parts are gone.",v.Name,gone);
            return true;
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
        internal (System.Func<Piece,int>[] Rows,bool Steps) RowsOf(Building house,Plan plan) => house.Plan==PondPlan.Name ? (new[] {ThePond is { } site && site.At==house.At && site.Drawing==house.Drawing ? site.Rows() : p=>p.Stage},false) :
            Ringwork.OfWall(house.Plan) ? WallRows(house,plan) : (new System.Func<Piece,int>[] {p=>p.Stage},true);
    }
}
