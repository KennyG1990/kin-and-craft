"""Stage actual tools and work surfaces only. Installation does not certify a trade."""
import json
import time
from trade_sites import SITES

# @ resolves a block stack. Other supplies are ordinary items.
STATIONS = [
    ("Cook", 46, 8, "firepit-cold", ""),
    ("Cook", 47, 5, "chest-east", "@claypot-blue-fired:1 @bowl-blue-fired:1 grain-spelt:6 firewood:8 firestarter:1"),
    ("Baker", 54, 5, "clayoven-south", ""),
    ("Baker", 55, 5, "table-normal", ""),
    ("Baker", 56, 6, "chest-west", "firestarter:1 firewood:12 @woodbucket:1"),
    ("Farmer", 59, 5, "chest-east", "hoe-copper:1 @woodbucket:1 seeds-spelt:4"),
    ("Botanist", 66, 5, "chest-west", "shovel-copper:1 @woodbucket:1"),
    ("Charcoal burner", 45, 14, "chest-south", "firewood:32 firestarter:1 shovel-copper:1"),
    ("Coke burner", 47, 13, "chest-south", "firestarter:1 shovel-copper:1"),
    ("Preserver", 71, 22, "barrel", ""),
    ("Preserver", 73, 20, "chest-west", "@woodbucket:1"),
    ("Herdsman", 57, 16, "trough-genericwood-small-ns", ""),
    ("Herdsman", 58, 16, "henbox", ""),
    ("Herdsman", 59, 16, "chest-south", "grain-flax:8 @woodbucket:1"),
    ("Panner", 75, 13, "chest-south", "@pan-wooden:1 shovel-copper:1"),
    ("Smelter", 69, 32, "firepit-cold", ""),
    ("Smelter", 69, 33, "chest-east", "@crucible-blue-fired:1 @ingotmold-blue-fired:1 tongs:1 charcoal:8 firestarter:1"),
    ("Prospector", 47, 32, "chest-east", "prospectingpick-copper:1 pickaxe-copper:1"),
    ("Millwright", 46, 9, "chest-east", "saw-copper:1 chisel-copper:1 hammer-copper:1"),
    ("Steelmaker", 51, 32, "chest-west", "tongs:1 hammer-copper:1 charcoal:8"),
    ("Cheesemaker", 65, 23, "barrel", ""),
    ("Cheesemaker", 64, 23, "chest-north", "@woodbucket:1 @bowl-blue-fired:1"),
    ("Orchardist", 60, 4, "chest-east", "shears-copper:1 @woodbucket:1"),
    ("Brewer", 56, 9, "barrel", ""),
    ("Brewer", 56, 8, "chest-west", "@woodbucket:1 @fruitpress-ns:1"),
    ("Dyer", 70, 5, "barrel", ""),
    ("Dyer", 71, 5, "chest-south", "@woodbucket:1"),
    ("Tanner", 74, 9, "barrel", ""),
    ("Tanner", 73, 9, "barrel", ""),
    ("Tanner", 74, 8, "chest-north", "@woodbucket:1"),
    ("Shipwright", 75, 17, "chest-north", "saw-copper:1 hammer-copper:1 chisel-copper:1"),
    ("Stablehand", 66, 17, "trough-genericwood-small-we", ""),
    ("Stablehand", 66, 18, "chest-west", "grain-flax:8"),
    ("Fisher", 77, 21, "chest-south", "fishingpole-simple-wood:1"),
    ("Stone knapper", 46, 30, "chest-east", "flint:8 stick:8"),
    ("Weaver", 57, 22, "table-normal", ""),
    ("Weaver", 57, 23, "chest-east", "flaxfibers:16"),
    ("Carpenter", 63, 16, "table-normal", ""),
    ("Carpenter", 64, 16, "chest-south", "saw-copper:1 chisel-copper:1 hammer-copper:1 @log-placed-oak-ud:1"),
    ("Beekeeper", 56, 13, "skep-reed-empty-south", ""),
    ("Beekeeper", 59, 13, "chest-north", "drygrass:8 stick:4"),
    ("Potter", 60, 30, "table-normal", ""),
]


