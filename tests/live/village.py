"""Live trial: seven villagers with six trades live and work in one village at the same time.

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/village.py run/local-01/engine

Everyone gets a bed and a workplace of their own, and lives here for good. Nobody gives an order. The village wants one
of each thing, so everybody must see for themselves what there is to do, do it once, and stop. Every product must lie
in the store of the villager who made it, and every workplace must be the same afterwards. The potter sleeps while the
kiln burns. The report says who had to wait, and how often the server could not keep up.
"""
import json
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait
from smith import PERSON as BERA
from timber import arrive, beside, join, resident
from trades import TRADES, chest, regain

SMITH = (BERA, "smith", "Smithing", "hammer", "Copper hammer ordered.", {"hammer-copper": 1})
CROWD = ["cook", "baker", "glass", "potter", "arborist", "smith", "smith"]
STATIONS = {"glass": (512056, 512030), "potter": (512066, 512008)}  # As in Site.cs.
OTHERS = (512057, 3, 512011), (512057, 3, 512019), (512057, 3, 512027), (512067, 3, 512005)


def places(s):
    """Each line of the list of workplaces, with where each thing in it stands."""
    lines = s.command("villagepact workplace", "").split("\n")
    return {line: {name: (512000 + int(x), int(y), 512000 + int(z)) for name, x, y, z in
                   re.findall(r"([a-z][a-z ]*) at (-?\d+), (-?\d+), (-?\d+)", line)} for line in lines if ": " in line}


def main(simulation):
    began = time.monotonic()
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        s.command("time set 12", "")
        s.command("time calendarspeedmul 0.1", "")
        s.aim((512066.5, 3, 512021), (512066.5, 3, 512018.5))
        s.command("testsite village", "Site ready.")
        crowd = []
        for n, trade in enumerate(CROWD):
            code, agreement, label, word, said, products = SMITH if trade == "smith" else TRADES[trade][:6]
            bed = (512060 + 2 * n, 3, 512021)
            who = arrive(s, code, bed[0] + .5, 512016.5)  # Behind the player.
            if not n:
                s.command("villagepact found Trial", "Founded Trial.")
                s.command("villagepact keep 0", "The village keeps: arborist 0, baker 0")
            join(s, who, agreement.split()[0] + " stay", label, bed, (bed[0] + .5, 3, 512018.5))
            crowd.append(dict(trade=trade, who=who, label=label, word=word, said=said, products=products, steps=[], waits=0))
        wait(lambda: len(places(s)) == len(CROWD), 20, "everyone to get a workplace")
        home = places(s)
        spots = [spot for line in home.values() for spot in line.values()]
        assert len(set(spots)) == len(spots), home
        print(f"PASS {len(crowd)} villagers have {len(home)} workplaces, and share nothing", flush=True)

        untouched = [chest(s, at) for at in OTHERS]
        s.command("time calendarspeedmul 1", "")
        assert not any(resident(s, one["who"])[1].get("orders") for one in crowd)
        s.command("villagepact keep 1", "The village keeps: arborist 1, baker 1")
        busy, most, fast = list(crowd), 0, False
        s.aim((512064.5, 3, 512021), (512068.5, 3, 512019))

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
            wait(finished, 25 * 60, "everyone to finish")
        except Exception:
            for one in busy:
                print(f"  {one['trade']} {one['who'][1]} did not finish:", one["steps"][-3:], flush=True)
            raise
        finally:
            s.photo("village")

        for line, spot in home.items():
            products = next(one["products"] for one in crowd if f"({one['label'].lower()})" in line)
            made = {}
            for name, count in chest(s, spot["store chest"]).values():
                made[name] = made.get(name, 0) + count
            assert all(made.get(name) == count for name, count in products.items()), (line, made)
            strange = [name for name in made if any(name in one["products"] and name not in products for one in crowd)]
            assert not strange, (line, made)
        assert untouched == [chest(s, at) for at in OTHERS]
        assert places(s) == home, (places(s), home)
        print("PASS everyone delivered to their own store and kept their workplace", flush=True)

        done = {f"{one['trade']} {one['who'][1]}": int(resident(s, one["who"])[1]["orders"]) for one in crowd}
        assert set(done.values()) == {1}, done
        print("PASS everyone found their own work and stopped when there was enough", flush=True)

        s.command("time set 12", "")
        s.command("villagepact keep baker 3", "baker 3")
        otto = next(one["who"] for one in crowd if one["trade"] == "baker")
        wait(lambda: "needs" in resident(s, otto)[1].get("activity", ""), 90, "the baker to say what is missing")
        lacks = resident(s, otto)[1]["activity"]
        time.sleep(40)
        said = (s.out / "data/Logs/client-chat.log").read_text("utf-8-sig", errors="replace").count(": " + lacks.rstrip("."))
        assert said == 1, (said, lacks)
        print("PASS the baker wants to make more, and says once what is missing:", lacks, flush=True)

        for one in crowd:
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
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")
