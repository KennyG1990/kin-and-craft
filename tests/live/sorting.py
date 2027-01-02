"""Live trial: a community whose chests hold a bit of everything puts its goods in order, while it goes on living.

    python -B tests/live/sorting.py <engine folder> <saved world> [hours]

Nobody tells them to. Every now and then one of them carries things of one kind to where others of that kind lie. In the end more of what they
have lies with its own kind than before, nothing went back and forth, and they have worked at other things most of the time.
"""
from collections import Counter
from pathlib import Path
import json
import re
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/sorting", 48160


def main(engine, saved, hours=30):
    s = Wild(engine, HOME, PORT)
    (s.data / "ModConfig").mkdir(parents=True, exist_ok=True)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    began, told, trips, busy = time.monotonic(), {}, [], Counter()
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("peace")
        s.host("rain 0")
        s.do("time set 8", "time set")
        at, _ = max(camps(s), key=lambda c: int((re.search(r"(\d+) people", c[1]) or "00")[1]))
        visit(s, at)
        settled(s, at)
        who = wait(lambda: near(s, at), 180, "the people")[0]["Id"]
        first = s.host(f"shelves {who}")
        for kind, names in sorted(first["Things"].items()):
            print(f"  {kind}: {sum(int(n.rsplit(' ', 1)[1]) for n in names)} things of the game, such as {', '.join(names[:12])}", flush=True)
        shared = {c["At"] for c in first["Chests"]}
        x, y, z = MIDDLE + at[0], at[1], MIDDLE + at[2]

        def everything():
            """All chests there, also those of the workshops and in the houses."""
            for c in s.host(f"find {x - 64},{y - 24},{z - 64} {x + 64},{y + 24},{z + 64} chest-"):
                print(f"    {'shared ' if c in shared else ''}{c}, {s.host(f'stuff {c} 99 stick:1')} free: {s.host(f'chest {c}')}", flush=True)
            print(f"    being built: {[(b['Plan'], b['Id'][:4]) for b in s.host('works')]}", flush=True)

        def right(state):
            slots = sum(sum(c["Kinds"].values()) for c in state["Chests"])
            return sum(c["Kinds"][c["Leads"]] for c in state["Chests"] if c["Leads"]) / max(1, slots)

        def tell(state):
            for c in state["Chests"]:
                print(f"    {c['At']}: {json.dumps(c['Kinds'])}, {c['Empty']} empty", flush=True)
        print(f"  {len(shared)} chests for all of them. {100 * right(first):.0f} % of what is in there lies with its own kind", flush=True)
        tell(first)
        everything()
        assert len(shared) > 1 and right(first) < .95, "Nothing here needs any order."

        def look():
            for p in near(s, at):
                now = p["Now"]
                busy["all"] += 1
                order = now.get("order") or {}
                key = json.dumps(p.get("Pack") or {}), now["activity"]
                if "in front of" in now["activity"] or "Waiting" in now["activity"]:
                    busy["waits"] += 1
                if told.get(p["Name"]) != key:
                    told[p["Name"]] = key
                    print(f"  {time.monotonic() - began:5.0f} s  {p['Name']}: {now['activity'][:120]} {p['Pack'] or ''}", flush=True)
            s.healthy()
        end = time.monotonic() + hours * 120  # A day has 48 minutes here.
        seen = time.monotonic()
        while time.monotonic() < end:
            look()
            time.sleep(4)
            if time.monotonic() - seen > 300:
                seen = time.monotonic()
                state = s.host(f"shelves {who}")
                trips.append(right(state))
                print(f"  {time.monotonic() - began:5.0f} s  {100 * trips[-1]:.0f} % lie with their own kind", flush=True)
        last = s.host(f"shelves {who}")
        tell(last)
        shared = {c["At"] for c in last["Chests"]}
        everything()
        print(f"  On the way: {', '.join(f'{100 * t:.0f}' for t in trips)} %. They waited {100 * busy['waits'] / max(1, busy['all']):.1f} % of the time", flush=True)
        assert right(last) > right(first) + .1 or right(last) > .9, (right(first), right(last))
        print(f"PASS {100 * right(first):.0f} % of the goods lay with their own kind, and now {100 * right(last):.0f} % do", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (3, 4):
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]).resolve(), sys.argv[2], *map(float, sys.argv[3:]))
