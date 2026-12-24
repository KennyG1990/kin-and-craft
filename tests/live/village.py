"""Live trial: seven villagers with six trades live and work in one village at the same time.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/village.py run/local-01/engine
    python -B tests/live/village.py run/local-01/engine 3    # three times as many, up to 9
    python -B tests/live/village.py run/local-01/engine 1 7  # in winter, with seven layers of snow

Everyone gets a bed and a workplace of their own, and stays. Nobody gets an order. They see for themselves what is
missing, make one thing each and stop. Every product must lie in the store of the villager who made it, and every
workplace must be the same afterwards. The potter sleeps while the kiln burns. The report says who had to wait, and how
often the server could not keep up.
"""
from itertools import cycle
import json
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait
from smith import PERSON as BERA
from timber import arrive, join, resident
from trades import TRADES, chest, regain

SMITH = (BERA, "smith", "Smithing", "hammer", "Copper hammer ordered.", {"hammer-copper": 1})
CROWD = ["cook", "baker", "glass", "potter", "arborist", "smith", "smith"]
STATIONS = {"glass": (512056, 512030), "potter": (512066, 512008)}  # As in Site.cs.
QUARTERS = [(0, 0), (-34, 0), (34, 0), (0, 32), (-34, 32), (34, 32), (0, -32), (-34, -32), (34, -32)]
OTHERS = (512057, 3, 512011), (512057, 3, 512019), (512057, 3, 512027), (512067, 3, 512005)


def places(s):
    """Each line of the list of workplaces, with where each thing in it stands."""
    lines = s.command("villagepact workplace", "").split("\n")
    return {line: {name: (512000 + int(x), int(y), 512000 + int(z)) for name, x, y, z in
                   re.findall(r"([a-z][a-z ]*) at (-?\d+), (-?\d+), (-?\d+)", line)} for line in lines if ": " in line}


def hire(s, beds):
    """Everyone comes, gets a bed and agrees to work. For each bed: its head, where the player stands, and where
    the villager appears. Returns who they are."""
    crowd = []
    for trade, (bed, stand, spot) in zip(cycle(CROWD), beds):
        code, agreement, label, word, said, products = SMITH if trade == "smith" else TRADES[trade][:6]
        who = arrive(s, code, spot[0], spot[2], spot[1])
        if not crowd:
            s.command("villagepact found Trial", "Founded Trial.")
            s.command("villagepact newcomer off", "Nobody new comes to Trial.")  # Everybody here is part of the trial.
            s.command("villagepact keep 0", "The village keeps: arborist 0, baker 0")
        join(s, who, agreement.split()[0] + " stay", label, bed, stand)
        crowd.append(dict(trade=trade, who=who, label=label, word=word, said=said, products=products, steps=[], waits=0))
    return crowd


def settled(s, crowd):
    """Everyone has a workplace, and nothing in it belongs to two of them. Returns the workplaces."""
    wait(lambda: len(places(s)) == len(crowd), 20, "everyone to get a workplace")
    home = places(s)
    spots = [spot for line in home.values() for spot in line.values()]
    assert len(set(spots)) == len(spots), home
    print(f"PASS {len(crowd)} villagers have {len(home)} workplaces, and share nothing", flush=True)
    return home


def overgrow(s, home):
    """Grass grows in every kiln pit and beside it, where it could burn (#264)."""
    for x, y, z in (spot["kiln pit"] for spot in home.values() if "kiln pit" in spot):
        for at in (x, y, z), (x + 1, y + 1, z), (x, y + 1, z + 1):
            s.command("testsite block:%d,%d,%d,tallgrass-medium-free" % at, "Was air")


def begin(s, crowd):
    """From now on the village wants one of everything. Nobody is told to make it."""
    s.command("weather setprecip 0", "")  # In the rain the smiths wait, as weather.py shows.
    s.command("time calendarspeedmul 1", "")
    assert not any(resident(s, one["who"])[1].get("orders") for one in crowd)
    s.command("villagepact keep 1", "The village keeps: arborist 1, baker 1")


def work(s, crowd, minutes=25):
    """Waits until everyone is done. Returns how many worked at the same moment."""
    busy, most, fast = list(crowd), 0, False

    def finished():
        nonlocal fast, most
        working = 0
        for one in list(busy):
            now = resident(s, one["who"])[1]
            step = [now.get(k) for k in ("activity", "job", "result")]
            if not one["steps"] or one["steps"][-1] != step:
                if step[1] == "blocked" and (not one["steps"] or one["steps"][-1][1] != "blocked"):
                    one["waits"] += 1
                    print(f"  {one['trade']} {one['who'][1]} has to wait:", step, flush=True)
                one["steps"].append(step)
            if step[1:] == ["done", "deposit completed"] and not now.get("unsettled"):
                busy.remove(one)
                print(f"  {one['trade']} {one['who'][1]} is done. {len(busy)} still at work", flush=True)
            elif "h left" not in step[0] and step[0] != "Sleeping":
                working += 1
        most = max(most, working)
        # Kilns burn for most of a day, and a night is long too.
        if (bool(busy) and not working) != fast:
            fast = not fast
            s.command(f"time calendarspeedmul {8 if fast else 1}", "")
        return not busy
    try:
        wait(finished, minutes * 60, "everyone to finish")
    except Exception:
        for one in busy:
            print(f"  {one['trade']} {one['who'][1]} did not finish:", one["steps"][-3:], flush=True)
        raise
    finally:
        s.photo("village")
    return most


