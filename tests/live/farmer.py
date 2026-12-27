"""#620: a farmer grows grain on a field, and the cook makes porridge of it.

    python -B tests/live/farmer.py <engine folder> <saved world>
    python -B tests/live/farmer.py <engine folder> own

In a camp a farmer comes to live. They want a field, somebody puts up its fence, and from then on nobody but the farmer works in the beds. The days go by until the grain is ripe. The farmer
brings it in and sows again. Then all other food is taken away, and somebody makes porridge, which people eat in the evening.

With "own" a player hires a farmer. The player has dug two rows of beds, and seeds lie in a chest beside them. The farmer sows, and brings in what is ripe. The beds of a neighbour close by stay
as they are, although something is ripe there.
"""
from collections import Counter
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from ropehire import Hires
from server import FOUNDER, ROOT, spot, wait
from stew import around, teller

CORN = "spelt|rye|rice|amaranth|sunflower|flax"
RIPE = {"spelt": 9, "rye": 9, "flax": 9, "amaranth": 9, "rice": 10, "sunflower": 12}


def camp(engine, saved):
    s = Wild(engine, ROOT / "run/farmer", 48090)
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    began = time.monotonic()
    clock = lambda: f"{time.monotonic() - began:.0f} s"  # noqa: E731
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or "00")[1]))
        visit(s, at)
        settled(s, at)
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        x, y, z, area = around(at)
        wide = f"{x - 48},{y - 8},{z - 48} {x + 48},{y + 12},{z + 48}"
        look = teller(s, at, began, "garden|hoe|Harvest|orridge|grain|seed|is full|could not|field")
        print("  a farmer comes:", s.host(f"call farmer {x},{z}"), flush=True)
        people = lambda: near(s, at, 120)  # noqa: E731
        farmers = lambda: [p["Name"] for p in people() if p["Now"]["trade"] == "Farmer" and p["Home"]]  # noqa: E731
        others, fed_at, field = Counter(), [0.0], [set(), 0.0]

        def goods(*kinds):
            """In chests and in packs."""
            all_of = Counter()
            for there in [s.host(f"chests {area}"), *[p["Pack"] or {} for p in people()]]:
                all_of.update({k: n for k, n in there.items() if k.startswith(kinds)})
            return all_of

        def fed():
            s.host(f"calm {x},{z} 100")
            now = look()
            if time.monotonic() - fed_at[0] > 20 and not goods("bread-"):
                chest = next((c for c in s.host(f"find {area} chest-") if len(s.host(f"chest {c}")) < 9), None)
                assert chest, "No chest has room."
                s.host(f"take {chest} rot")
                s.host(f"fill {chest} bread-spelt-perfect:32")
            fed_at[0] = time.monotonic() if time.monotonic() - fed_at[0] > 20 else fed_at[0]
            if own := farmers():
                if time.monotonic() - field[1] > 60:
                    field[:] = {(int(a), int(c)) for a, _, c in (k.split(",") for k in s.host(f"cells {wide} farmland-"))}, time.monotonic()
                for p in people():
                    beds = any((int(p["X"]) + a, int(p["Z"]) + b) in field[0] for a in (-1, 0, 1) for b in (-1, 0, 1))
                    if p["Name"] not in own and ((p["Now"]["activity"] or "").startswith("Working in the garden") or beds and "arvesting" in (p["Now"]["activity"] or "")):
                        others[p["Name"]] += 1
            return now
        wait(lambda: fed() and farmers(), 1200, "the farmer to live there", 3)
        farmer, = farmers()
        print(f"PASS after {clock()} {farmer}, a farmer, lives there", flush=True)
        crops = lambda: s.host(f"cells {wide} crop-({CORN})-")  # noqa: E731
        soil = lambda: {tuple(map(int, k.split(","))) for k in s.host(f"cells {wide} farmland-")}  # noqa: E731

        def grain():
            """What grows in their beds. Wild plants stand on other ground."""
            beds = soil()
            return {k: v for k, v in crops().items() if (lambda c: (c[0], c[1] - 1, c[2]))(tuple(map(int, k.split(",")))) in beds}
        wait(lambda: fed() and "wants a field of grain" in s.text(), 3600, "somebody to think of a field", 2)
        print(f"PASS after {clock()} the camp wants a field of grain", flush=True)
        wait(lambda: fed() and grain(), 5400, "the first grain in a bed", 2)
        print(f"PASS after {clock()} the first seed is in the ground: {grain()}. Seeds left: {dict(goods('seeds-'))}", flush=True)
        wait(lambda: fed() and len(grain()) >= 12, 1800, "a dozen beds to be sown", 2)
        kinds = Counter(v.split("-")[1] for v in grain().values())
        assert "flax" in kinds and len(kinds) == 2, kinds
        print(f"PASS after {clock()} they have sown {dict(kinds)}", flush=True)
        stage = lambda v: int(v.rsplit("-", 1)[1])  # noqa: E731
        ripe = lambda: [k for k, v in grain().items() if stage(v) == RIPE[v.split("-")[1]]]  # noqa: E731
        days = 0
        while not ripe() and not goods("grain-") and days < 60:
            s.do("time add 2 days", "")
            days += 2
            for _ in range(6):
                fed()
                time.sleep(1)
            print(f"  day {days}: {sorted(stage(v) for v in grain().values())}", flush=True)
            assert grain(), "Everything in the field is gone."
        wait(lambda: fed() and sum(goods("grain-").values()) >= 12, 1500, "a harvest", 1)
        print(f"PASS after {days} days and {clock()} {farmer} brings in the grain: {dict(goods('grain-', 'flaxfibers'))}", flush=True)
        assert not others, f"Somebody else worked in the beds: {others}"
        print("PASS nobody but the farmer worked in the beds", flush=True)
        young = lambda: [v for v in grain().values() if stage(v) < 4]  # noqa: E731
        late = "sown again" if wait(lambda: fed() and (len(young()) >= 3 or not ripe()), 900, "the beds to be empty or sown again", 2) and len(young()) >= 3 else "not sown again, it is too late in the year"
        print(f"PASS after {clock()} the field is {late}: {sorted(v for v in grain().values())}, and these seeds are left: {dict(goods('seeds-'))}", flush=True)

        # Only grain is left.
        for c in s.host(f"find {area} chest-"):
            for kind in ("vegetable-", "fruit-", "mushroom-", "bread-", "redmeat", "bushmeat", "poultry", "rot"):
                s.host(f"take {c} {kind}")
        fed_at[0] = float("inf")
        if not goods("claypot-"):
            chest = next(c for c in s.host(f"find {area} chest-") if len(s.host(f"chest {c}")) < 10)
            s.host(f"fill {chest} claypot-blue-fired:1 bowl-blue-fired:8")
        s.host("fed 50")
        s.do("time set 14", "time set")
        cooks, ate = set(), set()

        def dinner():
            s.host(f"calm {x},{z} 100")
            now = look()
            cooks.update(n for n, a in now.items() if a == "Cooking porridge")
            ate.update(n for n, a in now.items() if a == "Eating porridge")
            return len(ate) >= 2
        wait(dinner, 2400, "somebody to eat porridge", .5)
        assert cooks, "Nobody was seen to cook it."
        print(f"PASS after {clock()} {sorted(cooks)} cooked porridge, and {sorted(ate)} eat it", flush=True)
        s.healthy()
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


