using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;

namespace VillageSample
{
    internal sealed partial class Membership
    {
        // #904. Nobody can fell and saw yet, and nobody has put up a chest. Then a builder alone puts up the small cottage and weaves a basket for it, asked or not.
        bool FirstCottage(Register v,IPlayer self) => !Alone && !CreativeConstruction && !Gatherers(v,self) && self.WorldData?.CurrentGameMode==EnumGameMode.Survival &&
            v.Buildings?.Any(b=>!b.Quit)!=true && !Map.Standing.Any() && !FirstStores(v.Estate,self).Any();
        // The same where a chest stands already. All of them gather for the cottage and lay it into that chest, and only its door waits for a saw.
        bool PlainCottage(Register v,IPlayer self) => !Alone && !CreativeConstruction && !Gatherers(v,self) && v.Buildings?.Any(b=>!b.Quit)!=true && FirstChest(v) is { } chest && ChestAt(chest,self)!=null;
        void ThinkOfCottage(Register v,Resident builder,int people)
        {
            ThinkOfHome(v,builder,people,land:true,asked:false);
            if (homeThinking is { } usual) homeThinking=usual with {Work=Cottages(v,builder,people,true,usual.Work)};
        }
        // While it is built its basket is for nothing else. It has only eight slots.
        bool CottageRises(Register v) => !Alone && v.Buildings?.Any(SuppliesCottage)==true;
        // A player asks for a home. Otherwise the people gather for it, as for every house that they plan themselves.
        void AskForHome(Register v,Resident builder,int people)
        {
            if (people is 1 or 2 && Rights(v) is { } self && FirstCottage(v,self))
            {
                Listen();
                ThinkOfHome(v,builder,people);
                if (homeThinking is { } first) homeThinking=first with {Asked=true};
            }
            else if (people is 1 or 2 && Rights(v) is { } owner && PlainCottage(v,owner))
            {
                Listen();
                ThinkOfCottage(v,builder,people);
                if (homeThinking is { } first) homeThinking=first with {Asked=true};
            }
            else ThinkOfHome(v,builder,people,true,asked:true);
        }

        // The first home of a village on its first day. Everything else goes to the method with more arguments.
        // Camps, extensions and trade buildings pass their own design policy.
        void ThinkOfHome(Register village, Resident builder, int people)
        {
            bool first = !Alone && !CreativeConstruction && people is 1 or 2 &&
                village.Buildings?.Any(b => !b.Quit) != true && Within(village)==null &&
                !Map.Standing.Any() && !Mines.All.Any() && !WallGround.Any();
            // Read actual storage on the server thread before the terrain search.
            bool starter = first && Rights(village) is { } founder &&
                founder.WorldData?.CurrentGameMode==EnumGameMode.Survival &&
                !FirstStores(village.Estate,founder).Any();
            ThinkOfHome(village, builder, people, land:false);
            if (!first) return;
            var original = homeThinking;
            homeThinking = original with { Work = Cottages(village,builder,people,starter,original.Work) };
        }

        // The small cottage first, and then what they have thought of otherwise.
        Task<Thought[]> Cottages(Register village,Resident builder,int people,bool starter,Task<Thought[]> work)
        {
            var land=village.Estate;
            var feet=builder.Pos.AsBlockPos;
            if (feet.dimension!=land.Middle.Dimension) return work;
            var start=new Cell(feet.X,feet.Y,feet.Z);
            var zones=Zoned;
            var owner = Rights(village);
            var map = api.World.GetLockFreeBlockAccessor();
            return Task.Run(async () =>
            {
                var usual = await work;
                if (api.Server.IsShuttingDown) return usual;
                return FirstChoices(starter, usual, () => FirstPlots(land, zones, start, owner, map, people));
            });
        }

        // #883. Keep the normal plots for the final claims and access check.
        static Thought[] FirstChoices(bool starter, Thought[] usual, Func<Thought[]> small)
        {
            if (!starter && usual.Length!=0) return usual;
            var cottages=small();
            return cottages.Length==0 ? usual : cottages.Concat(usual).ToArray();
        }

        static class StarterDrawings
        {
            internal static readonly HashSet<string> Known=new(StringComparer.Ordinal)
                {Cottage(1),Cottage(2),Cottage(1,true),Cottage(2,true)};
        }

