"""Live trial: a wood cutter fells the tree although somebody else has used the only axe since the order began (#415).

    python -B tests/live/sharedaxe.py <folder with SocietySim.Cli.dll> <saved world>

The saved world is that of ahead.py. The trial takes the timber away, so the wood cutter wants more. Whenever they set off for the
tool chest the trial takes the axe out. The first time another one lies there at once, in another place of the chest. The second
time it comes back only when they have missed it. Then they sit in a hole with the timber, and climb out (#418).
"""
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT, AXE = ROOT / "run/sharedaxe", 47912, "axe-felling-copper"


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 9", "time set")
        at, _ = camps(s)[0]
        visit(s, at)
        settled(s, at)
        s.host("peace")
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        chests = s.host(f"find {x - 48},{y - 24},{z - 48} {x + 48},{y + 24},{z + 48} chest-")
        for c in chests:
            s.host(f"take {c} log-placed-")
        tools = next(c for c in chests if AXE in s.host(f"chest {c}"))
        began, told = time.time(), None

        def cutter():
            nonlocal told
            s.host(f"calm {x},{z} 100")
            p = next(p for p in near(s, at) if p["Now"]["trade"] == "Arborist")
            if told != (now := p["Now"]["activity"]):
                told = now
                print(f"  {time.time() - began:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
            return p

        def setting_off():
            p = cutter()
            return p["Now"]["activity"] == "Walking to the tool chest" and not p["Pack"] and AXE in s.host(f"chest {tools}")

        def felled():
            return any(k.startswith("log-placed-") for k in cutter()["Pack"] or {})
        wait(setting_off, 300, "the wood cutter to set off for the axe", .3)
        assert s.host(f"take {tools} {AXE}") == 1
        s.host(f"fill {tools} stick:1 {AXE}:1")
        wait(felled, 180, "a tree to fall", 1)
        s.healthy()
        assert "Check felling axe" not in s.text() and "Cannot equip" not in s.text()
        print("PASS they take the axe that lies in another place of the chest now, and fell the tree", flush=True)
        wait(lambda: not cutter()["Pack"], 180, "them to bring the timber home", 1)
        wait(setting_off, 300, "them to set off again", .3)
        assert s.host(f"take {tools} {AXE}") == 1
        wait(lambda: "Somebody else took the" in cutter()["Now"]["activity"], 60, "them to miss the axe", .5)
        s.host(f"fill {tools} {AXE}:1")
        wait(felled, 240, "another tree to fall", 1)
        s.healthy()
        print("PASS they miss the axe, wait until it is back, and fell the next tree", flush=True)
        # #418. A hole three blocks deep, with the timber on their back.
        p = cutter()
        a, b, c = (int(p[k]) for k in "XYZ")
        s.host(f"set game:air {a},{b - 3},{c} {a},{b - 1},{c}")
        s.host(f"bring {p['Id']} {a},{b - 3},{c}")
        wait(lambda: cutter() and "I cannot get anywhere from here" in s.text(), 90, "them to say that they cannot get out", 1)
        wait(lambda: not cutter()["Pack"], 300, "them to climb out and bring the timber home", 1)
        s.healthy()
        assert "No authorized action" not in s.text()
        print("PASS they say that they cannot get out of the hole, climb out of it, and bring the timber home", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), sys.argv[2])
