"""Live trial: a builder adds a room to a house while somebody lives in it (#199).

    python -B tests/live/growth.py <folder with SocietySim.Cli.dll> [<how many rooms>]

The builder thinks of the first house alone and builds it, and so they do with each new room. Nobody says where it goes.
Nothing that stood inside may move. Before the first room somebody asks the builder to stop, once while the house is still
whole, which works, and once when its roof is open, which they refuse. Then the server restarts, and they go on.
"""
from collections import Counter
import json
from pathlib import Path
import re
import sys
import time

from load import hire
from players import Village
from server import FOUNDER, ROOT, wait
from village import TRADES

HOME, PORT = ROOT / "run/growth", 47856
FIELD = "512010,1,511990 512110,14,512080"
TRADES["builder"] = ("villagersample:resident-thea", "builder", "Building")


def main(engine, rooms="2"):
    s, report = Village(engine, HOME, PORT), {}
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512010), "admin")
        s.do("time set 9", "time set")
        s.do("testsite home", "Site ready.")
        s.host("peace")
        s.host("rain 0")
        builder = hire(s, "builder", (512064, 3, 512021))
        now = lambda who: next(p for p in s.host("people") if p["Id"] == who)
        stock = lambda: Counter({k: v for k, v in s.host("chests " + FIELD).items()})
        given = [stock()]

        def fill():
            before = stock()
            s.do("testsite more", "Added ")
            given.append(stock() - before)

        def works(what, seconds=2400, until=lambda: False):
            """The builder goes on until it stands, or until this happens. Says what they do, one line for each change."""
            began, last, asked = time.monotonic(), None, 0
            while time.monotonic() - began < seconds:
                p = now(builder)["Now"]
                doing = [p["activity"], p["job"], p["builderProblem"], p["lacking"]]
                if doing != last:
                    last = doing
                    print(f"  {time.monotonic() - began:5.0f} s  {doing}", flush=True)
                if "still needs" in f"{doing}" and time.monotonic() - asked > 15:
                    asked = time.monotonic()
                    fill()
                if " is full" in f"{doing}" and time.monotonic() - asked > 15:
                    # The trial puts more kinds of things into the chest than it has room for. So a player takes something out, and brings it again when somebody asks for it.
                    asked = time.monotonic()
                    print(f"  the chest has {dict(stock())}, and with them they have {now(builder)['Pack']}", flush=True)
                    s.host("take 512060,3,512026 " + next((code for code in ("slantedroofingcornerinner", "slantedroofingridge", "glass", "slantedroofingcornerouter", "drygrass") if any(k.startswith(code) for k in stock())), "firewood"))
                if (p["activity"] or "") == "Finished the " + what or until():
                    return time.monotonic() - began
                if p["energy"] and float(p["energy"]) < 30 and "Sleeping" not in p["activity"]:
                    s.do("time set 9", "time set")
                time.sleep(1)
            raise AssertionError((what, last))

        def told(pattern, seconds=240):
            """Waits until somebody says this to the player. Each command begins a new list."""
            def said():
                lines = [h.get("Say") or "" for h in s.host("heard " + FOUNDER)]
                return next(((line, found) for line in lines if (found := re.search(pattern, line))), None)
            line, found = wait(said, seconds, pattern, 1)
            print("  ", line, flush=True)
            return found
        s.do("villagepact home 1", "is thinking about a house for")
        idea = told(r"I will build a house for .*? with (.*), at (-?\d+), (-?\d+), (-?\d+)")
        door = int(idea[2]) + 512000, int(idea[3]), int(idea[4]) + 512000
        took = works("house")
        area = f"{door[0] - 20},3,{door[2] - 20} {door[0] + 20},14,{door[2] + 20}"  # Above the ground. The answer has to fit into one line.
        parts = lambda: {k: v for k, v in s.host("cells " + area).items() if not re.match(r"soil|tallgrass|flower|rock|snow", v)}
        first = parts()
        report["house"] = [idea[1], round(took), len(first)]
        print(f"PASS a house with {idea[1]} at {door} after {took / 60:.0f} minutes", flush=True)
        doing = lambda: now(builder)["Now"]["activity"] or ""
        s.person, s.identity = builder, s.host("identity " + builder)
        gate = next(at for at, code in first.items() if code.startswith("door-") and int(at.split(",")[1]) == 3)
        for n in range(1, int(rooms) + 1):
            before = parts()
            s.host("litter " + gate)  # #325. Whatever lies in a doorway is in nobody's way.
            log, earlier = s.text().count("\n"), ""
            s.do("time set 9", "time set")
            if n == 1:
                # By talking. They ask which house, and there is only one.
                wait(lambda: "room" in s.replies(FOUNDER), 60, "somebody to ask for a room", 2)
                asked = s.talk(FOUNDER, "room")
                assert asked["State"] == "homes" and asked["Message"].count("=") == 1, asked
                assert s.talk(FOUNDER, "room", asked["Message"].split("=")[0])["State"] == "done"
                told("I will add one more bedroom")
                wait(lambda: "stophouse" in s.replies(FOUNDER), 60, "the work to begin", .3)
                answer = s.talk(FOUNDER, "stophouse")
                assert answer["State"] == "done" and "stays as it is now" in str(answer), answer
                wait(lambda: "room" in s.replies(FOUNDER), 180, "the builder to be free again", 2)
                assert parts() == before, "They stopped before they began, and the house is not as it was."
                print("PASS they were asked to stop, and the house is as it was", flush=True)
            s.do("villagepact home room", "is thinking about one more room for")
            told("I will add one more bedroom")
            began = time.monotonic()
            if n == 1:
                roof = lambda cells: sum("roofing" in code for code in cells.values())
                # They close the roof again right behind them, so any part of the old house that is gone or another one now counts.
                works("new room", until=lambda: any(now_there.get(at) != code for now_there in (parts(),) for at, code in before.items()))
                s.meet(FOUNDER)  # The house may stand too far away to talk from where they hired the builder.
                answer = s.talk(FOUNDER, "stophouse")
                assert answer["State"] == "closed" and "The old roof is open already" in str(answer), answer
                s.healthy()
                log, earlier = 0, "\n".join(s.text().splitlines()[log:])
                s.stop()
                s.start()
                s.join(FOUNDER, (512050, 3, 512010), "admin")
                s.host("peace")
                s.host("rain 0")
                builder = wait(lambda: next((p["Id"] for p in s.host("people") if p["Kind"] == "resident-thea"), None), 60, "the builder")
                s.person = builder
                print(f"PASS once the roof is open they want to finish. The server restarted with {roof(parts())} of {roof(before)} blocks of roof: {doing()}", flush=True)
            works("new room")
            took = time.monotonic() - began
            after = parts()
            furniture = {at: code for at, code in before.items() if re.match(r"(bed|chest|firepit|door)", code) and not code.startswith("firepit")}
            assert all(after.get(at) == code for at, code in furniture.items()), {at: (code, after.get(at)) for at, code in furniture.items() if after.get(at) != code}
            gone = Counter(code.split("-")[0] for at, code in before.items() if after.get(at) != code)
            new = Counter(code.split("-")[0] for at, code in after.items() if before.get(at) != code)
            beds = sum(code.startswith("bed-") and "-head-" in code for code in after.values()) - sum(code.startswith("bed-") and "-head-" in code for code in before.values())
            assert beds == 2, beds
            seen = s.map(FOUNDER)
            report[f"room {n}"] = [round(took), dict(gone), dict(new)]
            since, place = earlier + "\n".join(s.text().splitlines()[log:]), gate.replace(",", ", ")
            assert f"Village doorway {place} occupied" not in since, "Somebody waited in front of the door."
            crossed = len(re.findall(rf"Village passage \S+ exit at {place}", since))
            assert crossed, "Nobody went through the door."
            print(f"PASS {crossed} times somebody went through the doorway with things on its floor", flush=True)
            print(f"PASS room {n} stands after {took / 60:.0f} minutes with {beds} more beds. Gone: {dict(gone)}. New: {dict(new)}", flush=True)
            (s.home / f"map-{n}.json").write_text(json.dumps(seen), "utf-8")
        # After a restart with the roof open they first have to climb down from it.
        late = s.text().rsplit(" climbs from ", 1)[-1]
        assert "No authorized action" not in late, "They stood somewhere without a way."
        s.healthy(but="No authorized action")
        (s.home / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
        s.stop()
    finally:
        if s.process and s.process.poll() is None:
            s.kill()
    print(f"PASS the server ends and leaves no engine behind. Report in {HOME}", flush=True)


if __name__ == "__main__":
    main(Path(sys.argv[1]).resolve(), *sys.argv[2:])
