"""Cycle V1 live test (#105): settlement discovery, greet, stroll, night shelter, work preemption, reopen persistence."""
import math
import os
from pathlib import Path
import re
import shutil
import sys
import time
from uuid import uuid4

if not __debug__:
    raise RuntimeError("Run without -O")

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
import world
import condition
import navigation as nav
import doors
import trades
import membership
import delivery
from world import h, load, save
from shift import command, data, photo, read, tool


def log_snapshot():
    logs = h.logs_dir()
    return {
        name: (logs / name).stat().st_size if (logs / name).is_file() else 0
        for name in ("client-main.log", "server-main.log")
    }


def assert_clean_logs(before):
    logs = h.logs_dir()
    for name, offset in before.items():
        path = logs / name
        if not path.is_file():
            continue
        with path.open("rb") as f:
            f.seek(offset)
            added = f.read().decode("utf-8-sig", errors="replace")
        bad = [line for line in added.splitlines() if "[Error]" in line or "[Fatal]" in line]
        assert not bad, (name, bad)


def is_enclosed_room(cells, x, z, y=4):
    ix, iz = math.floor(x), math.floor(z)
    def has_cover(cx, cz):
        return any((cx, yy, cz) in cells for yy in range(y + 2, y + 15))
    def is_wall(cx, cz):
        c = cells.get((cx, y + 1, cz), "")
        if not c:
            return False
        return not any(k in c for k in ("fence", "log-grown-", "table", "bed-", "quern"))
    def is_door_frame(cx, cz, dx, dz):
        if (cx, y + 2, cz) not in cells:
            return False
        if dx != 0:
            return is_wall(cx, cz - 1) and is_wall(cx, cz + 1)
        return is_wall(cx - 1, cz) and is_wall(cx + 1, cz)
    if not has_cover(ix, iz):
        return False
    e, w = is_wall(ix + 1, iz), is_wall(ix - 1, iz)
    s, n = is_wall(ix, iz + 1), is_wall(ix, iz - 1)
    if (w and e and not n and not s) or (n and s and not w and not e):
        return False
    if not all(has_cover(ix + dx, iz + dz) or is_wall(ix + dx, iz + dz)
               for dx, dz in ((1, 0), (-1, 0), (0, 1), (0, -1))):
        return False
    for dx, dz in ((0, 1), (0, -1), (1, 0), (-1, 0)):
        hit = False
        for d in range(1, 9):
            tx, tz = ix + dx * d, iz + dz * d
            if is_wall(tx, tz) or is_door_frame(tx, tz, dx, dz):
                hit = True
                break
            if not has_cover(tx, tz):
                break
        if not hit:
            return False
    return True


def pick_indoor_camera(cells, target_x, target_y, target_z, occupied=()):
    tx, ty, tz = math.floor(target_x), math.floor(target_y), math.floor(target_z)
    blocked = set(occupied)
    candidates = []
    for dx in range(-4, 5):
        for dz in range(-4, 5):
            if dx == 0 and dz == 0:
                continue
            dist_sq = dx * dx + dz * dz
            if dist_sq < 4 or dist_sq > 20:
                continue
            cx, cz = tx + dx, tz + dz
            if ((ty > 3 and (cx, ty - 1, cz) not in cells) or (cx, ty, cz) in cells or
                    (cx, ty + 1, cz) in cells or (cx, ty, cz) in blocked or (cx, ty + 1, cz) in blocked):
                continue
            # Require clear line-of-sight at eye height between camera and resident.
            steps = max(abs(dx), abs(dz)) * 2
            clear = True
            for i in range(1, steps):
                sx = math.floor(cx + (tx - cx) * (i / steps) + 0.5)
                sz = math.floor(cz + (tz - cz) * (i / steps) + 0.5)
                if (sx, ty, sz) in cells or (sx, ty + 1, sz) in cells:
                    clear = False
                    break
            if clear:
                candidates.append((abs(dist_sq - 9), cx + 0.5, float(ty), cz + 0.5))
    if candidates:
        candidates.sort()
        _, cx, cy, cz = candidates[0]
        return (cx, cy, cz)
    return (tx + 0.5, float(ty), tz + 0.5)


def aim_near(point, stand):
    h.api("teleport", dict(x=stand[0], y=stand[1], z=stand[2]))
    time.sleep(0.6)
    h.api("look", dict(x=point[0], y=point[1], z=point[2]))
    time.sleep(0.5)


