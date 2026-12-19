"""#125. Run after condition.py start from vs-live with a fresh paired bakery profile."""
import json
import re
import shutil
import sys
import time

import in_game_cooking as k
from in_game_cooking import (world, h, load, save, guard, command, read, tool, photo, nav, aim,
                             BAKER_OVEN, BAKER_SUPPLY, BAKER_STORE, BAKER_OVEN_STAND)
from in_game_overnight import clock
from drop_condition import observer_digest, check_observer

CODE = "villagersample:resident-otto"
BED = k.abs_pos(52, 4, 5)
RESERVE = r"""
        if (op == "swap-reserve" || op == "restore-reserve" || op == "exchange")
        {
            if (map.GetBlockEntity(bakerSupply) is not IBlockEntityContainer box ||
                w.Claims.TestAccess(player, bakerSupply, EnumBlockAccessFlags.Use) != EnumWorldAccessResponse.Granted ||
                box.Inventory.Count != 16 || box.Inventory.PutLocked || box.Inventory.TakeLocked ||
                box.Inventory.HasOpened(player)) return TextCommandResult.Error("Check test supply");
            var source = box.Inventory[4];
            if (op == "exchange")
            {
                var original = source.Itemstack;
                if (original?.Collectible.Code.ToString() != "game:woodbucket")
                    return TextCommandResult.Error("No reserve");
                source.Itemstack = original.Clone();
                source.MarkDirty();
                if (ReferenceEquals(source.Itemstack, original) ||
                    !source.Itemstack.ToBytes().SequenceEqual(original.ToBytes()))
                    return TextCommandResult.Error("Not a matching replacement");
            }
            else
            {
                var other = box.Inventory[3];
                var bucket = op == "swap-reserve" ? source : other;
                var tool = op == "swap-reserve" ? other : source;
                if (bucket.Itemstack?.Collectible.Code.ToString() != "game:woodbucket" ||
                    tool.Itemstack?.Collectible.Code.ToString() != "game:firestarter")
                    return TextCommandResult.Error("Unexpected stock");
                (other.Itemstack, source.Itemstack) = (source.Itemstack, other.Itemstack);
                other.MarkDirty();
                source.MarkDirty();
            }
            map.GetBlockEntity(bakerSupply).MarkDirty(true);
            return TextCommandResult.Success("Changed reserve control");
        }
        if (op == "reserve")
        {
            if (map.GetBlockEntity(bakerSupply) is not IBlockEntityContainer box ||
                w.Claims.TestAccess(player, bakerSupply, EnumBlockAccessFlags.Use) != EnumWorldAccessResponse.Granted ||
                box.Inventory.Count != 16 || !box.Inventory[4].Empty || box.Inventory.PutLocked ||
                box.Inventory.HasOpened(player)) return TextCommandResult.Error("Check reserve");
            var bucket = new ItemStack(w.GetBlock(new AssetLocation("game:woodbucket")), 1);
            ((BlockLiquidContainerBase)bucket.Block).SetContent(bucket,
                new ItemStack(w.GetItem(new AssetLocation("game:waterportion")), 200));
            if (new DummySlot(bucket).TryPutInto(w, box.Inventory[4], 1) != 1)
                return TextCommandResult.Error("Reserve slot refused");
            map.GetBlockEntity(bakerSupply).MarkDirty(true);
            return TextCommandResult.Success("Two litres reserved");
        }
"""


