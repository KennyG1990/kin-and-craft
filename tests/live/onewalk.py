"""Live trial: a wood cutter fells several trees on one walk (#691).

    python -B tests/live/onewalk.py <folder with SocietySim.Cli.dll> <saved world> [how many walks]

The saved world has a camp with a wood cutter. Their logs are taken away, so they need wood. Nobody gets an order. On the second walk with
more than one tree the server is killed while they are between two trees, with logs in their pack. They finish that walk, and nothing is lost.
"""
import json
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/onewalk", 48206
BEFORE = 8  # So many logs came home on one walk when each was for one tree: 7, 7, 6, 16, 7 and 5 in the same world.


def main(engine, saved, walks=6):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")

        def ready():
            s.host("peace")
            s.host("rain 0")
            s.host(f"mode {FOUNDER} Spectator")
            s.do("time set 8", "time set")
        ready()
        at, name = camps(s)[0]
        visit(s, at)
        settled(s, at)
        x, z = MIDDLE + at[0], MIDDLE + at[2]
        area = f"{x - 48},{at[1] - 24},{z - 48} {x + 48},{at[1] + 24},{z + 48}"
        s.host("protects 99")

        def empty():
            """They always need wood."""
            return sum(int(s.host(f"take {c} log-")) for c in s.host(f"find {area} chest-"))
        print(f"{name}. {empty()} logs are taken away", flush=True)
        logs = lambda p: sum(n for k, n in (p["Pack"] or {}).items() if "log-placed-" in k)  # noqa: E731
        axe = lambda p: any("axe" in k for k in p["Pack"] or {})  # noqa: E731
        stored = lambda: sum(n for c in s.host(f"find {area} chest-") for k, n in s.host(f"chest {c}").items() if k.startswith("log-placed-"))  # noqa: E731
        began, came, last, most, trees, killed, told = time.time(), [], 0, 0, 0, False, None
        while len(came) < int(walks):
            assert time.time() - began < 3600, ("They did not go often enough.", came)
            s.host(f"calm {x},{z} 120")
            s.host("fed 100")
            if not 7 < float(s.host("hour")) % 24 < 17:
                s.do("time set 8", "time set")
            p = next((p for p in near(s, at, 200) if p["Now"]["trade"] == "Arborist"), None)
            assert p, "The wood cutter is gone."
            now, has = p["Now"]["activity"] or "", logs(p)
            if now != told:
                told = now
                print(f"  {time.time() - began:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
            if has > last:
                trees += 1
            most, last = max(most, has), has
            if has and axe(p) and now == "Walking to the tree" and came and not killed:
                killed = True
                s.do("autosavenow", "")
                time.sleep(3)
                at_least = logs(next(p for p in near(s, at, 200) if p["Now"]["trade"] == "Arborist"))
                print(f"  With {has} logs in the pack they go on to the next tree. The server is killed", flush=True)
                s.kill()
                s.start()
                s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
                ready()
                visit(s, at)
                wait(lambda: any(p["Now"]["trade"] == "Arborist" for p in near(s, at, 200)), 120, "the wood cutter to be there again", 2)
                before = stored()
                wait(lambda: not logs(next(p for p in near(s, at, 200) if p["Now"]["trade"] == "Arborist")) and stored() - before >= has, 900, "the wood to come home", 2)
                got = stored() - before
                assert got >= min(has, at_least), (got, has, at_least)
                print(f"PASS after {time.time() - began:.0f} s the {has} logs have come home over a killed server, and {got} are stored", flush=True)
                empty()
                last = most = trees = 0
                continue
            if most and not has and not axe(p):
                came.append((most, trees))
                print(f"PASS after {time.time() - began:.0f} s walk {len(came)} brought {most} logs of {trees} trees", flush=True)
                most = trees = 0
                empty()
            time.sleep(.7)
        middle = sorted(n for n, _ in came)[len(came) // 2]
        assert middle >= 2 * BEFORE, (f"A walk brings {middle} logs, and that is not twice as many as before.", came)
        assert killed, "They never went on to a second tree with logs in their pack."
        print(f"PASS half of the walks bring {middle} logs or more. It was {BEFORE} before. All of them: {came}", flush=True)
        s.healthy()
        (HOME / "report.json").write_text(json.dumps(dict(at=at, walks=came)), "utf-8")
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:4])
