using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace VillageSample
{
    // #216. The world in the way that the finder of rooms needs it. It only reads, so it can do that beside the game.
    internal sealed class MapSurvey
    {
        readonly IBlockAccessor map; readonly RoomKinds kinds; readonly int dimension; readonly BlockPos here; readonly HashSet<Cell> swing;
        readonly Dictionary<Cell,(Stuff What,string Name,bool Cool)> seen=new(); readonly Dictionary<(int,int),int> tops=new();
        internal View View {get;}

        internal const int Longest=20000;
        readonly long until=Environment.TickCount64+Longest; // Whatever goes wrong, a look comes to an end.
        internal MapSurvey(IBlockAccessor map,RoomKinds kinds,int dimension,HashSet<Cell> swing)
        {
            this.map=map; this.kinds=kinds; this.dimension=dimension; this.swing=swing; here=new(dimension);
            View=new(c=>Look(c).What,c=>c.Y>Top(c.X,c.Z),Sunny,c=>Look(c).Cool,c=>Look(c).Name);
        }

        BlockPos Pos(Cell c) { here.Set(c.X,c.Y,c.Z); here.SetDimension(dimension); return here; }
        int Top(int x,int z)
        {
            // With a BlockPos this accessor gives the ground of the untouched world, and not the roof that somebody built.
            if (!tops.TryGetValue((x,z),out int top)) tops[(x,z)]=top=map.GetRainMapHeightAt(x,z);
            return top;
        }
        // Only glass and the like is over it. This accessor cannot be asked for the light itself.
        bool Sunny(Cell c) => Enumerable.Range(c.Y+1,Math.Max(0,Top(c.X,c.Z)-c.Y)).All(y=>map.GetBlock(Pos(c with {Y=y}),BlockLayersAccess.Default).LightAbsorption==0);
        (Stuff What,string Name,bool Cool) Look(Cell c)
        {
            if (Environment.TickCount64>until) throw new TimeoutException($"It took longer than {Longest/1000} seconds. The last place was {c}.");
            // A large gate also takes the room that it needs to swing open.
            if (!seen.TryGetValue(c,out var known)) seen[c]=known=swing.Contains(c) ? (Stuff.Air,null,false) : Of(map.GetBlock(Pos(c),BlockLayersAccess.Default),Pos(c).Copy());
            return known;
        }

        (Stuff,string,bool) Of(Block block,BlockPos at)
        {
            if (block==null || block.Id==0) return (Stuff.Air,null,false);
            if (block is BlockMultiblock part)
            {
                var whole=map.GetBlock(at.AddCopy(part.OffsetInv));
                return whole.HasBehavior<BlockBehaviorDoor>() ? (Stuff.Door,null,false) : (Stuff.Thing,null,false);
            }
            string name=block.Code?.Domain is "game" or "kinandcraft" ? kinds.Name(block.Code.Path) : null;
            if (block.HasBehavior<BlockBehaviorDoor>() || block is BlockBaseDoor && !Resident.Leaf.IsGate(block)) return (Stuff.Door,null,false);
            if (Resident.Leaf.IsGate(block)) return (Stuff.Gate,null,false);
            if (block.HasBehavior<BlockBehaviorLadder>()) return (Stuff.Ladder,null,false);
            if (block is BlockStairs) return (Stuff.Stairs,null,Cools(block,at));
            if (block.Code?.Path is "woodenaxle-ns" or "woodenaxle-we") return (Stuff.Wall,null,false); // #568. It fills the hole in the wall of a mill.
            if (name=="soil") return (Stuff.Wall,name,true);
            if (name!=null || block.Code?.Path.StartsWith("hay-")==true) return (Stuff.Thing,name,false);
            if (block is BlockFence || block.Attributes?["isFence"].AsBool()==true) return (Stuff.Fence,null,false);
            // A roof of thatch is a plant too, but it keeps the rain out.
            if (block.BlockMaterial is EnumBlockMaterial.Leaves or EnumBlockMaterial.Snow || (block.BlockMaterial==EnumBlockMaterial.Plant || block.Replaceable>=6000) && !block.SideSolid.Any) return (Stuff.Air,null,false);
            var boxes=block.GetCollisionBoxes(map,at);
            // A carpet or a path is a part of the floor, and a picture is none of the wall.
            if (boxes==null || boxes.Length==0 || boxes.Max(b=>b.Y2)<.3f) return block.SideSolid[BlockFacing.DOWN.Index] && boxes?.Length>0 && boxes.Max(b=>b.Y2)>=.2f ? (Stuff.Wall,null,false) : (Stuff.Air,null,false);
            int closed=0; bool cool=false;
            foreach (var face in BlockFacing.ALLFACES)
            {
                int keeps=block.GetRetention(at,face,EnumRetentionType.Heat);
                if (keeps!=0 && face!=BlockFacing.UP) closed++;
                cool|=keeps<0;
            }
            return closed>0 || block is BlockSlab || boxes.Any(b=>b.X2-b.X1>.99f && b.Z2-b.Z1>.99f && b.Y2-b.Y1>.99f) ? (Stuff.Wall,null,cool) : (Stuff.Thing,null,false);
        }
        bool Cools(Block block,BlockPos at) => BlockFacing.ALLFACES.Any(f=>block.GetRetention(at,f,EnumRetentionType.Heat)<0);
    }
}
