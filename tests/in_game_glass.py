"""#27. Live in-editor trial for Glassmaker Enno: bloomery smelting, pickaxe breaking, tool wear, repeat, reopen and chimney-loss refusal."""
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


BED = (512075, 3.75, 512019)
BED_STAND = (512074.5, 4, 512020.5)
SUPPLY_CHEST = abs_pos(70, 4, 28)
SUPPLY_STAND = (512070.5, 4, 512029.5)
BLOOMERY_POS = abs_pos(72, 4, 30)
CHIMNEY_POS = abs_pos(72, 5, 30)
BLOOMERY_STAND = (512072.5, 4, 512028.5)
STORE_CHEST = abs_pos(74, 4, 22)
STORE_STAND = (512072.5, 4, 512021.5)
ENNO_SPAWN = (512073.5, 4.1, 512031.5)


GLASS_HELPER = r"""
    TextCommandResult GlassOp(ICoreServerAPI api, IPlayer player, string op)
    {
        var w = api.World;
        var map = w.BlockAccessor;
        if (w.WorldName != "@WORLD@" || w.WorldName != Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD") ||
            player.Entity.Pos.Dimension != 0 || w.AllOnlinePlayers.Length != 1)
            return TextCommandResult.Error("Wrong fixture");

        var bloomeryPos = new BlockPos(512072, 4, 512030, 0);
        var chimneyPos = new BlockPos(512072, 5, 512030, 0);
        if (op == "remove-chimney")
        {
            if (map.GetBlock(chimneyPos).Code?.Path != "bloomerychimney")
                return TextCommandResult.Error("Expected bloomery chimney");
            map.SetBlock(0, chimneyPos);
            map.MarkBlockDirty(chimneyPos);
            return TextCommandResult.Success("Removed bloomery chimney");
        }
        if (op == "restore-chimney")
        {
            var chimney = w.GetBlock(new AssetLocation("game:bloomerychimney"));
            if (chimney == null || map.GetBlock(chimneyPos).Id != 0 || map.GetBlock(bloomeryPos).Code?.Path != "bloomerybase-north")
                return TextCommandResult.Error("Cannot restore bloomery chimney");
            map.SetBlock(chimney.Id, chimneyPos);
            map.MarkBlockDirty(chimneyPos);
            return TextCommandResult.Success("Restored bloomery chimney");
        }
        if (op == "count-bricks")
        {
            var center = bloomeryPos.ToVec3d().Add(.5, .5, .5);
            int total = 0;
            foreach (var ent in w.GetEntitiesAround(center, 4.0f, 4.0f, e => e is EntityItem ei && ei.Alive &&
                ei.Slot?.Itemstack?.Collectible?.Code?.ToString() == "game:burnedbrick-fire"))
            {
                total += ((EntityItem)ent).Slot.StackSize;
            }
            return TextCommandResult.Success("Bricks " + total);
        }
        if (op == "rebuild-bloomery")
        {
            var center = bloomeryPos.ToVec3d().Add(.5, .5, .5);
            foreach (var ent in w.GetEntitiesAround(center, 4.5f, 4.5f, e => e is EntityItem))
                ent.Die(EnumDespawnReason.Removed);
            var baseBlock = w.GetBlock(new AssetLocation("game:bloomerybase-north"));
            var chimney = w.GetBlock(new AssetLocation("game:bloomerychimney"));
            if (baseBlock == null || chimney == null || map.GetBlock(bloomeryPos).Id != 0 || map.GetBlock(chimneyPos).Id != 0)
                return TextCommandResult.Error("Bloomery site not clear");
            map.SetBlock(baseBlock.Id, bloomeryPos);
            map.SetBlock(chimney.Id, chimneyPos);
            map.MarkBlockDirty(bloomeryPos);
            map.MarkBlockDirty(chimneyPos);
            return TextCommandResult.Success("Rebuilt bloomery");
        }
        if (op == "spoil-bloomery")
        {
            if (map.GetBlockEntity(bloomeryPos) is not BlockEntityBloomery be || !be.IsBurning ||
                map.GetBlock(chimneyPos).Code?.Path != "bloomerychimney")
                return TextCommandResult.Error("Expected burning bloomery with chimney");
            map.SetBlock(0, chimneyPos);
            map.MarkBlockDirty(chimneyPos);
            return TextCommandResult.Success("Removed lit bloomery chimney");
        }

        var supplyPos = new BlockPos(512070, 4, 512028, 0);
        if (op is "wear-firestarter" or "restore-firestarter" or "wear-pickaxe" or "restore-pickaxe")
        {
            if (map.GetBlockEntity(supplyPos) is not IBlockEntityContainer box || box.Inventory.Count < 4)
                return TextCommandResult.Error("Missing glass supply chest");
            int idx = op.Contains("firestarter") ? 2 : 3;
            string expectedCode = idx == 2 ? "game:firestarter" : "game:pickaxe-copper";
            if (box.Inventory[idx].Itemstack?.Collectible.Code.ToString() != expectedCode)
                return TextCommandResult.Error("Missing expected tool");
            var stack = box.Inventory[idx].Itemstack;
            if (op.StartsWith("wear-")) stack.Collectible.SetDurability(stack, 1);
            else stack.Attributes.RemoveAttribute("durability");
            box.Inventory[idx].MarkDirty();
            map.GetBlockEntity(supplyPos).MarkDirty(true);
            return TextCommandResult.Success(op switch
            {
                "wear-firestarter" => "Wore firestarter to 1",
                "restore-firestarter" => "Restored firestarter to 20",
                "wear-pickaxe" => "Wore pickaxe to 1",
                _ => "Restored pickaxe to 300"
            });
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

        return TextCommandResult.Error("Unknown glass operation");
    }
"""


