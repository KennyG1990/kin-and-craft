"""#25. Live in-editor trial for Arborist Ivo: contract, felling, axe wear, real drops, repeat, reopen and revocation."""
import base64
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import sys
import time
from uuid import uuid4

MOD = Path(__file__).resolve().parents[1]
LIVE = MOD.parent / "vs-live"
if Path.cwd() != LIVE:
    raise RuntimeError(f"Run from {LIVE}")
home = Path(os.environ["VILLAGE_SOCIETY_HOME"]).resolve(strict=True)
if home.parent != MOD / "run" or os.environ.get("VILLAGE_SEMANTIC") != "0":
    raise RuntimeError("Set VILLAGE_SOCIETY_HOME under vs-villagers/run and VILLAGE_SEMANTIC=0")
if not (home / "engine/SocietySim.Cli.exe").is_file():
    raise RuntimeError("Missing SocietySim.Cli.exe in VILLAGE_SOCIETY_HOME")

sys.path.insert(0, str(LIVE / "scripts/harness/paired"))
sys.path.insert(0, str(LIVE / "scripts/harness/village162"))
import condition
import doors
import navigation as nav
import trades
import world
from shift import command, photo, read, tool
from world import h, load, save


def abs_pos(x, z):
    return (512000 + x, 4, 512000 + z)


BED = (512075, 3.75, 512019)
BED_STAND = (512075.5, 4, 512021.5)
TOOLS_CHEST = abs_pos(61, 16)
TOOLS_STAND = (512060.5, 4, 512016.5)
STORE_CHEST = abs_pos(74, 22)
STORE_STAND = (512072.5, 4, 512021.5)
IVO_SPAWN = (512063.5, 4.1, 512017.5)
BUILDING_LOG = (512070, 4, 512018)
BUILDING_STAND = (512069.5, 4, 512018.5)

TREES = {
    1: (abs_pos(61, 13), (512061.5, 4, 512015.5)),
    2: (abs_pos(65, 21), (512065.5, 4, 512019.5)),
    3: (abs_pos(70, 14), (512070.5, 4, 512016.5)),
}


ARBORIST_HELPER = r"""
    static (int x, int z) TreeCoord(string n) => n switch {
        "1" => (512061, 512013),
        "2" => (512065, 512021),
        "3" => (512070, 512014),
        _ => throw new ArgumentException("Unknown tree")
    };

    TextCommandResult ArboristOp(ICoreServerAPI api, IPlayer player, string op, string arg)
    {
        var w = api.World;
        var map = w.BlockAccessor;
        if (w.WorldName != "@WORLD@" || w.WorldName != Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD") ||
            player.Entity.Pos.Dimension != 0 || w.AllOnlinePlayers.Length != 1)
            return TextCommandResult.Error("Wrong fixture");
        if (op == "plant")
        {
            var (tx, tz) = TreeCoord(arg);
            var log = w.GetBlock(new AssetLocation("game:log-grown-pine-ud"));
            var leaf = w.GetBlock(new AssetLocation("game:leaves-grown1-pine"));
            if (log == null || leaf == null) return TextCommandResult.Error("Missing pine blocks");
            var plan = new System.Collections.Generic.List<(BlockPos pos, Block block)>();
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                var floor = new BlockPos(tx + dx, 3, tz + dz, 0);
                if (map.GetChunkAtBlockPos(floor) == null || !map.GetBlock(floor).SideSolid[BlockFacing.UP.Index])
                    return TextCommandResult.Error("Need solid floor at " + floor);
                for (int y = 4; y <= 8; y++)
                {
                    var p = new BlockPos(tx + dx, y, tz + dz, 0);
                    if (map.GetBlock(p).Id != 0 || map.GetBlockEntity(p) != null ||
                        w.Claims.TestAccess(player, p, EnumBlockAccessFlags.BuildOrBreak) != EnumWorldAccessResponse.Granted)
                        return TextCommandResult.Error("Occupied tree cell " + p);
                    if (dx == 0 && dz == 0 && y <= 7) plan.Add((p, log));
                    else if (y >= 6) plan.Add((p, leaf));
                }
            }
            var bulk = w.GetBlockAccessorBulkUpdate(true, true);
            foreach (var cell in plan) bulk.SetBlock(cell.block.Id, cell.pos);
            bulk.Commit();
            return TextCommandResult.Success($"Planted pine {arg} with {plan.Count} blocks");
        }
        var toolsPos = new BlockPos(512061, 4, 512016, 0);
        if (op is "wear-axe" or "restore-axe")
        {
            if (map.GetBlockEntity(toolsPos) is not IBlockEntityContainer box || box.Inventory.Count < 1 ||
                box.Inventory[0].Itemstack?.Collectible.Code.ToString() != "game:axe-felling-copper")
                return TextCommandResult.Error("Missing felling axe");
            var stack = box.Inventory[0].Itemstack;
            if (op == "wear-axe") stack.Collectible.SetDurability(stack, 3);
            else stack.Attributes.RemoveAttribute("durability");
            box.Inventory[0].MarkDirty();
            map.GetBlockEntity(toolsPos).MarkDirty(true);
            return TextCommandResult.Success(op == "wear-axe" ? "Wore axe to 3" : "Restored axe to 250");
        }
        var storePos = new BlockPos(512074, 4, 512022, 0);
        if (op is "crowd-store" or "uncrowd-store")
        {
            if (map.GetBlockEntity(storePos) is not IBlockEntityContainer box || box.Inventory.Count != 16)
                return TextCommandResult.Error("Missing store chest");
            var inv = box.Inventory;
            if (op == "crowd-store")
            {
                if (inv.Any(s => !s.Empty)) return TextCommandResult.Error("Store not empty");
                var sticks = new DummySlot(new ItemStack(w.GetItem(new AssetLocation("game:stick")), 16));
                foreach (var s in inv)
                    if (sticks.TryPutInto(w, s, 1) != 1) return TextCommandResult.Error("Cannot crowd store");
            }
            else
            {
                foreach (var s in inv)
                    if (s.StackSize != 1 || s.Itemstack?.Collectible.Code.ToString() != "game:stick")
                        return TextCommandResult.Error("Unexpected store filler");
                foreach (var s in inv) { s.Itemstack = null; s.MarkDirty(); }
            }
            map.GetBlockEntity(storePos).MarkDirty(true);
            return TextCommandResult.Success(op == "crowd-store" ? "Store crowded" : "Store cleared");
        }
        return TextCommandResult.Error("Unknown arborist operation");
    }
"""


