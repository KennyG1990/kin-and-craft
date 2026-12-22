"""#39. Live in-editor trial for Cook Pia (firepit + porridge pot/bowl) and Baker Otto (dough + clay oven + bread)."""
import base64
import json
import os
from pathlib import Path
import re
import shutil
import sys
import time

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


def abs_pos(x, y, z):
    return (512000 + x, y, 512000 + z)


# Cook (Pia) Oak geometry (Room 1, x=45..50, z=5..9)
BED_2 = (512075, 3.75, 512019)
BED_2_STAND = (512074.5, 4, 512020.5)
COOK_PIT = abs_pos(46, 4, 8)
COOK_PIT_STAND = (512047.5, 4, 512008.5)
COOK_SUPPLY = abs_pos(47, 4, 5)
COOK_SUPPLY_STAND = (512047.5, 4, 512006.5)
COOK_STORE = abs_pos(49, 4, 5)
COOK_STORE_STAND = (512048.5, 4, 512006.5)
PIA_SPAWN = (512047.5, 4.1, 512007.5)

# Baker (Otto) Oak geometry (Room 2, x=52..57, z=5..9)
BED_1 = (512052, 3.75, 512005)
BED_1_STAND = (512053.5, 4, 512006.5)
BAKER_OVEN = abs_pos(54, 4, 5)
BAKER_OVEN_STAND = (512054.5, 4, 512006.5)
BAKER_SUPPLY = abs_pos(56, 4, 6)
BAKER_SUPPLY_STAND = (512055.5, 4, 512006.5)
BAKER_STORE = abs_pos(57, 4, 8)
BAKER_STORE_STAND = (512056.5, 4, 512008.5)
OTTO_SPAWN = (512053.5, 4.1, 512007.5)

EXTRA_STATIONS = [
    ("cook-pit", 46, 8, "firepit-cold", ""),
    ("cook-supply", 47, 5, "chest-east", ""),
    ("cook-store", 49, 5, "chest-south", ""),
    ("baker-oven", 54, 5, "clayoven-south", ""),
    ("baker-supply", 56, 6, "chest-west", ""),
    ("baker-store", 57, 8, "chest-west", ""),
]


