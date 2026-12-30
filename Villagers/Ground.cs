using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace VillageSample
{
    public partial class Resident
    {
        // #167. Nothing to bump into, such as air, grass or flowers.
        static bool Open(IBlockAccessor map,BlockPos p)
        {
            var block=map.GetBlock(p);
            return block.Id==0 || block.EntityClass==null && !block.IsLiquid() && !map.GetBlock(p,BlockLayersAccess.Fluid).IsLiquid() &&
                block.GetCollisionBoxes(map,p) is not {Length: >0};
        }

        // A clear cell with a floor. Someone can work there on what stands beside it. The same rule as Ground.Clear, so that
        // whoever finds a place there can also use it.
        internal static bool Footing(IBlockAccessor map,BlockPos p)
        {
            if (map.GetChunkAtBlockPos(p)==null) return false;
            var fill=FillOf(map,p.dimension);
            return fill(new(p.X,p.Y,p.Z)).Free && fill(new(p.X,p.Y+1,p.Z)).Open && fill(new(p.X,p.Y-1,p.Z)).Top==1;
        }
        bool Footing(BlockPos p) => Footing(World.BlockAccessor,p);

        // An empty cell with a floor, to put something in.
        bool Vacant(BlockPos p) => Footing(p) && Empty(World.BlockAccessor.GetBlock(p));

        // #264. Grass, flowers and snow grow or fall anywhere. Whoever works there pulls them out first, as a player would.
        // #287. Wild flowers, ferns and fallen leaves too, although the game puts nothing in their place by itself. Berries, mushrooms,
        // herbs, crops and saplings are worth something, and stay.
        internal static bool Weed(Block block) => block is {Id: >0,EntityClass: null} && (block.Replaceable>=6000 ? block.BlockMaterial is EnumBlockMaterial.Plant or EnumBlockMaterial.Snow :
            block.Code.Domain=="game" && block.FirstCodePart() is "flower" or "fern" or "fallenleaves" or "seaweed" or "aquatic" or "aquaticplant" or "coral" ||
            block is BlockPondAlgae); // #844. It grows in the water of a pond, and in a hole of its wall too. There it counted as a part of the wall.
        // What the game would not have replaced leaves its flower on the ground.
        static void Pull(IBlockAccessor map,BlockPos p)
        {
            if (map.GetBlock(p) is not { } plant || !Weed(plant)) return;
            if (plant.Replaceable>=6000) map.SetBlock(0,p); else map.BreakBlock(p,null);
        }
        internal static bool Empty(Block block) => block.Id==0 || Weed(block);
        internal static bool MayWeed(IWorldAccessor world,BlockPos p,IPlayer owner) => world.Claims.TestAccess(owner,p,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted;
        void PullWeeds(IEnumerable<BlockPos> cells,IPlayer owner)
        {
            foreach (var p in cells)
                if (MayWeed(World,p,owner)) Pull(World.BlockAccessor,p);
        }

        // #928. A lake with ice on it is still water: nobody builds there, and whoever breaks the ice can fill a bucket.
        internal static bool Frozen(Block fluid) => fluid is BlockLakeIce && fluid.Attributes?["stayIceWhenBroken"].AsBool()!=true;
        internal static bool Watery(Block fluid) => fluid is { LiquidCode: "water" or "saltwater" } || Frozen(fluid);
        // #929. How high the land is, or whatever keeps the rain off it. Snow that lies on top of it does not count.
        internal static int Surface(IBlockAccessor map,int x,int z,int dimension)
        {
            var at=new BlockPos(x,map.GetRainMapHeightAt(x,z),z,dimension);
            while (at.Y>1 && map.GetBlock(at).BlockMaterial==EnumBlockMaterial.Snow) at.Down();
            return at.Y;
        }

        static bool WaterBlock(Block block) => block != null && block.IsLiquid() && block.LiquidCode is "water" or "saltwater";

        // Reads the blocks for Ground. The same for everyone, and valid for as long as nothing changes.
        static Ground GroundOf(IBlockAccessor map,int dimension) => new(FillOf(map,dimension));
        // Wet: somebody builds in the sea there. (#703)
        internal static System.Func<Cell,Fill> FillOf(IBlockAccessor map,int dimension,bool wet=false)
        {
            var at=new BlockPos(dimension);
            return c=>
            {
                at.Set(c.X,c.Y,c.Z);
                var block=map.GetBlock(at);
                if (block.Id==0) return WaterBlock(map.GetBlock(at,BlockLayersAccess.Fluid)) ? new(false,float.NaN,false,true) : new(true,float.NaN);
                if (WaterBlock(block)) return new(false,float.NaN,false,true);
                if (wet && !Built(map,at) && WaterBlock(map.GetBlock(at,BlockLayersAccess.Fluid))) return new(false,float.NaN,false,true); // What grows in it gives way.
                // Furniture. The game's own search gives chests, tables, chairs and roofs this cost.
                if (block is BlockBed || block.GetTraversalCost(at,EnumAICreatureType.Humanoid)>=100) return new(false,float.NaN);
                if (block.SideSolid[BlockFacing.UP.Index]) return new(false,1);
                if (Open(map,at)) return new(true,float.NaN);
                if (block.EntityClass!=null && !block.IsLiquid() && block.GetCollisionBoxes(map,at) is not {Length: >0}) return new(false,float.NaN,true);
                // Slabs, stairs and snow fill the cell from side to side. A chest or a fence doesn't.
                bool stand=block.CanStep && (block.EntityClass==null || block is BlockMicroBlock or BlockFarmland);
                var boxes=stand ? block.GetCollisionBoxes(map,at) : null;
                return new(false,boxes is {Length: >0} && boxes.Any(b=>b.X1<=.01f && b.Z1<=.01f && b.X2>=.99f && b.Z2>=.99f && b.Y1<=.01f) ?
                    boxes.Max(b=>b.Y2) : float.NaN);
            };
        }

        static Cell At(BlockPos p) => new(p.X,p.Y,p.Z);
        BlockPos At(Cell c) => new(c.X,c.Y,c.Z,Pos.Dimension);

        // All ways from here. They stay in the village, or around these places if one of them is somewhere else.
        (Ways Ways,Ground Ground) Look(IPlayer owner,BlockPos from,IEnumerable<BlockPos> places,int limit=20000,bool beyond=false)
        {
            const int margin=48; // Outside of their land they look so far around the places they want to get to.
            var ground=GroundOf(World.BlockAccessor,from.dimension);
            var start=At(from);
            float level=ground.Feet(start);
            Cell? floor=null;
            if (float.IsNaN(level)) (level,floor)=((float)Pos.Y,ground.Landing(start)); // In a doorway, on an edge, or in the middle of a jump.
            var ends=places.Append(from).ToArray();
            var land=OurVillage?.Estate;
            int more=OurVillage?.Walks ?? 0; // #524. As far as the wall, and around it.
            if (beyond || !ends.All(p=>SettlementLogic.InBounds(land,p.dimension,p.X,p.Y,p.Z,more))) land=null;
            if ((land==null || more>0) && !beyond) limit*=2; // #413. A tree outside, and around whatever is on the way to it.
            var (west,east,north,south)=(ends.Min(p=>p.X)-margin,ends.Max(p=>p.X)+margin,ends.Min(p=>p.Z)-margin,ends.Max(p=>p.Z)+margin);
            // A path is worth a way that is a little longer.
            var paths=Trodden; int rough=paths?.Count>0 ? 3 : 0;
            int Rough(Cell c) => rough==0 || paths.ContainsKey((c.X,c.Z)) ? 0 : rough;
            bool Inside(Cell c) => land!=null ? SettlementLogic.InBounds(land,from.dimension,c.X,c.Y,c.Z,more) :
                c.X>=west && c.X<=east && c.Z>=north && c.Z<=south;
            // #403. Whoever is pushed against a fence stands in its cell. They only get out on their own side of it.
            bool leans=float.IsNaN(ground.Feet(start)) && from.Equals(Pos.AsBlockPos) && BlockFacing.HORIZONTALS.Any(f=>!Barred(f));
            var links=new List<Ways.Link>(4); // The same one for every cell.
            [MethodImpl(MethodImplOptions.AggressiveOptimization)]
            IEnumerable<Ways.Link> Links(Cell c)
            {
                links.Clear();
                if (c==start && floor is { } landing) links.Add(new(landing));
                float here=c==start ? level : ground.Feet(c);
                foreach (var dir in BlockFacing.HORIZONTALS)
                {
                    var side=new Cell(c.X+dir.Normali.X,c.Y,c.Z+dir.Normali.Z);
                    if (!Inside(side) || leans && c==start && Barred(dir)) continue;
                    if (ground.Step(c,here,dir.Normali.X,dir.Normali.Z) is { } next) links.Add(new(next,1,null,Rough(next)));
                    else if (Gate(ground,c,here,dir,owner) is { } gate) links.Add(new(At(gate.Exit),2,At(gate.At)));
                }
                return links;
            }
            return (new(start,Links,limit),ground);
        }

        // Something in the cell where they stand is between them and the next cell on this side.
        bool Barred(BlockFacing dir)
        {
            var at=Pos.AsBlockPos; var map=World.BlockAccessor;
            var boxes=map.GetBlock(at).GetCollisionBoxes(map,at);
            if (boxes==null) return false;
            float half=CollisionBox.XSize/2-.02f, feet=(float)(Pos.Y-at.Y);
            double x=Pos.X-at.X, z=Pos.Z-at.Z, toX=.5+dir.Normali.X, toZ=.5+dir.Normali.Z;
            return Enumerable.Range(1,10).Select(n=>(X:x+(toX-x)*n/10,Z:z+(toZ-z)*n/10)).Any(p=>boxes.Any(b=>
                b.Y2>feet+.01f && b.Y1<feet+1.8f && b.X1<p.X+half && b.X2>p.X-half && b.Z1<p.Z+half && b.Z2>p.Z-half));
        }

        // The door on this side, if this villager may use it. It can be a step higher or lower, and so can its far side.
        Passage Gate(Ground ground,Cell entry,float level,BlockFacing dir,IPlayer owner)
        {
            for (int up=-1;up<=1;up++)
            {
                var sill=new Cell(entry.X+dir.Normali.X,entry.Y+up,entry.Z+dir.Normali.Z);
                var at=At(sill);
                if (Leaf.At(World,at) is not { } door || door.Facing.Axis!=dir.Axis) continue;
                float floor=ground.Sill(sill);
                if (!(Math.Abs(floor-level)<=1) || ground.Step(sill,floor,-dir.Normali.X,-dir.Normali.Z)!=entry ||
                    ground.Step(sill,floor,dir.Normali.X,dir.Normali.Z) is not { } exit) return null;
                var gate=Latch(new Passage {Entry=At(entry),At=at,Exit=At(exit),Door=door,Direction=dir,Facing=door.Facing});
                return AuthorizedDoor(gate,owner) ? gate : null;
            }
            return null;
        }

        // The level of someone who stands in this cell, or NaN.
        float Level(BlockPos p) => GroundOf(World.BlockAccessor,p.dimension).Feet(At(p));

        // The clear cells beside a station or bed, where someone can work or lie down (#180).
        Cell[] Faces(BlockPos place) => BedFoot(World.BlockAccessor, place) is { } foot
            ? BedAccess.Sides(At(place), At(foot), c => Footing(At(c)))
            : BlockFacing.HORIZONTALS.Select(d=>place.AddCopy(d)).SelectMany(p=>OnSlope(place) ? Enumerable.Range(-Wilds.Below,Wilds.Below+Wilds.Above+1).Select(y=>p.AddCopy(0,y,0)) : new[] {p}).Where(Footing).Select(At).ToArray();

        // How far it is to the nearest working face of each of these places. The others are left out.
        Dictionary<BlockPos,int> SurveyFloor(IPlayer owner,IEnumerable<BlockPos> places)
        {
            var targets=places.ToArray();
            var ways=Look(owner,Pos.AsBlockPos,targets).Ways;
            var distance=new Dictionary<BlockPos,int>();
            foreach (var place in targets)
                if (ways.To(Faces(place)) is { } way) distance[At(way[^1].At)]=way[^1].Cost;
            return distance;
        }

        // Every clear cell of the village that can be reached, and how far it is.
        Dictionary<BlockPos,int> SurveyFloor(IPlayer owner,Site centre)
        {
            // A corner of the village keeps the search inside, also for somebody who stands just outside.
            var (ways,ground)=Look(owner,Pos.AsBlockPos,new[] {new BlockPos(centre.X,centre.Y,centre.Z,centre.Dimension)});
            return ways.Everywhere().Where(c=>ground.Clear(c.Key)).ToDictionary(c=>At(c.Key),c=>c.Value);
        }

        // The first door on the way to a place, or to one side of it, how far the whole way is, and for somebody who runs from something where they come
        // along. Null without a way.
        (Passage Gate,int Length,Cell[] Along)? Survey(BlockPos site,BlockPos face,IPlayer owner)
        {
            var (ways,ground)=Look(owner,Pos.AsBlockPos,new[] {site});
            var way=ways.To(face!=null ? new[] {At(face)} : Faces(site));
            if (way==null && face==null && Footing(site)) way=ways.To(new[] {At(site)}); // #520. In a niche one step up nothing beside it is level with it.
            if (way==null) return null;
            var paths=Trodden;
            var along=flight ? Ways.Walked(way,ground,paths?.Count>0 ? c=>paths.ContainsKey((c.X,c.Z)) : null) : null;
            if (way.Count>1 && way[1].Door==null && OutOfDoorway(At(way[1].At),owner) is { } own) return (own,way[^1].Cost,along);
            int n=way.ToList().FindIndex(stop=>stop.Door!=null);
            if (n<1) return (null,way[^1].Cost,along);
            var (entry,door)=(way[n-1].At,way[n].Door.Value);
            float level=ground.Feet(entry);
            return (Gate(ground,entry,float.IsNaN(level) ? (float)Pos.Y : level,
                BlockFacing.FromNormal(new Vec3i(door.X-entry.X,0,door.Z-entry.Z)),owner),way[^1].Cost,along);
        }

        // #397. Whoever runs from something cuts across, and does not follow the paths of the village.
        Dictionary<(int X,int Z),int> Trodden => flight ? null : OurVillage?.Paths;

        // The game's search knows nothing of the paths of a village, and turns at every block. The way that was found here comes
        // first, then that search, and after another miss this way again.
        static bool OwnWay(int missed) => missed!=1;

        // The game's search may repeatedly aim through a corner where two solid blocks meet, and gives up on
        // long ways. They walk in straight lines (#363). After a miss they go from corner to corner of the way that was found here.
        bool toDoor; // Whether that way ends in front of a door.
        List<Vec3d> ClearApproach(BlockPos station,BlockPos face,IPlayer owner,bool missed=false)
        {
            toDoor=false;
            var (ways,ground)=Look(owner,Pos.AsBlockPos,new[] {station});
            var way=ways.To(face!=null ? new[] {At(face)} : Faces(station));
            if (way==null) return null;
            toDoor=way.Skip(1).Any(stop=>stop.Door!=null);
            Vec3d Point(double x,double z,Cell c) => new(x,At(c).InternalY+(float.IsNaN(ground.Feet(c)) ? 0 : ground.Feet(c)-c.Y),z);
            if (!missed)
            {
                var paths=Trodden;
                var line=Ways.Lines(way,ground,paths?.Count>0 ? c=>paths.ContainsKey((c.X,c.Z)) : null);
                var (first,next)=(line[0],line[Math.Min(1,line.Count-1)]);
                // They set out from where they stand, and not from the middle of their cell.
                if (line.Count>1 && (float.IsNaN(ground.Feet(first.Of)) || Math.Pow(first.X-Pos.X,2)+Math.Pow(first.Z-Pos.Z,2)<.09 ||
                    ground.Along(first.Of,Pos.X,Pos.Z,next.X,next.Z)==next.Of)) line.RemoveAt(0);
                return line.Select(p=>Point(p.X,p.Z,p.Of)).ToList();
            }
            var cells=Ways.Corners(way,ground.Feet);
            // Someone close to the middle of their cell would only circle around it. On an edge there may be no
            // floor in the middle at all.
            var here=cells[0];
            while (cells.Count>1 && (cells[0].X,cells[0].Z)==(here.X,here.Z) && (float.IsNaN(ground.Feet(cells[0])) ||
                Math.Pow(here.X+.5-Pos.X,2)+Math.Pow(here.Z+.5-Pos.Z,2)<.09)) cells.RemoveAt(0);
            return cells.Select(c=>Point(c.X+.5,c.Z+.5,c)).ToList();
        }
    }
}