def install():
    name, root = guard()
    mod = root / "Villagers"
    src = k.MOD / "Villagers"
    assert all(p.resolve() == p and (p.is_dir() or p.suffix in (".cs", ".json")) for p in src.rglob("*"))
    shutil.copytree(src, mod)
    opened = h.editor("open", dict(mod=str(mod)))
    save("villagers-open", opened)
    assert opened.get("joined") and not opened["engineRelaunched"], str(opened)[:900]
    target = mod / "assets/villagersample/config/arrivals.json"
    data = json.loads(target.read_text(encoding="utf8"))
    assert data["otto"] == 90 and not h.api("entities?code=" + CODE)["server"]
    data["otto"] = 32
    mode = h.api("compile")["applyOnSave"]
    try:
        h.api("compile/mode", dict(applyOnSave=False))
        assert not h.api("compile")["applyOnSave"]
        target.write_text(json.dumps(data, indent=2) + "\n", encoding="utf8")
        result = tool("vs_compile", mod="Villagers")
        save("energy-compile", result)
        row, = result["mods"]
        assert result["ok"] and row["content"]["files"] == ["villagersample/config/arrivals.json"]
        assert row["content"]["server"] == row["content"]["client"] == "applied"
    finally:
        guard()
        h.api("compile/mode", dict(applyOnSave=mode))
    cells, _ = nav.layout()
    code = k.build_fixture(name, cells)
    # Supply three potential orders. The third is a separate refusal after reopen.
    assert code.count('"game:firewood")), 10);') == 1
    code = code.replace('"game:firewood")), 10);', '"game:firewood")), 12);')
    code = code.replace('box.Inventory[2], 10) != 10', 'box.Inventory[2], 12) != 12')
    marker = '        if (op is "seed-baker-empty"'
    assert code.count(marker) == 1
    folder = root / "CookFixture"
    folder.mkdir()
    (folder / "modinfo.json").write_text(json.dumps(dict(
        type="code", modid="cookfixture", name="CookFixture", version="0.0.1", dependencies={"game":"1.22.0"})))
    (folder / "Fixture.cs").write_text(code.replace(marker, RESERVE + marker), encoding="utf8")
    fix = h.editor("open", dict(mod=str(folder)))
    save("fixture-open", fix)
    assert fix.get("joined") and not fix["engineRelaunched"], str(fix)[:900]
    guard()


def stock(label, reopened=False):
    name, _ = guard(reopened)
    state = {}
    for key, at in (("supply", BAKER_SUPPLY), ("store", BAKER_STORE)):
        state[key] = k.chest_view(at, "game:chest-west", name)["server"]["inventory"]["slots"]
    save(label + "-stock", state)
    return state


def select():
    aim(BAKER_SUPPLY, k.BAKER_SUPPLY_STAND)
    command("villagepact supply", "Selected supply at ")
    aim(BAKER_STORE, k.BAKER_STORE_STAND)
    command("villagepact store", "Selected store at ")
    aim(BAKER_OVEN, BAKER_OVEN_STAND)


def setup():
    guard()
    command("testplot", "Player clear")
    command("testlayout", "differences 0")
    command("testdoor survey", "Ready 17")
    command("testdoor equip", "Equipped 17")
    command("time calendarspeedmul 0.01", "")
    command("time set 20", "")
    spawn = tool("vs_spawn_entity", code=CODE, **dict(zip("xyz", k.OTTO_SPAWN)))
    time.sleep(1.5)
    actor = read("otto")[0]
    assert actor["id"] == spawn["id"] and actor["watched"]["village:energy"] == "32"
    save("otto", actor)
    aim(k.BED_1, k.BED_1_STAND)
    command("villagepact found Oak", "Founded Oak.")
    who, _ = k.hire(CODE, "baker", k.BED_1, k.BED_1_STAND, BAKER_OVEN_STAND,
                    "Full 24-hour agreement", "baker-ticket")
    h.wait(lambda: read("otto")[0]["watched"]["village:energy"] == "24", 12)
    save("enrolled", clock())
    command("cookfix seed-baker-empty", "Seeded baker supply")
    empty = stock("empty")
    select()
    command("villagepact baker " + who, "Wood bucket needs at least 1 L of water", True)
    assert stock("refused") == empty and clock() == load("enrolled")
    command("cookfix reserve", "Two litres reserved")
    command("cookfix swap-reserve", "Changed reserve control")
    wrong = stock("wrong")
    command("villagepact baker " + who, "Wood bucket needs at least 1 L of water", True)
    assert stock("wrong-refused") == wrong and clock() == load("enrolled")
    command("cookfix restore-reserve", "Changed reserve control")
    command("cookfix fill-bucket-1l", "Filled bucket")
    initial = stock("before")
    assert initial["supply"][1]["condition"]["liquidCount"] == 100
    assert initial["supply"][4]["condition"]["liquidCount"] == 200
    save("observer", observer_digest(h.api("inventory")))
    print("PASS agreement, failed empty request and three litres before work", flush=True)

def dispatch(n):
    guard()
    assert n in (1, 2) and not (h.OUT / f"order-{n}.json").exists()
    who = str(load("otto")["id"])
    select()
    request = "villagepact baker " + who
    if n == 2:
        assert clock() == load("end-1-clock") and stock("start-2") == load("end-1-stock")
        command(request, "Order already recorded", True)
        request += " " + load("end-1")["watched"]["village:bakerOrder"]
    command(request, "Baking ordered.")
    actor = read("otto")[0]
    save(f"order-{n}", actor)
    aim(BAKER_SUPPLY, (512052.5, 4, 512008.5))
    watch(n)