def build_fixture(name, cells):
    raw = "\n".join(f"{x},{y},{z},{code}" for (x, y, z), code in sorted(cells.items(), key=lambda t: t[0][1]))
    payload = base64.b64encode(raw.encode("ascii")).decode("ascii")
    equip_rows = []
    for _, x, z, code, stock in trades.SITES:
        pos = (512000 + x, 4, 512000 + z)
        equip_rows.append(
            f'            (new BlockPos({pos[0]},{pos[1]},{pos[2]},0), "game:{code}", "{cells[pos[0], 3, pos[2]]}", "{stock}"),'
        )
        if code.startswith("bloomerybase"):
            equip_rows.append(
                f'            (new BlockPos({pos[0]},5,{pos[2]},0), "game:bloomerychimney", "game:{code}", ""),'
            )
    equip = trades.EQUIP.replace("@ROWS@", "\n".join(equip_rows)).replace(
        'var item=w.GetItem(new AssetLocation("game",pair[0]));',
        'CollectibleObject item=(CollectibleObject)w.GetItem(new AssetLocation("game",pair[0])) ?? w.GetBlock(new AssetLocation("game",pair[0]));'
    )
    door = doors.FIXTURE.replace("@EQUIP@", equip).replace(
        '        api.ChatCommands.Create("testdoor")',
        '        api.ChatCommands.Create("arboristfix").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)\n'
        '            .WithArgs(api.ChatCommands.Parsers.Word("op"), api.ChatCommands.Parsers.OptionalWord("arg"))\n'
        '            .HandleWith(args => ArboristOp(api, args.Caller.Player, (string)args[0], (string)args[1] ?? ""));\n'
        '        api.ChatCommands.Create("testdoor")'
    ).replace(
        "public sealed class TradeFixture : ModSystem\n{",
        "public sealed class TradeFixture : ModSystem\n{\n" + ARBORIST_HELPER
    )
    layout = nav.FIXTURE.replace("@DATA@", payload).replace("@WORLD@", name)
    src = layout.replace("public class NavFixture", "using Vintagestory.GameContent;\npublic class NavFixture") + \
          "\npublic sealed class TradeFixture" + door.split("public sealed class TradeFixture", 1)[1]
    return src.replace("@WORLD@", name)


def guard(reopened=False):
    name, root, target = world.context()
    status = h.api("status")
    assert status["phase"] == "in world" and status["world"] == name and target.is_file()
    expected_pid = load("arborist-reopen")["process"] if reopened else load("initial")["process"]
    assert status["process"] == expected_pid
    view = h.api("viewport")
    assert view["mode"] == "free" and not view["mouseGrabbed"]
    assert view["captures"] == 0 and view["pointerMoves"] == 0
    return name, root


