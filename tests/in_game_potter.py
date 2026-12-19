"""#26. Live in-editor trial for Potter Tala: clay forming, pit kiln firing, firestarter wear, repeat, reopen and spoiled kiln refusal."""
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


BED = (512059, 3.75, 512033)
BED_STAND = (512060.5, 4, 512032.5)
SUPPLY_CHEST = abs_pos(59, 4, 30)
SUPPLY_STAND = (512060.5, 4, 512030.5)
STORE_CHEST = abs_pos(74, 4, 22)
STORE_STAND = (512072.5, 4, 512021.5)
BENCH_FLOOR = abs_pos(63, 3, 28)
BENCH_POS = abs_pos(63, 4, 28)
BENCH_STAND = (512065.0, 4, 512027.0)
KILN_FLOOR = abs_pos(60, 2, 26)
KILN_POS = abs_pos(60, 3, 26)
KILN_STAND = (512060.5, 4, 512027.5)
TALA_SPAWN = (512060.5, 4.1, 512031.5)


POTTER_HELPER = r"""
    TextCommandResult PotterOp(ICoreServerAPI api, IPlayer player, string op)
    {
        var w = api.World;
        var map = w.BlockAccessor;
        if (w.WorldName != "@WORLD@" || w.WorldName != Environment.GetEnvironmentVariable("VSLIVE_TEST_WORLD") ||
            player.Entity.Pos.Dimension != 0 || w.AllOnlinePlayers.Length != 1)
            return TextCommandResult.Error("Wrong fixture");
        var kilnPos = new BlockPos(512060, 3, 512026, 0);
        if (op == "dig-pit")
        {
            if (map.GetBlock(kilnPos).Code.ToString() != "game:packeddirt")
                return TextCommandResult.Error("Expected packed dirt at pit cell");
            var floor = new BlockPos(512060, 2, 512026, 0);
            var pitBlock = w.GetBlock(new AssetLocation("game:pitkiln"));
            if (pitBlock == null || !map.GetBlock(floor).CanAttachBlockAt(map, pitBlock, floor, BlockFacing.UP, null) ||
                map.GetBlock(floor).GetCombustibleProperties(w, null, floor) != null)
                return TextCommandResult.Error("Invalid pit kiln floor");
            foreach (var f in BlockFacing.HORIZONTALS)
            {
                var wall = kilnPos.AddCopy(f);
                if (!map.GetBlock(wall).CanAttachBlockAt(map, pitBlock, wall, f.Opposite, null) ||
                    map.GetBlock(wall).GetCombustibleProperties(w, null, wall) != null)
                    return TextCommandResult.Error("Invalid pit kiln wall " + wall);
            }
            map.SetBlock(0, kilnPos);
            map.MarkBlockDirty(kilnPos);
            return TextCommandResult.Success("Dug pit kiln 60, 3, 26");
        }
        var supplyPos = new BlockPos(512059, 4, 512030, 0);
        if (op is "wear-firestarter" or "restore-firestarter")
        {
            if (map.GetBlockEntity(supplyPos) is not IBlockEntityContainer box || box.Inventory.Count < 5 ||
                box.Inventory[4].Itemstack?.Collectible.Code.ToString() != "game:firestarter")
                return TextCommandResult.Error("Missing firestarter");
            var stack = box.Inventory[4].Itemstack;
            if (op == "wear-firestarter") stack.Collectible.SetDurability(stack, 1);
            else stack.Attributes.RemoveAttribute("durability");
            box.Inventory[4].MarkDirty();
            map.GetBlockEntity(supplyPos).MarkDirty(true);
            return TextCommandResult.Success(op == "wear-firestarter" ? "Wore firestarter to 1" : "Restored firestarter to 20");
        }
        if (op == "restock-potter")
        {
            if (map.GetBlockEntity(supplyPos) is not IBlockEntityContainer box || box.Inventory.Count < 5 ||
                box.Inventory[4].Itemstack?.Collectible.Code.ToString() != "game:firestarter")
                return TextCommandResult.Error("Missing potter supply chest");
            var inv = box.Inventory;
            var desired = new (string code, int qty)[] {
                ("game:clay-blue", 16), ("game:drygrass", 16), ("game:stick", 16), ("game:firewood", 12)
            };
            for (int i = 0; i < desired.Length; i++)
            {
                var item = w.GetItem(new AssetLocation(desired[i].code));
                if (item == null) return TextCommandResult.Error("Missing item " + desired[i].code);
                inv[i].Itemstack = new ItemStack(item, desired[i].qty);
                inv[i].MarkDirty();
            }
            map.GetBlockEntity(supplyPos).MarkDirty(true);
            return TextCommandResult.Success("Restocked potter supply");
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
        if (op == "spoil-kiln")
        {
            var top = kilnPos.UpCopy();
            if (map.GetBlockEntity(kilnPos) is not BlockEntityPitKiln pk || !pk.Lit || map.GetBlock(top).Id != 0)
                return TextCommandResult.Error("Expected lit pit kiln with open top");
            var stone = w.GetBlock(new AssetLocation("game:cobblestone-granite"));
            if (stone == null) return TextCommandResult.Error("Missing cobblestone block");
            map.SetBlock(stone.Id, top);
            map.MarkBlockDirty(top);
            return TextCommandResult.Success("Covered pit kiln");
        }
        return TextCommandResult.Error("Unknown potter operation");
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
        '        api.ChatCommands.Create("potterfix").RequiresPlayer().RequiresPrivilege(Privilege.controlserver)\n'
        '            .WithArgs(api.ChatCommands.Parsers.Word("op"))\n'
        '            .HandleWith(args => PotterOp(api, args.Caller.Player, (string)args[0]));\n'
        '        api.ChatCommands.Create("testdoor")'
    ).replace(
        "public sealed class TradeFixture : ModSystem\n{",
        "public sealed class TradeFixture : ModSystem\n{\n" + POTTER_HELPER
    )
    layout = nav.FIXTURE.replace("@DATA@", payload).replace("@WORLD@", name)
    src = layout.replace("public class NavFixture", "using Vintagestory.GameContent;\npublic class NavFixture") + \
          "\npublic sealed class TradeFixture" + door.split("public sealed class TradeFixture", 1)[1]
    return src.replace("@WORLD@", name)


def guard(reopened=False):
    name, root, target = world.context()
    status = h.api("status")
    assert status["phase"] == "in world" and status["world"] == name and target.is_file()
    expected_pid = load("potter-reopen")["process"] if reopened else load("initial")["process"]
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


def check_supply(expected_firestarter, explicit_wear, expected_counts, label, reopened=False):
    name, _ = guard(reopened)
    view, items = chest_counts(SUPPLY_CHEST, "game:chest-east", condition_world=name)
    save(label + "-supply", view)
    expected = [
        (0, "game:clay-blue", expected_counts[0]),
        (1, "game:drygrass", expected_counts[1]),
        (2, "game:stick", expected_counts[2]),
        (3, "game:firewood", expected_counts[3]),
        (4, "game:firestarter", 1),
    ]
    assert items == expected, (items, expected)
    cond = view["server"]["inventory"]["slots"][4]["condition"]
    assert cond == dict(nominal=20, remaining=expected_firestarter, explicitWear=explicit_wear), cond
    return cond


def check_store_bowls(expected_bowls, label):
    _, items = chest_counts(STORE_CHEST, "game:chest-west")
    save(label + "-store", items)
    total = sum(cnt for _, code, cnt in items if code == "game:bowl-blue-fired")
    assert total == expected_bowls and all(code == "game:bowl-blue-fired" for _, code, _ in items), items
    return items


def log_lines():
    path = Path(os.environ["APPDATA"]) / "VintagestoryData/Logs/server-main.log"
    return path.read_text(encoding="utf-8-sig", errors="replace").splitlines()


def offer_and_hire(tala_state, who, label, stand):
    aim(BED, BED_STAND)
    command("villagepact bed", "Selected bed ")
    aim((tala_state["x"], 5.35, tala_state["z"]), stand)
    offer_res = h.api("command", dict(text=f"/villagepact offer {who} potter day", wait_ms=750))
    save(label + "-reply", offer_res)
    line = next(r["text"] for r in offer_res["replies"] if r["type"] == "CommandSuccess")
    ticket = re.search(r"Considering ([a-f0-9]{32})", line)[1]
    save(label, dict(ticket=ticket, duty="potter", person=tala_state["watched"]["village:identity"]))
    time.sleep(2.0)
    command("villagepact review " + ticket, "Pottery in exchange for lodging.")
    command("villagepact confirm " + ticket, "Joined Oak.")
    command("villagepact roster", "population 1")
    return ticket


def dispatch_potter(who, prev_order=""):
    aim(SUPPLY_CHEST, SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(STORE_CHEST, STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(KILN_FLOOR, KILN_STAND)
    command("villagepact kiln", "Selected kiln at ")
    aim(BENCH_FLOOR, BENCH_STAND)
    suffix = (" " + prev_order) if prev_order else ""
    command("villagepact potter " + who + suffix, "Pottery ordered.")


def watch_order(label, expected_orders, kiln_photo=None, timeout=140):
    before_lines = len(log_lines())
    rows = []
    carried = []
    sped = False
    start = time.monotonic()
    try:
        while time.monotonic() - start < timeout:
            s, c = read("tala")
            w = s["watched"]
            assert s["id"] == c["id"] and s["watched"]["village:identity"] == load("tala")["watched"]["village:identity"]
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
                raise RuntimeError("Potter blocked: " + str(w.get("village:activity")) + " / " + str(w.get("village:potterProblem")))
            if not sped and w.get("village:decision") == "fire" and w.get("village:result") == "build_kiln completed":
                kiln_view = nav.block(KILN_POS)
                save(label + "-kiln-lit", kiln_view)
                assert kiln_view["block"] == "game:pitkiln" and kiln_view["server"]["block"] == "game:pitkiln", kiln_view
                be_data = kiln_view["server"]["blockEntityData"]
                assert be_data["lit"] == "True" and be_data.get("isBurning") == "True" and int(be_data["currentBuildStage"]) == 11, be_data
                if kiln_photo:
                    aim((512060, 3.2, 512026), (512062.5, 4, 512028.5))
                    photo(kiln_photo)
                command("time calendarspeedmul 60", "")
                sped = True
            if sped and (w.get("village:decision") != "fire" or w.get("village:result") == "fire completed"):
                command("time calendarspeedmul 0.1", "")
                sped = False
            if w.get("village:result") == "deposit completed" and w.get("village:job") == "done":
                break
            time.sleep(0.15)
        else:
            raise AssertionError("Timed out waiting for potter order " + label)
    finally:
        if sped:
            command("time calendarspeedmul 0.1", "")

    save(label + "-trace", rows)
    save(label + "-carried", carried)
    s, c = read("tala")
    assert s["watched"] == c["watched"]
    assert s["watched"]["village:job"] == "done"
    assert s["watched"]["village:result"] == "deposit completed"
    assert s["watched"]["village:orders"] == str(expected_orders)
    assert int(s["watched"]["village:claySteps"]) > 0
    assert not s["watched"].get("village:unsettled")
    assert not [x for x in s["villagerInventory"]["slots"] if x["count"]]
    assert not [x for x in c["villagerInventory"]["slots"] if x["count"]]
    assert any(any(code == "game:clay-blue" for code, _ in bag) for bag in carried), carried
    assert any(any(code == "game:bowl-blue-raw" for code, _ in bag) for bag in carried), carried
    assert any(any(code == "game:bowl-blue-fired" for code, _ in bag) for bag in carried), carried
    trades.check_identity(nav.block(BENCH_POS), "game:air")
    trades.check_identity(nav.block(KILN_POS), "game:air")

    new_lines = log_lines()[before_lines:]
    receipts = []
    for line in new_lines:
        m = re.search(r"Village Society Sim receipt (\w+) (\w+) (\w+)", line)
        if m:
            receipts.append(m.groups())
    save(label + "-receipts", receipts)
    expected_verbs = ["walk", "gather", "walk", "form", "walk", "build_kiln", "fire", "retrieve", "walk", "stow_tool", "walk", "deposit"]
    assert [v for _, v, _ in receipts] == expected_verbs, receipts
    assert all(out == "completed" for _, _, out in receipts), receipts
    assert len({tok for tok, _, _ in receipts}) == 12, receipts
    return s["watched"]["village:potterOrder"]


def kiln_shelter(cells, stone, open_roof=False):
    # Granite overhang tied into the noncombustible back wall. Leave the
    # central roof cell empty only for the overnight refusal control.
    for y in (5, 6):
        cells[abs_pos(59, y, 24)] = stone
    for x in range(59, 62):
        for z in range(24, 28):
            if not open_roof or (x, z) != (60, 26):
                assert abs_pos(x, 7, z) not in cells
                cells[abs_pos(x, 7, z)] = stone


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
    # Keep the imported wooden fence outside the kiln's spread footprint (#117).
    stone = cells[abs_pos(50, 3, 27)]
    assert "granite" in stone
    for x in range(58, 61):
        cells[abs_pos(x, 3, 24)] = cells[abs_pos(x, 4, 24)] = stone
    kiln_shelter(cells, stone)
    fixture_dir = root / "PotterFixture"
    fixture_dir.mkdir()
    (fixture_dir / "modinfo.json").write_text(json.dumps(dict(
        type="code", modid="potterfixture", name="PotterFixture", version="0.0.1", dependencies={"game": "1.22.0"}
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

    spawn = tool("vs_spawn_entity", code="villagersample:resident-tala", x=TALA_SPAWN[0], y=TALA_SPAWN[1], z=TALA_SPAWN[2])
    time.sleep(1.5)
    tala = read("tala")[0]
    assert tala["id"] == spawn["id"] and tala["watched"]["village:trade"] == "Potter"
    save("tala", tala)
    who = str(tala["id"])

    # 1. Refusal before contract & pre-dig kiln refusal
    h.api("teleport", dict(x=512060.5, y=4, z=512031.5))
    time.sleep(0.75)
    command("villagepact found Oak", "Founded Oak.")
    command("villagepact potter " + who, "Need a nearby contracted potter", True)

    offer_and_hire(tala, who, "potter-ticket-1", SUPPLY_STAND)

    aim(KILN_FLOOR, KILN_STAND)
    command("villagepact kiln", "Look at the floor of a valid 1x1x1 pit kiln.", True)
    command("potterfix dig-pit", "Dug pit kiln")
    time.sleep(0.4)
    trades.check_identity(nav.block(KILN_POS), "game:air")

    # 2. Initial condition check & negative refusals (same chests, worn firestarter, crowded store)
    check_supply(20, False, (16, 16, 16, 12), "initial")
    aim(SUPPLY_CHEST, SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    command("villagepact store", "Selected store at ")
    aim(KILN_FLOOR, KILN_STAND)
    command("villagepact kiln", "Selected kiln at ")
    aim(BENCH_FLOOR, BENCH_STAND)
    command("villagepact potter " + who, "Select separate supply and store chests", True)

    command("potterfix wear-firestarter", "Wore firestarter to 1")
    check_supply(1, True, (16, 16, 16, 12), "worn-check")
    aim(SUPPLY_CHEST, SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(STORE_CHEST, STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(KILN_FLOOR, KILN_STAND)
    command("villagepact kiln", "Selected kiln at ")
    aim(BENCH_FLOOR, BENCH_STAND)
    command("villagepact potter " + who, "Replace worn firestarter", True)
    command("potterfix restore-firestarter", "Restored firestarter to 20")
    check_supply(20, False, (16, 16, 16, 12), "restored-check")

    command("potterfix crowd-store", "Store crowded")
    aim(BENCH_FLOOR, BENCH_STAND)
    command("villagepact potter " + who, "Store needs a free slot for fired pottery", True)
    command("potterfix uncrowd-store", "Store cleared")

    # 3. Order 1: Full clayform -> lit pit kiln -> fired bowl -> store -> firestarter 20->19
    dispatch_potter(who)
    order1 = watch_order("order1", 1, kiln_photo="potter26-kiln", timeout=140)
    check_supply(19, True, (15, 6, 8, 8), "order1")
    store1 = check_store_bowls(1, "order1")
    t1 = read("tala")[0]
    aim((t1["x"] - 0.5, 4.5, t1["z"] - 0.5), STORE_STAND)
    photo("potter26-done")

    # 4. Bare replay refusal
    command("potterfix restock-potter", "Restocked potter supply")
    check_supply(19, True, (16, 16, 16, 12), "restocked-1")
    aim(SUPPLY_CHEST, SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(STORE_CHEST, STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(KILN_FLOOR, KILN_STAND)
    command("villagepact kiln", "Selected kiln at ")
    aim(BENCH_FLOOR, BENCH_STAND)
    command("villagepact potter " + who, "Order already recorded", True)

    # 5. Renew 24h agreement and run Order 2 -> firestarter 19->18, 2 fired bowls
    command("time add 25 hours", "")
    time.sleep(0.6)
    offer_and_hire(t1, who, "potter-ticket-2", STORE_STAND)
    dispatch_potter(who, order1)
    order2 = watch_order("order2", 2, timeout=140)
    assert order2 != order1
    check_supply(18, True, (15, 6, 8, 8), "order2")
    store2 = check_store_bowls(2, "order2")

    # 6. Deliberate stop and reopen persistence
    pid = h.api("status")["process"]
    world.stop()
    new_pid = world.play()
    assert new_pid != pid
    save("potter-reopen", dict(process=new_pid))
    time.sleep(1.5)
    guard(reopened=True)
    reopened_tala, reopened_client = read("tala")
    assert reopened_tala["id"] == tala["id"]
    who = str(reopened_tala["id"])
    assert reopened_tala["watched"] == reopened_client["watched"]
    assert reopened_tala["watched"]["village:identity"] == tala["watched"]["village:identity"]
    assert reopened_tala["watched"]["village:orders"] == "2"
    assert reopened_tala["watched"]["village:potterOrder"] == order2
    assert reopened_tala["watched"]["village:job"] == "done"
    check_supply(18, True, (15, 6, 8, 8), "reopened", reopened=True)
    assert check_store_bowls(2, "reopened") == store2

    # 7. Spoiled / extinguished kiln rejection on Order 3
    command("potterfix restock-potter", "Restocked potter supply")
    command("time add 25 hours", "")
    time.sleep(0.6)
    offer_and_hire(reopened_tala, who, "potter-ticket-3", STORE_STAND)
    dispatch_potter(who, order2)
    h.wait(lambda: (
        read("tala")[0]["watched"].get("village:decision") == "fire" and
        nav.block(KILN_POS)["block"] == "game:pitkiln" and
        nav.block(KILN_POS)["server"]["blockEntityData"].get("lit") == "True" and
        nav.block(KILN_POS)["server"]["blockEntityData"].get("isBurning") == "True"
    ), 60)
    command("potterfix spoil-kiln", "Covered pit kiln")
    h.wait(lambda: read("tala")[0]["watched"].get("village:job") == "blocked", 12)
    spoiled_tala, spoiled_client = read("tala")
    save("spoiled", spoiled_tala)
    assert spoiled_tala["watched"] == spoiled_client["watched"]
    assert "extinguished" in spoiled_tala["watched"].get("village:potterProblem", ""), spoiled_tala["watched"]
    assert spoiled_tala["watched"]["village:orders"] == "2"
    assert check_store_bowls(2, "spoiled") == store2
    assert not h.api("failures")["failures"]
    print("PASS Potter Tala complete: bowls x2, wear 20->19->18, 12x2 receipts, reopen & spoiled kiln clean")


if __name__ == "__main__":
    assert __debug__ and re.fullmatch(r"potter26-[a-z0-9]+", sys.argv[1])
    world.select("run/paired/" + sys.argv[1])
    condition.start()
    run()