def watch(n):
    original = load("otto")
    ticket = load(f"order-{n}")["watched"]["village:bakerOrder"]
    start = time.monotonic()
    prev = None
    seen = set()
    with (h.OUT / f"batch-{n}.jsonl").open("x") as file:
        try:
            while time.monotonic() - start < 300:
                guard()
                actor, client = read("otto")
                for row in (actor, client):
                    assert row["alive"] and row["id"] == original["id"]
                    assert row["watched"]["village:identity"] == original["watched"]["village:identity"]
                w = actor["watched"]
                assert w["village:bakerOrder"] == ticket
                verb = w.get("village:decision")
                activity = w.get("village:activity")
                result = w.get("village:result")
                item = (verb, (activity or "").split(" ·")[0], result, w["village:energy"])
                if item != prev:
                    print(n, round(time.monotonic() - start, 2), *item, flush=True)
                    prev = item
                file.write(json.dumps(dict(server=actor, client=client, at=time.monotonic()-start))+"\n")
                file.flush()
                assert w.get("village:job") != "blocked", w.get("village:bakerProblem", activity)
                if n == 1 and verb == "gather" and "closing" not in seen:
                    command("time calendarspeedmul 24", "")
                    seen.add("closing")
                if n == 1 and activity == "Walking to bed" and "slow" not in seen:
                    command("time calendarspeedmul 0.1", "")
                    seen.add("slow")
                if n == 1 and activity == "Sleeping" and "night" not in seen:
                    command("time calendarspeedmul 0.05", "")
                    bed = nav.block(BED)
                    assert int(bed["server"]["blockEntityData"]["mountedByEntityId"]) == actor["id"]
                    save("asleep", dict(actor=actor, bed=bed, sim=clock()))
                    aim(k.BED_1, (512054.5,4,512008.5))
                    photo("sleeping")
                    command("time calendarspeedmul 14", "")
                    seen.add("night")
                if w.get("village:bedLeft") and "awake" not in seen:
                    command("time calendarspeedmul 0.1", "")
                    seen.add("awake")
                if n == 2 and verb == "gather" and "refilled" not in seen:
                    stock("refilled")
                    seen.add("refilled")
                if verb == "preheat" and "dough" not in seen:
                    pack = actor["villagerInventory"]["slots"]
                    if pack == client["villagerInventory"]["slots"] and pack[0]["code"] == "game:dough-spelt":
                        save(f"dough-{n}", pack)
                        aim(BAKER_OVEN, (512052.5,4,512008.5))
                        photo(f"preheat-{n}")
                        seen.add("dough")
                if verb == "bake" and "oven" not in seen:
                    oven = nav.block(BAKER_OVEN)
                    slots = oven["server"]["inventory"]["slots"]
                    if slots == oven["inventory"]["slots"] and slots[0]["code"] in (
                            "game:dough-spelt","game:bread-spelt-partbaked","game:bread-spelt-perfect"):
                        save(f"oven-{n}", oven)
                        photo(f"baking-{n}")
                        seen.add("oven")
                if (w.get("village:orders") == str(n) and result == "deposit completed" and
                        w["village:job"] == "done" and w == client["watched"]):
                    break
                time.sleep(.12)
            else:
                raise TimeoutError("Bakery")
        finally:
            guard()
            command("time calendarspeedmul 0.01", "")
    save(f"end-{n}", actor)
    save(f"end-{n}-clock", clock())
    stock(f"end-{n}")
    check_observer(load("observer"), h.api("inventory"))
    assert not w.get("village:unsettled") and not h.api("failures")["failures"]
    print("Delivered", n, seen, flush=True)

