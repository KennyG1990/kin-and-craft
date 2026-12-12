"""#52. Two original 13-bed halls on the flat strip north of the imported test village."""
import base64
import re

BASE = 512000
ORIGINAL = {"Orin":(52,5,"east"), "Nell":(75,19,"west"), "Elsa":(59,33,"north"), "Nico":(52,34,"north")}


def plan():
    cells, beds = {}, []
    def put(x,y,z,code):
        at = (BASE+x,y,BASE+z)
        assert at not in cells and 40<=x<=80 and -12<=z<=0 and 3<=y<=13
        cells[at] = "game:"+code
    for west in (42,62):
        for i in range(17):
            x = west+i
            for j in range(9):
                z = j-10
                edge = i in (0,16) or j in (0,8)
                door = j==8 and 7<=i<=9
                post = edge and (i in (0,16) and j%4==0 or j in (0,8) and i in (3,6,10,13))
                put(x,3,z,"cobblestone-granite" if edge else "planks-oak-we")
                if edge:
                    for y in (4,5,6):
                        if door and y<6:
                            continue
                        timber = "log-placed-aged-ud" if post else "planks-oak-we"
                        if not post and y==5 and not door:
                            timber = "glasspane-leaded-aged-"+("ns" if i in (0,16) else "ew")
                        put(x,y,z,timber)
                if i in (0,16):
                    for y in range(7,7+min(j,8-j)):
                        put(x,y,z,"planks-oak-ns")
            if 0<i<16 and i%2==0:
                for z,face,dz in [(-9,"south",1),(-3,"north",-1)]:
                    if z==-3 and i==8:
                        continue
                    put(x,4,z,"bed-wood-head-"+face)
                    put(x,4,z+dz,"bed-wood-feet-"+face)
                    beds.append((BASE+x,4,BASE+z,face))
        for x in range(west-1,west+18):
            for j in range(-1,10):
                roof = "slantedroofingridge-oak-we-free" if j==4 else (
                    "slantedroofing-oak-"+("south" if j<4 else "north")+"-free")
                put(x,7+min(j,8-j),j-10,roof)
    assert len(beds)==26 and len(set(beds))==26
    return cells,beds


def source(name):
    assert re.fullmatch("vs-live-test-[0-9a-f]{10}",name)
    cells,_ = plan()
    raw = "\n".join(f"{x},{y},{z},{code}" for (x,y,z),code in sorted(cells.items(),key=lambda r:r[0][1]))
    return FIXTURE.replace("@WORLD@",name).replace("@DATA@",base64.b64encode(raw.encode("ascii")).decode("ascii"))