def build_fixture(name, cells):
    raw = "\n".join(f"{x},{y},{z},{code}" for (x, y, z), code in sorted(cells.items(), key=lambda t: t[0][1]))
    payload = base64.b64encode(raw.encode("ascii")).decode("ascii")
    equip_rows = []
    for role, x, z, code, stock in trades.SITES:
        if role == "glass" and code == "chest-south":
            # Shift 1 block east so the fence gate at (69, 4, 27) remains walkable.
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
        '        api.ChatCommands.Create("glassfix").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)\n'
        '            .WithArgs(api.ChatCommands.Parsers.Word("op"))\n'
        '            .HandleWith(args => GlassOp(api, args.Caller.Player, (string)args[0]));\n'
        '        api.ChatCommands.Create("testdoor")'
    ).replace(
        "public sealed class TradeFixture : ModSystem\n{",
        "public sealed class TradeFixture : ModSystem\n{\n" + GLASS_HELPER
    )
    layout = nav.FIXTURE.replace("@DATA@", payload).replace("@WORLD@", name)
    src = layout.replace("public class NavFixture", "using Vintagestory.GameContent;\npublic class NavFixture") + \
          "\npublic sealed class TradeFixture" + door.split("public sealed class TradeFixture", 1)[1]
    return src.replace("@WORLD@", name)


def guard(reopened=False):
    name, root, target = world.context()
    status = h.api("status")
    assert status["phase"] == "in world" and status["world"] == name and target.is_file()
    expected_pid = load("glass-reopen")["process"] if reopened else load("initial")["process"]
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


def check_supply(expected_firestarter, starter_wear, expected_pickaxe, pick_wear, expected_quartz, expected_charcoal, label, reopened=False):
    name, _ = guard(reopened)
    view, items = chest_counts(SUPPLY_CHEST, "game:chest-south", condition_world=name)
    save(label + "-supply", view)
    expected = [
        (0, "game:ore-quartz", expected_quartz),
        (1, "game:charcoal", expected_charcoal),
        (2, "game:firestarter", 1),
        (3, "game:pickaxe-copper", 1),
    ]
    assert items == expected, (items, expected)
    cond_f = view["server"]["inventory"]["slots"][2]["condition"]
    cond_p = view["server"]["inventory"]["slots"][3]["condition"]
    assert cond_f == dict(nominal=20, remaining=expected_firestarter, explicitWear=starter_wear), cond_f
    assert cond_p == dict(nominal=300, remaining=expected_pickaxe, explicitWear=pick_wear), cond_p
    return cond_f, cond_p


def check_store_glass(expected_glass, label):
    _, items = chest_counts(STORE_CHEST, "game:chest-west")
    save(label + "-store", items)
    total = sum(cnt for _, code, cnt in items if code == "game:glass-plain")
    assert total == expected_glass and all(code == "game:glass-plain" for _, code, _ in items), items
    return items


