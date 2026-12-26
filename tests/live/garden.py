"""Live trial: a camp lays out a vegetable garden, sows it, and brings in what it has grown (#486).

    python -B tests/live/garden.py <folder with SocietySim.Cli.dll> <saved world>

The saved world is that of a camp where everybody has a bed under a roof. Nobody gets an order. They put up a fence, make a hoe,
turn the soil and sow. The server ends while they turn the soil, and while they sow. Hares sit outside the fence and do not get in,
and nobody walks over the beds. Then the days go by, with the weather of that land, until the first beds are ripe. They harvest, sow again, and eat of it in the evening. At last it is winter, and nobody sows.
"""
import math
from pathlib import Path
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait
from stew import around, teller

HOME, PORT = ROOT / "run/garden", 47980
EATEN = ("vegetable-", "fruit-", "mushroom-", "bread-", "redmeat", "bushmeat", "poultry")


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)

    def begin():
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")  # The weather is that of the land, because the beds need the rain.
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or "00")[1]))
        visit(s, at)
        settled(s, at)
        return at
    began = time.monotonic()
    clock = lambda: f"{time.monotonic() - began:.0f} s"  # noqa: E731
    try:
        at = begin()
        s.do("time set 8", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        x, y, z, area = around(at)
        look = teller(s, at, began, "garden|hoe|fence|Harvest|Eating|seed|turnip|carrot|onion|parsnip|cabbage|is full|could not")

        def bread(count):
            """So that nobody is hungry before anything is ripe."""
            for c in s.host(f"find {area} chest-"):
                if "rot" in s.host(f"chest {c}"):  # What spoiled while days were skipped. Nobody takes it out yet (#503).
                    s.host(f"take {c} rot")
                if len(s.host(f"chest {c}")) < 9:
                    return s.host(f"fill {c} bread-spelt-perfect:{count}")
            raise AssertionError("No chest has room.")

        def goods(*kinds):
            """In chests and in packs."""
            all_of = {}
            for there in [s.host(f"chests {area}"), *[p["Pack"] or {} for p in near(s, at, 120)]]:
                for code, count in there.items():
                    if code.startswith(kinds):
                        all_of[code] = all_of.get(code, 0) + count
            return all_of
        bread(32)
        wide = f"{x - 48},{y - 8},{z - 48} {x + 48},{y + 12},{z + 48}"
        beds = lambda: [k for k in s.host(f"cells {wide} farmland-")]  # noqa: E731
        crops = lambda: {k: v for k, v in s.host(f"cells {wide} crop-(turnip|carrot|onion|parsnip|cabbage)-").items() if ",".join([k.split(",")[0], str(int(k.split(",")[1]) - 1), k.split(",")[2]]) in set(beds())}  # noqa: E731

        def fed():
            s.host(f"calm {x},{z} 100")
            now = look()
            if not goods("bread-"):
                bread(32)
            return now
        def growing():
            """All plants and all seeds. Somebody sows while this counts them."""
            for _ in range(20):
                before = len(crops())
                seeds = sum(goods("seeds-").values())
                if len(crops()) == before:
                    return before + seeds
            raise AssertionError("They sow faster than anybody can count.")
        assert not beds(), "There are fields already."
        trod, hares, inside = {}, [], []

        def watch():
            """Who stands on a bed, and which hare is between them."""
            soil = {tuple(map(int, k.split(","))) for k in beds()}
            for p in near(s, at, 60):
                if any((math.floor(p["X"]), math.floor(p["Y"] + .1) - d, math.floor(p["Z"])) in soil for d in (0, 1)):
                    trod.setdefault(p["Name"], []).append(p["Now"]["activity"])
            if soil:
                (x0, _, z0), (x1, _, z1) = ([f(k[i] for k in soil) for i in range(3)] for f in (min, max))
                for h in hares:
                    if (e := s.host("there " + h)) and x0 <= e["X"] <= x1 + 1 and z0 <= e["Z"] <= z1 + 1:
                        inside.append((h, round(e["X"], 1), round(e["Z"], 1)))
        wait(lambda: fed() and "wants a vegetable garden" in s.text(), 3600, "somebody to think of a garden", 2)
        print(f"PASS after {clock()} the camp wants a vegetable garden", flush=True)
        wait(lambda: fed() and beds(), 3600, "the first bed", .5)
        tilled, all_seeds = len(beds()), growing()
        s.stop()
        assert begin() == at
        s.do("time calendarspeedmul 0.5", "0.5")
        assert len(beds()) >= tilled and growing() == all_seeds, (tilled, beds(), all_seeds, crops(), goods("seeds-"))
        print(f"PASS after {clock()} the server ended with {tilled} beds dug, and they are still there", flush=True)
        wait(lambda: fed() and crops(), 3600, "the first seed in a bed", 1)
        gates = s.host(f"cells {wide} roughhewnfencegate-")
        seeds = goods("seeds-")
        print(f"PASS after {clock()} the fence stands, and the first seed is in the ground. Seeds left: {seeds}. Gates: {list(gates)}", flush=True)
        before = len(crops()) + sum(goods("seeds-").values())
        wait(lambda: len(crops()) >= 5, 600, "some more seeds", .5)
        s.stop()
        assert begin() == at
        s.do("time calendarspeedmul 0.5", "0.5")
        now = len(crops()) + sum(goods("seeds-").values())
        assert now == before, (before, now, crops(), goods("seeds-"))
        print(f"PASS the server ended while they sowed, and all {now} seeds are there: {len(crops())} in the ground", flush=True)

        # Some seeds stay in the chest, so not every bed has something in it.
        def sown():
            fed()
            have = crops()
            return have if len(have) >= 8 and len(have) + 4 >= len(beds()) and not any("garden" in a for a in look().values()) and not any(a.startswith(("Making flint hoe", "Storing 1 flint hoe")) for a in look().values()) else None
        full = wait(sown, 1500, "all beds to be sown", 2)
        kinds = sorted({v.split("-")[1] for v in full.values()})
        assert len(kinds) == 2, full
        tools = goods("hoe-", "hoehead-")
        assert sum(tools.values()) == 1 and "hoe-flint" in tools, f"They need one hoe and made {tools}."
        assert goods("seeds-"), "They kept no seeds back."
        print(f"PASS after {clock()} {len(full)} of {len(beds())} beds are sown with {kinds}. Seeds left: {goods('seeds-')}, and one hoe: {tools}", flush=True)

        # Hares outside the fence. They eat what grows.
        soil = [tuple(map(int, k.split(","))) for k in beds()]
        x0, x1, z0, z1 = min(k[0] for k in soil), max(k[0] for k in soil), min(k[2] for k in soil), max(k[2] for k in soil)
        for a, b in ((x0 - 5, (z0 + z1) // 2), (x1 + 5, (z0 + z1) // 2), ((x0 + x1) // 2, z0 - 5), ((x0 + x1) // 2, z1 + 5)):
            high = s.host(f"lay {a},{b} 1 1")[1][1]
            if high is not None:
                hares.append(s.host(f"spawn game:hare-european-adult-male {a},{high + 1},{b}"))
        assert len(hares) >= 2, hares
        watch()
        assert not inside, inside

        # The days go by.
        days, grown = 0, {}
        ripe = lambda: [k for k, v in crops().items() if v in ("crop-turnip-5", "crop-carrot-7", "crop-onion-7", "crop-parsnip-8", "crop-cabbage-12")]  # noqa: E731
        def grew():
            """How far each bed is, so that a bed that is ripe can be told from one sown again."""
            return {k: int(v.rsplit("-", 1)[1]) for k, v in crops().items()}
        best = {}
        while not ripe() and not goods("vegetable-") and days < 40:
            s.do("time add 2 days", "")
            days += 2
            for _ in range(8):
                fed()
                watch()
                time.sleep(1)
            grown = crops()
            best = {k: max(n, best.get(k, 0)) for k, n in grew().items()}
            print(f"  day {days}: {sorted(grown.values())}", flush=True)
            if not grown:
                break
        assert grown, "Everything in the beds is gone."
        # Somebody may have picked it already.
        assert ripe() or goods("vegetable-"), f"Nothing got ripe in {days} days: {sorted(grown.values())}"
        got = lambda: goods("vegetable-")  # noqa: E731
        wait(lambda: fed() and sum(got().values()) >= 10, 1500, "a harvest", 1)
        print(f"PASS after {days} days and {clock()} they bring in what is ripe: {got()}", flush=True)
        assert not inside, f"A hare was between the beds: {inside}"
        alive = [h for h in hares if (s.host("there " + h) or {}).get("Alive")]
        assert alive, "No hare was there any more, so this shows nothing."
        # Whoever works at a bed bends over it from the path.
        assert not trod, f"They walk over the beds: {trod}"
        print(f"PASS {len(alive)} hares never got between the beds, and nobody walked over them", flush=True)
        for c in s.host(f"find {area} chest-"):
            for kind in EATEN[1:]:
                s.host(f"take {c} {kind}")
        s.host(f"ripen {area} no")
        s.host("fed 50")
        s.do("time set 17", "time set")
        ate = set()

        def eats():
            s.host(f"calm {x},{z} 100")
            ate.update(n for n, a in look().items() if re.search("Eating .*(turnip|carrot|onion|parsnip|cabbage)", a))
            return len(ate) >= 2
        wait(eats, 900, "somebody to eat vegetables", .5)
        print(f"PASS in the evening {sorted(ate)} eat vegetables from their garden", flush=True)
        s.do("time set 8", "time set")
        bread(32)
        # Winter. The beds lie open, and there are seeds.
        s.do("time setmonth jan", "")
        s.do("time set 9", "time set")
        lines, end = len(s.text().splitlines()), time.monotonic() + 120
        had, open_beds = sum(goods("seeds-").values()), len(beds()) - len(grew())
        assert had > 4 and open_beds > 4, f"{had} seeds and {open_beds} open beds. Nobody could sow anyway."
        while time.monotonic() < end:
            bad = [f"{n}: {a}" for n, a in fed().items() if a.startswith("Working in the garden")]
            assert not bad, bad
            time.sleep(1)
        more = [line for line in s.text().splitlines()[lines:] if "HOST|" not in line and re.search("illage.*(garden|sow|seed)", line)]
        assert sum(goods("seeds-").values()) >= had and len(more) < 5, (had, goods("seeds-"), more[:10])
        print(f"PASS in winter nobody sows, with {had} seeds and {open_beds} open beds. The log has {len(more)} lines about it in two minutes", flush=True)

        # In spring it begins again.
        s.do("time setmonth may", "")
        s.do("time set 8", "time set")

        def resown():
            fed()
            now = {k: v for k, v in grew().items() if v < 5}
            return now if len(now) >= min(had - 4, open_beds) / 2 else None
        again = wait(resown, 1500, "the beds to be sown again in spring", 2)
        print(f"PASS in spring {len(again)} beds are sown again: {sorted(crops().values())}. Seeds left: {goods('seeds-')}", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit("Give the folder that holds SocietySim.Cli.dll and a saved world.")
    main(Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve())
