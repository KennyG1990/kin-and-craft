"""Live trial: whoever is shot by a bowtorn gets out of its reach (#933).

    python -B tests/live/shot.py <folder with SocietySim.Cli.dll>

Somebody sleeps under the open sky at night, and a bowtorn comes to 22 blocks. It shoots from up to 29 and walks after them. What they do, where, how far away it is and how they are is written
down for three minutes.
It passes when they live, and nothing hits them any more once they had half a minute to get away. When the bowtorn leaves the world by itself, a minute after its first hit is enough.
"""
from pathlib import Path
import sys
import time

from newcomers import World
from ownvillage import hiring
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/shot", 48300
LASTS, GRACE = 180, 30


def main(engine):
    s = World(engine, HOME, PORT)
    (s.data / "ModConfig/villagers.json").write_text('{"Villages": 0, "Newcomers": false, "Children": false}', "utf-8")
    try:
        s.start()
        uneven, (x, y, z) = s.meadow()
        print(f"A meadow at {x}, {y}, {z}, {uneven:.1f} blocks uneven", flush=True)
        ground = lambda i, j: s.host(f"lay {i},{j} 0 1")[0][0] + 1  # noqa: E731
        s.join(FOUNDER, (x, y, z), "admin")
        s.do("time set 23", "time set")
        s.do("time calendarspeedmul 0.2", "0.2")
        s.host("rain 0")
        s.do("villagepact found Dale", "Founded Dale.")
        s.do("villagepact newcomer off", "Nobody new comes to Dale.")
        thea = hiring(s, x, z, ground)("thea", "builder", (x, ground(x, z + 6), z + 6))
        s.host(f"mode {FOUNDER} Spectator")
        s.host(f"move {FOUNDER} {x},{ground(x, z) + 12},{z}", 60)
        who = lambda: next(iter(p for p in s.host("people") if p["Id"] == thea), None)  # noqa: E731
        # Always the same person: one who walks slowly, which is the hardest case, and goes to bed at ten. A night owl would be up until one.
        s.host(f"nature {thea} slow")
        said = []

        def asleep():
            if (now := (p := who())["Now"]["activity"] or "Nothing") not in said[-1:]:
                said.append(now)
                print(f"  Before it comes: {now} ({p['Who'].split(' ', 1)[-1]})", flush=True)
            return "Sleeping" in now
        try:
            wait(asleep, 180, "somebody asleep", 1)
        except TimeoutError:
            raise AssertionError(f"FAIL nobody sleeps, so nothing is shown. {who()['Now']} Within 40 blocks: {s.host(f'about {x},{z} 40')}") from None
        i, j = x, z - 16
        foe = s.host(f"spawn bowtorn-surface {i},{ground(i, j)},{j} awake")
        began, last, had, hits = time.monotonic(), None, None, []
        print("  A bowtorn stands 22 blocks from the bed", flush=True)
        while time.monotonic() - began < LASTS:
            now, me, it = time.monotonic() - began, s.host(f"there {thea}"), s.host(f"there {foe}")
            p = who()
            assert p and me and me["Alive"], f"FAIL after {now:.0f} s they are dead. Hits: {hits}"
            if not (it and it["Alive"]):
                assert hits and now > hits[0] + 2 * GRACE, f"FAIL after {now:.0f} s the bowtorn is gone, so nothing is shown. Hits: {hits}"
                print(f"  {now:4.0f} s  The bowtorn is gone", flush=True)
                break
            off = sum((me[k] - it[k]) ** 2 for k in "XYZ") ** .5
            if had is not None and me["Health"] < had - .2:
                hits.append(round(now))
                print(f"  {now:4.0f} s  hit, {me['Health']:.1f} left, {off:.0f} blocks away", flush=True)
            had = me["Health"]
            spot = f"{me['X'] - x:.0f}, {me['Z'] - z:.0f} from the middle, it at {it['X'] - x:.0f}, {it['Z'] - z:.0f}"
            if p["Now"]["activity"] != last:
                last = p["Now"]["activity"]
                print(f"  {now:4.0f} s  {last or 'Nothing'}, {off:.0f} blocks away, {spot}", flush=True)
            s.healthy()
            time.sleep(1)
        assert hits, "FAIL The bowtorn never hit them, so nothing is shown"
        late = [h for h in hits if h > hits[0] + GRACE]
        assert not late, f"FAIL They were hit again after {late} s, and first after {hits[0]} s"
        print(f"PASS after the first hit at {hits[0]} s nothing hit them any more from {GRACE} s later on: {hits}", flush=True)
        s.host(f"gone {foe}")
        wait(lambda: "Sleeping" in (who()["Now"]["activity"] or ""), 120, "them to go back to bed when it is gone", 1)
        print("PASS once it is gone they are in bed again", flush=True)
    finally:
        s.stop()
    print("PASS the server ends and leaves no engine behind", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve())
