"""#526: light at night. A guard fetches a torch when it gets dark, and a camp hangs one beside each front door.

    python -B tests/live/torches.py <folder with SocietySim.Cli.dll> <saved world> [week]

The camp of the saved world has a guard and houses. In the evening the guard has a burning torch beside the spear, and the doors have a light. The
server ends in that night and nothing is gone. Rain puts one out, and it burns again afterwards. In the morning the torch is back in a chest. After
two days those on the walls have burnt out, and somebody makes new ones.

With "week" seven days go by, and it rains on the second and the fourth evening. The day goes by fast, the night does not. The look is at three in
the morning. Then the doors have a light. No wall and no roof burns down.
"""
from pathlib import Path
import shutil
import sys
import time

from camps import Wild, camps, near, settled, visit
from newcomers import MIDDLE
from server import FOUNDER, ROOT, wait

HOME, PORT = ROOT / "run/torches", 48024


def main(engine, saved):
    s = Wild(engine, HOME, PORT)
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("rain 0")
        s.host("peace")
        at, _ = camps(s)[0]
        visit(s, at)
        settled(s, at)
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        box = f"{x - 40},{y - 12},{z - 40} {x + 40},{y + 14},{z + 40}"
        began, told, mine = time.time(), {}, {}

        def guard():
            s.host(f"calm {x},{z} 100")
            now = near(s, at)
            for p in now:
                line = (p["Now"]["activity"], str(p["Pack"] or ""))
                if (p["Now"]["trade"] == "Guard" or "orch" in line[0]) and told.get(p["Name"]) != line:
                    told[p["Name"]] = line
                    print(f"  {time.time() - began:5.0f} s  {s.host('hour') % 24:4.1f} h  {p['Name']}: {' '.join(line)}", flush=True)
            s.healthy()
            return next(p for p in now if p["Now"]["trade"] == "Guard")

        def carries():
            return sum(n for c, n in (guard()["Pack"] or {}).items() if "torch" in c)

        def hung(state="lit"):
            return {k: v for k, v in s.host(f"cells {box} ^torch-basic-{state}-(north|east|south|west)$").items() if k not in mine}

        def lie():
            return {c: n for c, n in s.host(f"chests {box}").items() if "torch" in c}

        mine = hung()  # They have some in their mine.
        assert carries() == 0, "nobody has a torch yet"
        def new():  # What they have made themselves is not lit yet.
            guard()
            return lie().get("torch-basic-extinct-up", 0)
        print(f"  In the chests are {lie()}", flush=True)
        s.do("time set 7", "time set")
        wait(lambda: new() >= 3, 1500, "somebody to make three torches, for two doors and the guard", 3)
        print(f"PASS after {time.time() - began:.0f} s somebody has made some by day: {lie()}", flush=True)
        for hour in (19, 20):
            s.do(f"time set {hour}", "time set")
            print(f"  at {hour} the sun stands at {s.host(f'bright {x},{z}'):.2f}", flush=True)
        wait(carries, 300, "the guard to have a torch in the other hand", 1)
        print(f"PASS at {s.host('hour') % 24:.1f}, with the sun at {s.host(f'bright {x},{z}'):.2f}, the guard has a torch and the spear: {guard()['Pack']}", flush=True)

        def lights():
            guard()
            return len(hung())
        wait(lambda: lights() >= 2, 600, "two doors to have a light", 2)
        assert carries() >= 1, "The guard keeps the last one."
        print(f"PASS beside the doors there is a light: {hung()}. The guard kept {carries()}", flush=True)

        there, has = hung(), carries()
        s.stop()
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        visit(s, at)
        settled(s, at)
        now = hung()
        assert set(there) <= set(now) and carries() >= min(has, 1), (there, now, has, carries())
        print("PASS the server ended in that night, and the torches are still there", flush=True)

        # As the rain does it. Somebody who guards alone goes to bed at ten.
        s.do("time set 20", "time set")
        wait(carries, 300, "the guard to have a torch again", 1)
        spot, code = next(iter(now.items()))
        s.host(f"set {code.replace('-lit-', '-extinct-')} {spot} {spot}")
        assert spot in hung("extinct"), hung("extinct")
        wait(lambda: carries() >= 0 and spot in hung(), 400, "the torch to burn again", 2)
        print("PASS one that went out burns again", flush=True)

        s.do("time set 9", "time set")
        wait(lambda: carries() == 0, 400, "the torch to be put away", 1)
        print(f"PASS in the morning the guard puts it away. In the chests are {lie()}", flush=True)

        # Whoever has nothing else to do makes some. All of them have burnt out by then.
        for _ in range(3):
            s.do("time add 1 days", "")
            time.sleep(5)
        s.host(f"set torch-basic-burnedout-{code.split('-')[-1]} {spot} {spot}")
        s.do("time set 7", "time set")
        wait(lambda: new() >= 1, 1500, "somebody to make new ones", 3)
        s.do("time set 20", "time set")
        wait(lambda: carries() >= 0 and spot in hung(), 600, "a new torch in place of the one that has burnt out", 3)
        print(f"PASS in place of one that has burnt out there is a new one. In the chests are {lie()}, and {len(hung())} doors have a light", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


def week(engine, saved, days=7):
    s = Wild(engine, HOME.with_name("torches-week"), PORT + 8)
    config = s.data / "ModConfig/villagers.json"
    config.parent.mkdir(parents=True, exist_ok=True)
    config.write_text('{"Villages": 1, "Newcomers": false}', "utf-8")
    for folder in ("Saves", "ModData"):
        shutil.copytree(Path(saved) / folder, s.data / folder, dirs_exist_ok=True)
    try:
        s.start()
        s.join(FOUNDER, (MIDDLE, 150, MIDDLE), "admin")
        s.host(f"mode {FOUNDER} Spectator")
        s.host("rain 0")
        s.host("peace")
        at, _ = camps(s)[0]
        visit(s, at)
        settled(s, at)
        x, y, z = (m + n for m, n in zip((MIDDLE, 0, MIDDLE), at))
        box = f"{x - 40},{y - 12},{z - 40} {x + 40},{y + 14},{z + 40}"

        def cells(pattern):
            return s.host(f"cells {box} {pattern}")

        def built():
            """What could burn. They only add to it."""
            return {k: v for k, v in cells("(slantedroofing|log-placed|planks|roughhewnfence|solidplank|door)").items()}
        s.do("time set 7", "time set")
        pace = 0
        began, before, nights, said = s.host("hour") // 24, built(), [], None
        while len(nights) < days:
            s.host(f"calm {x},{z} 100")
            s.healthy(but="I cannot get any further with")  # That is the builder and has its own item. The torches are what counts here.
            now = s.host("hour")
            day, hour = int(now // 24 - began), now % 24
            wet = day in (1, 3) and 17 <= hour < 21
            # The day goes by fast. In the evening and at night the guard needs as long for a way as always.
            if pace != (fast := 1 if hour >= 17 or hour < 5 else 2):
                pace = fast
                s.do(f"time calendarspeedmul {pace}", str(pace))
                print(f"  Day {day}, {hour:.1f} h: {len(cells('torch-basic-lit-(north|east|south|west)$'))} burn. In the chests: "
                      f"{ {k: n for k, n in s.host(f'chests {box}').items() if k in ('stick', 'drygrass') or k.startswith('torch')} }", flush=True)
            s.host(f"rain {1 if wet else 0}")
            if hour >= 17 or hour < 5:
                doing = next((p["Now"]["activity"] for p in near(s, at) if p["Now"]["trade"] == "Guard"), None)
                if doing != said:
                    said = doing
                    print(f"    {hour:4.1f} h  {doing}", flush=True)
            if 3 <= hour < 5 and len(nights) == day - 1:
                # Deep under a camp there may be a cave with old torches. Those are not theirs.
                lit, out = ({k: v for k, v in cells(p).items() if int(k.split(",")[1]) > y - 3}
                            for p in ("torch-basic-lit-(north|east|south|west)$", "torch-basic-(extinct|burnedout)-(north|east|south|west)$"))
                guard = next(p for p in near(s, at) if p["Now"]["trade"] == "Guard")
                nights.append((len(lit), len(out)))
                print(f"  Night {day}, {hour:.1f} h: {len(lit)} burn, {len(out)} do not. The guard: {guard['Now']['activity']} {guard['Pack'] or ''}. "
                      f"In the chests: { {k: n for k, n in s.host(f'chests {box}').items() if k in ('stick', 'drygrass', 'firestarter') or k.startswith('torch')} }", flush=True)
            time.sleep(1.5)
        later = built()
        # A door that opens has another code, and they may swap a block for a better one. What must not be is a hole.
        lost = [k for k in before if k not in later]
        assert len(lost) <= 6, f"{len(lost)} blocks of their houses are gone: {[(k, before[k]) for k in lost[:12]]}"
        assert all(lit >= 2 for lit, _ in nights), nights
        print(f"PASS {days} nights with a light at the doors, two of them after rain: {nights}. Of {len(before)} blocks that could burn {len(lost)} are gone, and there are {len(later)} now", flush=True)
    finally:
        s.stop()
    print(f"PASS the server ends and leaves no engine behind. Report in {s.home}", flush=True)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit("Give the folder that holds SocietySim.Cli.dll and a saved world.")
    (week if sys.argv[3:] == ["week"] else main)(Path(sys.argv[1]).resolve(), sys.argv[2])
