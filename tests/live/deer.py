"""Live trial: deer have young when they are fed and a male is with them, and not otherwise (#367).

    python -B tests/live/deer.py <folder with SocietySim.Cli.dll>

One pen with a trough, and one without. The calendar runs fast, so a year of a herd fits into some minutes.
"""
from pathlib import Path
import sys
import time

from server import FOUNDER, ROOT, Server, wait

HOME, PORT = ROOT / "run/deer", 47884
KIND = "deer-fallow"
PENS = {"fed": 512060, "hungry": 512090}  # The western wall of each.
Z, WIDE = 512050, 9


def main(engine):
    s = Server(engine, HOME, PORT)
    try:
        s.start()
        s.join(FOUNDER, (512080, 3, 512030), "admin")
        s.do("time set 9", "time set")
        s.host("peace")
        s.host("rain 0")
        for what, x in PENS.items():
            s.host(f"set game:cobblestone-granite {x},3,{Z} {x + WIDE},5,{Z + WIDE}")
            s.host(f"set game:air {x + 1},3,{Z + 1} {x + WIDE - 1},5,{Z + WIDE - 1}")
            s.host(f"set game:paperlantern-on {x + 1},5,{Z + 1} {x + 1},5,{Z + 1}")
            s.host(f"set game:paperlantern-on {x + WIDE - 1},5,{Z + WIDE - 1} {x + WIDE - 1},5,{Z + WIDE - 1}")
            for n, sex in enumerate(("female", "female", "male")):
                s.host(f"spawn {KIND}-adult-{sex} {x + 3 + 2 * n},3,{Z + 5}")
        trough = f"{PENS['fed'] + 2},3,{Z + 3}"
        x, y, z = map(int, trough.split(","))
        s.host(f"set game:trough-genericwood-large-head-north {trough} {trough}")
        s.host(f"set game:trough-genericwood-large-feet-north {x},{y},{z - 1} {x},{y},{z - 1}")
        herd = lambda what: s.host(f"herd {PENS[what] + WIDE // 2},{Z + WIDE // 2} {WIDE // 2 + 1}")
        assert all(len(herd(what)) == 3 for what in PENS), {what: herd(what) for what in PENS}
        s.host("speed 240")
        began, last, born, grown = time.monotonic(), "", None, None
        # On a busy computer they come to the trough less often for each day of the calendar.
        while time.monotonic() - began < (born or 900) + 900 and not grown:
            if not any("drygrass" in str(i) for i in (s.host(f"chest {trough}") or [])):
                s.host(f"fill {trough} drygrass:64")
            now = {what: herd(what) for what in PENS}
            line = "; ".join(what + ": " + ", ".join(f"{a['Code'][len(KIND) + 1:]} g{a['Generation']} {a['Eaten']:.0f}{' pregnant' if a['Pregnant'] else ''}" for a in all) for what, all in now.items())
            if line != last:
                print(f"  {time.monotonic() - began:4.0f} s  {line}", flush=True)
                last = line
            assert len(now["hungry"]) <= 3, "a deer without food had young"
            young = [a for a in now["fed"] if a["Generation"] == 1]
            if young and not born:
                born = time.monotonic() - began
                print(f"PASS a fawn was born after {born:.0f} s", flush=True)
            grown = any("adult" in a["Code"] for a in young)
            time.sleep(2)
        assert born, "no fawn was born"
        assert grown, "no fawn grew up"
        print(f"PASS it grew up after {time.monotonic() - began:.0f} s, and the hungry ones had none", flush=True)
        s.healthy()
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())
