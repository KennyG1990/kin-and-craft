using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace VillageSample
{
    // #524. One piece of the wall, as a building that somebody can put up in a day or so.
    // N: which one it is on the way around. Walk: where a guard goes along on it, three numbers for each block.
    internal sealed record WallPart(int N,string Name,Site At,string Drawing,int[] Ground,int[] Walk)
    {
        // #540. Of a kit: which one, how far around the village this piece is, and what comes first in it.
        public string Kit {get;init;}
        public int Along {get;init;}=-1;
        public int[] First {get;init;}
        internal int Way => Along<0 ? N : Along;
        internal System.Func<Piece,int> Rows()
        {
            var first=Building.Drawn(Drawing).Moved(new(At.X,At.Y,At.Z)).Pieces.Zip(First).GroupBy(p=>(p.First.At,p.First.Role)).ToDictionary(g=>g.Key,g=>g.First().Second);
            return p=>first.TryGetValue((p.At,p.Role),out int n) ? n : p.Digs ? Ringwork.Ditch : p.Stage; // The ditch before anything else, or they shut themselves out of it.
        }
    }
    internal sealed record Wall(WallPart[] Parts);

    // People who live by themselves put a wall around all that they have, once everybody has a roof. The line is thought out once. After
    // that the builder does one piece after the other, and a roof that somebody needs comes before the next piece.
    internal sealed partial class Membership
    {
        const int High=SettlementLogic.VerticalRadius-6; // How far above or below the middle of the village it may stand.
        const int Hoped=20; // #539. For so many people they leave room behind the wall.
        const int WallBeyond=Ringwork.Outskirts-Ringwork.Wide-3; // How far outside of their land its line may run.
        // How far they walk around their middle.
        internal int Walks => TheirWall==null ? 0 : Ringwork.Outskirts;
        internal static int Protects=6; // So many people live there at least. Until the simulation decides about it.
        string WallKey => Kept("wall");
        Wall wall; bool wallRead; double nextWall;
        Task<(Wall Wall,string Why)> lining;
        (string Person,WallPart Part,Task<(int[] Ground,int[] Order)?> Work)? wallThinking;

        internal Wall TheirWall
        {
            get
            {
                if (wallRead) return wall;
                wallRead=true;
                try { if (save.GetData(WallKey) is { Length: >0 } raw) wall=JsonSerializer.Deserialize<Wall>(raw); }
                catch (Exception e) { api.Logger.Warning("The wall of the village cannot be read, so they think of it anew: {0}",e.Message); }
                if (wall?.Parts==null || wall.Parts.Any(p=>p?.At==null || p.Walk==null || Building.Drawn(p.Drawing ?? "")==null)) wall=null;
                return wall;
            }
            private set { save.StoreData(WallKey,value==null ? Array.Empty<byte>() : JsonSerializer.SerializeToUtf8Bytes(value)); (wall,wallRead,wallGround)=(value,true,null); putOff.Clear(); }
        }

        // The land that the wall takes or is going to take, from the ditch to the way behind the trunks. Nothing else comes there.
        HashSet<(int X,int Z)> wallGround;
        internal HashSet<(int X,int Z)> WallGround
        {
            get
            {
                if (TheirWall is not { } ring) return new();
                if (wallGround!=null) return wallGround;
                var all=new HashSet<(int,int)>();
                foreach (var part in ring.Parts)
                {
                    var plan=Building.Drawn(part.Drawing).Moved(new(part.At.X,part.At.Y,part.At.Z));
                    all.UnionWith(plan.Pieces.Select(p=>(p.At.X,p.At.Z)).Concat(part.Ground.Select(n=>Footholds.Place(plan,-Math.Abs(n))).Select(c=>(c.X,c.Z))));
                    if (part.Kit!=null) all.UnionWith(part.Walk.Chunk(3).Select(w=>(w[0],w[2]))); // Behind a narrow wall the guards go on the ground.
                }
                return wallGround=all;
            }
        }
        // What lies within the wall, or null when there is none.
        HashSet<(int X,int Z)> Within(Register v) => WallGround is { Count: >0 } line ? Ringwork.Within(line,(v.Centre.X,v.Centre.Z),v.Estate.Reach+Ringwork.Outskirts+1) : null;

        // Pieces that could not be done. Each one waits for itself, and a little longer each time.
        readonly Dictionary<int,(double Until,int Times)> putOff=new();
        const int Vain=5;
        void PutOff(Register v,WallPart part,string reason)
        {
            int times=putOff.GetValueOrDefault(part.N).Times+1;
            putOff[part.N]=(Hour+Math.Min(Day*4,Day/4*Math.Pow(2,times-1)),times);
            nextWall=0; // #861. Another piece may be possible, and it comes before a house.
            api.Logger.Notification("Village: {0} waits with a piece of the wall at {1}: {2}",v.Name,Location(Block(part.At)),reason);
            if (times<Vain || TheirWall is not { } ring || ring.Parts.Any(p=>Of(v,p)!=null)) return;
            // Nothing of it stands. Perhaps there is a better line.
            TheirWall=null; nextWall=Hour+Day;
            api.Logger.Notification("Village: {0} thinks of another line for the wall.",v.Name);
        }

        // They get no further with this piece for more than a day. A roof and the other pieces do not wait for it. What stands of it stays, and counts when they begin it again.
        bool HeldUp(Register v,Building piece)
        {
            if (!PondPlan.InRows(piece.Plan) || Halted(v,piece) is not { } left) return false;
            if (GiveUpPond(v,piece,$"nobody gets any further with it, and {left} parts are missing")) return true;
            Leave(v,piece,$"nobody gets any further with it, and {left} parts are missing");
            return true;
        }
        void Leave(Register v,Building piece,string reason)
        {
            GiveUp(v,piece);
            if (TheirWall?.Parts.FirstOrDefault(p=>p.At==piece.At && p.Drawing==piece.Drawing) is { } part) PutOff(Read(),part,reason);
        }

        // #538. A finished piece that lacks something again is put right before they begin anything new. What somebody else has put in its
        // place stays, because it closes the gap as well.
        double nextMend;
        bool Mend(Register v,Resident builder)
        {
            if (TheirWall is not { } ring || Hour<nextMend && nextMend-Hour<=1) return false;
            nextMend=Hour+1;
            var map=api.World.BlockAccessor; var at=new BlockPos(v.Centre.Dimension);
            foreach (var part in ring.Parts)
            {
                if (Of(v,part) is not { Done: true } piece) continue;
                var plan=Standing(piece);
                if (plan.Pieces.Any(p=>map.GetChunkAtBlockPos(at.Set(p.At.X,p.At.Y,p.At.Z))==null)) continue; // Land that is not loaded looks like air.
                var gone=Resident.Missing(api.World,piece with {Evened=false},plan).Where(p=>!p.Digs && !Resident.Built(map,at.Set(p.At.X,p.At.Y,p.At.Z))).ToArray();
                if (gone.Length==0) continue;
                nextHouse=Hour+.25; still.Remove(piece.Id);
                Keep(piece with {Done=false,Mends=true,Evened=!gone.Any(p=>p.Ground),Person=builder.Read("identity")});
                api.Logger.Notification("Village: {0} mends the wall at {1}, where {2} parts are gone.",v.Name,Location(Block(part.At)),gone.Length);
                return true;
            }
            return false;
        }

        // The leaves of the gates in the wall, once they stand. They are shut again, whoever has left them open.
        (Wall Of,int Many,BlockPos[] Leaves) gateway;
        internal BlockPos[] Gateway(Register v)
        {
            if (TheirWall is not { } ring) return Array.Empty<BlockPos>();
            var gates=ring.Parts.Where(p=>p.Name==Ringwork.WallGate && Of(v,p) is { Done: true }).ToArray();
            if (!ReferenceEquals(gateway.Of,ring) || gateway.Many!=gates.Length)
                gateway=(ring,gates.Length,gates.SelectMany(g=>Building.Drawn(g.Drawing).Moved(new(g.At.X,g.At.Y,g.At.Z)).Pieces).Where(p=>p.Opens).Select(p=>new BlockPos(p.At.X,p.At.Y,p.At.Z,v.Centre.Dimension)).ToArray());
            return gateway.Leaves;
        }

        // The building that this piece has become, also when it is not finished yet.
        static Building Of(Register v,WallPart part) => v.Buildings?.FirstOrDefault(b=>!b.Quit && b.At==part.At && b.Drawing==part.Drawing);

        // True when they think about it or begin a piece. Nothing more urgent is left when this is asked.
        bool WantWall(Register v,Grant[] members,Resident builder,IPlayer self)
        {
            if (Hour<nextWall || members.Length<Protects || !Gatherers(v,self)) return false;
            if (TheirWall is { } known)
            {
                if (wallThinking!=null) return true;
                var open=known.Parts.Where(p=>Of(v,p)==null && !(putOff.TryGetValue(p.N,out var w) && Hour<w.Until && w.Until-Hour<=Day*4)).OrderBy(p=>p.N).ToArray();
                if (open.Length==0) return false; // It stands, or the rest has to wait.
                // The gate is the first one. What the ditch of one piece gives too much lies in the chest then, and goes into one that lacks it.
                int earth=Trunk is { } trunk && ChestAt(trunk,self) is { } chest ? chest.Where(s=>s.Itemstack?.Block is { } b && Material.Fits("earth",b.Code.Path)).Sum(s=>s.StackSize) : 0;
                var next=open.FirstOrDefault(p=>p.N==0) ?? open.FirstOrDefault(p=>Ringwork.Lacks(p.Ground)<=earth) ?? open.OrderBy(p=>Ringwork.Lacks(p.Ground)).First();
                Begin(v,builder,next,earth);
                return true;
            }
            // #613. What trees grow further out decides about the wall as well. The look at them takes a moment, and it goes by again when nobody can look.
            if (lining==null && (Groves(v)!=null || Hour>=(treesBy=treesBy>Hour+1 || treesBy==0 ? Hour+.5 : treesBy))) DrawLine(v);
            return true; // Nobody chooses a place for a house before they know where the wall goes.
        }

        // #602. The piece of the wall that has a hole. The only guard stays up for that as well.
        Building Breach => Read() is { } v ? Open(v).FirstOrDefault(b=>b.Mends && Ringwork.OfWall(b.Plan)) : null;

        // #525. The round of the guards along the wall, once half of it stands. Before that they go around the houses.
        internal BlockPos[] Beat()
        {
            if (TheirWall is not { } ring || Read() is not { } v) return null;
            var walks=ring.Parts.Where(p=>p.Walk.Length>0).ToArray(); var stands=walks.Where(p=>Of(v,p) is { Done: true }).OrderBy(p=>p.Way).ToArray();
            if (stands.Length*2<walks.Length) return null;
            BlockPos Middle(WallPart p) => p.Walk.Length/6*3 is var m ? new BlockPos(p.Walk[m],p.Walk[m+1],p.Walk[m+2],v.Centre.Dimension) : null;
            // #602. By night they stay where the wall has a hole, and go to and fro between the pieces on both sides of it.
            if (!Arrivals.Light(Hour,Day) && Breach is { } hole && stands.Length>1)
                return stands.OrderBy(p=>Math.Abs(p.At.X-hole.At.X)+Math.Abs(p.At.Z-hole.At.Z)).Take(2).Select(Middle).ToArray();
            return stands.Select(Middle).ToArray();
        }

        // Each second, as for houses.
        void WatchWall()
        {
            if ((lining!=null || wallThinking!=null) && Read() is { } land) KeepLandOpen(land.Centre,land.Estate.Reach+WallBeyond+Ringwork.Wide+2);
            if (lining is { IsCompleted: true } done)
            {
                lining=null;
                if (!done.IsCompletedSuccessfully) { nextWall=Hour+Day; api.Logger.Warning("Nobody could think of a wall: {0}",done.Exception?.GetBaseException()); return; }
                var (found,why)=done.Result;
                if (Read() is not { } v) return;
                // Whatever they have planned meanwhile, such as a garden, would lie under the wall or outside of it. Then they draw it once more.
                if (Planned(v).Except(linedFor).Any()) { api.Logger.Notification("Village: {0} draws its wall again, because there is something new to go around.",v.Name); return; }
                if (found!=null && why!=null) api.Logger.Notification("Village: {0} cannot have the wall that it likes best: {1}.",v.Name,why);
                if (found==null) { nextWall=Hour+Day*3; api.Logger.Notification("Village: {0} has no line for a wall, because {1}.",v.Name,why); return; }
                TheirWall=found;
                if (!ReferenceEquals(taken,linedAround) && WallGround.Overlaps(taken.Except(linedAround)))
                {
                    TheirWall=null;
                    api.Logger.Notification("Village: {0} draws its wall again, because somebody has begun to build there.",v.Name);
                    return;
                }
                api.Logger.Notification("Village: {0} wants a wall{2}. It takes {1} pieces of work.",v.Name,found.Parts.Length,found.Parts[0].Kit is { } kit ? $" ({kit})" : "");
            }
            if (wallThinking is not { Work.IsCompleted: true } thought) return;
            wallThinking=null;
            if (Read() is not { } now || Rights(now) is not { } owner) return;
            var part=thought.Part;
            if (!thought.Work.IsCompletedSuccessfully || thought.Work.Result is not { } way) { PutOff(now,part,$"nobody can build it. {thought.Work.Exception?.GetBaseException().Message}"); return; }
            if (now.Active(thought.Person,Hour)?.Terms.Duty!="builder" || now.Buildings?.Any(b=>b.Person==thought.Person && !b.Done && !b.Room)==true || Of(now,part)!=null) return;
            var order=way.Order;
            var piece=new Building(Guid.NewGuid().ToString("N"),part.Name,thought.Person,part.At,0,new()) {Drawing=part.Drawing,Order=order,Ground=way.Ground,Land=true};
            if (Hindrance(now,owner,Standing(piece),ref order) is { } problem) { PutOff(now,part,problem); return; }
            piece=piece with {Used=Footing(now,piece)};
            Store(now,now.Build(piece));
            nextWall=0; // #693. Once this piece stands, do not hold back the next one behind the rehearsal throttle.
            api.Logger.Notification("Village: {0} begins piece {1} of {2} of the wall, at {3}.",now.Name,part.N+1,TheirWall.Parts.Length,Location(Block(part.At)));
        }

        // What has to be inside of the wall, and the mines, over which no bank can stand.
        const int Homestead=32; // As far from the middle a workplace of a player's village comes behind the wall.
        ((int X,int Z)[] Keep,Shaft[] Mines) Enclosed(Register v)
        {
            var c=v.Centre;
            var houses=(v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Room && !b.Quit).Select(Standing).ToArray();
            var keep=Map.Standing.SelectMany(s=>s.Room.Shape.Floor).Select(f=>(f.X,f.Z)).Concat(theirLots.Where(l=>!l.Long).SelectMany(l=>l.Cells)).Concat(theirPlots).Concat(houses.SelectMany(h=>h.Space.Concat(h.Yard)).Select(s=>(s.X,s.Z)))
                .Concat(Members(v).Select(g=>(g.Terms.Bed.X,g.Terms.Bed.Z))).Concat(SettlementScan.Stations(api,v.Estate).Where(s=>Grounds(s.At)).Select(s=>(s.At.X,s.At.Z)))
                // Where a player gave somebody a place to work.
                .Concat(Alone ? Array.Empty<(int,int)>() : (v.Workplaces ?? Array.Empty<Workshop>()).Where(w=>v.Active(w.Person,Hour)!=null).SelectMany(w=>w.Places.Values).Where(p=>p.Dimension==c.Dimension && Math.Max(Math.Abs(p.X-c.X),Math.Abs(p.Z-c.Z))<=Homestead).Select(p=>(p.X,p.Z)))
                .Where(p=>v.Estate.Has(p.Item1,p.Item2)).Distinct().ToArray();
            var mines=Mines.All.Select(p=>p.Way).ToArray();
            return (keep,mines);
        }

        HashSet<(int X,int Z)> linedAround=new(); // What others had there when they began to think of the line.
        string[] linedFor=Array.Empty<string>(); // What stood or was planned when they began to think of the line.
        static IEnumerable<string> Planned(Register v) => (v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Room && !b.Quit).Select(b=>b.Id);

        double treesBy; // Until when they wait for that.
        void DrawLine(Register v)
        {
            linedFor=Planned(v).ToArray();
            var c=v.Centre; int dimension=c.Dimension;
            var (keep,mines)=Enclosed(v); var land=v.Estate;
            var map=api.World.GetLockFreeBlockAccessor();
            int further=Groves(v)?.Many ?? 0; // The wood cutter goes there too.
            KeepLandOpen(c,v.Estate.Reach+WallBeyond+Ringwork.Wide+2);
            int more=Math.Min(Settings.Now.MostTogether,Settings.Now.Newcomers ? Hoped : 0)-Members(v).Length; // #539. So many can still come.
            var others=linedAround=taken; // #911. No wall runs over the land of somebody else. It crosses a road or a fence, as far away from the rest of it as it can.
            bool creative=CreativeConstruction; // Read the authoritative mode on the server thread.
            var zoned=Zoned; System.Func<int,int,int> wish=zoned.All.Count==0 ? null : zoned.Wall;
            var stones=Untold(v); string rock=Masonry.Rock(1,stones) ?? (creative ? "granite" : null);
            var lying=Look(v); int ropes=Handwork.Reeds.Max(r=>Fetchable(v,lying,r,96))/Handwork.All.First(w=>w.Makes==Handwork.Rope).From[0].Count; // A plant gives one or two.
            api.Logger.VerboseDebug("Village: {0} thinks of a wall with reeds for {1} ropes within reach.",v.Name,ropes);
            var library=ModuleBooks(); int village=(int)(unchecked((uint)(c.X*73856093)^(uint)(c.Z*19349663))%9973);
            var fill=Resident.FillOf(map,dimension);
            lining=Task.Run<(Wall,string)>(async ()=>
            {
                var ground=new Plain(map,dimension);
                var over=mines.SelectMany(m=>m.Ground.Select(g=>(g,m))).ToLookup(m=>m.g,m=>m.m);
                var open=new Dictionary<(int,int),int?>(); // The search comes back to each column dozens of times.
                int? Free(int x,int z) => open.TryGetValue((x,z),out var known) ? known : open[(x,z)]=ground.At(x,z);
                int? Level(int x,int z) => land.Has(x,z,WallBeyond) && !others.Contains((x,z)) && (Free(x,z) ?? ground.Beneath(x,z)) is { } y && Math.Abs(y-c.Y)<=High && !over[(x,z)].Any(m=>m.Below(new(x,y,z))) ? y : null;
                bool Tight(int x,int z) => over[(x,z)].Any() || Free(x,z)==null;
                var paths=(from x in Enumerable.Range(c.X-land.Reach,2*land.Reach+1) from z in Enumerable.Range(c.Z-land.Reach,2*land.Reach+1) where land.Has(x,z) && ground.Paved(x,z) select (x,z)).ToArray();
                if (Ringwork.Roomy((c.X,c.Z),keep,Level,ground.Loam,land.Reach+WallBeyond,paths,more,out string why,Tight,ground.Wild,wish) is not { } ring) return (null,why);
                var books=await library; string other=null; int trees=ground.Look((c.X,c.Z),HomeReach).Trunks.Count+further;
                foreach (var (kit,style,made) in FineWalls.Liked(books.Walls,village,rock,creative ? int.MaxValue : ropes))
                {
                    if (api.Server.IsShuttingDown) throw new OperationCanceledException();
                    if (FineWalls.Lay(kit,style,made,books.Shared,ring.Line,ring.Gate[0],village,dimension,trees,fill,Level,Tight,ground.Poor,ground.Paved,out string no,stones,creative) is { } fine) return (fine,other);
                    other=(other==null ? "" : other+"; ")+$"{kit.Name}, because {no}";
                }
                return (new(ring.Sections().Select((s,n)=>
                {
                    var (plan,level)=s.Draw();
                    return new WallPart(n,s.Gate ? Ringwork.WallGate : Ringwork.WallPiece,new(plan.Corner.X,plan.Corner.Y,plan.Corner.Z,dimension),s.Drawing,level,s.Walk.SelectMany(w=>new[] {w.X,w.Y,w.Z}).ToArray());
                }).ToArray()),other);
            });
        }

        // What comes first in a piece of the wall, and whether they may stand on a block of earth while they build it.
        internal (System.Func<Piece,int>[] Rows,bool Steps) WallRows(Building piece,Plan plan) =>
            TheirWall?.Parts.FirstOrDefault(p=>p.First!=null && p.At==piece.At && p.Drawing==piece.Drawing) is { } part ? (new[] {part.Rows()},true) : (Ringwork.Orders.Select(o=>o(plan)).ToArray(),false);

        // How to build it on the land as it is now.
        void Begin(Register v,Resident builder,WallPart part,int earth)
        {
            nextWall=Hour+.25;
            int dimension=v.Centre.Dimension;
            var map=api.World.GetLockFreeBlockAccessor();
            KeepLandOpen(v.Centre,v.Estate.Reach+WallBeyond+Ringwork.Wide+2);
            var fill=Resident.FillOf(map,dimension);
            var bare=Building.Drawn(part.Drawing).Moved(new(part.At.X,part.At.Y,part.At.Z));
            builder.Lacking("Thinking about our wall");
            Piece last=null; // What nobody gets to.
            System.Exception Nowhere() => new System.InvalidOperationException($"They do not get to {last?.Role ?? "it"} at {(last==null ? "?" : Location(new BlockPos(last.At.X,last.At.Y,last.At.Z,v.Centre.Dimension)))}.");
            if (part.First!=null)
            {
                // They stand on what they build, and on a block of earth where it is too high.
                var rows=part.Rows(); var free=Resident.Clear(api.World,map,v.Centre,Rights(v),v.Estate.Reach);
                wallThinking=(builder.Read("identity"),part,Task.Run<(int[] Ground,int[] Order)?>(()=>
                {
                    if (api.Server.IsShuttingDown) throw new OperationCanceledException();
                    return Ringwork.Rehearse(bare,part.Ground,new System.Func<Plan,System.Func<Piece,int>>[] {_=>rows},(plan,rank)=>
                    {
                        var mind=new Rehearsal(fill,(p,f,more,from)=>Resident.SiteWays(p,f,more,from),free) {Rank=rank};
                        last=mind.Build(plan,plan.Front[1],out _);
                        return (mind.Order,last);
                    }) ?? throw Nowhere();
                }));
                return;
            }
            wallThinking=(builder.Read("identity"),part,Task.Run<(int[] Ground,int[] Order)?>(()=>Ringwork.Rehearse(bare,Ringwork.Lower(bare,part.Ground,Ringwork.Lacks(part.Ground)-earth),Ringwork.Orders,(plan,rank)=>
            {
                if (api.Server.IsShuttingDown) throw new OperationCanceledException();
                var order=new Rehearsal(fill,(p,f,more,from)=>Resident.SiteWays(p,f,more,from),_=>false) {Rank=rank}; // The bank is their ladder. They bring nothing to stand on.
                last=order.Build(plan,plan.Front[1],out _);
                return (order.Order,last);
            }) ?? throw Nowhere()));
        }
    }
}
