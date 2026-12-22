"""#24. Live in-editor trial for Botanist Nell: long-approach planting, changed-stock & revocation refusals, repeat planting, real growth Seed->Sapling->Mature Oak, return-visit survival/loss checks, and reopen persistence."""
import base64
import json
import math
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
CHEST = abs_pos(68, 4, 6)
CHEST_STAND = (512067.5, 4, 512008.5)
SOIL = abs_pos(66, 3, 6)
SEED_POS = abs_pos(66, 4, 6)
SKY_POS = abs_pos(66, 5, 6)
WRONG_SOIL = abs_pos(66, 3, 7)
INFERTILE_SOIL = abs_pos(67, 3, 6)
LOOK_SEED_STAND = (512066.5, 4, 512007.5)
NELL_SQUARE = (512058.5, 4.1, 512014.5)


GARDEN_HELPER = r"""
    TextCommandResult GardenOp(ICoreServerAPI api, IPlayer player, string op)
    {
        var w = api.World;
        var map = w.BlockAccessor;
        if (w.WorldName != "@WORLD@" || w.WorldName != Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD") ||
            player.Entity.Pos.Dimension != 0 || w.AllOnlinePlayers.Length != 1)
            return TextCommandResult.Error("Wrong fixture");

        var chestPos = new BlockPos(512068, 4, 512006, 0);
        var seedPos = new BlockPos(512066, 4, 512006, 0);
        var skyPos = new BlockPos(512066, 5, 512006, 0);

        if (op == "move-nell")
        {
            var nell = w.LoadedEntities.Values.FirstOrDefault(e => e.Alive && e.Code?.ToString() == "villagersample:resident-nell");
            if (nell == null) return TextCommandResult.Error("Missing Nell");
            nell.ServerPos.Motion.Set(0, 0, 0);
            nell.TeleportTo(new Vec3d(512058.5, 4.05, 512014.5));
            return TextCommandResult.Success("Moved Nell");
        }
        if (op == "obstruct-sky")
        {
            var stone = w.GetBlock(new AssetLocation("game:cobblestone-granite"));
            if (stone == null || map.GetBlock(skyPos).Id != 0) return TextCommandResult.Error("Cannot obstruct sky");
            map.SetBlock(stone.Id, skyPos);
            map.MarkBlockDirty(skyPos);
            return TextCommandResult.Success("Obstructed nursery sky");
        }
        if (op == "clear-sky")
        {
            map.SetBlock(0, skyPos);
            map.MarkBlockDirty(skyPos);
            return TextCommandResult.Success("Cleared nursery sky");
        }
        if (op == "remove-seedling")
        {
            if (map.GetBlock(seedPos).Id == 0) return TextCommandResult.Error("Seedling already absent");
            map.SetBlock(0, seedPos);
            map.MarkBlockDirty(seedPos);
            return TextCommandResult.Success("Removed seedling");
        }
        if (op is "stock-stick" or "stock-birch" or "stock-oak3" or "restore-stock")
        {
            if (map.GetBlockEntity(chestPos) is not IBlockEntityContainer box || box.Inventory.Count < 2)
                return TextCommandResult.Error("Missing nursery chest");
            var inv = box.Inventory;
            var oak = w.GetItem(new AssetLocation("game:treeseed-oak"));
            var birch = w.GetItem(new AssetLocation("game:treeseed-birch"));
            var stick = w.GetItem(new AssetLocation("game:stick"));
            if (oak == null || birch == null || stick == null) return TextCommandResult.Error("Missing stock items");
            inv[0].Itemstack = op switch
            {
                "stock-stick" => new ItemStack(stick, 1),
                "stock-birch" => new ItemStack(birch, 4),
                "stock-oak3" => new ItemStack(oak, 3),
                _ => new ItemStack(oak, 4),
            };
            inv[0].MarkDirty();
            inv[1].Itemstack = new ItemStack(birch, 4);
            inv[1].MarkDirty();
            map.GetBlockEntity(chestPos).MarkDirty(true);
            return TextCommandResult.Success("Stock set " + op);
        }
        if (op == "climate")
        {
            var climate = map.GetClimateAt(seedPos, EnumGetClimateMode.ForSuppliedDate_TemperatureOnly, w.Calendar.TotalDays);
            return TextCommandResult.Success(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Climate hours={0:F3} hourOfDay={1:F2} temp={2:F2} month={3}",
                w.Calendar.TotalHours, w.Calendar.HourOfDay, climate.Temperature, w.Calendar.MonthName));
        }
        return TextCommandResult.Error("Unknown garden operation");
    }
"""