def check_order(n):
    row = load(f"end-{n}")
    w = row["watched"]
    ticket = w["village:bakerOrder"]
    fact = json.loads(w[f"village:fact-{n}"])
    assert fact["Ticket"] == ticket and fact["Duty"] == "baker" and fact["Product"] == "spelt-bread"
    assert fact["Site"] == "baker/0/512057/4/512008" and fact["Hour"] > float(w["village:bedLeft"])
    assert ticket == load(f"order-{n}")["watched"]["village:bakerOrder"]
    assert w["village:identity"] == load("otto")["watched"]["village:identity"]
    assert w["village:rests"] == "1" and w["village:orders"] == str(n)
    assert w["village:energy"] == ("70" if n == 1 else "54")
    assert not any(s["count"] for s in row["villagerInventory"]["slots"])
    assert load(f"dough-{n}")[0]["code"] == "game:dough-spelt"
    assert load(f"oven-{n}")["block"] == "game:clayoven-south"
    box = load(f"end-{n}-stock")
    items = [(s["code"], s["count"]) for s in box["supply"] if s["count"]]
    assert items == [("game:flour-spelt",3-n), ("game:woodbucket",1), ("game:firewood",load("before-stock")["supply"][2]["count"]-4*n),
                     ("game:firestarter",1), ("game:woodbucket",1)]
    assert box["supply"][1]["condition"] == dict(liquidCode=None, liquidCount=0, litres=0)
    assert box["supply"][3]["condition"] == dict(nominal=20, remaining=20-n, explicitWear=True)
    assert box["supply"][4]["condition"] == dict(liquidCode="game:waterportion", liquidCount=100*(3-n), litres=3-n)
    assert [(s["code"], s["count"]) for s in box["store"] if s["count"]] == [("game:bread-spelt-perfect",1)]*n
    person, = load(f"end-{n}-clock")["People"].values()
    assert person["Training"] == "baker" and person["Grant"] == load("baker-ticket")["ticket"]
    assert person["Last"] == ticket and person["Completed"] == n and not person["Order"] and not person["Pending"]
    if n == 2:
        assert w["village:work-1"] and w["village:work-2"]
        assert ticket != load("end-1")["watched"]["village:bakerOrder"]
        refill = load("refilled-stock")
        assert refill["store"] == load("end-1-stock")["store"]
        for index in (1, 4):
            assert refill["supply"][index]["condition"] == dict(liquidCode="game:waterportion", liquidCount=100, litres=1)
    print("PASS order", n, ticket, "energy", w["village:energy"])


def audit():
    check_order(1)
    check_order(2)
    logs = (h.logs_dir() / "server-main.log").read_text(encoding="utf8")
    assert not re.search(r"\[(Fatal|Error)\]|Baker work stopped", logs)
    assert logs.count("Bakery refill confirmed: 100 water portions transferred, 100 in reserve") == 1
    issued = re.findall(r"Village Society Sim intent (\w+) (\w+) score", logs)
    replies = re.findall(r"Village Society Sim receipt (\w+) (\w+) (\w+)", logs)
    assert len(set(t for t,v in issued)) == len(issued)
    assert issued == [(t,v) for t,v,status in replies if status == "completed"]
    assert len(issued) == len(replies)
    verbs = [v for token,v in issued if v != "walk"]
    tail = ["preheat","wait_heat","load_dough","bake","stow_tool","deposit"]
    # The clock can cross the rest boundary after gathering or after mixing.
    # The interrupted stage determines what he must carry throughout the night.
    assert verbs.count("rest") == 1
    gap = verbs.index("rest")
    assert gap in (1, 2), verbs
    assert [v for v in verbs if v != "rest"] == ["gather", "mix_dough"] + tail + [
        "refill", "gather", "mix_dough"] + tail, verbs
    states = [json.loads(s) for s in (h.OUT / "batch-1.jsonl").read_text().splitlines()]
    night = [r for r in states if r["server"]["watched"].get("village:activity") == "Sleeping"]
    assert len(night) >= 2
    pack = night[0]["server"]["villagerInventory"]
    assert [(s["code"],s["count"]) for s in pack["slots"] if s["count"]] == [
        ("game:flour-spelt" if gap == 1 else "game:dough-spelt",1),
        ("game:woodbucket",1), ("game:firewood",4), ("game:firestarter",1)]
    assert all(side["villagerInventory"] == pack for r in night for side in (r["server"], r["client"]))
    w = load("end-1")["watched"]
    entered, left = float(w["village:bedEntered"]), float(w["village:bedLeft"])
    assert entered % 24 >= 21 and left // 24 == entered // 24 + 1, (entered, left)
    assert 6 <= float(w["village:bedLeft"]) % 24 < 7
    assert int(load("asleep")["bed"]["server"]["blockEntityData"]["mountedByEntityId"]) == load("otto")["id"]
    resting = 24 - gap * 2
    assert all(int(r["server"]["watched"]["village:energy"]) == resting for r in night)
    gains = []
    for before, after in zip(states, states[1:]):
        a, b = [int(r["server"]["watched"]["village:energy"]) for r in (before, after)]
        if b > a:
            gains.append((a,b))
            assert after["server"]["watched"]["village:bedLeft"] == w["village:bedLeft"]
            assert after["server"]["villagerInventory"] == pack
    assert gains == [(resting, resting + 60)], gains
    save("audit", dict(issued=issued, responses=replies, nightSamples=len(night)))
    print("PASS", len(issued), "unique choices and receipts, two native loaves, one refill and one occupied bed")