COOK_HELPER = r"""
    TextCommandResult CookOp(ICoreServerAPI api, IPlayer player, string op)
    {
        var w = api.World;
        var map = w.BlockAccessor;
        if (w.WorldName != "@WORLD@" || w.WorldName != Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD") ||
            player.Entity.Pos.Dimension != 0 || w.AllOnlinePlayers.Length != 1)
            return TextCommandResult.Error("Wrong fixture");

        var cookSupply = new BlockPos(512047, 4, 512005, 0);
        var cookStore = new BlockPos(512049, 4, 512005, 0);
        var cookPit = new BlockPos(512046, 4, 512008, 0);
        var bakerSupply = new BlockPos(512056, 4, 512006, 0);
        var bakerStore = new BlockPos(512057, 4, 512008, 0);

        if (op is "seed-cook-no-pot" or "seed-cook-filled-bowl" or "seed-cook" or "clear-cook-supply")
        {
            if (map.GetBlockEntity(cookSupply) is not IBlockEntityContainer box || box.Inventory.Count != 16)
                return TextCommandResult.Error("Missing cook supply chest");
            foreach (var s in box.Inventory) { s.Itemstack = null; s.MarkDirty(); }
            if (op == "clear-cook-supply")
            {
                map.GetBlockEntity(cookSupply).MarkDirty(true);
                return TextCommandResult.Success("Cleared cook supply");
            }
            bool full = op == "seed-cook";
            var bowl = new ItemStack(w.GetBlock(new AssetLocation("game:bowl-blue-fired")), full ? 2 : 1);
            if (op == "seed-cook-filled-bowl")
                ((BlockLiquidContainerBase)bowl.Block).SetContent(bowl, new ItemStack(w.GetItem(new AssetLocation("game:waterportion")), 100));
            var items = new[] {
                (1, bowl),
                (2, new ItemStack(w.GetItem(new AssetLocation("game:grain-spelt")), full ? 8 : 4)),
                (3, new ItemStack(w.GetItem(new AssetLocation("game:firewood")), full ? 6 : 3)),
                (4, new ItemStack(w.GetItem(new AssetLocation("game:firestarter")), 1)),
            };
            if (op is "seed-cook" or "seed-cook-filled-bowl")
            {
                var pot = new ItemStack(w.GetBlock(new AssetLocation("game:claypot-blue-fired")), full ? 2 : 1);
                int potNeed = pot.StackSize;
                if (new DummySlot(pot).TryPutInto(w, box.Inventory[0], potNeed) != potNeed)
                    return TextCommandResult.Error("Cannot put clay pot");
            }
            foreach (var (idx, stack) in items)
            {
                int need = stack.StackSize;
                if (new DummySlot(stack).TryPutInto(w, box.Inventory[idx], need) != need)
                    return TextCommandResult.Error("Cannot seed cook supply at " + idx);
            }
            map.GetBlockEntity(cookSupply).MarkDirty(true);
            return TextCommandResult.Success(op == "seed-cook" ? "Seeded cook supply"
                : op == "seed-cook-filled-bowl" ? "Seeded cook supply with filled bowl"
                : "Seeded cook supply without pot");
        }

        if (op is "set-pit-construct" or "reset-firepit")
        {
            string code = op == "set-pit-construct" ? "game:firepit-construct1" : "game:firepit-cold";
            var pitBlock = w.GetBlock(new AssetLocation(code));
            if (pitBlock == null) return TextCommandResult.Error("Missing " + code);
            map.SetBlock(0, cookPit);
            map.SetBlock(pitBlock.Id, cookPit);
            map.MarkBlockDirty(cookPit);
            return TextCommandResult.Success(op == "set-pit-construct" ? "Set firepit-construct1" : "Reset firepit");
        }

        if (op is "crowd-cook-store" or "uncrowd-cook-store")
        {
            if (map.GetBlockEntity(cookStore) is not IBlockEntityContainer box || box.Inventory.Count != 16)
                return TextCommandResult.Error("Missing cook store chest");
            var inv = box.Inventory;
            if (op == "crowd-cook-store")
            {
                var sticks = new DummySlot(new ItemStack(w.GetItem(new AssetLocation("game:stick")), 16));
                foreach (var s in inv)
                {
                    if (!s.Empty) continue;
                    if (sticks.TryPutInto(w, s, 1) != 1) return TextCommandResult.Error("Cannot crowd cook store");
                }
                map.GetBlockEntity(cookStore).MarkDirty(true);
                return TextCommandResult.Success("Cook store crowded");
            }
            foreach (var s in inv)
            {
                if (s.Itemstack?.Collectible?.Code?.ToString() == "game:stick")
                {
                    s.Itemstack = null;
                    s.MarkDirty();
                }
            }
            map.GetBlockEntity(cookStore).MarkDirty(true);
            return TextCommandResult.Success("Cook store uncrowded");
        }

        if (op is "seed-baker-empty" or "fill-bucket" or "fill-bucket-1l")
        {
            if (map.GetBlockEntity(bakerSupply) is not IBlockEntityContainer box || box.Inventory.Count != 16)
                return TextCommandResult.Error("Missing baker supply chest");
            if (op == "seed-baker-empty")
            {
                foreach (var s in box.Inventory) { s.Itemstack = null; s.MarkDirty(); }
                var flour = new ItemStack(w.GetItem(new AssetLocation("game:flour-spelt")), 3);
                var bucket = new ItemStack(w.GetBlock(new AssetLocation("game:woodbucket")), 1);
                var wood = new ItemStack(w.GetItem(new AssetLocation("game:firewood")), 10);
                var starter = new ItemStack(w.GetItem(new AssetLocation("game:firestarter")), 1);
                if (new DummySlot(flour).TryPutInto(w, box.Inventory[0], 3) != 3 ||
                    new DummySlot(bucket).TryPutInto(w, box.Inventory[1], 1) != 1 ||
                    new DummySlot(wood).TryPutInto(w, box.Inventory[2], 10) != 10 ||
                    new DummySlot(starter).TryPutInto(w, box.Inventory[3], 1) != 1)
                    return TextCommandResult.Error("Cannot seed baker supply");
                map.GetBlockEntity(bakerSupply).MarkDirty(true);
                return TextCommandResult.Success("Seeded baker supply with empty bucket");
            }
            var slot = box.Inventory[1];
            if (slot.Itemstack?.Block is not BlockLiquidContainerBase liquid ||
                slot.Itemstack.Collectible.Code.ToString() != "game:woodbucket")
                return TextCommandResult.Error("Expected woodbucket in slot 2");
            int amount = op == "fill-bucket-1l" ? 100 : 500;
            liquid.SetContent(slot.Itemstack, new ItemStack(w.GetItem(new AssetLocation("game:waterportion")), amount));
            slot.MarkDirty();
            map.GetBlockEntity(bakerSupply).MarkDirty(true);
            return TextCommandResult.Success(amount == 100 ? "Filled bucket with 1 L water" : "Filled bucket with 5 L water");
        }

        if (op is "crowd-baker-store" or "uncrowd-baker-store")
        {
            if (map.GetBlockEntity(bakerStore) is not IBlockEntityContainer box || box.Inventory.Count != 16)
                return TextCommandResult.Error("Missing baker store chest");
            var inv = box.Inventory;
            if (op == "crowd-baker-store")
            {
                var sticks = new DummySlot(new ItemStack(w.GetItem(new AssetLocation("game:stick")), 16));
                foreach (var s in inv)
                {
                    if (!s.Empty) continue;
                    if (sticks.TryPutInto(w, s, 1) != 1) return TextCommandResult.Error("Cannot crowd baker store");
                }
                map.GetBlockEntity(bakerStore).MarkDirty(true);
                return TextCommandResult.Success("Baker store crowded");
            }
            foreach (var s in inv)
            {
                if (s.Itemstack?.Collectible?.Code?.ToString() == "game:stick")
                {
                    s.Itemstack = null;
                    s.MarkDirty();
                }
            }
            map.GetBlockEntity(bakerStore).MarkDirty(true);
            return TextCommandResult.Success("Baker store uncrowded");
        }

        return TextCommandResult.Error("Unknown cook operation");
    }
"""