def log_lines():
    path = Path(os.environ["APPDATA"]) / "VintagestoryData/Logs/server-main.log"
    return path.read_text(encoding="utf-8-sig", errors="replace").splitlines()


def offer_and_hire(enno_state, who, label, stand):
    aim(BED, BED_STAND)
    command("villagepact bed", "Selected bed ")
    aim((enno_state["x"], 5.35, enno_state["z"]), stand)
    offer_res = h.api("command", dict(text=f"/villagepact offer {who} glass day", wait_ms=750))
    save(label + "-reply", offer_res)
    line = next(r["text"] for r in offer_res["replies"] if r["type"] == "CommandSuccess")
    ticket = re.search(r"Considering ([a-f0-9]{32})", line)[1]
    save(label, dict(ticket=ticket, duty="glass", person=enno_state["watched"]["village:identity"]))
    time.sleep(2.0)
    command("villagepact review " + ticket, "Glassmaking in exchange for lodging.")
    command("villagepact confirm " + ticket, "Joined Oak.")
    command("villagepact roster", "population 1")
    return ticket


def dispatch_glass(who, prev_order=""):
    aim(SUPPLY_CHEST, SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(STORE_CHEST, STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(BLOOMERY_POS, BLOOMERY_STAND)
    suffix = (" " + prev_order) if prev_order else ""
    command("villagepact glass " + who + suffix, "Glassmaking ordered.")


def wait_bloomery(expected_items, burning, timeout=5.0):
    def check():
        view = nav.block(BLOOMERY_POS)
        trades.check_identity(view, "game:bloomerybase-north")
        if view["inventory"] != view["server"]["inventory"]:
            return None
        if view["server"]["blockEntityData"].get("burning") != burning:
            return None
        slots = view["server"]["inventory"]["slots"]
        items = [(s["index"], s["code"], s["count"]) for s in slots if s["count"]]
        if items != expected_items:
            return None
        return view
    return h.wait(check, timeout)


def watch_order(label, expected_orders, bloomery_photo=None, timeout=140):
    before_lines = len(log_lines())
    rows = []
    carried = []
    sped = False
    start = time.monotonic()
    try:
        while time.monotonic() - start < timeout:
            s, c = read("enno")
            w = s["watched"]
            assert s["id"] == c["id"] and s["watched"]["village:identity"] == load("enno")["watched"]["village:identity"]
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
                raise RuntimeError("Glassmaker blocked: " + str(w.get("village:activity")) + " / " + str(w.get("village:glassProblem")))
            if not sped and w.get("village:decision") == "fire" and w.get("village:result") == "load completed":
                lit_view = wait_bloomery([(0, "game:charcoal", 1), (1, "game:ore-quartz", 4)], "1", timeout=5.0)
                save(label + "-bloomery-lit", lit_view)
                if bloomery_photo:
                    aim(BLOOMERY_POS, BLOOMERY_STAND)
                    photo(bloomery_photo)
                command("time calendarspeedmul 60", "")
                sped = True
            if sped and (w.get("village:decision") != "fire" or w.get("village:result") == "fire completed"):
                command("time calendarspeedmul 0.1", "")
                sped = False
            if w.get("village:result") == "deposit completed" and w.get("village:job") == "done" and s["watched"] == c["watched"]:
                break
            time.sleep(0.15)
        else:
            raise AssertionError("Timed out waiting for glassmaker order " + label)
    finally:
        if sped:
            command("time calendarspeedmul 0.1", "")

    save(label + "-trace", rows)
    save(label + "-carried", carried)
    s, c = h.wait(lambda: (lambda p: p if p[0]["watched"] == p[1]["watched"] else None)(read("enno")), 5)
    assert s["watched"] == c["watched"]
    assert s["watched"]["village:job"] == "done"
    assert s["watched"]["village:result"] == "deposit completed"
    assert s["watched"]["village:orders"] == str(expected_orders)
    assert not s["watched"].get("village:unsettled")
    assert not [x for x in s["villagerInventory"]["slots"] if x["count"]]
    assert not [x for x in c["villagerInventory"]["slots"] if x["count"]]
    assert any(any(code == "game:ore-quartz" for code, _ in bag) for bag in carried), carried
    assert any(any(code == "game:glass-plain" for code, _ in bag) for bag in carried), carried
    trades.check_identity(nav.block(BLOOMERY_POS), "game:air")
    trades.check_identity(nav.block(CHIMNEY_POS), "game:air")

    bricks_res = h.api("command", dict(text="/glassfix count-bricks", wait_ms=600))
    bricks_text = next(r["text"] for r in bricks_res["replies"] if r["type"] == "CommandSuccess")
    brick_count = int(bricks_text.split("Bricks ", 1)[1].split()[0])
    assert brick_count >= 1, bricks_res

    new_lines = log_lines()[before_lines:]
    receipts = []
    for line in new_lines:
        m = re.search(r"Village Society Sim receipt (\w+) (\w+) (\w+)", line)
        if m:
            receipts.append(m.groups())
    save(label + "-receipts", receipts)
    expected_verbs = ["walk", "gather", "walk", "load", "fire", "break_bloomery", "collect", "walk", "stow_tool", "walk", "deposit"]
    assert [v for _, v, _ in receipts] == expected_verbs, receipts
    assert all(out == "completed" for _, _, out in receipts), receipts
    assert len({tok for tok, _, _ in receipts}) == 11, receipts
    return s["watched"]["village:glassOrder"]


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
    fixture_dir = root / "GlassFixture"
    fixture_dir.mkdir()
    (fixture_dir / "modinfo.json").write_text(json.dumps(dict(
        type="code", modid="glassfixture", name="GlassFixture", version="0.0.1", dependencies={"game": "1.22.0"}
    )))
    (fixture_dir / "Fixture.cs").write_text(build_fixture(name, cells), encoding="utf-8")
    fix = h.editor("open", {"mod": str(fixture_dir)})
    save("fixture-open", fix)
    assert fix.get("joined") and not fix["engineRelaunched"], fix

    command("testplot", "Player clear")
    command("testlayout", "differences 0")
    command("testdoor survey", "Ready 11")
    command("testdoor equip", "Equipped 11")
    command("time set 7", "")
    command("time calendarspeedmul 0.1", "")

    spawn = tool("vs_spawn_entity", code="villagersample:resident-enno", x=ENNO_SPAWN[0], y=ENNO_SPAWN[1], z=ENNO_SPAWN[2])
    time.sleep(1.5)
    enno = read("enno")[0]
    assert enno["id"] == spawn["id"] and enno["watched"]["village:trade"] == "Glassmaker"
    save("enno", enno)
    who = str(enno["id"])

    # 1. Refusal before contract & negative checks (same chests, missing chimney, worn tools, crowded store)
    h.api("teleport", dict(x=512071.5, y=4, z=512030.5))
    time.sleep(0.75)
    command("villagepact found Oak", "Founded Oak.")
    command("villagepact glass " + who, "Need a nearby contracted glassmaker.", True)

    offer_and_hire(enno, who, "glass-ticket-1", SUPPLY_STAND)
    check_supply(20, False, 300, False, 16, 16, "initial")
    wait_bloomery([], "0", timeout=5.0)

    aim(SUPPLY_CHEST, SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    command("villagepact store", "Selected store at ")
    aim(BLOOMERY_POS, BLOOMERY_STAND)
    command("villagepact glass " + who, "Select separate supply and store chests", True)

    command("glassfix remove-chimney", "Removed bloomery chimney")
    aim(SUPPLY_CHEST, SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(STORE_CHEST, STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(BLOOMERY_POS, BLOOMERY_STAND)
    command("villagepact glass " + who, "Look at an empty, unlit bloomery with chimney within five blocks.", True)
    command("glassfix restore-chimney", "Restored bloomery chimney")

    command("glassfix wear-firestarter", "Wore firestarter to 1")
    check_supply(1, True, 300, False, 16, 16, "worn-firestarter")
    aim(BLOOMERY_POS, BLOOMERY_STAND)
    command("villagepact glass " + who, "Replace worn firestarter", True)
    command("glassfix restore-firestarter", "Restored firestarter to 20")

    command("glassfix wear-pickaxe", "Wore pickaxe to 1")
    check_supply(20, False, 1, True, 16, 16, "worn-pickaxe")
    aim(BLOOMERY_POS, BLOOMERY_STAND)
    command("villagepact glass " + who, "Replace worn copper pickaxe", True)
    command("glassfix restore-pickaxe", "Restored pickaxe to 300")
    check_supply(20, False, 300, False, 16, 16, "restored-tools")

    command("glassfix crowd-store", "Store crowded")
    aim(BLOOMERY_POS, BLOOMERY_STAND)
    command("villagepact glass " + who, "Store needs a free slot for glass", True)
    command("glassfix uncrowd-store", "Store cleared")

    # 2. Order 1: Full quartz smelt -> break bloomery -> collect glass -> stow tools -> store
    dispatch_glass(who)
    order1 = watch_order("order1", 1, bloomery_photo="glass27-bloomery", timeout=140)
    check_supply(19, True, 299, True, 12, 15, "order1")
    store1 = check_store_glass(2, "order1")
    e1 = read("enno")[0]
    aim((e1["x"] - 0.5, 4.5, e1["z"] - 0.5), STORE_STAND)
    photo("glass27-done")

    # 3. Rebuild bloomery and test bare replay refusal
    command("glassfix rebuild-bloomery", "Rebuilt bloomery")
    wait_bloomery([], "0", timeout=5.0)
    aim(SUPPLY_CHEST, SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(STORE_CHEST, STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(BLOOMERY_POS, BLOOMERY_STAND)
    command("villagepact glass " + who, "Order already recorded", True)

    # 4. Order 2 with fresh 24h agreement -> firestarter 19->18, pickaxe 299->298, 4 plain glass
    command("time add 15 hours", "")
    time.sleep(0.6)
    offer_and_hire(e1, who, "glass-ticket-2", STORE_STAND)
    dispatch_glass(who, order1)
    order2 = watch_order("order2", 2, timeout=140)
    assert order2 != order1
    check_supply(18, True, 298, True, 8, 14, "order2")
    store2 = check_store_glass(4, "order2")

    # 5. Deliberate stop and reopen persistence
    pid = h.api("status")["process"]
    world.stop()
    new_pid = world.play()
    assert new_pid != pid
    save("glass-reopen", dict(process=new_pid))
    time.sleep(1.5)
    guard(reopened=True)
    reopened_enno, reopened_client = read("enno")
    assert reopened_enno["id"] == enno["id"]
    who = str(reopened_enno["id"])
    assert reopened_enno["watched"] == reopened_client["watched"]
    assert reopened_enno["watched"]["village:identity"] == enno["watched"]["village:identity"]
    assert reopened_enno["watched"]["village:orders"] == "2"
    assert reopened_enno["watched"]["village:glassOrder"] == order2
    assert reopened_enno["watched"]["village:job"] == "done"
    check_supply(18, True, 298, True, 8, 14, "reopened", reopened=True)
    assert check_store_glass(4, "reopened") == store2

    # 6. Counterexample: mid-fire chimney loss on Order 3 blocks safely with store & orders unchanged
    command("glassfix rebuild-bloomery", "Rebuilt bloomery")
    wait_bloomery([], "0", timeout=5.0)
    command("time add 15 hours", "")
    time.sleep(0.6)
    offer_and_hire(reopened_enno, who, "glass-ticket-3", STORE_STAND)
    dispatch_glass(who, order2)
    h.wait(lambda: (
        read("enno")[0]["watched"].get("village:decision") == "fire" and
        nav.block(BLOOMERY_POS)["server"]["blockEntityData"].get("burning") == "1"
    ), 60)
    command("glassfix spoil-bloomery", "Removed lit bloomery chimney")
    spoiled_enno, spoiled_client = h.wait(lambda: (
        lambda p: p if p[0]["watched"].get("village:job") == "blocked" and p[0]["watched"] == p[1]["watched"] else None
    )(read("enno")), 12)
    save("spoiled", spoiled_enno)
    assert spoiled_enno["watched"] == spoiled_client["watched"]
    assert "chimney" in spoiled_enno["watched"].get("village:glassProblem", "").lower(), spoiled_enno["watched"]
    assert spoiled_enno["watched"]["village:orders"] == "2"
    assert check_store_glass(4, "spoiled") == store2
    assert not h.api("failures")["failures"]
    print("PASS Glassmaker Enno complete: glass x4, firestarter 20->19->18, pickaxe 300->299->298, 11x2 receipts, reopen & spoiled bloomery clean")


if __name__ == "__main__":
    assert __debug__ and re.fullmatch(r"glass27-[a-z0-9]+", sys.argv[1])
    world.select("run/paired/" + sys.argv[1])
    condition.start()
    run()
