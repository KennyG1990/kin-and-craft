"""Live trial: what a village needs from the land is found in winter, too (#928, #929).

    python -B tests/live/frost.py <folder with SocietySim.Cli.dll>

It is January, snow lies on the ground, and all water has ice on it, a pond close by and the lake at the edge of the village. A baker has flour, firewood and an empty bucket in the chest beside
the oven, which stands nearer to the middle of the village than any other one (#943). They break the ice, fill the bucket and bake. A potter finds clay below the snow and brings it home. Nobody
gives an order.
"""
from collections import Counter
from pathlib import Path
import sys
import time

from newcomers import World
from ownvillage import hiring
from server import FOUNDER, ROOT, spot, wait

HOME, PORT = ROOT / "run/frost", 48288


def main(engine):
    s = World(engine, HOME, PORT)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0, "Newcomers": false, "Children": false}', "utf-8")
    try:
        s.start()
        uneven, (x, y, z) = s.meadow()
        print(f"A meadow at {x}, {y}, {z}, {uneven:.1f} blocks uneven", flush=True)
        ground = lambda i, j: s.host(f"lay {i},{j} 0 1")[0][0] + 1  # noqa: E731
        s.join(FOUNDER, (x, y, z), "admin")
        s.host(f"mode {FOUNDER} Survival")
        s.do("time setmonth jan", "")
        s.do("time set 9", "time set")
        s.do("time calendarspeedmul 0.5", "0.5")
        s.host("rain 0")

        def put(code, i, j):
            at = i, ground(i, j), j
            s.host(f"set game:{code} {spot(at)} {spot(at)}")
            return at
        put("clayoven-north", x - 6, z - 6)
        supply, store = put("chest-south", x - 3, z - 9), put("chest-south", x - 9, z - 9)
        shared = put("chest-south", x + 5, z - 9)  # For what everybody finds. There is enough of everything else in it, so they go for clay.
        s.host(f"fill {spot(shared)} flint:32 stick:64 stone-sandstone:128")
        s.host(f"fill {spot(supply)} woodbucket:1 flour-spelt:8 firewood:16 firestarter:1")
        # A pond of five times five blocks with ice on it, and as much clay on the other side.
        a, h, b = x - 16, ground(x - 14, z + 2) - 1, z
        s.host(f"set game:air {a},{h + 1},{b} {a + 4},{h + 4},{b + 4}")
        s.host(f"set game:water-still-7 {a},{h - 1},{b} {a + 4},{h - 1},{b + 4}")
        ice = f"set game:lakeice {a},{h},{b} {a + 4},{h},{b + 4}"
        s.host(ice)
        clay = []
        for i in range(x + 16, x + 21):
            for j in range(z, z + 5):
                top = ground(i, j) - 1
                s.host(f"set game:air {i},{top + 1},{j} {i},{top + 3},{j}")
                s.host(f"set game:rawclay-blue-none {i},{top},{j} {i},{top},{j}")
                clay.append((i, top + 1, j))
        area = f"{x - 48},{y - 12},{z - 48} {x + 48},{y + 16},{z + 48}"
        fell = s.host(f"snow {x},{z} 28")
        white = [c for c in clay if s.host(f"cells {spot(c)} {spot(c)} snowlayer")]
        assert len(white) == len(clay), f"Snow lies on {len(white)} of {len(clay)} blocks of clay"

        def unfrozen():
            """Where water lies open."""
            wet, frozen = ({tuple(map(int, c.split(","))) for c in s.host(f"find {area} {kind}")} for kind in ("water-", "lakeice"))
            return [(i, k, j) for i, k, j in wet if (i, k + 1, j) not in wet | frozen]

        def freeze():
            """Ice on all water that has none yet. The game takes days for that. How many blocks it was."""
            bare, rows = unfrozen(), {}
            for i, k, j in bare:
                rows.setdefault((k, j), []).append(i)
            for (k, j), row in rows.items():
                row.sort()
                while row:
                    n = next((n for n in range(1, len(row)) if row[n] != row[0] + n), len(row))
                    s.host(f"set game:lakeice {row[0]},{k},{j} {row[n - 1]},{k},{j}")
                    row = row[n:]
            return len(bare)
        lake = left = freeze()
        for _ in range(5):  # What flows away from under the first ice.
            time.sleep(1)
            if not (left := freeze()):
                break
        assert not left, f"{left} blocks of water do not stay below the ice"
        print(f"  {lake} blocks of a lake are frozen as well", flush=True)
        print(f"  Snow lies on {fell} blocks, also on the clay, and the pond is frozen", flush=True)
        # Now they come. Whoever is there earlier digs clay before the snow falls, or fills the bucket before the lake freezes.
        s.do("villagepact found Dale", "Founded Dale.")
        s.do("villagepact newcomer off", "Nobody new comes to Dale.")
        hire = hiring(s, x, z, ground)
        baker = hire("otto", "baker", (x, ground(x, z + 6), z + 6))
        potter = hire("tala", "potter", (x + 3, ground(x + 3, z + 6), z + 6))
        s.host(f"move {FOUNDER} {x + 1},{ground(x + 1, z + 12) + 1},{z + 12}", 60)
        began, told, seen = time.monotonic(), {}, {}
        clock = lambda: f"{time.monotonic() - began:.0f} s"  # noqa: E731

        def goods():
            """In all chests and packs."""
            lie = Counter(s.host(f"chests {area}"))
            for p in s.host("people"):
                lie.update(p["Pack"] or {})
            return lie

        def look():
            s.healthy()
            for p in s.host("people"):
                if p["Id"] == baker:
                    where = p["X"], p["Z"]
                now = p["Now"]["activity"] or "", p["Now"]["lacking"] or ""
                if told.get(p["Id"]) != now:
                    told[p["Id"]] = now
                    print(f"  {clock():>6}  {p['Name']}: {now[0]}" + (f" ({now[1]})" if now[1] and now[1] != now[0] else "") + f" {p['Pack'] or ''}", flush=True)
                if p["Id"] == baker and now[0].startswith(("Getting 1 bucket", "Fetching water")) and "water" not in seen:  # What they lack has these words in it, too.
                    seen["water"] = clock()
                    print(f"PASS after {clock()} the baker works from the filled chest and goes for water", flush=True)
            if "water" not in seen:  # It must not melt before they set out.
                freeze()
            if "water" in seen and "ice" not in seen and (holes := [c for c in unfrozen() if abs(c[0] - where[0]) + abs(c[2] - where[1]) < 8]):  # In the pond or in the lake. It was all below ice when they set out.
                seen["ice"] = clock()
                print(f"PASS after {clock()} the ice is gone where the baker was: {holes[:3]}", flush=True)
            if "ice" in seen and "bucket" not in seen and (full := [v for v in s.host(f"holds {spot(supply)}") if v["What"] == "waterportion"]):
                seen["bucket"] = clock()
                print(f"PASS after {clock()} the bucket in the chest holds {full[0]['Litres']} litres of water", flush=True)
            if "clay" not in seen and (dug := goods()["clay-blue"]):
                seen["clay"] = clock()
                print(f"PASS after {clock()} the potter has dug up {dug} clay below the snow", flush=True)
            if "bread" not in seen and (bread := goods()["bread-spelt-perfect"]):
                seen["bread"] = clock()
                print(f"PASS after {clock()} the water made {bread} loaves of bread", flush=True)
            return {"ice", "bucket", "clay", "bread"} <= set(seen)
        try:
            wait(look, 900, "clay and bread", 1)
        except TimeoutError:
            raise AssertionError(f"FAIL after {clock()} only {seen}. The baker: {told.get(baker)}. The potter: {told.get(potter)}") from None
        assert s.host(f"chest {spot(supply)}").get("woodbucket") == 1, s.host(f"chest {spot(supply)}")
        print("PASS the bucket is back in its chest", flush=True)
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())
