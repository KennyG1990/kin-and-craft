"""Live trial: a butcher takes what the herd of the animal breeder can spare (#205).

    python -B tests/live/butcher.py <folder with SocietySim.Cli.dll> [shared]

In a pen live two rams, four ewes and a lamb, and one more ewe of a player stands outside. An animal breeder and a butcher are hired, and nobody
gives an order. A knife lies in a chest. The butcher takes a ram and two ewes, one after the other, and puts everything they give into
the chest. While they carry home the first meat the server stops and starts again. A ram, two ewes, the lamb and the one outside stay,
however often the meat in the chest is used up.

With "shared" the knife lies in another chest that nobody works from, and one animal is enough (#908).
"""
from collections import Counter
from pathlib import Path
import re
import sys
import time

import load
from newcomers import MIDDLE
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/butcher", 48166
load.TRADES["breeder"] = ("kinandcraft:resident-hilda", "breeder", "Looking after animals")
load.TRADES["butcher"] = ("kinandcraft:resident-ylva", "butcher", "Slaughtering")
X, Z, WIDE = 512034, 512014, 9  # The north-western corner of the pen.


def main(engine, shared=""):
    s = Server(engine, HOME, PORT)
    at = lambda p: "{},{},{}".format(*p)  # noqa: E731
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512030), "admin")
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        s.host("rain 0")
        s.host("peace")
        fence = "roughhewnfence-oak-{}-free"
        for n in range(1, WIDE):
            for x, z, way in ((X + n, Z, "ew"), (X + n, Z + WIDE, "ew"), (X, Z + n, "ns"), (X + WIDE, Z + n, "ns")):
                s.host(f"set game:{fence.format(way)} {x},3,{z} {x},3,{z}")
        for x, z, way in ((X, Z, "es"), (X + WIDE, Z, "sw"), (X, Z + WIDE, "ne"), (X + WIDE, Z + WIDE, "nw")):
            s.host(f"set game:{fence.format(way)} {x},3,{z} {x},3,{z}")
        s.host("set game:roughhewnfencegate-oak-w-closed-free {0},{1},{2} {0},{1},{2}".format(X + WIDE, 3, Z + 4))
        trough = (X + WIDE - 2, 3, Z + 6)
        s.host("set game:trough-genericwood-large-head-north {0},{1},{2} {0},{1},{2}".format(*trough))
        s.host("set game:trough-genericwood-large-feet-north {0},{1},{2} {0},{1},{2}".format(trough[0], 3, trough[2] - 1))
        hay, chest = (X + WIDE + 2, 3, Z + 7), (X + WIDE + 3, 3, Z + 1)
        for place in (hay, chest):
            s.host("set game:chest-east {0},{1},{2} {0},{1},{2}".format(*place))
        s.host(f"fill {at(hay)} drygrass:40")  # Too little for any of them to have young.
        herd = lambda: s.host(f"herd {X + WIDE // 2 + 1},{Z + WIDE // 2 + 1} {WIDE / 2}")  # noqa: E731
        kinds = lambda: Counter(a["Code"].split("bighorn-")[-1] for a in herd())  # noqa: E731
        for n, one in enumerate(("adult-male", "adult-male", "adult-female", "adult-female", "adult-female", "adult-female", "baby-female")):
            s.host(f"spawn sheep-bighorn-{one} {X + 2 + n % 4},3,{Z + 2 + 2 * (n // 4)}")
        theirs = s.host(f"spawn sheep-bighorn-adult-female {X + WIDE + 5},3,{Z + 3} released")
        began = kinds()
        assert began == {"adult-male": 2, "adult-female": 4, "baby-female": 1}, began
        load.hire(s, "breeder", (512060, 3, 512021))
        who = load.hire(s, "butcher", (512062, 3, 512021))
        s.host(f"move {FOUNDER} 512050,30,512040")
        s.host(f"mode {FOUNDER} Spectator")
        start, told, got, taken = time.monotonic(), [], Counter(), 0
        clock = lambda: f"{time.monotonic() - start:4.0f} s"  # noqa: E731
        me = lambda: next(p for p in s.host("people") if p["Id"] == who)  # noqa: E731

        def look():
            s.healthy()
            p = me()
            line = f"{p['Now']['activity']} {p['Pack'] or ''} {p['Now'].get('lacking') or ''}"
            if not told or told[-1] != line:
                told.append(line)
                print(f"  {clock()}  {line} | {dict(kinds())}", flush=True)
            return p
        time.sleep(20)
        assert kinds() == began, kinds()
        lacks = look()["Now"].get("lacking") or ""
        print(f"PASS without a knife the herd is left alone, and the butcher says: {lacks}", flush=True)
        named = re.search(r"knife in my work chest at (-?\d+), (-?\d+), (-?\d+)", lacks)
        assert named, told
        chest = int(named[1]) + MIDDLE, int(named[2]), int(named[3]) + MIDDLE  # A player has nothing else to go by.
        knives = (X + WIDE + 6, 3, Z + 12) if shared else chest
        if shared:
            s.host("set game:chest-east {0},{1},{2} {0},{1},{2}".format(*knives))
        s.host(f"fill {at(knives)} knife-generic-copper:1")

        def used():
            """Somebody of the village eats what lies in the chest."""
            nonlocal taken
            holds = s.host("chest " + at(chest)) or {}
            if any(k.endswith("-raw") for k in holds) and not look()["Pack"]:
                assert any(k.startswith("hide-raw") for k in holds) and "knife-generic-copper" in s.host("chest " + at(knives)), holds
                got.update({k: n for k, n in holds.items() if not k.startswith("knife")})
                taken += 1
                print(f"PASS {clock()}  number {taken}: {holds}. In the pen: {dict(kinds())}", flush=True)
                for k in holds:
                    if not k.startswith("knife"):
                        s.host(f"take {at(chest)} {k}")
            return taken
        wait(lambda: any(k.startswith("redmeat") for k in (look()["Pack"] or {})), 900, "the first meat", .5)
        carried = me()["Pack"]
        s.stop()
        s.start()
        s.join(FOUNDER, (512050, 30, 512040), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        s.host("rain 0")
        wait(lambda: used() >= 1, 600, "the first meat in the chest", 1)
        assert all(got[k] >= n for k, n in carried.items() if not k.startswith("knife")), (carried, got)
        print("PASS the server stopped while they carried it home, and nothing is gone", flush=True)
        if shared:
            return print("PASS the knife came from a chest that all of them share, and lies there again", flush=True)
        wait(lambda: used() >= 3, 1800, "three animals", 1)
        rest = {"adult-male": 1, "adult-female": 2, "baby-female": 1}
        assert kinds() == rest, kinds()
        quiet = time.monotonic()
        while time.monotonic() - quiet < 300:
            used()
            assert kinds() == rest, kinds()
            time.sleep(2)
        assert taken == 3 and s.host("there " + theirs)["Alive"], (taken, theirs)
        lies = s.host(f"fallen {X - 12},0,{Z - 12} {X + 30},9,{Z + 24}")
        assert not lies, lies
        print(f"PASS a ram, two ewes and the lamb stay, and so does the one outside. Everything the others gave is in the chest: {dict(got)}. Nothing lies on the ground", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        sys.exit("Give the folder that holds SocietySim.Cli.dll.")
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])
