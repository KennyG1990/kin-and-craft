"""#593: villagers work the draw gate in their wall.

    python -B tests/live/gatekeeper.py <engine folder> <saved world with a whole wall>
    python -B tests/live/gatekeeper.py <engine folder> own

The timber gate of the wall is replaced by bars and a winch with a crank. Nobody tells the villagers to do anything. By day they bring the gate up, and in the evening, when everybody is inside, they let it
down and bar it. At night somebody of the village stands outside, and they open and shut again behind them. The server ends in the morning, right after somebody has taken the bar away, and the gate goes up all
the same. A drifter comes near by day, and the gate is down before it gets in, or the report says how far it came. Then a guest shuts the
gate while the only guard is outside, and somebody else lets them in.

With "own" a player founds a village and hires a guard. The guard opens the gate of the village by day. When the player shuts it, it stays
shut until the evening. A guest builds a gate of their own beside the village, and nobody touches it.
"""
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
import load
from newcomers import MIDDLE
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/gatekeeper", 48110
load.TRADES["guard"] = ("kinandcraft:resident-halvar", "guard", "Keeping watch")


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    began, told = time.monotonic(), {}
    since = lambda: round(time.monotonic() - began)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("rain 0")
        s.do("time set 16", "time set")
        at, _ = max(camps(s), key=lambda c: "people" in c[1])
        visit(s, at)
        settled(s, at)
        s.host("peace")
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]
        ring = s.host("ring")
        gate = sorted(ring["Gate"])
        line = {(a, c) for a, _, c in ring["Trunks"] + gate}
        inside, todo = {(x, z)}, [(x, z)]
        while todo:
            a, b = todo.pop()
            for c in ((a + 1, b), (a - 1, b), (a, b + 1), (a, b - 1)):
                if c not in line and c not in inside:
                    assert abs(c[0] - x) < 80 and abs(c[1] - z) < 80, f"The line is open near {c}"
                    inside.add(c)
                    todo.append(c)

        # Bars where the timber gate was, as high as that, and one block more on top so that the drop is worth looking at.
        columns = sorted({(a, c) for a, _, c in gate})
        low, high = min(b for _, b, _ in gate), max(b for _, b, _ in gate)
        gx, gz = columns[0]
        along = (gx + 1, gz) in line or (gx - 1, gz) in line
        way = (0, 1) if along else (1, 0)
        within = way if (gx + way[0], gz + way[1]) in inside else (-way[0], -way[1])
        for a, c in columns:
            s.host(f"set air {a},{low},{c} {a},{high + 6},{c}")
            s.host(f"set kinandcraft:gatebars-full0-{'we' if along else 'ns'} {a},{low},{c} {a},{max(high, low + 1)},{c}")
        # The winch stands inside, beside the way through, on the ground there.
        spots = []
        for a in range(gx - 4, gx + 5):
            for c in range(gz - 4, gz + 5):
                deep = (a - gx) * within[0] + (c - gz) * within[1]
                aside = min(abs((a - g[0]) * way[1]) + abs((c - g[1]) * way[0]) for g in columns)
                if (a, c) in inside and 1 <= deep <= 3 and aside >= 2:
                    spots.append((deep + aside, a, c))
        winch = None
        for _, a, c in sorted(spots):
            ground = s.host(f"lay {a},{c} 1 1")
            level = ground[1][1]
            if level is not None and abs(level + 1 - low) <= 3 and all(g is not None and abs(g - level) <= 1 for row in ground for g in row):
                winch = f"{a},{level + 1},{c}"
                break
        if winch is None:  # As a player would do it, three by three blocks right behind the gate.
            _, a, c = min(spots)
            a, c = a + within[0], c + within[1]
            s.host(f"set air {a - 1},{low},{c - 1} {a + 1},{low + 4},{c + 1}")
            s.host(f"set soil-medium-none {a - 1},{low - 2},{c - 1} {a + 1},{low - 1},{c + 1}")
            winch = f"{a},{low},{c}"
        s.host(f"set kinandcraft:gatewinch-0-{'east' if along else 'north'} {winch} {winch}")
        out = (gx - within[0] * 4, gz - within[1] * 4)
        print(f"  The gate {gate}, {'along x' if along else 'along z'}, bars from {low} to {max(high, low + 1)}, the winch at {winch}", flush=True)
        know = lambda: s.host(f"winch {winch}")
        hour = lambda: s.host("arrivals")[0]["Now"] % 24
        last = [None]

        def look():
            people = near(s, at)
            for p in people:
                does = p["Now"]["activity"]
                if told.get(p["Name"]) != does and (" gate" in does or " gate" in told.get(p["Name"], "")):
                    print(f"  {since():5d} s  {hour():4.1f} h  {p['Name']} ({p['Now']['trade']}): {does[:100]}", flush=True)
                told[p["Name"]] = does
            k = know()
            now = (k["Raised"], k["Barred"], k["Wants"])
            if now != last[0]:
                last[0] = now
                print(f"  {since():5d} s  {hour():4.1f} h  the gate: notch {now[0]}{', barred' if now[1] else ''}{', going ' + now[2] if now[2] else ''}", flush=True)
            return people

        def click(*how):
            """Whoever only watches cannot touch anything."""
            s.host(f"mode {FOUNDER} Creative")
            s.host(f"press {FOUNDER} {winch} " + " ".join(map(str, how)))
            time.sleep(.3)
            s.host(f"mode {FOUNDER} Spectator")

        def is_out(p):
            return (int(p["X"] // 1), int(p["Z"] // 1)) not in inside | line

        # #651. In a cave far below the gate a drifter lives. It gets nowhere, so it is no reason to keep the gate shut by day.
        cave = low - 14
        s.host(f"set rock-granite {gx - 3},{cave - 2},{gz - 3} {gx + 3},{cave + 4},{gz + 3}")
        s.host(f"set air {gx - 1},{cave},{gz - 1} {gx + 1},{cave + 2},{gz + 1}")
        below = [s.host(f"spawn game:drifter-deep {gx},{cave},{gz}")]
        time.sleep(2)
        assert s.host(f"there {below[0]}"), "There is no drifter in the cave."

        def haunted():
            """They go by themselves after a while, and then there is another one."""
            t = s.host(f"there {below[0]}")
            if not t or not t["Alive"]:
                below[0] = s.host(f"spawn game:drifter-deep {gx},{cave},{gz}")
            return True

        # They find it by themselves. A guest who shuts it does not say how this village keeps its gate.
        wait(lambda: haunted() and look() and know()["Up"], 400, "them to find the gate and open it", 1)
        click(.1)
        wait(lambda: know()["Down"], 10, "the gate to be down", .2)
        wait(lambda: haunted() and look() and know()["Up"], 300, "them to open it again", 1)
        t = s.host(f"there {below[0]}")
        assert t and t["Y"] < low - 8, ("There is no drifter in the cave, so this shows nothing.", t)
        s.host(f"gone {below[0]}")
        print(f"PASS after {since()} s they have opened the gate, and again after a guest had shut it, with a drifter in the cave below", flush=True)
        wait(lambda: look() and hour() >= 20 and know()["Barred"], 900, "them to bar the gate in the evening", 1)
        assert not [p["Name"] for p in near(s, at) if is_out(p)], near(s, at)
        timber = s.host(f"cells {gx - 3},{low - 1},{gz - 3} {gx + 3},{high + 3},{gz + 3} (roughhewn|wooden)fencegate|wattlegate|bamboogate")
        assert not timber, f"Somebody has put a timber gate below the bars: {timber}"  # #872.
        print(f"PASS after {since()} s, at {hour():.1f} h, the gate is down and barred, and everybody is inside", flush=True)

        # Somebody is still out there.
        who = next(p for p in near(s, at) if p["Now"]["trade"] != "Guard")
        level = s.host(f"lay {out[0]},{out[1]} 1 1")[1][1]
        s.host(f"bring {who['Id']} {out[0]},{level + 1},{out[1]}")
        assert is_out(next(p for p in near(s, at) if p["Id"] == who["Id"]))
        seen = [0]

        def late():
            """Where they are, and what else is out there that keeps the gate shut."""
            p = next((p for p in look() if p["Id"] == who["Id"]), None)
            if time.time() - seen[0] > 15:
                seen[0] = time.time()
                beasts = [f"{b['Code']} {((b['X'] - gx) ** 2 + (b['Z'] - gz) ** 2) ** .5:.0f}" for b in s.host(f"herd {gx},{gz} 40")]
                print(f"  {since():5d} s  {hour():4.1f} h  {who['Name']} {'gone' if p is None else ('outside' if is_out(p) else 'inside') + f' at {p["X"]:.0f},{p["Y"]:.0f},{p["Z"]:.0f}: ' + p['Now']['activity'][:70]}; within 40 of the gate: {', '.join(beasts) or 'nothing'}", flush=True)
            return know()["Up"]

        wait(late, 300, f"them to open for {who['Name']}", .5)
        opened = since()
        wait(lambda: not is_out(next(p for p in look() if p["Id"] == who["Id"])), 300, f"{who['Name']} to come in", .5)
        wait(lambda: look() and know()["Barred"], 300, "them to shut it again", .5)
        print(f"PASS at night they opened for {who['Name']} after {opened} s, and after {since()} s it is barred again", flush=True)
        s.healthy()

        # The morning, and the server ends as soon as the bar is off.
        s.do("time set 5:48", "time set")
        wait(lambda: look() and not know()["Barred"], 400, "somebody to take the bar off", .1)
        before = know()
        s.stop()
        s.start()
        s.join(FOUNDER, (x + 6, y + 30, z), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        after = wait(know, 60, "the winch", .3)
        print(f"  At the end of the server: {before}. After the start: {after}", flush=True)
        settled(s, at)
        wait(lambda: look() and know()["Up"], 400, "the gate to be open", .5)
        assert 5.5 < hour() < 12, hour()
        print(f"PASS after {since()} s, at {hour():.1f} h, the gate is up, although the server ended between the bar and the winch", flush=True)

        # By day something comes.
        s.do("time set 10", "time set")
        s.do("worldconfig creatureHostility aggressive", "")
        for p in near(s, at):
            if is_out(p):
                s.host(f"bring {p['Id']} {x + 2},{y + 1},{z}")
        far = (gx - within[0] * 22, gz - within[1] * 22)
        level = s.host(f"lay {far[0]},{far[1]} 1 1")[1][1]
        assert level is not None, f"No ground at {far}"
        foe, closest, got_in, shut = s.host(f"spawn game:drifter-normal {far[0]},{level + 1},{far[1]}"), 99, False, None
        end = time.time() + 150
        while time.time() < end:
            look()
            t = s.host(f"there {foe}")
            if not t or not t["Alive"]:
                print(f"  {since():5d} s  the drifter is dead", flush=True)
                break
            off = ((t["X"] - gx - .5) ** 2 + (t["Z"] - gz - .5) ** 2) ** .5
            closest = min(closest, off)
            got_in |= (int(t["X"] // 1), int(t["Z"] // 1)) in inside
            if shut is None and know()["Down"]:
                shut = off
                print(f"  {since():5d} s  the gate is down, and the drifter is {off:.1f} blocks away", flush=True)
            time.sleep(.3)
        print(f"{'PASS' if not got_in else 'NOTE'} by day: a drifter came as close as {closest:.1f} blocks, the gate was {'down when it was ' + format(shut, '.1f') + ' blocks away' if shut else 'never down'}, and it "
              f"{'got in' if got_in else 'did not get in'}", flush=True)
        s.host(f"gone {foe}")
        s.host("peace")
        wait(lambda: look() and know()["Up"], 300, "the gate to be open again", .5)
        print(f"PASS after {since()} s it is open again", flush=True)

        # The only guard stands outside, and somebody shuts the gate.
        for guard in (p for p in near(s, at) if p["Now"]["trade"] == "Guard"):
            s.host(f"bring {guard['Id']} {out[0]},{s.host(f'lay {out[0]},{out[1]} 1 1')[1][1] + 1},{out[1]}")
        click(.1)
        wait(lambda: know()["Down"], 10, "the gate to be down", .1)
        assert all(is_out(p) for p in near(s, at) if p["Now"]["trade"] == "Guard"), "The guard came in too soon."
        wait(lambda: look() and know()["Up"], 300, "somebody else to open for the guard", .5)
        wait(lambda: not any(is_out(p) for p in look() if p["Now"]["trade"] == "Guard"), 300, "the guard to come in", 1)
        print(f"PASS after {since()} s somebody else has let the only guard in", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


def own(engine):
    s = Server(engine, ROOT / "run/gatekeeper-own", 48170)
    x, y, z = 512046, 3, 512056  # The lowest corner of the gate.
    winch, theirs = f"{x + 4},{y},{z - 1}", f"{x + 16},{y},{z - 1}"
    know = lambda where=winch: s.host(f"winch {where}")  # noqa: E731
    began = time.monotonic()
    since = lambda: round(time.monotonic() - began)  # noqa: E731
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        s.host("rain 0")
        s.host("peace")
        guard = load.hire(s, "guard", (512062, 3, 512021))
        s.host(f"set planks-oak-ud {x - 6},{y},{z} {x - 1},{y + 6},{z}")
        s.host(f"set planks-oak-ud {x + 3},{y},{z} {x + 8},{y + 6},{z}")
        s.host(f"set kinandcraft:gatebars-full0-we {x},{y},{z} {x + 2},{y + 2},{z}")
        s.host(f"set kinandcraft:gatewinch-0-east {winch} {winch}")
        s.host(f"move {FOUNDER} {x + 1},{y},{z - 6}", 30)
        told = []

        def look():
            s.healthy()
            p = next(p for p in s.host("people") if p["Id"] == guard)
            if not told or told[-1] != p["Now"]["activity"]:
                told.append(p["Now"]["activity"])
                print(f"  {since():5d} s  {p['Name']}: {told[-1]} | {know()['Raised']}", flush=True)
            return True
        wait(lambda: look() and know()["Up"], 300, "the guard to open the gate", 1)
        print(f"PASS after {since()} s the guard has found the gate and opened it", flush=True)
        # A guest builds a gate a few steps away, and puts up the winch with their own hands.
        s.join("Guest", (x + 14, y, z - 4))
        s.host(f"set kinandcraft:gatebars-full0-we {x + 12},{y},{z} {x + 14},{y + 2},{z}")
        s.host(f"set kinandcraft:gatewinch-0-east {theirs} {theirs}")
        s.host(f"owner {theirs} Guest")
        s.host(f"press Guest {theirs} .1")
        assert know(theirs)["Known"], know(theirs)
        s.host(f"press Guest {theirs} .1")
        wait(lambda: know(theirs)["Down"], 10, "the gate of the guest to be down", .2)
        s.host(f"press Guest {theirs} .2 shift")
        assert know(theirs)["Barred"], "The guest cannot bar their own gate."
        s.host(f"press {FOUNDER} {winch} .1")
        wait(lambda: know()["Down"], 10, "the gate to be down", .2)
        quiet = time.monotonic()
        while time.monotonic() - quiet < 120:
            look()
            assert know()["Down"] and not know()["Barred"] and know(theirs)["Barred"], (know(), know(theirs))
            time.sleep(1)
        print(f"PASS after {since()} s it is still as the founder left it, and nobody has touched the gate of the guest", flush=True)
        s.host(f"move {FOUNDER} {x + 1},{y + 30},{z - 60}", 30)
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 19:54", "time set")
        wait(lambda: look() and know()["Barred"], 400, "the guard to bar the gate in the evening", 1)
        print(f"PASS after {since()} s it is barred for the night", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    if sys.argv[2] == "own":
        raise SystemExit(own(Path(sys.argv[1]).resolve()))
    main(Path(sys.argv[1]).resolve(), sys.argv[2])
