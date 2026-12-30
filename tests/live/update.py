"""Live trial: a server gets a newer simulation while seven villagers are in the middle of their work.

    python -B tests/live/update.py <folder with the old SocietySim.Cli.dll> <folder with the new one>

The village is founded and begins its work with the old one. Then the server stops, the owner puts the new file into the
Mods folder, and starts it again. Everybody still lives there with their agreement and their workplace, finishes what they
had begun, and then a second order that begins with the new one. At the end the owner goes back to the old file. When it
cannot read the new record, the server says so, and the record stays as it is. When it can, everybody goes on.
"""
import json
from pathlib import Path
import re
import shutil
import sys
import time

from load import hire
from package import package
from server import FOUNDER, GAME, ROOT, Server, spot, wait
from village import CROWD, places

HOME, PORT = ROOT / "run/update", 47824


def main(old, new):
    s, report = Server(old, HOME, PORT), {}
    s.command = s.do  # As the trials in the editor call it.

    def begin():
        s.start()
        s.join(FOUNDER, (512050, 3, 512010), "admin")
        s.host("rain 0")

    def people():
        return {p["Id"]: p for p in s.host("people")}

    def finish(before, seconds, what):
        """Everybody delivers something. Kilns burn for hours, so time runs faster while nobody does anything else."""
        steps, busy, fast, began = {i: [] for i in before}, set(before), False, time.monotonic()

        def done():
            nonlocal fast
            working = 0
            for i, p in people().items():
                step = [p["Now"][k] or "" for k in ("activity", "job", "result")]
                if not steps[i] or steps[i][-1] != step:
                    steps[i].append(step)
                    if step[1] == "blocked":
                        print("  ", i, "has to wait:", step, flush=True)
                if i in busy and step[1:] == ["done", "deposit completed"]:
                    busy.remove(i)
                    print(f"  {time.monotonic() - began:5.0f} s  {i} delivered. {len(busy)} still at work", flush=True)
                working += i in busy and "h left" not in step[0] and step[0] != "Sleeping"
            if (bool(busy) and not working) != fast:
                fast = not fast
                s.host(f"speed {8 if fast else 1}")
            return not busy
        try:
            wait(done, seconds, what, 1)
        except TimeoutError:
            print({i: steps[i][-3:] for i in busy}, flush=True)
            raise
        s.host("speed 1")
        return steps
    try:
        begin()
        s.do("time set 12", "time set")
        s.do("testsite village:1", "Site ready.")
        for n, trade in enumerate(CROWD):
            hire(s, trade, (512060 + 2 * n, 3, 512021))
        wait(lambda: len(places(s)) == len(CROWD), 20, "everyone to get a workplace", 2)
        s.host("speed 1")
        s.do("villagepact keep 1", "The village keeps")
        time.sleep(18)  # Some walk, some carry something, and some fires burn.
        before, home = people(), places(s)
        roster = s.do("villagepact roster", "population")
        report["old"] = {i: p["Now"] for i, p in before.items()}
        assert sum(p["Now"]["job"] not in ("", "done", None) for p in before.values()) >= 5, report["old"]
        s.stop()

        package(new, GAME, s.work)
        shutil.copy(s.package, s.data / "Mods")
        shutil.copytree(s.data / "ModData", s.work / "ModData-old")
        begin()
        now = people()
        assert {i: p["Who"] for i, p in now.items()} == {i: p["Who"] for i, p in before.items()}, (before, now)
        people_of = lambda text: sorted(re.findall(r"[0-9a-f]{8} \w+", text))
        assert people_of(s.do("villagepact roster", "population")) == people_of(roster) and places(s) == home
        print("PASS the same villagers, agreements and workplaces with the new simulation", flush=True)
        report["after"] = finish(before, 1500, "everyone to finish what they began with the old one")
        s.healthy()
        print("PASS everybody finished what they had begun with the old simulation", flush=True)

        s.do("time set 12", "time set")
        s.do("villagepact keep cook 2", "cook 2")
        cook = next(i for i, p in now.items() if CROWD[sorted(now, key=int).index(i)] == "cook")
        orders = people()[cook]["Now"]
        wait(lambda: people()[cook]["Now"]["job"] == "cook", 300, "the cook to begin with the new one", 1)
        wait(lambda: people()[cook]["Now"]["job"] == "done", 600, "the cook to finish", 1)
        assert people()[cook]["Now"]["result"] == "deposit completed", (orders, people()[cook])
        s.healthy()
        print("PASS a new order from beginning to end with the new simulation", flush=True)
        s.stop()

        # Back to the old one. It may refuse a record of the new one, but it must say so and leave it alone.
        kept = {f.relative_to(s.data): f.read_bytes() for f in (s.data / "ModData").rglob("latest.json")}
        package(old, GAME, s.work)
        shutil.copy(s.package, s.data / "Mods")
        begin()
        time.sleep(15)
        heard = [h["Say"] for h in s.host("heard " + FOUNDER) if h.get("Say")]
        warned = [line for line in s.text().splitlines() if re.search(r"\[(Error|Warning)\]", line) and "illag" in line]
        report["back"] = dict(heard=heard, warned=warned[:10], people={i: p["Now"] for i, p in people().items()})
        same = kept == {f.relative_to(s.data): f.read_bytes() for f in (s.data / "ModData").rglob("latest.json")}
        assert len(people()) == len(CROWD), report["back"]
        if any("does not open" in line for line in warned):
            assert same, report["back"]
            print("PASS the old simulation cannot read the new record. The server says so, and the record stays as it was", flush=True)
        else:
            s.healthy()
            assert {i: p["Who"] for i, p in people().items()} == {i: p["Who"] for i, p in before.items()} and people_of(s.do("villagepact roster", "population")) == people_of(roster), report["back"]
            print("PASS the old simulation can still read this record, and everybody goes on with it", flush=True)
        s.stop()
        print("PASS the server ends and leaves no engine behind. Report in", s.home, flush=True)
    finally:
        (s.home / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
        if s.process and s.process.poll() is None:
            s.process.kill()


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]), Path(sys.argv[2]))