def build_fixture(name, cells):
    raw = "\n".join(f"{x},{y},{z},{code}" for (x, y, z), code in sorted(cells.items(), key=lambda t: t[0][1]))
    payload = base64.b64encode(raw.encode("ascii")).decode("ascii")
    equip_rows = []
    for role, x, z, code, stock in trades.SITES + EXTRA_STATIONS:
        if role == "glass" and code == "chest-south":
            x = 70
        pos = (512000 + x, 4, 512000 + z)
        equip_rows.append(
            f'            (new BlockPos({pos[0]},{pos[1]},{pos[2]},0), "game:{code}", "{cells[pos[0], 3, pos[2]]}", "{stock}"),'
        )
        if code.startswith("bloomerybase"):
            equip_rows.append(
                f'            (new BlockPos({pos[0]},5,{pos[2]},0), "game:bloomerychimney", "game:{code}", ""),'
            )
    equip = trades.EQUIP.replace("@ROWS@", "\n".join(equip_rows))
    door = doors.FIXTURE.replace("@EQUIP@", equip).replace(
        '        api.ChatCommands.Create("testdoor")',
        '        api.ChatCommands.Create("cookfix").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)\n'
        '            .WithArgs(api.ChatCommands.Parsers.Word("op"))\n'
        '            .HandleWith(args => CookOp(api, args.Caller.Player, (string)args[0]));\n'
        '        api.ChatCommands.Create("testdoor")'
    ).replace(
        "public sealed class TradeFixture : ModSystem\n{",
        "public sealed class TradeFixture : ModSystem\n{\n" + COOK_HELPER
    )
    layout = nav.FIXTURE.replace("@DATA@", payload).replace("@WORLD@", name)
    src = layout.replace("public class NavFixture", "using Vintagestory.GameContent;\npublic class NavFixture") + \
          "\npublic sealed class TradeFixture" + door.split("public sealed class TradeFixture", 1)[1]
    return src.replace("@WORLD@", name)


def guard(reopened=False):
    name, root, target = world.context()
    status = h.api("status")
    assert status["phase"] == "in world" and status["world"] == name and target.is_file()
    expected_pid = load("cook-reopen")["process"] if reopened else load("initial")["process"]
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


def chest_view(pos, code, name=None):
    view = tool("vs_get_block", x=pos[0], y=pos[1], z=pos[2],
                **({"condition_world": name} if name else {}))
    trades.check_identity(view, code)
    slots = view["server"]["inventory"]["slots"]
    if name:
        assert [{k: v for k, v in s.items() if k != "condition"} for s in slots] == view["inventory"]["slots"]
    else:
        assert slots == view["inventory"]["slots"]
    return view


def log_lines():
    path = Path(os.environ["APPDATA"]) / "VintagestoryData/Logs/server-main.log"
    return path.read_text(encoding="utf-8-sig", errors="replace").splitlines()


def find_residents():
    data = h.api("entities")
    by_code = {}
    for side in ("server", "client"):
        by_code[side] = {e["code"]: e for e in data[side]}
    return by_code


def read_resident(code):
    by_code = find_residents()
    return by_code["server"][code], by_code["client"][code]