def build_fixture(name, cells):
    raw = "\n".join(f"{x},{y},{z},{code}" for (x, y, z), code in sorted(cells.items(), key=lambda t: t[0][1]))
    payload = base64.b64encode(raw.encode("ascii")).decode("ascii")
    equip_rows = []
    for role, x, z, code, stock in trades.SITES:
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
        '        api.ChatCommands.Create("gardenfix").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)\n'
        '            .WithArgs(api.ChatCommands.Parsers.Word("op"))\n'
        '            .HandleWith(args => GardenOp(api, args.Caller.Player, (string)args[0]));\n'
        '        api.ChatCommands.Create("testdoor")'
    ).replace(
        "public sealed class TradeFixture : ModSystem\n{",
        "public sealed class TradeFixture : ModSystem\n{\n" + GARDEN_HELPER
    )
    layout = nav.FIXTURE.replace("@DATA@", payload).replace("@WORLD@", name)
    src = layout.replace("public class NavFixture", "using System.Linq;\nusing Vintagestory.GameContent;\npublic class NavFixture") + \
          "\npublic sealed class TradeFixture" + door.split("public sealed class TradeFixture", 1)[1]
    return src.replace("@WORLD@", name)


def guard(reopened_count=0):
    name, root, target = world.context()
    status = h.api("status")
    assert status["phase"] == "in world" and status["world"] == name and target.is_file()
    expected_pid = load(f"garden-reopen-{reopened_count}")["process"] if reopened_count else load("initial")["process"]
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


def check_stock(expected_oak, label):
    view = nav.block(CHEST)
    trades.check_identity(view, "game:chest-west")
    slots = view["server"]["inventory"]["slots"]
    assert slots == view["inventory"]["slots"], view
    items = [(s["index"], s["code"], s["count"]) for s in slots if s["count"]]
    save(label + "-stock", items)
    expected = ([(0, "game:treeseed-oak", expected_oak)] if expected_oak else []) + [(1, "game:treeseed-birch", 4)]
    assert items == expected, (label, items, expected)
    return items


def gardenfix(op, expected=""):
    res = h.api("command", dict(text="/gardenfix " + op, wait_ms=600))
    for line in res["replies"]:
        if line["type"] == "CommandSuccess" and (not expected or expected in line["text"]):
            return line["text"]
    raise AssertionError((op, res))


def log_lines():
    path = Path(os.environ["APPDATA"]) / "VintagestoryData/Logs/server-main.log"
    return path.read_text(encoding="utf-8-sig", errors="replace").splitlines()


def offer_and_hire(nell_state, who, label, stand):
    aim(BED, BED_STAND)
    command("villagepact bed", "Selected bed ")
    aim((nell_state["x"], 5.35, nell_state["z"]), stand)
    offer_res = h.api("command", dict(text=f"/villagepact offer {who} garden", wait_ms=750))
    save(label + "-reply", offer_res)
    line = next(r["text"] for r in offer_res["replies"] if r["type"] == "CommandSuccess")
    ticket = re.search(r"Considering ([a-f0-9]{32})", line)[1]
    save(label, dict(ticket=ticket, duty="garden", person=nell_state["watched"]["village:identity"]))
    time.sleep(2.0)
    command("villagepact review " + ticket, "Gardening in exchange for lodging.")
    command("villagepact confirm " + ticket, "Joined Oak.")
    command("villagepact roster", "population 1")
    return ticket


def move_nell_to_square():
    # Wait until prior order/settlement finished before repositioning Nell across the square.
    h.wait(lambda: (lambda p: p if (
        p[0]["watched"] == p[1]["watched"] and not p[0]["watched"].get("village:unsettled")
    ) else None)(read("nell")), 8)
    gardenfix("move-nell", "Moved Nell")
    s, c = h.wait(lambda: (lambda p: p if (
        p[0]["x"] < 512060 and p[1]["x"] < 512060 and abs(p[0]["x"] - p[1]["x"]) < 0.4
    ) else None)(read("nell")), 6)
    return s