        // Check the original drawing, independent of its turn, site and grading.
        // A copied label is not enough to authorize a reed contribution.
        static bool SuppliesCottage(Building house) =>
            house is {Plan:"home",Drawing:not null,Done:false,Quit:false,Room:false,Land:false,Razes:false,Was:null} &&
            StarterDrawings.Known.Contains(house.Drawing);

        // Single room, two clear steps to the door, beds at the sides, hearth on the back wall.
        // Use an ordinary drawing so site checks, construction and saves follow the same path.
        static string Cottage(int people,bool legacy=false)
        {
            var parts = new List<Piece>();
            var ground = new List<Cell>();
            var door = new Cell(2,0,4);
            for (int z=0; z<5; z++)
            for (int x=0; x<5; x++)
            {
                ground.Add(new(x,0,z));
                if (x==0 || x==4 || z==0 || z==4)
                {
                    if (x==2 && z==4) parts.Add(new(door,"door","south"));
                    else for (int y=0; y<2; y++) parts.Add(new(new(x,y,z),"wall"));
                    if (z==0 || z==4)
                        for (int y=0; y<Math.Min(x,4-x); y++) parts.Add(new(new(x,2+y,z),"wall"));
                }
                var top = new Cell(x,2+Math.Min(x,4-x),z);
                parts.Add(x==2 ? new(top,"ridge","north") : new(top,"roof",x<2 ? "east" : "west"));
            }
            // #820. Leave a way from the door to each pillow, even with a hearth.
            // Recreate the old geometry only for comparing an existing drawing.
            Piece Bed(int x)=>legacy ? new(new(x,0,1),"bed","south") : new(new(x,0,2),"bed","north");
            parts.Add(Bed(1));
            if (people==2) parts.Add(Bed(3));
            parts.Add(new(new(2,0,1),"firepit"));
            return Plan.Draw("woodland cottage",parts.ToArray(),ground,door,new Dictionary<string,string[]>
            {
                ["wall"]=new[]{Handwork.Cob},
                ["roof"]=new[]{"slantedroofing-thatch-east-free"},
                ["ridge"]=new[]{"slantedroofingridge-thatch-ns-free"},
                ["bed"]=new[]{"bed-hay-head-north"}
            });
        }

        internal static bool CottageLand(Estate land,Zones zones,int x,int z,bool own=false) =>
            land.Has(x,z) && zones.Fits(Zones.Homes,x,z,own);

        internal static IEnumerable<(bool Own,bool Walled,int Far)> CottageRounds(Estate land,Zones zones) =>
            Zones.Rounds(zones.Any(Zones.Homes),false,HomeReach,Math.Max(HomeReach,land.Reach-4));

        // A route over unowned ground would be refused by the builder.
        // Take the worker's position before starting the off-thread search.
        internal static HashSet<Cell> CottageRoutes(Estate land,Cell start,Ground ground)
        {
            bool Owned(Cell p) => SettlementLogic.InBounds(land,land.Middle.Dimension,p.X,p.Y,p.Z);
            if (!Owned(start) || float.IsNaN(ground.Feet(start))) return new();
            IEnumerable<Ways.Link> Steps(Cell p)
            {
                float feet=ground.Feet(p);
                foreach(var side in Ways.Sides(p))
                    if (Owned(side) && ground.Step(p,feet,side.X-p.X,side.Z-p.Z) is { } next && Owned(next))
                        yield return new(next);
            }
            int limit=Math.Max(20000,land.Plots.Count*Estate.Size*Estate.Size*2);
            return new Ways(start,Steps,limit).Everywhere().Keys.Where(ground.Clear).ToHashSet();
        }

        Thought[] FirstPlots(Estate land, Zones zones, Cell start, IPlayer owner, IBlockAccessor map, int people)
        {
            var ways=CottageRoutes(land,start,new Ground(Resident.FillOf(map,land.Middle.Dimension)));
            if (ways.Count==0) return Array.Empty<Thought>();
            foreach(var (own,_,reach) in CottageRounds(land,zones))
            {
                if (api.Server.IsShuttingDown) break;
                var plans=FirstPlotsIn(land,zones,owner,map,people,own,reach,ways);
                if (plans.Length>0) return plans;
            }
            return Array.Empty<Thought>();
        }