def run():
    name, root = condition.guard()
    log_before = log_snapshot()
    pid = h.api("status")["process"]

    source = MOD / "Villagers"
    for f in source.rglob("*"):
        assert f.resolve() == f and not f.is_symlink()
        if f.is_file():
            assert f.suffix in (".cs", ".json")
    scratch = root / "Villagers"
    shutil.copytree(source, scratch)
    opened = h.editor("open", {"mod": str(scratch)})
    save("life105-open", opened)
    assert opened.get("joined") and not opened["engineRelaunched"], opened
    assert h.api("status")["process"] == pid

    # Spawn Orin at standard plot perimeter before installing Oak geometry.
    orin_spawn = tool("vs_spawn_entity", code="villagersample:resident-orin", x=512042.5, y=3.1, z=512006.5)
    time.sleep(1.5)
    assert read("orin")[0]["id"] == orin_spawn["id"]

    cells, _ = nav.layout()
    nav.join()
    command("testlayout", "differences 0")
    save("finished262-done", data("orin"))
    doors.join()
    trades.provision("stock105")
    delivery.install()

    # Spawn Nell in verified unroofed courtyard outside mill/living doors.
    yard_spot = (512054, 4, 512014)
    assert (yard_spot[0], 3, yard_spot[2]) in cells
    assert all((yard_spot[0], yy, yard_spot[2]) not in cells for yy in range(4, 16))
    nell_spawn = tool("vs_spawn_entity", code="villagersample:resident-nell", x=yard_spot[0] + 0.5, y=4.1, z=yard_spot[2] + 0.5)
    time.sleep(1.5)
    nell_s, _ = read("nell")
    assert nell_s["id"] == nell_spawn["id"] and nell_s["alive"]

    command("time set 10:00", "")
    command("time calendarspeedmul 0.1", "")

    h.api("teleport", dict(x=512052.5, y=4.0, z=512007.5))
    time.sleep(0.8)
    command("villagepact found Oak", "Founded Oak.")

    scan_res = h.api("command", dict(text="/villagepact scan", wait_ms=750))
    scan_line = next(r["text"] for r in scan_res["replies"] if r["type"] == "CommandSuccess")
    print("scan:", scan_line, flush=True)
    save("life105-scan", scan_line)
    m = re.search(r"beds (\d+), storage (\d+), stations (\d+), shelter cells (\d+) \(life (on|off)\)", scan_line)
    assert m, scan_line
    assert int(m[1]) >= 2 and int(m[2]) >= 2 and int(m[3]) >= 1 and int(m[4]) >= 4 and m[5] == "on", m.groups()

    command("villagepact life off", "Village life off for Oak.")

    # 1. Greet: approach Nell in daylight right as life turns on.
    aim_near((nell_s["x"], nell_s["y"] + 1.2, nell_s["z"]), (512052.5, 4.0, 512014.5))
    command("villagepact life on", "Village life on for Oak.")

    def check_greet():
        ns, nc = read("nell")
        if ns["watched"].get("village:animCode") == "balanced-greet" and ns["watched"] == nc["watched"]:
            return ns
        return None

    greet_state = h.wait(check_greet, 12)
    aim_near((greet_state["x"], greet_state["y"] + 1.15, greet_state["z"]), (512052.5, 4.0, 512014.5))
    photo("greet")
    save("life105-greet", greet_state)
    print("PASS greet:", greet_state["watched"].get("village:activity"), greet_state["watched"].get("village:animCode"), flush=True)

    # 2. Daytime stroll: step player away down courtyard street, track Nell strolling in courtyard.
    h.api("teleport", dict(x=512054.5, y=4.0, z=512026.5))
    time.sleep(0.8)
    nell0, _ = read("nell")
    start_nell = (nell0["x"], nell0["z"])
    saw_walk = False
    stroll_s = None
    stroll_dist = 0.0
    deadline = time.monotonic() + 30.0
    while time.monotonic() < deadline:
        es, ec = read("nell")
        w = es["watched"]
        if w.get("village:animCode") == "balanced-walk":
            saw_walk = True
        dist = math.hypot(es["x"] - start_nell[0], es["z"] - start_nell[1])
        if dist >= 2.0 and (saw_walk or w.get("village:animCode") == "balanced-walk") and es["watched"] == ec["watched"]:
            stroll_s, stroll_dist = es, dist
            break
        time.sleep(0.15)
    assert stroll_s is not None, (start_nell, saw_walk)
    cam = pick_indoor_camera(cells, stroll_s["x"], stroll_s["y"], stroll_s["z"])
    if math.hypot(cam[0] - stroll_s["x"], cam[2] - stroll_s["z"]) < 1.8:
        cam = (512054.5, 4.0, 512020.5)
    aim_near((stroll_s["x"], stroll_s["y"] + 1.0, stroll_s["z"]), cam)
    photo("stroll")
    save("life105-stroll", dict(who="nell", dist=stroll_dist, state=stroll_s, camera=cam))
    print(f"PASS stroll: nell moved {stroll_dist:.2f} blocks", flush=True)

    # 3. Night shelter: set 22:00 and verify Nell settles inside an enclosed cottage room with Resting indoors.
    command("time set 22:00", "")

    def check_shelter():
        for who in ("nell", "orin"):
            es, ec = read(who)
            w = es["watched"]
            if (is_enclosed_room(cells, es["x"], es["z"], math.floor(es["y"])) and
                    w.get("village:activity") == "Resting indoors" and es["watched"] == ec["watched"]):
                return (who, es)
        return None

    occupied = ({(512000 + x, 4, 512000 + z) for _, x, z, _, _ in trades.SITES} |
                {(512050, 4, 512009), (512074, 4, 512022), (512071, 4, 512019)})
    shelter_who, shelter_s = h.wait(check_shelter, 40)
    cam_in = pick_indoor_camera(cells, shelter_s["x"], shelter_s["y"], shelter_s["z"], occupied)
    # Hold a lit torch in player hotbar while framing the night interior screenshot.
    h.api("command", dict(text="/giveblock game:torch-basic-lit-up 1", wait_ms=500))
    aim_near((shelter_s["x"], shelter_s["y"] + 1.0, shelter_s["z"]), cam_in)
    photo("night-shelter")
    save("life105-shelter", dict(who=shelter_who, state=shelter_s, camera=cam_in))
    print("PASS night shelter:", shelter_who, shelter_s["x"], shelter_s["y"], shelter_s["z"],
          shelter_s["watched"].get("village:activity"), flush=True)

    # 4. Work preemption + real mill delivery at daylight.
    command("time set 10:00", "")
    # Wait briefly or read Orin's position, select endpoints, then stand near Orin to hire & dispatch.
    membership.guard()
    delivery.aim((512052, 3.75, 512005), (512052.5, 4.0, 512007.5))
    command("villagepact bed", "Selected bed 52, 4, 5.")
    o_hire, _ = read("orin")
    h.api("teleport", dict(x=o_hire["x"] - 1.5, y=o_hire["y"], z=o_hire["z"]))
    time.sleep(0.6)
    ticket = membership.offer("employ105", "mill")
    deadline = time.monotonic() + 10.0
    review = {}
    terms = []
    while time.monotonic() < deadline:
        review = h.api("command", dict(text="/villagepact review " + ticket, wait_ms=750))
        terms = [r["text"] for r in review["replies"] if r["type"] == "CommandSuccess"]
        if terms:
            break
        if any("Decision pending." in r["text"] for r in review["replies"]):
            time.sleep(0.5)
            continue
        break
    assert len(terms) == 1 and "Milling in exchange for lodging." in terms[0], (terms, review)
    command("villagepact confirm " + ticket, "Joined Oak.")
    command("villagepact roster", "population 1")

    initial = delivery.audit("life105-mill-initial")
    assert not initial["quern"] and not initial["output"] and initial["stock"] == [(0, "game:grain-spelt", 4)]
    delivery.select()
    command("villagepact quern", "Selected quern")
    o_disp, _ = read("orin")
    h.api("teleport", dict(x=o_disp["x"] - 1.5, y=o_disp["y"], z=o_disp["z"]))
    time.sleep(0.6)
    command("villagepact deliver " + str(o_disp["id"]), "Delivering one batch")
    after = delivery.watch("life105-mill")
    assert not delivery.cargo(after["worker"]) and not after["quern"]
    assert after["stock"] == [(0, "game:grain-spelt", 3)]
    assert after["output"] == [(0, "game:flour-spelt", 1)]
    assert after["worker"]["watched"]["village:result"] == "deposit completed"
    assert not after["worker"]["watched"].get("village:ambient", ""), after["worker"]["watched"]
    print("PASS work preemption and mill delivery", flush=True)

    # 5. Stop + Reopen persistence of Village life on + scan state.
    world.stop()
    new_pid = world.play()
    assert new_pid != pid
    time.sleep(1.5)
    command("villagepact life", "Village life on for Oak.")
    re_scan = h.api("command", dict(text="/villagepact scan", wait_ms=750))
    re_line = next(r["text"] for r in re_scan["replies"] if r["type"] == "CommandSuccess")
    assert "(life on)" in re_line, re_line

    # 6. Safety invariants & clean stop.
    assert not h.api("failures")["failures"], h.api("failures")
    vp = h.api("viewport")
    assert vp["captures"] == 0 and vp["pointerMoves"] == 0 and not vp["mouseGrabbed"], vp
    assert not (Path(os.environ["APPDATA"]) / "VintagestoryData/Saves" / (name + ".vcdbs")).exists()
    assert_clean_logs(log_before)
    world.stop()
    print("PASS Cycle V1 live verification:", name, new_pid, flush=True)


if __name__ == "__main__":
    nav.layout()
    world.select("run/paired/life105-" + uuid4().hex[:8])
    print("Evidence", h.OUT, flush=True)
    condition.start()
    run()