def delivered(s, crowd, home):
    """Every product lies in the store of the villager who made it."""
    for line, spot in home.items():
        one = next(one for one in crowd if f"({one['label'].lower()})" in line)
        made = {}
        for name, count in chest(s, spot["store chest"]).values():
            made[name] = made.get(name, 0) + count
        if one["trade"] == "arborist":  # Every natural tree is different, and they split logs for the others.
            assert any(name.startswith("log-placed-") or name == "firewood" for name in made), (line, made)
        else:
            assert all(made.get(name) == count for name, count in one["products"].items()), (line, made)
        strange = [name for name in made if any(name in other["products"] and name not in one["products"] for other in crowd)]
        assert not strange, (line, made)


def enough(s, crowd):
    done = {f"{one['trade']} {one['who'][1]}": int(resident(s, one["who"])[1]["orders"]) for one in crowd}
    assert set(done.values()) == {1}, done
    print("PASS everyone found their own work and stopped when there was enough", flush=True)


def main(simulation, quarters=1, snow=0):
    began = time.monotonic()
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((512066.5, 3, 512021), (512066.5, 3, 512018.5))
        s.command(f"testsite village:{quarters}", "Site ready.")
        beds = [(512060 + 2 * n + east, 3, 512021 + south) for east, south in QUARTERS[:quarters] for n in range(len(CROWD))]
        crowd = hire(s, [(at, (at[0] + .5, 3, at[2] - 2.5), (at[0] + .5, 3, at[2] - 4.5)) for at in beds])
        home = settled(s, crowd)
        s.command("testsite path:512056,512017,512076,512017", "Paths 21")  # Nobody loses their way because there is one.
        s.command("testsite path:512058,512006,512058,512032", "Paths 47")
        overgrow(s, home)
        if snow:  # #265. It falls again and again, also where they pulled it out.
            s.command("time setmonth jan", "")
            s.command("time set 12", "")
            s.command(f"testsite snow:512050,512000,512084,512036,{snow}", "Snow ")
        others = [(x + east, y, z + south) for east, south in QUARTERS[:quarters] for x, y, z in OTHERS]
        untouched = [chest(s, at) for at in others]
        begin(s, crowd)
        s.aim((512064.5, 3, 512021), (512068.5, 3, 512019))
        most = work(s, crowd)
        if snow:
            left = int(re.search(r"Snow (\d+)", str(s.command("testsite snow:512050,512000,512084,512036", "Snow ")))[1])
            assert left > 300, left  # Else it has melted, and this was no winter.
            print(f"PASS all of this in {snow} layers of snow, and it still lies on {left} places", flush=True)
        delivered(s, crowd, home)
        assert untouched == [chest(s, at) for at in others]
        assert places(s) == home, (places(s), home)
        print("PASS everyone delivered to their own store and kept their workplace", flush=True)

        enough(s, crowd)

        s.command("time set 12", "")
        s.command("villagepact keep baker 9", "baker 9")  # They fetch firewood from the others, and go on until the flour is gone.
        otto = next(one["who"] for one in crowd if one["trade"] == "baker")
        wait(lambda: "needs" in resident(s, otto)[1].get("activity", ""), 600, "the baker to say what is missing")
        lacks = resident(s, otto)[1]["activity"]
        time.sleep(40)
        said = (s.out / "data/Logs/client-chat.log").read_text("utf-8-sig", errors="replace").count(": " + lacks.rstrip("."))
        assert said == 1, (said, lacks)
        print("PASS the baker wants to make more, and says once what is missing:", lacks, flush=True)

        for one in crowd if quarters == 1 else ():
            if one["trade"] in STATIONS:
                regain(s, one["trade"], one["who"][1], one["label"], STATIONS[one["trade"]])
        s.healthy()
        s.stop()
    log = (s.out / "data/Logs/server-main.log").read_text("utf-8-sig", errors="replace")
    slow = len(re.findall("overloaded", log))
    waits = {f"{one['trade']} {one['who'][1]}": one["waits"] for one in crowd if one["waits"]}
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, workplaces=list(home), crowd=crowd,
        most=most, slow=slow, minutes=round((time.monotonic() - began) / 60, 1)), indent=2), "utf-8")
    print(f"PASS at most {most} worked at the same moment. Had to wait: {waits or 'nobody'}. Server behind {slow} times", flush=True)
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3, 4) or not all(n in list("123456789") for n in sys.argv[2:]):
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe, how many times seven villagers, and how many layers of snow.")
    try:
        main(Path(sys.argv[1]), *map(int, sys.argv[2:]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")
