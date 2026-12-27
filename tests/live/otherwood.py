"""Live trial: a house that lacks a ridge of birch where no birch grows gets one of another wood (#604, #644).

    python -B tests/live/otherwood.py <folder with SocietySim.Cli.dll> <saved world> [minutes]

The saved world has a camp whose house has a roof of birch without its ridge. Planks of birch for the floor lie in the chest, and no birch grows near or far.
Nobody gets an order. The wood cutter looks for a birch and finds none, and then the builder takes what there is.
"""
from collections import Counter
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/otherwood", 48158


def main(engine, saved, minutes=60):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.host("peace")
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.2", "0.2")
        s.host("rain 0")
        at = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or [0, 0])[1]))[0]
        visit(s, at)
        settled(s, at)
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        low, high = f"{x - 48},{y - 24},{z - 48}", f"{x + 48},{y + 30},{z + 48}"

        def roof():
            kinds = Counter()
            for code, n in s.host(f"tally {low} {high}").items():
                if code.startswith("slantedroofing"):
                    kinds[re.sub(r"-(ns|we|north|east|south|west)\b.*", "", code)] += n
            return kinds
        had, began, told = roof(), time.monotonic(), {}
        axe = max(s.host(f"find {low} {high} chest-"), key=lambda c: sum(k.startswith("saw-") for k in s.host(f"chest {c}")))
        s.host(f"take {axe} axe-")
        s.host(f"fill {axe} axe-felling-copper:1")
        print(f"  The roof so far: {dict(had)}", flush=True)
        problems = lambda: {p["Name"]: p["Now"]["builderProblem"] or p["Now"]["lacking"] for p in near(s, at, 200) if p["Now"]["trade"] == "Builder"}  # noqa: E731
        print("  The builder says:", problems(), flush=True)

        def look():
            s.host("fed 100")
            for p in near(s, at, 200):
                now = p["Now"]["activity"] or ""
                if told.get(p["Name"]) != now:
                    told[p["Name"]] = now
                    if re.search("ridge|roof|build|boards|birch", now, re.I):
                        print(f"  {time.monotonic() - began:5.0f} s  {p['Name']}: {now} {p['Pack'] or ''}", flush=True)
            s.healthy()
            return True
        ridge = lambda: Counter({k: n - had[k] for k, n in roof().items() if "ridge" in k and n > had[k]})  # noqa: E731
        wait(lambda: look() and sum(ridge().values()) >= 9, minutes * 60, "the ridge", 3)
        new = ridge()
        assert not any("birch" in k for k in new), new
        print(f"PASS after {time.monotonic() - began:.0f} s the ridge is on, of another wood: {dict(new)}", flush=True)
        wait(lambda: look() and not any("house still needs" in (t or "") for t in problems().values()), 1800, "the house to be done", 3)
        print(f"PASS after {time.monotonic() - began:.0f} s nothing is missing any more at that house: {problems()}", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll, and a saved world.")
    main(Path(sys.argv[1]).resolve(), sys.argv[2], *(int(a) for a in sys.argv[3:4]))
