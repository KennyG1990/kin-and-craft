"""Live trial: a zone that is too small, and what the people say about it (VILLAGE PLAN 3).

    python -B tests/live/zonefull.py <folder with SocietySim.Cli.dll> <saved world>

The saved world has people with houses, a potter among them, and no kiln. All of their land is for homes, and 5 by 5 blocks are for industry. There is clay in a chest, so they want a kiln. They say that the
zone for it is full, and build none. Then the player makes that zone larger, and the whole kiln goes in there.
"""
import json
import shutil
import sys
import time
from pathlib import Path

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait
from zones import cells

HOME, PORT = ROOT / "run/zonefull", 48192
SAYS = "The zone for it is full"


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false, "Children": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    began = time.monotonic()
    since = lambda: f"{time.monotonic() - began:5.0f} s"  # noqa: E731
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        s.host("rain 0")
        s.do("time set 8", "time set")
        at = max(camps(s), key=lambda c: "people" in c[1])[0]
        visit(s, at)
        settled(s, at)
        who = wait(lambda: near(s, at), 180, "the people")[0]["Id"]
        s.host(f"manages {FOUNDER} {who}")
        ask = lambda **what: s.host(f"estate {FOUNDER} {who} {json.dumps(what)}")["Reply"]  # noqa: E731
        name = ask()
        x0, y0, z0 = name["X"], name["Y"], name["Z"]
        kilns = lambda: [p for p in ask()["Places"] if p["Plan"] == "kiln"]  # noqa: E731
        assert not kilns(), "They have a kiln already."
        plots = list(zip(name["Plots"][::2], name["Plots"][1::2]))
        whole = [min(x for x, _ in plots) * 16, min(z for _, z in plots) * 16, max(x for x, _ in plots) * 16 + 15, max(z for _, z in plots) * 16 + 15]

        def draw(kind, box):
            got = ask(What="zone", Kind=kind, Box=box)
            assert not got["Problem"], got["Problem"]
            land = {k: set().union(*(cells(z["Rows"]) for z in got["Zones"] if z["Kind"] == k)) for k in {z["Kind"] for z in got["Zones"]}}
            print(f"  {since()}  {kind}: {box}. Now {({k: len(c) for k, c in land.items()})}", flush=True)
            return land
        draw("homes", whole)
        # Level ground without buildings, and not far from the middle.
        built = set().union(*(cells(p["Rows"]) for p in name["Places"]))
        spots = sorted(((x, z) for x in range(x0 - 40, x0 + 22, 6) for z in range(z0 - 40, z0 + 22, 6)
                        if not {(x + i, z + j) for i in range(-2, 22) for j in range(-2, 22)} & built and all((a >> 4, b >> 4) in plots for a in (x, x + 19) for b in (z, z + 19))),
                       key=lambda p: (p[0] + 10 - x0) ** 2 + (p[1] + 10 - z0) ** 2)
        assert spots, "There is no free land for this."
        x, z = spots[0]
        draw("industry", [x + 7, z + 7, x + 11, z + 11])
        chest = s.host(f"find {x0 - 40},{y0 - 24},{z0 - 40} {x0 + 40},{y0 + 24},{z0 + 40} chest-")
        for c in chest:
            free = s.host(f"stuff {c} 99 clay-blue:16")
            if free > 1 and s.host(f"stuff {c} {free - 1} clay-blue:16") >= 0:
                print(f"  16 clay lie in {c}", flush=True)
                break
        said, told = set(), {}

        def look_at():
            for p in near(s, at):
                now = p["Now"]
                for text in (now["activity"], now.get("lacking"), now.get("builderProblem")):
                    if text and "no good place" in text:
                        if text not in said:
                            print(f"  {since()}  {p['Name']}: {text}", flush=True)
                        said.add(text)
                if told.get(p["Name"]) != now["activity"] and now["trade"] == "Builder":
                    told[p["Name"]] = now["activity"]
                    print(f"  {since()}  {p['Name']}: {now['activity']}", flush=True)
            s.host("fed 80")
            s.healthy()
            return any(SAYS in t and ("kiln" in t or "potter" in t) for t in said)
        wait(look_at, 2400, "them to say that the zone is full", 4)
        assert not kilns(), "A kiln stands outside of its zone."
        print(f"PASS {since()}  they say that the zone for the kiln is full, and plan none", flush=True)
        land = draw("industry", [x, z, x + 19, z + 19])

        def planned():
            look_at()
            return kilns()
        kiln = wait(planned, 2400, "a kiln in the larger zone", 4)[0]
        out = cells(kiln["Rows"]) - land["industry"]
        assert not out, f"{len(out)} blocks of the kiln are outside of the zone."
        print(f"PASS {since()}  with a larger zone they want a kiln, and all of its {len(cells(kiln['Rows']))} blocks lie in there", flush=True)
        others = [(p["Plan"], len(cells(p["Rows"]) & land["industry"])) for p in ask()["Places"] if p["Plan"] != "kiln" and cells(p["Rows"]) & land["industry"]]
        assert not others, others
        s.healthy()
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]).resolve(), sys.argv[2])