def watch_garden(label, expected_result, expected_verbs, timeout=45, before_lines=None):
    if before_lines is None:
        before_lines = len(log_lines())
    rows = []
    start = time.monotonic()
    while time.monotonic() - start < timeout:
        s, c = read("nell")
        w = s["watched"]
        assert s["id"] == c["id"] and w["village:identity"] == load("nell")["watched"]["village:identity"]
        row = [round(time.monotonic() - start, 2), s["x"], s["z"],
               w.get("village:job"), w.get("village:decision"), w.get("village:activity"),
               w.get("village:seedling", ""), w.get("village:result")]
        if not rows or rows[-1][3:] != row[3:]:
            print(row, flush=True)
        rows.append(row)
        if expected_result == "blocked":
            if w.get("village:job") == "blocked" and w.get("village:result", "").endswith("declined") and w == c["watched"]:
                break
        else:
            if w.get("village:job") == "blocked":
                raise RuntimeError("Gardener blocked: " + str(w.get("village:activity")))
            if w.get("village:result") == expected_result and w.get("village:job") == "done" and w == c["watched"]:
                break
        time.sleep(0.15)
    else:
        raise AssertionError("Timed out waiting for " + label)

    save(label + "-trace", rows)
    new_lines = log_lines()[before_lines:]
    receipts = []
    for line in new_lines:
        m = re.search(r"Village Society Sim receipt (\w+) (\w+) (\w+)", line)
        if m:
            receipts.append(m.groups())
    save(label + "-receipts", receipts)
    assert [v for _, v, _ in receipts] == expected_verbs, (label, receipts)
    assert len({tok for tok, _, _ in receipts}) == len(expected_verbs), receipts
    return read("nell")[0], receipts


def verify_planted_seed(stage_int="0", label="seed"):
    view = h.wait(lambda: (lambda b: b if (
        b["block"] == "game:sapling-oak-free" and
        b["server"]["block"] == "game:sapling-oak-free" and
        b["id"] == b["server"]["id"] and
        b["server"]["blockEntity"] == "BlockEntitySapling" and
        b["server"]["blockEntityData"].get("plantedFromSeed") == "True" and
        b["server"]["blockEntityData"].get("growthStage") == stage_int
    ) else None)(nav.block(SEED_POS)), 6)
    save(label + "-bed", view)
    return view


def parse_climate():
    text = gardenfix("climate", "Climate hours=")
    m = re.search(r"hours=([0-9.]+) hourOfDay=([0-9.]+) temp=([-0-9.]+) month=(\w+)", text)
    assert m, text
    return float(m[1]), float(m[2]), float(m[3]), m[4], text