def plan(nav, trades):
    cells, doors = nav.layout()
    occupied = {tuple(row["at"]) for row in trades.plan()} | set(doors)
    occupied.update((512000+x,4,512000+z) for _,_,x,z,_ in SITES)
    occupied.update([(512050,4,512009),(512071,4,512019)])
    rows = []
    for role,x,z,code,stock in STATIONS:
        a,b = 512000+x,512000+z
        pos = (a,4,b)
        assert pos not in occupied and pos not in cells and (a,5,b) not in cells, pos
        occupied.add(pos)
        rows.append((pos,code,cells[a,3,b],stock))
    # The cook's cold pit once sealed the last face of the mill supply chest.
    # Check the entire plan together. Real pathfinding is tested separately.
    work = {tuple(r["at"]) for r in trades.plan()} | {row[0] for row in rows}
    work.update([(512050,4,512009),(512071,4,512019)])
    for x,y,z in work:
        if y != 4:
            continue
        assert any((a,y,b) not in work and (a,y,b) not in cells and
                   (a,y+1,b) not in cells and (a,y-1,b) in cells
                   for a,b in ((x-1,z),(x+1,z),(x,z-1),(x,z+1))), ("No approach",x,y,z)
    return rows


def fixture(rows, doors, trades, name):
    # Reuse the editor's checked placement and inventory writes. Restrict the
    # extra fixture to survey/equip only and require the same isolated world.
    rows_cs = "\n".join(f'            (new BlockPos({x},{y},{z},0), "game:{code}", "{floor}", "{stock}"),'
                        for (x,y,z),code,floor,stock in rows)
    marker = 'var item=w.GetItem(new AssetLocation("game",pair[0]));'
    assert trades.EQUIP.count(marker) == 1
    body = trades.EQUIP.replace("@ROWS@",rows_cs).replace(marker, """
                var asBlock = pair[0].StartsWith("@");
                var id = new AssetLocation("game",pair[0].TrimStart('@'));
                CollectibleObject item = asBlock ? w.GetBlock(id) : w.GetItem(id);""")
    prefix,rest = doors.FIXTURE.split('if (op=="survey" || op=="equip")')
    return (prefix.replace("@WORLD@",name).replace("@EQUIP@",body)
            .replace("TradeFixture","TradeEquipment").replace('"testdoor"','"tradetools"')
            + 'return op=="survey" || op=="equip" ? Equip(api,player,op=="equip") : '
              'TextCommandResult.Error("Unknown operation"); } }')


def verify(label, rows, nav, trades, save):
    views = [nav.block(pos) for pos,*_ in rows]
    save(label,views)
    for (pos,code,_,stock),block in zip(rows,views,strict=True):
        trades.check_identity(block,"game:"+code)
        if stock:
            expected = [("game:"+k.lstrip("@"),int(n)) for k,n in
                        (i.split(":") for i in stock.split())]
            for state in (block,block["server"]):
                items = [(i["code"],i["count"]) for i in state["inventory"]["slots"] if i["count"]]
                assert items == expected, (pos, items, expected)
    print("Confirmed",len(rows),"additional station and storage blocks on both sides")


def equip():
    from in_game_mill import h, nav, doors, trades, command, save
    name,root = nav.context()
    assert not h.api("viewport")["mouseGrabbed"]
    rows = plan(nav,trades)
    for pos,*_ in rows:
        trades.check_identity(nav.block(pos),"game:air")
    folder = root/"TradeEquipment"
    source = fixture(rows,doors,trades,name)
    if not folder.exists():
        folder.mkdir()
        (folder/"modinfo.json").write_text(json.dumps(dict(type="code", modid="tradeequipment",
            name="TradeEquipment", version="0.0.1", dependencies={"game":"1.22.0"})))
        (folder/"Tools.cs").write_text(source)
        result = h.editor("open", {"mod":str(folder)})
        save("equipment-join",result)
        assert result["joined"] and not result["engineRelaunched"], result
    else:
        assert (folder/"Tools.cs").read_text() == source
    command("tradetools survey",f"Ready {len(rows)}")
    command("tradetools equip",f"Equipped {len(rows)}")
    time.sleep(1)
    command("tradetools equip","Unsafe site",True)
    verify("installed36",rows,nav,trades,save)