def aim(point, stand):
    h.api("teleport", dict(zip("xyz", stand)))
    time.sleep(0.75)
    h.api("look", dict(zip("xyz", point)))
    time.sleep(0.65)


def tree_cells(center):
    tx, _, tz = center
    rows = []
    for dx in (-1, 0, 1):
        for dz in (-1, 0, 1):
            for y in range(4, 9):
                if dx == 0 and dz == 0 and y <= 7:
                    rows.append(((tx + dx, y, tz + dz), "game:log-grown-pine-ud"))
                elif y >= 6:
                    rows.append(((tx + dx, y, tz + dz), "game:leaves-grown1-pine"))
    return rows


def verify_tree(tree_id, standing):
    center, _ = TREES[tree_id]
    for pos, code in tree_cells(center):
        trades.check_identity(nav.block(pos), code if standing else "game:air")


def chest_counts(pos, code, condition_world=None):
    view = tool("vs_get_block", x=pos[0], y=pos[1], z=pos[2],
                **({"condition_world": condition_world} if condition_world else {}))
    trades.check_identity(view, code)
    slots = view["server"]["inventory"]["slots"]
    if condition_world:
        assert [{k: v for k, v in s.items() if k != "condition"} for s in slots] == view["inventory"]["slots"]
    else:
        assert slots == view["inventory"]["slots"]
    return view, [(s["index"], s["code"], s["count"]) for s in slots if s["count"]]


def log_lines():
    path = Path(os.environ["APPDATA"]) / "VintagestoryData/Logs/server-main.log"
    return path.read_text(encoding="utf-8-sig", errors="replace").splitlines()


def watch_order(label, expected_orders, timeout=90):
    before_lines = len(log_lines())
    rows = []
    carried = []
    start = time.monotonic()
    while time.monotonic() - start < timeout:
        s, c = read("ivo")
        w = s["watched"]
        assert s["id"] == c["id"] and s["watched"]["village:identity"] == load("ivo")["watched"]["village:identity"]
        row = [round(time.monotonic() - start, 2), s["x"], s["z"],
               w.get("village:job"), w.get("village:decision"), w.get("village:activity"), w.get("village:result")]
        if not rows or rows[-1][3:] != row[3:]:
            print(row, flush=True)
        rows.append(row)
        sinv, cinv = s.get("villagerInventory"), c.get("villagerInventory")
        if sinv and cinv and sinv == cinv:
            items = [(x["code"], x["count"]) for x in sinv["slots"] if x["count"]]
            if items and (not carried or carried[-1] != items):
                carried.append(items)
        if w.get("village:job") == "blocked":
            raise RuntimeError("Arborist blocked: " + str(w.get("village:activity")) + " / " + str(w.get("village:arboristProblem")))
        if w.get("village:result") == "deposit completed" and w.get("village:job") == "done":
            break
        time.sleep(0.15)
    save(label + "-trace", rows)
    save(label + "-carried", carried)
    s, c = read("ivo")
    assert s["watched"] == c["watched"]
    assert s["watched"]["village:job"] == "done"
    assert s["watched"]["village:result"] == "deposit completed"
    assert s["watched"]["village:orders"] == str(expected_orders)
    assert not s["watched"].get("village:unsettled")
    assert not [x for x in s["villagerInventory"]["slots"] if x["count"]]
    assert not [x for x in c["villagerInventory"]["slots"] if x["count"]]
    assert any(any(code == "game:axe-felling-copper" for code, _ in bag) for bag in carried), carried
    assert any(any(code == "game:log-placed-pine-ud" for code, _ in bag) for bag in carried), carried

    new_lines = log_lines()[before_lines:]
    receipts = []
    for line in new_lines:
        m = re.search(r"Village Society Sim receipt (\w+) (\w+) (\w+)", line)
        if m:
            receipts.append(m.groups())
    save(label + "-receipts", receipts)
    expected_verbs = ["walk", "equip", "walk", "fell", "collect", "walk", "stow_tool", "walk", "deposit"]
    assert [v for _, v, _ in receipts] == expected_verbs, receipts
    assert all(out == "completed" for _, _, out in receipts), receipts
    assert len({tok for tok, _, _ in receipts}) == 9, receipts
    return s["watched"]["village:arboristOrder"]


def verify_store_logs(expected_logs, label):
    view, items = chest_counts(STORE_CHEST, "game:chest-west")
    save(label + "-store", items)
    total_logs = sum(cnt for _, code, cnt in items if code == "game:log-placed-pine-ud")
    assert total_logs == expected_logs, (expected_logs, items)
    for _, code, _ in items:
        assert code in ("game:log-placed-pine-ud", "game:treeseed-pine", "game:stick"), items
    return items