def advance_to_growth(target_hours, expected_fn, label, timeout=45):
    now_h, hod, temp, month, info = parse_climate()
    print(f"[{label}] before jump: {info}, target={target_hours:.2f}", flush=True)
    # Round up in whole 24h increments so HourOfDay stays near warm midday 12:00.
    delta = max(2.0, target_hours - now_h + 2.0)
    days = math.ceil(delta / 24.0)
    rem_hours = days * 24
    while rem_hours > 0:
        step = min(rem_hours, 96)
        command(f"time add {step} hours", "")
        rem_hours -= step
        time.sleep(0.2)
    now2, hod2, temp2, month2, info2 = parse_climate()
    for _ in range(45):
        if temp2 >= 6.0:
            break
        command("time add 24 hours", "")
        time.sleep(0.15)
        now2, hod2, temp2, month2, info2 = parse_climate()
    print(f"[{label}] after jump: {info2}", flush=True)
    assert temp2 >= 5.0 and now2 >= target_hours, (info2, target_hours)
    return h.wait(expected_fn, timeout)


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
    fixture_dir = root / "GardenFixture"
    fixture_dir.mkdir()
    (fixture_dir / "modinfo.json").write_text(json.dumps(dict(
        type="code", modid="gardenfixture", name="GardenFixture", version="0.0.1", dependencies={"game": "1.22.0"}
    )))
    (fixture_dir / "Fixture.cs").write_text(build_fixture(name, cells), encoding="utf-8")
    fix = h.editor("open", {"mod": str(fixture_dir)})
    save("fixture-open", fix)
    assert fix.get("joined") and not fix["engineRelaunched"], fix

    command("testplot", "Player clear")
    command("testlayout", "differences 0")
    command("testdoor survey", "Ready 11")
    command("testdoor equip", "Equipped 11")
    command("time set lunch", "")
    command("time calendarspeedmul 0.1", "")

    spawn = tool("vs_spawn_entity", code="villagersample:resident-nell", x=NELL_SQUARE[0], y=NELL_SQUARE[1], z=NELL_SQUARE[2])
    time.sleep(1.5)
    nell = read("nell")[0]
    assert nell["id"] == spawn["id"] and nell["watched"]["village:trade"] == "Botanist"
    save("nell", nell)
    who = str(nell["id"])

    # 1. Refusals before agreement & hire Nell on garden agreement
    aim(CHEST, CHEST_STAND)
    command("villagepact found Oak", "Founded Oak.")
    command("villagepact plant " + who, "Need a nearby contracted gardener.", True)
    check_stock(4, "initial")
    trades.check_identity(nav.block(SEED_POS), "game:air")

    ticket1 = offer_and_hire(nell, who, "garden-ticket-1", (NELL_SQUARE[0] + 1.5, 4, NELL_SQUARE[2] + 1.0))
    command("village assign " + who, "No current village agreement", True)

    # 2. Pre-plant negative checks: wrong alignment, infertile floor, sky obstruction, stick, birch
    aim(CHEST, CHEST_STAND)
    command("villagepact supply", "Selected supply at 68, 4, 6.")
    aim(WRONG_SOIL, CHEST_STAND)
    command("villagepact plant " + who, "Need oak seeds", True)
    aim(INFERTILE_SOIL, CHEST_STAND)
    command("villagepact plant " + who, "Need oak seeds", True)

    gardenfix("obstruct-sky", "Obstructed nursery sky")
    aim(SOIL, CHEST_STAND)
    command("villagepact plant " + who, "Need oak seeds", True)
    gardenfix("clear-sky", "Cleared nursery sky")

    for bad_op in ("stock-stick", "stock-birch"):
        gardenfix(bad_op, "Stock set")
        aim(CHEST, CHEST_STAND)
        command("villagepact supply", "Selected supply at 68, 4, 6.")
        aim(SOIL, CHEST_STAND)
        command("villagepact plant " + who, "Need oak seeds", True)
    gardenfix("restore-stock", "Stock set")
    check_stock(4, "preplant-restored")

    # 3. Mid-walk changed seed stock refusal (Nell still in square far from chest)
    nell_sq = move_nell_to_square()
    aim(CHEST, CHEST_STAND)
    command("villagepact supply", "Selected supply at 68, 4, 6.")
    aim(SOIL, CHEST_STAND)
    log_pos = len(log_lines())
    command("villagepact plant " + who, "Oak planting requested.")
    h.wait(lambda: (lambda p: p if p[0]["watched"].get("village:decision") == "walk" else None)(read("nell")), 12)
    gardenfix("stock-oak3", "Stock set")
    changed_nell, changed_r = watch_garden("changed-stock", "blocked", ["walk"], before_lines=log_pos)
    assert changed_r == [(changed_r[0][0], "walk", "declined")], changed_r
    assert changed_nell["watched"]["village:activity"] == "Nursery changed or no longer available", changed_nell["watched"]
    trades.check_identity(nav.block(SEED_POS), "game:air")
    gardenfix("restore-stock", "Stock set")
    check_stock(4, "after-changed-stock")

    # 4. Mid-walk agreement revocation refusal -> re-hire on fresh garden agreement
    move_nell_to_square()
    aim(CHEST, CHEST_STAND)
    command("villagepact supply", "Selected supply at 68, 4, 6.")
    aim(SOIL, CHEST_STAND)
    log_pos = len(log_lines())
    command("villagepact plant " + who, "Oak planting requested.")
    h.wait(lambda: (lambda p: p if p[0]["watched"].get("village:decision") == "walk" else None)(read("nell")), 12)
    command("villagepact end " + ticket1, "Agreement ended. Rights withdrawn.")
    revoked_nell, revoked_r = watch_garden("revoked-walk", "blocked", ["walk"], before_lines=log_pos)
    assert revoked_r == [(revoked_r[0][0], "walk", "declined")], revoked_r
    assert revoked_nell["watched"]["village:activity"] == "Work suspended. Check the village agreement.", revoked_nell["watched"]
    trades.check_identity(nav.block(SEED_POS), "game:air")
    check_stock(4, "after-revoked")

    revoked_nell = move_nell_to_square()
    offer_and_hire(revoked_nell, who, "garden-ticket-2", (NELL_SQUARE[0] + 1.5, 4, NELL_SQUARE[2] + 1.0))

    # 5. Plant #1 on fresh long approach from Oak square (58,4,14) -> Seed (stage 0)
    move_nell_to_square()
    aim(CHEST, CHEST_STAND)
    command("villagepact supply", "Selected supply at 68, 4, 6.")
    aim(SOIL, CHEST_STAND)
    log_pos = len(log_lines())
    command("villagepact plant " + who, "Oak planting requested.")
    planted1, plant1_r = watch_garden("plant1", "plant completed", ["walk", "plant"], timeout=55, before_lines=log_pos)
    assert all(out == "completed" for _, _, out in plant1_r), plant1_r
    assert planted1["watched"]["village:orders"] == "1"
    assert planted1["watched"]["village:seedling"] == "seed"
    check_stock(3, "after-plant1")
    verify_planted_seed("0", "plant1")
    command("villagepact plant " + who, "Select a nearby seed chest", True)

    # 6. Negative Return Visit: seedling destroyed -> Nell walks back & declines survival
    gardenfix("remove-seedling", "Removed seedling")
    trades.check_identity(nav.block(SEED_POS), "game:air")
    move_nell_to_square()
    aim(SOIL, LOOK_SEED_STAND)
    log_pos = len(log_lines())
    command("villagepact check-seedling " + who, "Seedling check requested.")
    lost_nell, lost_r = watch_garden("check-lost", "blocked", ["walk", "inspect"], timeout=55, before_lines=log_pos)
    assert lost_r == [(lost_r[0][0], "walk", "completed"), (lost_r[1][0], "inspect", "declined")], lost_r
    assert lost_nell["watched"]["village:seedling"] == "lost", lost_nell["watched"]
    assert "missing" in lost_nell["watched"]["village:activity"].lower(), lost_nell["watched"]
    check_stock(3, "after-lost-check")

    # 7. Repeat Planting #2 from square after confirmed loss -> stock 3 -> 2 oak
    move_nell_to_square()
    aim(CHEST, CHEST_STAND)
    command("villagepact supply", "Selected supply at 68, 4, 6.")
    aim(SOIL, CHEST_STAND)
    log_pos = len(log_lines())
    command("villagepact plant " + who, "Oak planting requested.")
    planted2, plant2_r = watch_garden("plant2", "plant completed", ["walk", "plant"], timeout=55, before_lines=log_pos)
    assert all(out == "completed" for _, _, out in plant2_r), plant2_r
    assert planted2["watched"]["village:orders"] == "2"
    check_stock(2, "after-plant2")
    verify_planted_seed("0", "plant2")

    # 8. Save & Reopen #1: confirm planted oak seed, Nell's identity/orders & chest stock persist
    pid0 = h.api("status")["process"]
    world.stop()
    pid1 = world.play()
    assert pid1 != pid0
    save("garden-reopen-1", dict(process=pid1))
    time.sleep(1.5)
    guard(1)
    r1_s, r1_c = read("nell")
    assert r1_s["id"] == nell["id"] and r1_s["watched"] == r1_c["watched"]
    assert r1_s["watched"]["village:identity"] == nell["watched"]["village:identity"]
    assert r1_s["watched"]["village:orders"] == "2"
    check_stock(2, "reopen1")
    seed_view = verify_planted_seed("0", "reopen1")

    # 9. Return Visit #2 (alive at Seed stage, checks=1)
    move_nell_to_square()
    aim(SOIL, LOOK_SEED_STAND)
    log_pos = len(log_lines())
    command("villagepact check-seedling " + who, "Seedling check requested.")
    chk1, chk1_r = watch_garden("check-seed", "inspect completed", ["walk", "inspect"], timeout=55, before_lines=log_pos)
    assert all(out == "completed" for _, _, out in chk1_r), chk1_r
    assert chk1["watched"]["village:seedling"] == "seed" and chk1["watched"]["village:checks"] == "1"

    # 10. Real Vintage Story growth: Seed -> Sapling (stage 1) -> Return Visit #3 ("sprouted")
    till_sapling = float(seed_view["server"]["blockEntityData"]["totalHoursTillGrowth"])
    sapling_view = advance_to_growth(till_sapling, lambda: (lambda b: b if (
        b["block"] == "game:sapling-oak-free" and
        b["server"]["block"] == "game:sapling-oak-free" and
        b["server"]["blockEntityData"].get("plantedFromSeed") == "True" and
        b["server"]["blockEntityData"].get("growthStage") == "1"
    ) else None)(nav.block(SEED_POS)), "seed-to-sapling", timeout=35)
    save("sapling-stage", sapling_view)

    # Refresh garden agreement after calendar jump (prior 8h term expired)
    chk1 = move_nell_to_square()
    offer_and_hire(chk1, who, "garden-ticket-3", (NELL_SQUARE[0] + 1.5, 4, NELL_SQUARE[2] + 1.0))
    aim(SOIL, LOOK_SEED_STAND)
    log_pos = len(log_lines())
    command("villagepact check-seedling " + who, "Seedling check requested.")
    chk2, chk2_r = watch_garden("check-sprouted", "inspect completed", ["walk", "inspect"], timeout=55, before_lines=log_pos)
    assert all(out == "completed" for _, _, out in chk2_r), chk2_r
    assert chk2["watched"]["village:seedling"] == "sprouted" and chk2["watched"]["village:checks"] == "2"
    aim((512066, 4.3, 512006), (512063.5, 5.2, 512009.5))
    photo("garden24-sprouted")

    # 11. Real Vintage Story growth: Sapling -> Mature Oak Tree (game:log-grown-oak-ud) -> Return Visit #4 ("mature")
    till_tree = float(sapling_view["server"]["blockEntityData"]["totalHoursTillGrowth"])
    tree_view = advance_to_growth(till_tree, lambda: (lambda b: b if (
        b["block"] == "game:log-grown-oak-ud" and b["server"]["block"] == "game:log-grown-oak-ud"
    ) else None)(nav.block(SEED_POS)), "sapling-to-tree", timeout=45)
    save("mature-tree", tree_view)

    chk2 = move_nell_to_square()
    offer_and_hire(chk2, who, "garden-ticket-4", (NELL_SQUARE[0] + 1.5, 4, NELL_SQUARE[2] + 1.0))
    aim(SEED_POS, LOOK_SEED_STAND)
    log_pos = len(log_lines())
    command("villagepact check-seedling " + who, "Seedling check requested.")
    chk3, chk3_r = watch_garden("check-mature", "inspect completed", ["walk", "inspect"], timeout=55, before_lines=log_pos)
    assert all(out == "completed" for _, _, out in chk3_r), chk3_r
    assert chk3["watched"]["village:seedling"] == "mature" and chk3["watched"]["village:checks"] == "3"
    check_stock(2, "after-mature")
    aim((512066, 5.5, 512006), (512060.5, 6.0, 512011.5))
    photo("garden24-mature")

    # 12. Save & Reopen #2: mature oak tree, Nell's orders/checks/memory & chest stock persist
    world.stop()
    pid2 = world.play()
    assert pid2 != pid1
    save("garden-reopen-2", dict(process=pid2))
    time.sleep(1.5)
    guard(2)
    r2_s, r2_c = read("nell")
    assert r2_s["id"] == nell["id"] and r2_s["watched"] == r2_c["watched"]
    assert r2_s["watched"]["village:identity"] == nell["watched"]["village:identity"]
    assert r2_s["watched"]["village:orders"] == "2"
    assert r2_s["watched"]["village:checks"] == "3"
    assert r2_s["watched"]["village:seedling"] == "mature"
    assert r2_s["watched"]["village:job"] == "done"
    assert "mature oak" in r2_s["watched"].get("village:check-3", "")
    trades.check_identity(nav.block(SEED_POS), "game:log-grown-oak-ud")
    check_stock(2, "reopen2")
    assert not h.api("failures")["failures"]
    print("PASS Botanist Nell complete (#24): changed-stock & revocation refusals, 2 oak plantings (4->3->2), lost-seedling refusal, Seed->Sapling->Mature Oak survival inspections, 2 reopens")


if __name__ == "__main__":
    assert __debug__ and re.fullmatch(r"garden24-[a-z0-9]+", sys.argv[1])
    world.select("run/paired/" + sys.argv[1])
    condition.start()
    run()