def hire(code, trade_duty, bed, bed_stand, person_stand, expected_duty_line, label):
    s0, _ = read_resident(code)
    who = str(s0["id"])
    aim(bed, bed_stand)
    command("villagepact bed", "Selected bed ")
    aim((s0["x"], 5.35, s0["z"]), person_stand)
    res = h.api("command", dict(text=f"/villagepact offer {who} {trade_duty} day", wait_ms=750))
    save(label + "-reply", res)
    line = next(r["text"] for r in res["replies"] if r["type"] == "CommandSuccess")
    ticket = re.search(r"Considering ([a-f0-9]{32})", line)[1]
    save(label, dict(ticket=ticket, duty=trade_duty, person=s0["watched"]["village:identity"]))
    time.sleep(2.0)
    command("villagepact review " + ticket, expected_duty_line)
    command("villagepact confirm " + ticket, "Joined Oak.")
    return who, ticket


def dispatch_cook(who, prev_order=""):
    aim(COOK_SUPPLY, COOK_SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(COOK_STORE, COOK_STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(COOK_PIT, COOK_PIT_STAND)
    suffix = (" " + prev_order) if prev_order else ""
    command("villagepact cook " + who + suffix, "Cooking ordered.")


def dispatch_baker(who, prev_order=""):
    aim(BAKER_SUPPLY, BAKER_SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(BAKER_STORE, BAKER_STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(BAKER_OVEN, BAKER_OVEN_STAND)
    suffix = (" " + prev_order) if prev_order else ""
    command("villagepact baker " + who + suffix, "Baking ordered.")


def station_view(pos, expected_block=None):
    view = tool("vs_get_block", x=pos[0], y=pos[1], z=pos[2])
    assert view["block"] == view["server"]["block"], view
    if expected_block is not None:
        assert view["block"] == expected_block, view
    assert view["server"]["inventory"]["slots"] == view["inventory"]["slots"], view
    return view


def watch_cook(who_id, expected_orders, timeout=140):
    before_lines = len(log_lines())
    rows = []
    seen_cooking = False
    start = time.monotonic()
    while time.monotonic() - start < timeout:
        s, c = read_resident("villagersample:resident-pia")
        assert s["id"] == c["id"] == who_id
        w = s["watched"]
        row = [round(time.monotonic() - start, 2), s["x"], s["z"],
               w.get("village:job"), w.get("village:decision"), w.get("village:activity"), w.get("village:result")]
        if not rows or rows[-1][3:] != row[3:]:
            print("[Pia]", row, flush=True)
        rows.append(row)
        if not seen_cooking and w.get("village:decision") == "cook":
            pit_mid = station_view(COOK_PIT, "game:firepit-lit")
            save("cook-pit-active", pit_mid)
            pit_items = [(sl["index"], sl["code"], sl["count"]) for sl in pit_mid["server"]["inventory"]["slots"] if sl["count"]]
            assert any(code == "game:firewood" for _, code, _ in pit_items), pit_items
            assert any(code == "game:claypot-blue-fired" for _, code, _ in pit_items), pit_items
            seen_cooking = True
        if w.get("village:job") == "blocked":
            raise RuntimeError("Cook blocked: " + str(w.get("village:activity")) + " / " + str(w.get("village:cookProblem")))
        if w.get("village:result") == "deposit completed" and w.get("village:job") == "done" and s["watched"] == c["watched"]:
            break
        time.sleep(0.2)
    else:
        raise AssertionError("Timed out waiting for Cook Pia")
    assert seen_cooking, "Never observed firepit cooking on server and client"

    save("cook-order1-trace", rows)
    s, c = h.wait(lambda: (lambda p: p if p[0]["watched"] == p[1]["watched"] else None)(read_resident("villagersample:resident-pia")), 5)
    assert s["watched"] == c["watched"]
    assert s["watched"]["village:job"] == "done"
    assert s["watched"]["village:orders"] == str(expected_orders)
    assert not s["watched"].get("village:unsettled")
    assert not [x for x in s["villagerInventory"]["slots"] if x["count"]]
    assert not [x for x in c["villagerInventory"]["slots"] if x["count"]]

    receipts = [tuple(m.groups()) for line in log_lines()[before_lines:]
                if (m := re.search(r"Village Society Sim receipt (\w+) (\w+) (\w+)", line))]
    save("cook-order1-receipts", receipts)
    expected_verbs = ["walk", "gather", "walk", "load", "cook", "walk", "stow_tool", "walk", "deposit"]
    assert [v for _, v, _ in receipts] == expected_verbs, receipts
    assert all(out == "completed" for _, _, out in receipts), receipts
    assert len({tok for tok, _, _ in receipts}) == 9, receipts
    return s["watched"]["village:cookOrder"]


def watch_baker(who_id, expected_orders, timeout=240):
    before_lines = len(log_lines())
    rows = []
    seen_dough_transit = False
    seen_baking = False
    start = time.monotonic()
    while time.monotonic() - start < timeout:
        s, c = read_resident("villagersample:resident-otto")
        assert s["id"] == c["id"] == who_id
        w = s["watched"]
        row = [round(time.monotonic() - start, 2), s["x"], s["z"],
               w.get("village:job"), w.get("village:decision"), w.get("village:activity"), w.get("village:result")]
        if not rows or rows[-1][3:] != row[3:]:
            print("[Otto]", row, flush=True)
        rows.append(row)
        if not seen_dough_transit and w.get("village:decision") == "preheat":
            pack_s = [(sl["code"], sl["count"]) for sl in s["villagerInventory"]["slots"] if sl["count"]]
            pack_c = [(sl["code"], sl["count"]) for sl in c["villagerInventory"]["slots"] if sl["count"]]
            if ("game:dough-spelt", 1) in pack_s and pack_s == pack_c and ("game:woodbucket", 1) in pack_s:
                seen_dough_transit = True
        if not seen_baking and w.get("village:decision") == "bake":
            oven_mid = station_view(BAKER_OVEN, "game:clayoven-south")
            save("baker-oven-active", oven_mid)
            oven_items = [(sl["index"], sl["code"], sl["count"]) for sl in oven_mid["server"]["inventory"]["slots"] if sl["count"]]
            assert any(code in ("game:dough-spelt", "game:bread-spelt-partbaked", "game:bread-spelt-perfect") for _, code, _ in oven_items), oven_items
            seen_baking = True
        if w.get("village:job") == "blocked":
            raise RuntimeError("Baker blocked: " + str(w.get("village:activity")) + " / " + str(w.get("village:bakerProblem")))
        if w.get("village:result") == "deposit completed" and w.get("village:job") == "done" and s["watched"] == c["watched"]:
            break
        time.sleep(0.25)
    else:
        raise AssertionError("Timed out waiting for Baker Otto")
    assert seen_dough_transit, "Never observed dough+woodbucket transit in Otto villagerInventory"
    assert seen_baking, "Never observed clay oven baking on server and client"

    save("baker-order1-trace", rows)
    s, c = h.wait(lambda: (lambda p: p if p[0]["watched"] == p[1]["watched"] else None)(read_resident("villagersample:resident-otto")), 5)
    assert s["watched"] == c["watched"]
    assert s["watched"]["village:job"] == "done"
    assert s["watched"]["village:orders"] == str(expected_orders)
    assert not s["watched"].get("village:unsettled")
    assert not [x for x in s["villagerInventory"]["slots"] if x["count"]]
    assert not [x for x in c["villagerInventory"]["slots"] if x["count"]]

    receipts = [tuple(m.groups()) for line in log_lines()[before_lines:]
                if (m := re.search(r"Village Society Sim receipt (\w+) (\w+) (\w+)", line))]
    save("baker-order1-receipts", receipts)
    expected_verbs = [
        "walk", "gather", "mix_dough", "walk", "preheat",
        "wait_heat", "load_dough", "bake", "walk", "stow_tool", "walk", "deposit"
    ]
    assert [v for _, v, _ in receipts] == expected_verbs, receipts
    assert all(out == "completed" for _, _, out in receipts), receipts
    assert len({tok for tok, _, _ in receipts}) == 12, receipts
    return s["watched"]["village:bakerOrder"]


def verify_cook_state(name, label):
    porridge = dict(
        recipeCode="porridge",
        quantityServings=1,
        contents=[dict(code="game:grain-spelt", count=1), dict(code="game:grain-spelt", count=1)],
    )
    store = chest_view(COOK_STORE, "game:chest-south", name)
    save(label + "-cook-store", store)
    slots = [s for s in store["server"]["inventory"]["slots"] if s["count"]]
    assert len(slots) == 2, slots
    assert slots[0]["code"] == "game:bowl-blue-meal" and slots[0]["condition"] == porridge, slots[0]
    assert slots[1]["code"] == "game:claypot-blue-cooked" and slots[1]["condition"] == porridge, slots[1]

    supply = chest_view(COOK_SUPPLY, "game:chest-east", name)
    save(label + "-cook-supply", supply)
    ss = supply["server"]["inventory"]["slots"]
    items = [(s["index"], s["code"], s["count"]) for s in ss if s["count"]]
    expected = [
        (0, "game:claypot-blue-fired", 1),
        (1, "game:bowl-blue-fired", 1),
        (2, "game:grain-spelt", 4),
        (3, "game:firewood", 3),
        (4, "game:firestarter", 1),
    ]
    assert items == expected, (items, expected)
    assert ss[4]["condition"] == dict(nominal=20, remaining=19, explicitWear=True), ss[4]
    return items, ss[4]["condition"]


def verify_baker_state(name, label, expected_water=None):
    if expected_water is None:
        expected_water = dict(liquidCode=None, liquidCount=0, litres=0)
    store = chest_view(BAKER_STORE, "game:chest-west", name)
    save(label + "-baker-store", store)
    slots = [s for s in store["server"]["inventory"]["slots"] if s["count"]]
    assert [(s["code"], s["count"]) for s in slots] == [("game:bread-spelt-perfect", 1)], slots

    supply = chest_view(BAKER_SUPPLY, "game:chest-west", name)
    save(label + "-baker-supply", supply)
    ss = supply["server"]["inventory"]["slots"]
    items = [(s["index"], s["code"], s["count"]) for s in ss if s["count"]]
    expected = [
        (0, "game:flour-spelt", 2),
        (1, "game:woodbucket", 1),
        (2, "game:firewood", 6),
        (3, "game:firestarter", 1),
    ]
    assert items == expected, (items, expected)
    assert ss[1]["condition"] == expected_water, (ss[1], expected_water)
    assert ss[3]["condition"] == dict(nominal=20, remaining=19, explicitWear=True), ss[3]
    return items, ss[1]["condition"], ss[3]["condition"]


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
    fixture_dir = root / "CookFixture"
    fixture_dir.mkdir()
    (fixture_dir / "modinfo.json").write_text(json.dumps(dict(
        type="code", modid="cookfixture", name="CookFixture", version="0.0.1", dependencies={"game": "1.22.0"}
    )))
    (fixture_dir / "Fixture.cs").write_text(build_fixture(name, cells), encoding="utf-8")
    fix = h.editor("open", {"mod": str(fixture_dir)})
    save("fixture-open", fix)
    assert fix.get("joined") and not fix["engineRelaunched"], fix

    command("testplot", "Player clear")
    command("testlayout", "differences 0")
    command("testdoor survey", "Ready 17")
    command("testdoor equip", "Equipped 17")
    command("time set 7", "")
    command("time calendarspeedmul 0.1", "")

    pia_spawn = tool("vs_spawn_entity", code="villagersample:resident-pia", x=PIA_SPAWN[0], y=PIA_SPAWN[1], z=PIA_SPAWN[2])
    otto_spawn = tool("vs_spawn_entity", code="villagersample:resident-otto", x=OTTO_SPAWN[0], y=OTTO_SPAWN[1], z=OTTO_SPAWN[2])
    time.sleep(1.5)
    pia_s, _ = read_resident("villagersample:resident-pia")
    otto_s, _ = read_resident("villagersample:resident-otto")
    assert pia_s["id"] == pia_spawn["id"] and pia_s["watched"]["village:trade"] == "Cook"
    assert otto_s["id"] == otto_spawn["id"] and otto_s["watched"]["village:trade"] == "Baker"
    save("residents-initial", dict(pia=pia_s, otto=otto_s))
    pia_id = str(pia_s["id"])
    otto_id = str(otto_s["id"])

    # Found village and prove pre-agreement refusals for both trades
    h.api("teleport", dict(x=512047.5, y=4, z=512007.5))
    time.sleep(0.75)
    command("villagepact found Oak", "Founded Oak.")
    command("villagepact cook " + pia_id, "Need a nearby contracted cook.", True)
    command("villagepact baker " + otto_id, "Need a nearby contracted baker.", True)

    # ---------------- Phase A: Cook Pia ----------------
    _, cook_ticket = hire("villagersample:resident-pia", "cook", BED_2, BED_2_STAND, COOK_SUPPLY_STAND,
                          "Cooking in exchange for lodging.", "cook-ticket")
    command("villagepact roster", "population 1")

    pit_initial = station_view(COOK_PIT, "game:firepit-cold")
    assert all(sl["count"] == 0 for sl in pit_initial["server"]["inventory"]["slots"]), pit_initial

    command("cookfix seed-cook-no-pot", "Seeded cook supply without pot")
    aim(COOK_SUPPLY, COOK_SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(COOK_STORE, COOK_STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(COOK_PIT, COOK_PIT_STAND)
    command("villagepact cook " + pia_id, "Need a fired clay pot", True)
    aim(COOK_SUPPLY, COOK_SUPPLY_STAND)
    command("villagepact cook " + pia_id, "Look at an empty, cold firepit within five blocks.", True)

    command("cookfix seed-cook-filled-bowl", "Seeded cook supply with filled bowl")
    aim(COOK_SUPPLY, COOK_SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(COOK_STORE, COOK_STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(COOK_PIT, COOK_PIT_STAND)
    command("villagepact cook " + pia_id, "Slot 2 must hold an empty serving bowl", True)

    command("cookfix seed-cook", "Seeded cook supply")
    command("cookfix set-pit-construct", "Set firepit-construct1")
    aim(COOK_SUPPLY, COOK_SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(COOK_STORE, COOK_STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(COOK_PIT, COOK_PIT_STAND)
    command("villagepact cook " + pia_id, "Look at an empty, cold firepit within five blocks.", True)
    command("cookfix reset-firepit", "Reset firepit")

    command("cookfix crowd-cook-store", "Cook store crowded")
    aim(COOK_SUPPLY, COOK_SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(COOK_STORE, COOK_STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(COOK_PIT, COOK_PIT_STAND)
    command("villagepact cook " + pia_id, "Store needs at least two free slots for cooked meal vessels", True)
    command("cookfix uncrowd-cook-store", "Cook store uncrowded")

    dispatch_cook(pia_id)
    cook_order1 = watch_cook(pia_s["id"], 1, timeout=140)
    verify_cook_state(name, "order1")
    pit_after = station_view(COOK_PIT)
    assert all(sl["count"] == 0 for sl in pit_after["server"]["inventory"]["slots"]), pit_after
    p_after, _ = read_resident("villagersample:resident-pia")
    aim((p_after["x"], 4.8, p_after["z"]), COOK_STORE_STAND)
    photo("cook39-pia")

    # Replay without prior order token refused
    command("cookfix reset-firepit", "Reset firepit")
    aim(COOK_SUPPLY, COOK_SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(COOK_STORE, COOK_STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(COOK_PIT, COOK_PIT_STAND)
    command("villagepact cook " + pia_id, "Order already recorded", True)

    # Mid-order revocation during walk to supply cancels cleanly with zero phantom meal
    dispatch_cook(pia_id, cook_order1)
    h.wait(lambda: read_resident("villagersample:resident-pia")[0]["watched"].get("village:decision") == "walk", 10)
    command("villagepact end " + cook_ticket, "Agreement ended.")
    revoked_pia, revoked_client = h.wait(lambda: (
        lambda p: p if p[0]["watched"].get("village:job") == "blocked" and p[0]["watched"] == p[1]["watched"] else None
    )(read_resident("villagersample:resident-pia")), 12)
    assert revoked_pia["watched"]["village:orders"] == "1"
    verify_cook_state(name, "revoked")

    # ---------------- Phase B: Baker Otto (exact 1 L -> 0 L water boundary) ----------------
    _, baker_ticket = hire("villagersample:resident-otto", "baker", BED_1, BED_1_STAND, BAKER_OVEN_STAND,
                           "Baking in exchange for lodging.", "baker-ticket")
    command("villagepact roster", "population 1")

    oven_initial = station_view(BAKER_OVEN, "game:clayoven-south")
    assert all(sl["count"] == 0 for sl in oven_initial["server"]["inventory"]["slots"]), oven_initial

    command("cookfix seed-baker-empty", "Seeded baker supply with empty bucket")
    empty_view = chest_view(BAKER_SUPPLY, "game:chest-west", name)
    assert empty_view["server"]["inventory"]["slots"][1]["condition"] == dict(liquidCode=None, liquidCount=0, litres=0)
    aim(BAKER_SUPPLY, BAKER_SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(BAKER_STORE, BAKER_STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(BAKER_OVEN, BAKER_OVEN_STAND)
    command("villagepact baker " + otto_id, "Wood bucket needs at least 1 L of water", True)

    command("cookfix fill-bucket-1l", "Filled bucket with 1 L water")
    water_view = chest_view(BAKER_SUPPLY, "game:chest-west", name)
    assert water_view["server"]["inventory"]["slots"][1]["condition"] == dict(liquidCode="game:waterportion", liquidCount=100, litres=1)
    aim(BAKER_SUPPLY, BAKER_SUPPLY_STAND)
    command("villagepact baker " + otto_id, "Look at an empty, unlit clay oven within five blocks.", True)

    dispatch_baker(otto_id)
    baker_order1 = watch_baker(otto_s["id"], 1, timeout=240)
    verify_baker_state(name, "order1", dict(liquidCode=None, liquidCount=0, litres=0))
    oven_after = station_view(BAKER_OVEN, "game:clayoven-south")
    assert all(sl["count"] == 0 for sl in oven_after["server"]["inventory"]["slots"]), oven_after
    o_after, _ = read_resident("villagersample:resident-otto")
    aim((o_after["x"], 4.8, o_after["z"]), BAKER_STORE_STAND)
    photo("cook39-otto")

    # Bare replay refused
    aim(BAKER_SUPPLY, BAKER_SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(BAKER_STORE, BAKER_STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(BAKER_OVEN, BAKER_OVEN_STAND)
    command("villagepact baker " + otto_id, "Order already recorded", True)

    # Full-store refusal (refill bucket to 1 L first so store-full is the gating condition)
    command("cookfix fill-bucket-1l", "Filled bucket with 1 L water")
    command("cookfix crowd-baker-store", "Baker store crowded")
    aim(BAKER_SUPPLY, BAKER_SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(BAKER_STORE, BAKER_STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(BAKER_OVEN, BAKER_OVEN_STAND)
    command("villagepact baker " + otto_id + " " + baker_order1, "Store needs a free slot for baked bread", True)
    command("cookfix uncrowd-baker-store", "Baker store uncrowded")

    # Test mid-order revocation during walk to supply (bucket still holds 1 L)
    dispatch_baker(otto_id, baker_order1)
    h.wait(lambda: read_resident("villagersample:resident-otto")[0]["watched"].get("village:decision") == "walk", 10)
    command("villagepact end " + baker_ticket, "Agreement ended.")
    revoked_otto, _ = h.wait(lambda: (
        lambda p: p if p[0]["watched"].get("village:job") == "blocked"
        and "agreement" in p[0]["watched"].get("village:activity", "").lower()
        and p[0]["watched"] == p[1]["watched"] else None
    )(read_resident("villagersample:resident-otto")), 12)
    assert revoked_otto["watched"]["village:orders"] == "1"
    expected_revoked_water = dict(liquidCode="game:waterportion", liquidCount=100, litres=1)
    verify_baker_state(name, "revoked", expected_revoked_water)

    # ---------------- Phase C: Deliberate Stop + Reopen ----------------
    pid = h.api("status")["process"]
    world.stop()
    new_pid = world.play()
    assert new_pid != pid
    save("cook-reopen", dict(process=new_pid))
    time.sleep(1.5)
    guard(reopened=True)

    r_pia_s, r_pia_c = read_resident("villagersample:resident-pia")
    r_otto_s, r_otto_c = read_resident("villagersample:resident-otto")
    assert r_pia_s["id"] == pia_s["id"] and r_pia_s["watched"] == r_pia_c["watched"]
    assert r_otto_s["id"] == otto_s["id"] and r_otto_s["watched"] == r_otto_c["watched"]
    assert r_pia_s["watched"]["village:orders"] == "1" and "porridge" in r_pia_s["watched"]["village:memory"]
    assert r_otto_s["watched"]["village:orders"] == "1" and "bread" in r_otto_s["watched"]["village:memory"]
    assert not [x for x in r_pia_s["villagerInventory"]["slots"] if x["count"]]
    assert not [x for x in r_pia_c["villagerInventory"]["slots"] if x["count"]]
    assert not [x for x in r_otto_s["villagerInventory"]["slots"] if x["count"]]
    assert not [x for x in r_otto_c["villagerInventory"]["slots"] if x["count"]]
    pit_reopen = station_view(COOK_PIT)
    assert all(sl["count"] == 0 for sl in pit_reopen["server"]["inventory"]["slots"]), pit_reopen
    oven_reopen = station_view(BAKER_OVEN, "game:clayoven-south")
    assert all(sl["count"] == 0 for sl in oven_reopen["server"]["inventory"]["slots"]), oven_reopen
    verify_cook_state(name, "reopened")
    verify_baker_state(name, "reopened", expected_revoked_water)
    assert not h.api("failures")["failures"]
    print("PASS Cook Pia (porridge bowl+pot, firepit S/C, firestarter 20->19, filled-bowl/construct/full-store/revocation, reopen) & Baker Otto (1L->0L water, dough S/C, clayoven bread-spelt-perfect, firestarter 20->19, full-store/revocation, reopen)")


if __name__ == "__main__":
    assert __debug__ and re.fullmatch(r"cook39-[a-z0-9]+", sys.argv[1])
    world.select("run/paired/" + sys.argv[1])
    condition.start()
    run()