FIXTURE = """
using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

public sealed class HousingFixture : ModSystem
{
    public override void StartServerSide(ICoreServerAPI api)
    {
        api.ChatCommands.Create("testhousing").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)
            .WithDescription("Disposable village housing trial")
            .WithArgs(api.ChatCommands.Parsers.Word("operation"))
            .HandleWith(a=>Run(api,a.Caller.Player,(string)a[0]));
    }

    TextCommandResult Run(ICoreServerAPI api,IPlayer player,string op)
    {
        var w=api.World;
        var map=w.BlockAccessor;
        if (w.WorldName!="@WORLD@" || w.WorldName!=Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD")
            || w.AllOnlinePlayers.Length!=1 || player.Entity.Pos.Dimension!=0)
            return TextCommandResult.Error("Wrong test world");
        if (int.TryParse(op,out int index) && index>=0 && index<30)
        {
            var save=api.WorldManager.SaveGame;
            using var data=JsonDocument.Parse(save.GetData("villagersample:membership"));
            var root=data.RootElement;
            var list=root.GetProperty("History");
            if (root.GetProperty("World").GetString()!=save.SavegameIdentifier ||
                root.GetProperty("Owner").GetString()!=player.PlayerUID || list.GetArrayLength()!=30 ||
                root.GetProperty("Revision").GetInt32()!=31)
                return TextCommandResult.Error("Unexpected roster");
            var grant=list[index];
            var t=grant.GetProperty("Terms");
            var b=t.GetProperty("Bed");
            if (grant.GetProperty("Released").GetBoolean() || b.GetProperty("Dimension").GetInt32()!=0 ||
                w.Calendar.TotalHours<t.GetProperty("Starts").GetDouble() || w.Calendar.TotalHours>=t.GetProperty("Ends").GetDouble())
                return TextCommandResult.Error("Inactive grant");
            return TextCommandResult.Success("Housing "+index+" "+t.GetProperty("Person").GetString()+" "+
                t.GetProperty("Duty").GetString()+" "+b.GetProperty("X").GetInt32()+" "+b.GetProperty("Y").GetInt32()+" "+
                b.GetProperty("Z").GetInt32()+" "+t.GetProperty("Ticket").GetString()+" "+grant.GetProperty("Evidence").GetString());
        }
        bool Allowed(BlockPos p) => map.GetChunkAtBlockPos(p)!=null &&
            w.Claims.TestAccess(player,p,EnumBlockAccessFlags.BuildOrBreak)==EnumWorldAccessResponse.Granted;
        if (op=="cover" || op=="uncover")
        {
            var p=new BlockPos(512044,5,511991,0);
            var block=w.GetBlock(new AssetLocation("game:planks-oak-we"));
            if (block==null || block.Id==0 || !Allowed(p) || map.GetBlockEntity(p)!=null ||
                map.GetBlockEntity(p.DownCopy()) is not BlockEntityBed head || head.MountedBy!=null ||
                map.GetBlock(p.DownCopy()).Code.ToString()!="game:bed-wood-head-south" ||
                map.GetBlock(p).Id!=(op=="cover" ? 0 : block.Id) ||
                w.GetIntersectingEntities(p,new[]{new Cuboidf(0,0,0,1,1,1)},e=>e.Alive).Length!=0)
                return TextCommandResult.Error("Unexpected trial bed");
            map.SetBlock(op=="cover" ? block.Id : 0,p);
            return TextCommandResult.Success("Trial "+op);
        }
        if (op!="place" && op!="verify") return TextCommandResult.Error("Unknown operation");
        var cells=new List<(BlockPos p,Block b)>();
        if (op=="place" && w.LoadedEntities.Values.Any(e=>e.Pos.X>=512040 && e.Pos.X<512081 &&
            e.Pos.Z>=511988 && e.Pos.Z<512001)) return TextCommandResult.Error("Occupied district");
        foreach (string row in Encoding.ASCII.GetString(Convert.FromBase64String("@DATA@")).Split('\\n'))
        {
            var v=row.Split(',');
            var p=new BlockPos(int.Parse(v[0]),int.Parse(v[1]),int.Parse(v[2]),0);
            var b=w.GetBlock(new AssetLocation(v[3]));
            if (b==null || b.Id==0 || p.X<512040 || p.X>512080 || p.Z<511988 || p.Z>512000 ||
                p.Y<3 || p.Y>13 || !Allowed(p) ||
                p.Y==3 && !map.GetBlock(p.DownCopy()).SideSolid[BlockFacing.UP.Index])
                return TextCommandResult.Error("Invalid housing site "+p+" "+v[3]);
            if (op=="place" && (map.GetBlock(p).Id!=0 || map.GetBlockEntity(p)!=null))
                return TextCommandResult.Error("Would overwrite "+p);
            cells.Add((p,b));
        }
        if (op=="place")
        {
            var bulk=w.GetBlockAccessorBulkUpdate(true,true);
            foreach (var cell in cells) bulk.SetBlock(cell.b.Id,cell.p);
            bulk.Commit();
        }
        var mismatch=cells.FirstOrDefault(c=>map.GetBlock(c.p).Id!=c.b.Id);
        if (mismatch.p!=null) return TextCommandResult.Error("Unexpected block "+mismatch.p);
        return TextCommandResult.Success("Housing blocks "+cells.Count);
    }
}
"""
