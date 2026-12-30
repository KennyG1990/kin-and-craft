"""#529: a community grows to twenty people, a piece at a time.

    python -B tests/live/grow.py <engine folder> <folder of the world> [<minutes> [<people> [<how many times as fast>]]]

It goes on from the world in that folder for so many minutes, 25 without a number. Then it puts the world back there, and the next call goes on where this one has ended. So nobody else waits for hours.
When something goes wrong the folder stays as it was, and the world that shows the fault lies in run/grow.

Timber and grass for the houses lie with the wood cutter, there is always some bread, and somebody comes for every free bed. Everything else they do themselves. It passes when nobody is gone, everybody has a
bed of their own, no land is lost, and they have got further: more people, something finished, or fewer parts missing.
"""
from collections import Counter
from pathlib import Path
import json
import shutil
import sys
import time

from bigger import ORDER
from camps import near
from server import FOUNDER, ROOT, wait
from walls import trunk_of
from works import Site

HOME, PORT, BREAD = ROOT / "run/grow", 48264, "bread-spelt-perfect"
IDLE = "Strolling", "Resting", "Visiting", "Greeting", "Watching", "Chatting", "Sitting", "Waiting"


def keep(data, folder):
    """The world as it is now, in place of the one that they began with."""
    fresh = folder.with_name(folder.name + "-next")
    shutil.rmtree(fresh, ignore_errors=True)
    for part in ("Saves", "ModData"):
        shutil.copytree(data / part, fresh / part)
    for part in ("Saves", "ModData"):
        shutil.rmtree(folder / part)
        (fresh / part).rename(folder / part)
    fresh.rmdir()


def main(engine, folder, minutes=25, people=20, speed=1):
    folder = Path(folder).resolve()
    assert (folder / "Saves").is_dir() and (folder / "ModData").is_dir(), f"No world in {folder}"
    c = Site(engine, folder, HOME, PORT, True)
    (c.s.data / "ModConfig/villagers.json").write_text('{"Villages": 1, "MostVillagers": 40, "Children": false}', "utf-8")
    s = c.s
    try:
        c.begin()
        s.host(f"fast {speed}")
        lives = lambda: [p for p in near(s, c.at) if p["Village"]]  # noqa: E731
        first = {p["Id"]: p["Name"] for p in lives()}
        some = next(iter(first))
        s.host(f"manages {FOUNDER} {some}")

        def plots():
            kept = s.host(f"estate {FOUNDER} {some} {json.dumps({})}")["Reply"]
            return set(zip(kept["Plots"][::2], kept["Plots"][1::2])), kept["Due"]
        works = lambda: {b["Id"]: (b["Pattern"] or b["Plan"], b["Left"]) for b in s.host("works")}  # noqa: E731
        had, begun = plots()[0], works()
        print(f"  {len(first)} people on {len(had)} plots of land. They work at: {', '.join(f'{plan} ({left} parts)' for plan, left in begun.values()) or 'nothing'}", flush=True)
        larder = trunk_of(folder, (c.x, c.y, c.z), "Heap")
        told, called, fed, busy, looks, done, least = len(first), 0, 0, Counter(), Counter(), [], {k: left for k, (_, left) in begun.items()}
        known, end = dict(begun), time.time() + 60 * float(minutes)
        while time.time() < end and told < int(people):
            c.look()
            here, now = near(s, c.at), works()
            home = [p for p in here if p["Village"]]
            for k, (plan, left) in now.items():
                if k not in known:
                    print(f"  {c.since():>5} s  They begin: {plan}, {left} parts", flush=True)
                least.setdefault(k, left)
            for k in [k for k in known if k not in now]:
                done.append(known[k][0])
                print(f"  {c.since():>5} s  Nobody works at this any more: {known[k][0]}, {known[k][1]} parts were missing", flush=True)
            known = now
            for p in home:
                looks[p["Name"]] += 1
                busy[p["Name"]] += not (p["Now"]["activity"] or "").startswith(IDLE)
            if time.time() - fed > 60:
                fed = time.time()
                if s.host(f"chest {larder}").get(BREAD, 0) < 48 and (free := s.host(f"stuff {larder} 99 {BREAD}:32")) > 2:  # With 99 nothing goes in, and it says how many places are free.
                    s.host(f"stuff {larder} {free - 2} {BREAD}:32")
            if len(home) != told:
                told = len(home)
                print(f"  {c.since():>5} s  {told} people live there: {', '.join(sorted(p['Name'] + ' ' + p['Now']['trade'].lower() for p in home))}", flush=True)
            state = s.host("arrivals")[0]
            if state["Goal"] == "guest" and not state["Waiting"] and len(here) == len(home) and time.time() - called > 60 / float(speed) and end - time.time() > 180:
                called = time.time()
                print(f"  {c.since():>5} s  There is a free bed. {s.host(f'call {ORDER[len(home) % len(ORDER)]} {c.x},{c.z}')} comes", flush=True)
            time.sleep(5)
        try:  # Nobody is left on the way for the next piece.
            wait(lambda: all(p["Village"] and p["Home"] for p in near(s, c.at)), 180, "everybody to have a bed", 3)
        except TimeoutError:
            print("  Somebody is still on the way", flush=True)
        print(f"  The clock ran {s.host('fast 1')['Went']} times as fast", flush=True)
        s.host("pace start")
        time.sleep(30)
        pace = s.host("pace stop")
        home, (land, due), now = lives(), plots(), works()
        beds = [p["Home"] for p in home]
        s.healthy()
        gone = {i: n for i, n in first.items() if i not in {p["Id"] for p in home}}
        assert not gone, f"Gone: {sorted(gone.values())}"
        assert all(beds) and len(set(beds)) == len(beds), f"Not everybody has a bed of their own: {[(p['Name'], p['Home']) for p in home]}"
        assert had <= land, f"They lost land: {had - land}"
        assert len(land) >= due, f"{len(home)} people should have {due} plots, and have {len(land)}"
        further = [k for k, (_, left) in now.items() if left < least.get(k, left)]
        assert len(home) > len(first) or done or further, f"Nothing got any further in {minutes} minutes: {now}"
        print("  At work: " + ", ".join(f"{n} {100 * busy[n] // looks[n]}%" for n in sorted(looks)), flush=True)
        print(f"  Pace of the server: {pace}", flush=True)
        print(f"PASS from {len(first)} to {len(home)} people in {minutes} minutes, on {len(land)} plots. Finished: {', '.join(done) or 'nothing'}. Still at work: {', '.join(f'{plan} ({left} parts)' for plan, left in now.values()) or 'nothing'}", flush=True)
    finally:
        s.stop()
    keep(s.data, folder)
    print("PASS the server has ended, and the world lies ready for the next piece", flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (3, 4, 5, 6):
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])