def check_axe(remaining, explicit_wear, label):
    name, _ = guard(label.startswith("reopened"))
    view, items = chest_counts(TOOLS_CHEST, "game:chest-south", condition_world=name)
    save(label + "-tools", view)
    assert items == [(0, "game:axe-felling-copper", 1), (1, "game:treeseed-pine", 2)], items
    cond = view["server"]["inventory"]["slots"][0]["condition"]
    assert cond == dict(nominal=250, remaining=remaining, explicitWear=explicit_wear), cond
    return cond


def run():
    name, root = condition.guard()
    src = MOD / "Villagers"
    for f in src.rglob("*"):
        assert f.resolve() == f and (f.is_dir() or f.suffix in (".cs", ".json"))
    scratch = root / "Villagers"
    shutil.copytree(src, scratch)
    opened = h.editor("open", {"mod": str(scratch)})
    save("villagers-open", opened)
    assert opened.get("joined") and not opened["engineRelaunched"], opened

    cells, _ = nav.layout()
    fixture_dir = root / "ArboristFixture"
    fixture_dir.mkdir()
    (fixture_dir / "modinfo.json").write_text(json.dumps(dict(
        type="code", modid="arboristfixture", name="ArboristFixture", version="0.0.1", dependencies={"game": "1.22.0"}
    )))
    (fixture_dir / "Fixture.cs").write_text(build_fixture(name, cells), encoding="utf-8")
    fix = h.editor("open", {"mod": str(fixture_dir)})
    save("fixture-open", fix)
    assert fix.get("joined") and not fix["engineRelaunched"], fix

    command("testplot", "Player clear")
    command("testlayout", "differences 0")
    command("testdoor survey", "Ready 11")
    command("testdoor equip", "Equipped 11")
    command("time set 10", "")
    command("time calendarspeedmul 0.1", "")

    spawn = tool("vs_spawn_entity", code="villagersample:resident-ivo", x=IVO_SPAWN[0], y=IVO_SPAWN[1], z=IVO_SPAWN[2])
    time.sleep(1.5)
    ivo = read("ivo")[0]
    assert ivo["id"] == spawn["id"] and ivo["watched"]["village:trade"] == "Arborist"
    save("ivo", ivo)
    who = str(ivo["id"])

    # 1. Refusal before contract
    h.api("teleport", dict(x=512062.5, y=4, z=512017.5))
    time.sleep(0.75)
    command("villagepact found Oak", "Founded Oak.")
    command("villagepact timber " + who, "Need a nearby contracted arborist", True)

    # 2. Hire Ivo on BED (75, 4, 19)
    aim(BED, BED_STAND)
    command("villagepact bed", "Selected bed ")
    aim((ivo["x"], 5.35, ivo["z"]), (512062.5, 4, 512018.5))
    offer_res = h.api("command", dict(text=f"/villagepact offer {who} arborist", wait_ms=750))
    save("arborist-ticket-reply", offer_res)
    line = next(r["text"] for r in offer_res["replies"] if r["type"] == "CommandSuccess")
    ticket = re.search(r"Considering ([a-f0-9]{32})", line)[1]
    save("arborist-ticket", dict(ticket=ticket, duty="arborist", person=ivo["watched"]["village:identity"]))
    time.sleep(2.0)
    command("villagepact review " + ticket, "Forestry in exchange for lodging.")
    command("villagepact confirm " + ticket, "Joined Oak.")
    command("villagepact roster", "population 1")

    # 3. Initial axe condition + plant Tree 1 & Tree 2
    check_axe(250, False, "initial")
    command("arboristfix plant 1", "Planted pine 1 with 29 blocks")
    command("arboristfix plant 2", "Planted pine 2 with 29 blocks")
    time.sleep(0.8)
    verify_tree(1, True)
    verify_tree(2, True)
    aim(TREES[1][0], (512063.5, 4, 512018.5))
    photo("arborist25-trees")

    # 4. Negative checks: same chests, building log, worn axe, crowded store
    aim(TOOLS_CHEST, TOOLS_STAND)
    command("villagepact supply", "Selected supply at ")
    command("villagepact store", "Selected store at ")
    aim(*TREES[1])
    command("villagepact timber " + who, "Select separate tool and store chests", True)

    aim(STORE_CHEST, STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(BUILDING_LOG, BUILDING_STAND)
    command("villagepact timber " + who, "Target block is not a natural tree trunk", True)

    command("arboristfix wear-axe", "Wore axe to 3")
    check_axe(3, True, "worn-check")
    aim(TOOLS_CHEST, TOOLS_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(*TREES[1])
    command("villagepact timber " + who, "Replace worn axe-felling-copper", True)
    command("arboristfix restore-axe", "Restored axe to 250")
    check_axe(250, False, "restored-check")

    command("arboristfix crowd-store", "Store crowded")
    aim(TOOLS_CHEST, TOOLS_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(STORE_CHEST, STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(*TREES[1])
    command("villagepact timber " + who, "Store needs free slots for harvested timber", True)
    command("arboristfix uncrowd-store", "Store cleared")
    verify_tree(1, True)
    verify_tree(2, True)

    # 5. Order 1: Harvest Tree 1 -> 250->246 wear, 4 pine logs in store, 9 receipts
    aim(TOOLS_CHEST, TOOLS_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(STORE_CHEST, STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(*TREES[1])
    command("villagepact timber " + who, "Timber harvest ordered.")
    order1 = watch_order("order1", 1, timeout=90)
    verify_tree(1, False)
    check_axe(246, True, "order1")
    store1 = verify_store_logs(4, "order1")
    s_after = read("ivo")[0]
    aim((s_after["x"] - 0.5, 4.5, s_after["z"] - 0.5), STORE_STAND)
    photo("arborist25")

    # 6. Bare replay refusal
    aim(TOOLS_CHEST, TOOLS_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(STORE_CHEST, STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(*TREES[2])
    command("villagepact timber " + who, "Order already recorded", True)
    verify_tree(2, True)

    # 7. Order 2: Repeat order with explicit order1 token -> 246->242 wear, 8 logs
    command("villagepact timber " + who + " " + order1, "Timber harvest ordered.")
    order2 = watch_order("order2", 2, timeout=90)
    assert order2 != order1
    verify_tree(2, False)
    check_axe(242, True, "order2")
    store2 = verify_store_logs(8, "order2")

    # 8. Deliberate stop and reopen persistence
    pid = h.api("status")["process"]
    world.stop()
    new_pid = world.play()
    assert new_pid != pid
    save("arborist-reopen", dict(process=new_pid))
    time.sleep(1.5)
    guard(reopened=True)
    reopened_ivo, reopened_client = read("ivo")
    assert reopened_ivo["watched"] == reopened_client["watched"]
    assert reopened_ivo["watched"]["village:identity"] == ivo["watched"]["village:identity"]
    assert reopened_ivo["watched"]["village:orders"] == "2"
    assert reopened_ivo["watched"]["village:arboristOrder"] == order2
    assert reopened_ivo["watched"]["village:job"] == "done"
    check_axe(242, True, "reopened")
    assert verify_store_logs(8, "reopened") == store2
    assert reopened_ivo["id"] == ivo["id"]
    who = str(reopened_ivo["id"])

    # 9. Mid-shift interruption / revocation on Tree 3
    command("arboristfix plant 3", "Planted pine 3 with 29 blocks")
    time.sleep(0.6)
    verify_tree(3, True)
    aim(TOOLS_CHEST, TOOLS_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(STORE_CHEST, STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(*TREES[3])
    command("villagepact timber " + who + " " + order2, "Timber harvest ordered.")
    h.wait(lambda: read("ivo")[0]["watched"].get("village:job") == "arborist", 10)
    command("villagepact end " + ticket, "Agreement ended. Rights withdrawn.")
    time.sleep(3)
    revoked_ivo, revoked_client = read("ivo")
    assert revoked_ivo["watched"] == revoked_client["watched"]
    assert revoked_ivo["watched"]["village:job"] == "blocked"
    assert "Work suspended" in revoked_ivo["watched"].get("village:activity", "")
    assert revoked_ivo["watched"]["village:orders"] == "2"
    verify_tree(3, True)
    assert verify_store_logs(8, "revoked") == store2
    _, tool_items = chest_counts(TOOLS_CHEST, "game:chest-south")
    axe_in_chest = any(c == "game:axe-felling-copper" for _, c, _ in tool_items)
    axe_in_pack = any(s["code"] == "game:axe-felling-copper" for s in revoked_ivo["villagerInventory"]["slots"])
    assert axe_in_chest ^ axe_in_pack, (tool_items, revoked_ivo["villagerInventory"])
    assert not h.api("failures")["failures"]
    print("PASS Arborist Ivo complete: orders 1 & 2, wear 250->246->242, 8 logs, reopen & revocation clean")


if __name__ == "__main__":
    assert __debug__ and re.fullmatch(r"arborist25-[a-z0-9]+", sys.argv[1])
    world.select("run/paired/" + sys.argv[1])
    condition.start()
    run()
