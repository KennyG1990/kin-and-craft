using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace VillageSample
{
    // #230. The paths of the village in the game. They are planned beside the game when a house is added or gets another front
    // door. Nobody lays them at first: the grass goes away where villagers walk, until bare earth is left.
    internal sealed partial class Membership
    {
        string PathKey => Kept("paths");
        const int PathReach=46, Deep=20;
        // So many steps on the same block, and what is left of its grass.
        static readonly (int Times,string Grass)[] wear={(3,"sparse"),(7,"verysparse"),(12,"none")};
        const int Earth=20, Counted=1000;
        // How often somebody stepped on every cell of the paths.
        Dictionary<(int X,int Z),int> paths; int unsaved;
        Task<PathNet> pathing; string pathsFor;

        internal Dictionary<(int X,int Z),int> Paths
        {
            get
            {
                if (paths!=null) return paths;
                paths=new();
                var saved=save.GetData<int[]>(PathKey) ?? Array.Empty<int>();
                for (int n=0;n+2<saved.Length;n+=3) paths[(saved[n],saved[n+1])]=saved[n+2];
                return paths;
            }
        }
        void KeepPaths() { unsaved=0; save.StoreData(PathKey,Paths.SelectMany(p=>new[] {p.Key.X,p.Key.Z,p.Value}).ToArray()); }

        // The front doors, and the places of houses that somebody is going to build. The one in the middle comes first.
        Cell[] PathEnds(Register v,Plan[] planned) => Map.Buildings.Where(b=>b.Shape!=null).Select(b=>WaysInto(b,v.Centre)).Where(w=>w.Count>0).Select(w=>w[0].Out)
            .Concat(planned.Select(p=>p.Front[0])).Distinct().OrderBy(c=>Math.Abs(c.X-v.Centre.X)+Math.Abs(c.Z-v.Centre.Z)).ThenBy(c=>(c.X,c.Z)).ToArray();

        // Each second, after the village looked at its buildings.
        internal void WatchPaths()
        {
            if (pathing is {IsCompleted: true} done)
            {
                pathing=null;
                var net=done.GetAwaiter().GetResult(); var before=Paths;
                paths=net.Cells.Keys.ToDictionary(c=>c,c=>before.TryGetValue(c,out int times) ? times : 0);
                KeepPaths();
                api.Logger.VerboseDebug("The paths of the village have {0} blocks. {1} doors have none.",paths.Count,net.Apart.Count);
            }
            if (pathing!=null || lastMapLook<0 || looking!=null || Read() is not { } v || Rights(v)==null) return;
            var planned=(v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Done && !b.Room).Select(Standing).ToArray();
            var ends=PathEnds(v,planned);
            // A path may lie where a new room comes.
            string now=theirTurn+" "+string.Join(" ",ends.Select(c=>$"{c.X},{c.Y},{c.Z}").Concat((v.Buildings ?? Array.Empty<Building>()).Where(b=>b.Was!=null).Select(b=>b.Id)));
            if (now==pathsFor || ends.Length<2) return;
            pathsFor=now;
            var steps=new[] {-PathReach,0,PathReach};
            InSight(v.Centre.Dimension,steps.SelectMany(x=>steps.Select(z=>new Cell(v.Centre.X+x,v.Centre.Y,v.Centre.Z+z))));
            // Not through a room, a yard, or the place of a house to come.
            var closed=Map.Standing.SelectMany(s=>s.Room.Shape.Floor).Concat(planned.SelectMany(p=>p.Space.Where(c=>!p.Front.Contains(c with {Y=p.Front[0].Y})))).Select(c=>(c.X,c.Z)).ToHashSet();
            // #311. Nor over the ground where a house may grow, or it could not any more. The way to a door stays open.
            var doors=ends.Select(c=>(c.X,c.Z)).ToHashSet();
            closed.UnionWith((v.Buildings ?? Array.Empty<Building>()).Where(b=>!b.Room && !b.Quit).SelectMany(b=>Standing(b).Yard).Select(c=>(c.X,c.Z)).Where(c=>!doors.Contains(c)));
            // #911. Nor through what a player has begun. A house that they know already has its own way to the door.
            var floors=Map.Standing.SelectMany(s=>s.Room.Shape.Floor).Select(c=>(c.X,c.Z)).ToHashSet();
            foreach (var lot in theirLots) if (!lot.Cells.Overlaps(floors)) closed.UnionWith(lot.Cells);
            closed.UnionWith(claimed.Concat(theirPlots).Where(c=>!doors.Contains(c)));
            var known=Paths.Keys.ToArray(); var land=new Land(api.World.GetLockFreeBlockAccessor(),v.Centre,closed);
            var middle=v.Centre;
            var from=ends.Select(e=>PathNet.Outside(e,land.At,land.Stands) ?? e).Distinct().ToArray();
            pathing=Task.Run(()=>PathNet.Plan(from,land.At,land.Paved,(middle.X-PathReach,middle.Z-PathReach,middle.X+PathReach,middle.Z+PathReach),known));
        }

        // Where a path can be: on natural ground or on a path, under the sky, a tree or the edge of a roof.
        sealed class Land
        {
            readonly IBlockAccessor map; readonly Site middle; readonly HashSet<(int,int)> closed; readonly HashSet<(int,int)> paved=new(); readonly BlockPos here;
            internal Land(IBlockAccessor map,Site middle,HashSet<(int,int)> closed) { this.map=map; this.middle=middle; this.closed=closed; here=new(middle.Dimension); }
            internal int? At(int x,int z)
            {
                here.Set(x,0,z);
                if (closed.Contains((x,z)) || map.GetChunkAtBlockPos(here)==null) return null;
                int free=2;
                for (int y=map.GetRainMapHeightAt(x,z),end=Math.Max(1,y-Deep);y>=end;y--)
                {
                    here.Set(x,y,z);
                    if (map.GetBlock(here,BlockLayersAccess.Fluid).Id!=0) return null;
                    var block=map.GetBlock(here);
                    if (block.Id==0 || block.Replaceable>=6000 || Resident.Leaf.IsGate(block)) { free++; continue; } // Villagers open gates.
                    bool path=IsPath(block);
                    if (path || block.Code.Domain=="game" && Plain.Natural(block))
                    {
                        // Saplings, torches and signs do not count as ground for the rain, and are in the way.
                        for (int up=1;up<3;up++) if (map.GetBlock(here.Set(x,y+up,z)) is {Id: >0,Replaceable: <6000} high && !Resident.Leaf.IsGate(high)) return null;
                        if (free<2 || !path && !block.SideSolid[BlockFacing.UP.Index] || // #458. A stone path is a little lower than a block, and has no firm top for the game.
                            Math.Abs(y+1-middle.Y)>Deep) return null;
                        if (path) paved.Add((x,z));
                        return y+1;
                    }
                    free=0;
                }
                return null;
            }
            // On a floor or a step, or in an open gate.
            internal bool Stands(Cell c)
            {
                bool Free(int y) => map.GetBlock(here.Set(c.X,y,c.Z)) is var b && (b.Id==0 || b.Replaceable>=6000 || Resident.Leaf.IsGate(b));
                return Free(c.Y) && Free(c.Y+1) && map.GetBlock(here.Set(c.X,c.Y-1,c.Z)) is {Id: >0} under && (under.SideSolid[BlockFacing.UP.Index] || IsPath(under) || under.Code.Path.Contains("stairs") || under.Code.Path.Contains("slab"));
            }
            internal bool Paved(int x,int z) => paved.Contains((x,z));
        }
        internal static bool IsPath(Block block) => block.FirstCodePart() is "stonepath" or "stonepathstairs" or "stonepathfullblock" or "woodenpath" or "packeddirt";

        // Somebody who lives here comes onto another block.
        internal void Tread(BlockPos at,IPlayer owner)
        {
            if (!Paths.TryGetValue((at.X,at.Z),out int times) || times>=Counted) return;
            Paths[(at.X,at.Z)]=++times;
            var map=api.World.BlockAccessor;
            if (times>1 && map.GetBlock(at) is {Id: >0} plant && plant.Code.Domain=="game" && plant.Code.Path.StartsWith("tallgrass-",StringComparison.Ordinal) && Mine(at,owner)) map.SetBlock(0,at);
            if (IsPath(map.GetBlock(at))) return; // The feet are in the cell of a path that is a little lower.
            var under=at.DownCopy(); var block=map.GetBlock(under);
            // Only grass and bare soil. What the player laid stays.
            if (block.Code?.Domain=="game" && block.FirstCodePart()=="soil" && Mine(under,owner))
            {
                string grass=times>=Earth ? null : wear.LastOrDefault(w=>times>=w.Times).Grass;
                var next=times>=Earth ? api.World.GetBlock(new AssetLocation("game","packeddirt-trampledearth")) :
                    grass==null || Rank(block.Variant["grasscoverage"])<=Rank(grass) ? null : api.World.GetBlock(block.CodeWithVariant("grasscoverage",grass));
                if (next is {Id: >0}) { map.SetBlock(next.Id,under); KeepPaths(); }
            }
            if (++unsaved>200) KeepPaths();
        }
        static int Rank(string grass) => Array.IndexOf(new[] {"none","verysparse","sparse","normal"},grass);
        bool Mine(BlockPos at,IPlayer owner) => owner!=null && api.World.Claims.TestAccess(owner,at,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted;
    }
}