        Thought[] FirstPlotsIn(Estate land,Zones zones,IPlayer owner,IBlockAccessor map,int people,bool own,int reach,HashSet<Cell> ways)
        {
            var centre=land.Middle;
            var drawing = Cottage(people);
            var plan = Plan.Read(drawing);
            var plain = new Plain(map,centre.Dimension);
            var seen = new Dictionary<(int,int),int?>();
            int? Level(int x,int z)
            {
                if (seen.TryGetValue((x,z),out var known)) return known;
                if (!CottageLand(land,zones,x,z,own)) return seen[(x,z)] = null;
                var height = plain.At(x,z) ?? plain.Beneath(x,z);
                return seen[(x,z)] = height is int y && Math.Abs(y-centre.Y)<=8 ? y : null;
            }
            var plots = Plots.Find(plan,(centre.X,centre.Z),reach,Level,Array.Empty<(int,int)>(),
                soft:plain.Soft,reached:ways.Contains);
            var usable = new List<(Plots.Plot,int[],int[],string[])>();
            // On woodland sites leave the surrounding terrain alone. Never level a
            // tree, cut into an unknown bank or assume the crew can walk through it.
            var options = plots.Select(p=>(Plot:p,Small:false)).Concat(
                Woodland(plan,centre,reach,Level,plain,ways.Contains).Select(p=>(Plot:p,Small:true)));
            int checkedCount=0;
            foreach (var (plot,small) in options)
            {
                if (api.Server.IsShuttingDown) break;
                checkedCount++;
                var there = plan.Turned(plot.Turn).Moved(plot.Corner);
                var firm = Plots.Firm(there).ToHashSet();
                var level = Plots.Ground(there,(x,z)=>!small || firm.Contains((x,z)) ? Level(x,z) : null);
                there = there.Levelled(level);
                if (!ways.Contains(there.Front[1]) ||
                    there.Space.Concat(there.Front).Any(c=>!CottageLand(land,zones,c.X,c.Z,own))) continue;
                var rehearsal = new Rehearsal(Resident.FillOf(map,centre.Dimension),
                    (fill,more,from)=>Resident.SiteWays(there,fill,more,from),Resident.Clear(api.World,map,centre,owner,land.Reach));
                if (rehearsal.Build(there,there.Front[1],out _)==null)
                    usable.Add((plot,rehearsal.Order,level,null));
                if (usable.Count==4) break;
            }
            api.Logger.Notification("First home: {0} wide plots, {1} checked, {2} rehearsed.",plots.Count,checkedCount,usable.Count);
            return usable.Count==0 ? Array.Empty<Thought>() :
                new[] { new Thought(drawing,"one room and a hearth",usable.ToArray()) };
        }

        static IEnumerable<Plots.Plot> Woodland(Plan plan,Site centre,int reach,System.Func<int,int,int?> level,
            Plain plain,System.Func<Cell,bool> reached)
        {
            var choices = new List<Plots.Plot>();
            for (int turn=0;turn<4;turn++)
            {
                var facing=plan.Turned(turn);
                var first=facing.Front[0];
                var step=facing.Front[1];
                var columns=Plots.Firm(facing).ToArray();
                for (int x=centre.X-reach;x<=centre.X+reach;x++)
                for (int z=centre.Z-reach;z<=centre.Z+reach;z++)
                {
                    int a=x+step.X,b=z+step.Z;
                    if (level(a,b) is not int y || level(x+first.X,z+first.Z)!=y || !reached(new(a,y,b))) continue;
                    int work=0,bring=0;
                    bool can=true;
                    foreach (var (dx,dz) in columns)
                    {
                        int i=x+dx,j=z+dz;
                        if (level(i,j) is not int h || Math.Abs(h-y)>Plots.Deepest ||
                            (work+=Math.Abs(h-y))>Plots.Heaviest) {can=false;break;}
                        if (h<=y) {bring+=y-h;continue;}
                        var dig=plain.Soft(i,j);
                        if (dig.Deep<h-y || level(i+1,j)==null || level(i-1,j)==null ||
                            level(i,j+1)==null || level(i,j-1)==null) {can=false;break;}
                        if (dig.Fills) bring-=h-y;
                    }
                    if (!can) continue;
                    double distance=Math.Sqrt((a-centre.X)*(a-centre.X)+(b-centre.Z)*(b-centre.Z));
                    choices.Add(new(new(x,y,z),turn,distance+work+2*Math.Max(0,bring)) {Moved=work,Reached=true});
                }
            }
            foreach (var p in choices.OrderBy(p=>p.Cost).Take(32)) yield return p;
        }
    }
}