def own(engine):
    s = Hires(engine, ROOT / "run/farmer-own", 48082)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0}', "utf-8")
    began, told = time.monotonic(), []
    try:
        s.start()
        _, middle = s.meadow()
        s.join(FOUNDER, middle, "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.host("peace")
        s.do("time setmonth may", "")
        s.do("time set 9", "time set")
        mine = s.page(FOUNDER, "found", "Oak")
        assert mine["Village"] == "Oak" and mine["Problem"] is None, mine
        s.do("villagepact newcomer off", "Nobody new comes to Oak.")
        s.put_up((middle[0] + 9, middle[2]))
        x, z = middle[0] + 2, middle[2] + 2
        high = lambda a, b: s.host(f"lay {a},{b} 0 1")[0][0]  # noqa: E731
        assert s.host("bed " + spot((x, high(x, z) + 1, z))) == "BlockEntityBed"
        # Two rows with a way between them, and a chest at the end of it.
        fx, fz = middle[0] - 8, middle[2] + 5
        ground = high(fx + 2, fz)
        rows = [(fx, fz - 1), (fx, fz + 1)]
        for a, b in rows:
            s.host(f"dig {a},{ground},{b} {a + 4},{ground},{b}")
        chest = f"{fx + 6},{ground + 1},{fz}"
        s.host(f"set chest-east {chest} {chest}")
        s.host(f"fill {chest} seeds-turnip:8 seeds-spelt:8")
        # The neighbour has three beds close by, and all of them are ripe.
        s.host(f"dig {fx},{ground},{fz + 5} {fx + 2},{ground},{fz + 5}")
        s.host(f"set crop-turnip-5 {fx},{ground + 1},{fz + 5} {fx + 2},{ground + 1},{fz + 5}")
        s.host(f"claim {fx - 1},{ground - 2},{fz + 4} {fx + 3},{ground + 4},{fz + 6}")
        name = s.take_on("farmer", middle)
        beds = f"{fx},{ground + 1},{fz - 1} {fx + 4},{ground + 1},{fz + 1}"
        crops = lambda: s.host(f"cells {beds} crop-")  # noqa: E731
        theirs = lambda: s.host(f"cells {fx},{ground + 1},{fz + 5} {fx + 2},{ground + 1},{fz + 5} crop-")  # noqa: E731

        def now():
            p = s.people()[name]
            if not told or told[-1] != p["Now"]["activity"]:
                told.append(p["Now"]["activity"])
                print(f"  {time.monotonic() - began:5.0f} s  {name}: {told[-1]} {p['Pack'] or ''} {p['Now'].get('lacking') or ''}", flush=True)
            s.healthy()
            return p
        wait(lambda: now() and len(crops()) == 10, 900, "all ten beds to be sown", 1)
        kinds = Counter(v.split("-")[1] for v in crops().values())
        assert set(kinds) == {"turnip", "spelt"}, kinds
        print(f"PASS after {time.monotonic() - began:.0f} s {name} has sown all ten beds: {dict(kinds)}. Left in the chest: {s.host(f'chest {chest}')}", flush=True)
        for at, v in list(crops().items())[:6]:
            s.host(f"set crop-{v.split('-')[1]}-{ {'turnip': 5, 'spelt': 9}[v.split('-')[1]] } {at} {at}")
        wait(lambda: now() and sum(n for k, n in s.host(f"chest {chest}").items() if k.startswith(("vegetable-", "grain-"))) >= 6, 600, "the harvest in the chest", 1)
        wait(lambda: now() and len(crops()) == 10 and not any(v in ("crop-turnip-5", "crop-spelt-9") for v in crops().values()), 900, "the beds to be sown again", 1)
        print(f"PASS after {time.monotonic() - began:.0f} s they brought in what was ripe and sowed again. In the chest: {s.host(f'chest {chest}')}", flush=True)
        assert list(theirs().values()) == ["crop-turnip-5"] * 3, theirs()
        print("PASS the ripe beds of the neighbour are as they were", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit("Give the folder that holds SocietySim.Cli.dll, and the saved world or own.")
    engine_ = Path(sys.argv[1]).resolve()
    own(engine_) if sys.argv[2] == "own" else camp(engine_, sys.argv[2])
