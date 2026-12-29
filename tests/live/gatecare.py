"""Live trial: a draw gate that is only half loaded, and one that something blocks (#650, #653).

    python -B tests/live/gatecare.py <engine folder>

A gate lies across the border of two columns of the world. It is up, and then only the column with the winch and a part of the bars is loaded.
The winch must not forget its gate. After that it goes down as ever.
Then a player founds a village with two gates and hires a guard. Something is in the way above the closer one. The guard opens the other one, and
does not begin at the blocked one again every second. When the way is free that one is opened too, without anybody's help.
"""
from pathlib import Path
import sys
import time

import load
from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/gatecare", 48120
Y, Z = 3, 512056
load.TRADES["guard"] = ("kinandcraft:resident-halvar", "guard", "Keeping watch")


def main(engine):
    s = Server(engine, HOME, PORT)
    know = lambda where: s.host(f"winch {where}")  # noqa: E731
    began = time.monotonic()
    since = lambda: f"after {time.monotonic() - began:.0f} s"  # noqa: E731

    def gate(x):
        """A gate between two posts, and the winch beside it. Says where that is."""
        s.host(f"set planks-oak-ud {x - 2},{Y},{Z} {x - 1},{Y + 6},{Z}")
        s.host(f"set planks-oak-ud {x + 3},{Y},{Z} {x + 5},{Y + 6},{Z}")
        s.host(f"set kinandcraft:gatebars-full0-we {x},{Y},{Z} {x + 2},{Y + 2},{Z}")
        at = f"{x + 4},{Y},{Z - 1}"
        s.host(f"set kinandcraft:gatewinch-0-east {at} {at}")
        return at

    bars = lambda x: sorted(s.host(f"cells {x},{Y},{Z} {x + 2},{Y + 5},{Z} gatebars"))  # noqa: E731
    try:
        s.start()
        s.join(FOUNDER, (512060, Y, 512030), "admin")
        s.do("time set 9", "time set")
        s.do("testsite village:1", "Site ready.")
        s.host("rain 0")
        s.host("peace")

        # #650. The first of its three columns is in another part of the world than the winch.
        x = 512063
        winch = gate(x)
        s.host(f"move {FOUNDER} {x + 1},{Y},{Z - 6}", 30)
        s.host(f"press {FOUNDER} {winch} 12")
        wait(lambda: know(winch)["Up"], 20, "the gate to be up", .3)
        up = bars(x)
        s.host("load 512064,512032 512095,512063")
        s.host(f"move {FOUNDER} {x + 1200},{Y + 60},{Z}", 30)
        s.do("autosavenow", "")  # The game saves land before it lets it go, and the order below does not.
        time.sleep(4)
        s.host("unload 512032,512032 512063,512063")
        time.sleep(8)
        half = know(winch)
        assert half["Known"] and half["Up"], half
        s.host(f"move {FOUNDER} {x + 1},{Y},{Z - 6}", 30)
        time.sleep(3)
        assert know(winch)["Up"] and bars(x) == up, (know(winch), bars(x), up)
        s.host(f"press {FOUNDER} {winch} .1")
        wait(lambda: know(winch)["Down"], 15, "the gate to be down again", .3)
        assert len(bars(x)) == 9 and all(int(c.split(",")[1]) < Y + 3 for c in bars(x)), bars(x)
        print(f"PASS {since()} the winch still knew its gate while a part of that was not loaded, and lets it down as ever", flush=True)
        s.host(f"set air {x - 2},{Y},{Z - 1} {x + 5},{Y + 6},{Z}")

        # #653. The closer gate cannot go up.
        near, far = 512058, 512038
        blocked, free = gate(near), gate(far)
        s.host(f"set planks-oak-ud {near + 1},{Y + 4},{Z} {near + 1},{Y + 4},{Z}")
        guard = load.hire(s, "guard", (512062, 3, 512021))
        s.host(f"move {FOUNDER} 512050,{Y + 30},{Z - 60}", 30)
        s.host(f"mode {FOUNDER} Spectator")
        told, begun = [], []

        def look():
            s.healthy()
            p = next(p for p in s.host("people") if p["Id"] == guard)
            does = p["Now"]["activity"]
            if not told or told[-1] != does:
                told.append(does)
                print(f"  {time.monotonic() - began:5.0f} s  {p['Name']}: {does} | {know(blocked)['Raised']} {know(blocked)['Stuck']} | {know(free)['Raised']}", flush=True)
                if does == "Opening the gate":
                    begun.append(time.monotonic())
            return True
        wait(lambda: look() and know(free)["Up"], 400, "the guard to open the gate that works", .5)
        assert not know(blocked)["Up"], know(blocked)
        print(f"PASS {since()} the other gate is open, although the closer one is blocked: {know(blocked)['Stuck'] or 'not tried yet'}", flush=True)
        start = time.monotonic()
        while time.monotonic() - start < 240:
            look()
            time.sleep(.5)
        tries = sum(t >= start for t in begun)
        assert tries <= 5 and know(free)["Up"], (tries, know(free))
        assert any(t for t in begun) and know(blocked)["Raised"] < 12, know(blocked)
        print(f"PASS in four minutes the guard has tried the blocked one {tries} times", flush=True)
        s.host(f"set air {near + 1},{Y + 4},{Z} {near + 1},{Y + 4},{Z}")
        wait(lambda: look() and know(blocked)["Up"], 1000, "the guard to open the gate that is free now", 1)
        print(f"PASS {since()} the way is free, and that gate is open as well", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]).resolve())