def verify(label, reopened=False):
    guard(reopened)
    expected = load("end-2")
    for actor in read("otto"):
        assert actor["id"] == expected["id"] and actor["alive"]
        for key in ("identity","orders","job","energy","rests","work-1","work-2","bedEntered","bedLeft",
                    "bakerOrder","result"):
            assert actor["watched"]["village:"+key] == expected["watched"]["village:"+key]
        assert actor["villagerInventory"] == expected["villagerInventory"]
        assert not actor["watched"].get("village:unsettled")
    assert stock(label, reopened) == load("end-2-stock")
    assert clock() == load("end-2-clock")
    assert not any(s["count"] for s in k.station_view(BAKER_OVEN, "game:clayoven-south")["inventory"]["slots"])
    assert int(nav.block(BED)["server"]["blockEntityData"]["mountedByEntityId"]) == 0
    check_observer(load("observer"), h.api("inventory"))
    assert not h.api("failures")["failures"]
    save(label + "-resident", read("otto"))
    print("PASS", label, "same baker, empty pack and oven, agreement, simulation and inventory")


def backup(label):
    _, root, path = world.context()
    dest = k.home / label
    dest.mkdir()
    shutil.copy2(path, dest / path.name)
    for folder in (root / "Villagers", k.home / "residents", k.home / "engine"):
        shutil.copytree(folder, dest / folder.name)


def reopen():
    audit()
    verify("pre-save")
    shutil.copytree(h.logs_dir(), h.OUT / "first-logs")
    world.stop()
    backup("finished")
    pid = world.play()
    assert pid != load("initial")["process"]
    save("cook-reopen", dict(process=pid))
    time.sleep(3)
    verify("restored", True)

def stale():
    # Only after the two successful orders and the saved checkpoint are verified.
    verify("before-exchange", True)
    actor = load("end-2")
    assert load("end-2-stock")["supply"][2]["count"] >= 4
    select()
    who = str(actor["id"])
    command("villagepact baker " + who + " " + load("end-1")["watched"]["village:bakerOrder"],
            "Order already recorded", True)
    current = json.loads(actor["watched"]["village:fact-2"])["Hour"] % 24
    release = int(current * 60) + 15
    command(f"villagepact startat {release//60:02}:{release%60:02}", "New specialist orders start at")
    command("villagepact baker " + who + " " + actor["watched"]["village:bakerOrder"], "Baking ordered.")
    h.wait(lambda: read("otto")[0]["watched"].get("village:activity") == "Waiting for shift", 8)
    command("cookfix exchange", "Changed reserve control")
    assert stock("exchanged", True) == load("end-2-stock")
    try:
        command("time calendarspeedmul 2", "")
        def blocked():
            a, b = read("otto")
            if (a["watched"] == b["watched"] and a["watched"].get("village:job") == "blocked" and
                    a["watched"].get("village:result") == "refill declined"):
                return a
        stopped = h.wait(blocked, 45)
    finally:
        guard(True)
        command("time calendarspeedmul 0.01", "")
    save("stale-refusal", stopped)
    after = clock()
    save("stale-clock", after)
    person, = after["People"].values()
    assert not person["Pending"] and person["Completed"] == 2 and person["Last"] == actor["watched"]["village:bakerOrder"]
    assert stopped["watched"]["village:energy"] == actor["watched"]["village:energy"]
    assert not stopped["watched"].get("village:unsettled")
    assert stopped["watched"]["village:orders"] == "2"
    assert "Check bakery water reserve" in stopped["watched"]["village:bakerProblem"]
    assert stock("after-exchange", True) == load("end-2-stock")
    assert not any(s["count"] for s in stopped["villagerInventory"]["slots"])
    assert not h.api("failures")["failures"]
    print("PASS identical reserve exchange stopped a third request with no transfer")

if __name__ == "__main__":
    assert __debug__ and re.fullmatch("loose446-baker[a-z0-9]+", sys.argv[1])
    assert k.home.name == "baker125" + sys.argv[1].split("-baker")[1]
    world.select("run/paired/" + sys.argv[1])
    for op in sys.argv[2:]:
        {"install": install, "setup": setup, "first": lambda: dispatch(1), "second": lambda: dispatch(2),
         "check1": lambda: check_order(1), "stale": stale, "audit": audit, "reopen": reopen, "restored": lambda: verify("restored", True)}[op]()
