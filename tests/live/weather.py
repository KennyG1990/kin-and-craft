"""Live trial: seven villagers with six trades on a dedicated server, in the rain and without their founder (#266, #256).

    python -B tests/live/weather.py <folder with SocietySim.Cli.dll>

The founder hires them, says what the village keeps, and leaves. Only a guest without rights is there from then on. It
rains for some minutes, and nobody lights a fire under the open sky. The rain comes back while the food cooks, the copper
melts and the forge glows. Every time they wait, light the fire again and go on with what is in it. In the end everybody
has made what they make in dry weather, and it lies in their own store.
"""
import json
from pathlib import Path
import sys
import time

from load import hire
from server import FOUNDER, GUEST, ROOT, Server, spot, wait
from village import CROWD, SMITH, TRADES, places

HOME, PORT = ROOT / "run/weather", 47823
WAITS, AGAIN = "Waiting for dry weather", "Lighting the fire again"
# What somebody does at an open fire, and in which trade.
FORGE = "Heating copper ingot"
FIRES = ("cook", "Cooking spelt porridge"), ("smith", "Smelting copper"), ("smith", FORGE)


def main(engine):
    s, report = Server(engine, HOME, PORT), dict(steps={})
    s.command = s.do  # As the trials in the editor call it.
    try:
        s.start()
        s.join(FOUNDER, (512050, 3, 512010), "admin")
        s.host("rain 0")
        s.do("time set 12", "time set")
        s.do("testsite village:1", "Site ready.")
        crowd = [dict(id=hire(s, trade, (512060 + 2 * n, 3, 512021)), trade=trade, steps=[], waits=0) for n, trade in enumerate(CROWD)]
        wait(lambda: len(places(s)) == len(crowd), 20, "everyone to get a workplace", 2)
        home = places(s)
        s.join(GUEST, (512064, 3, 512018))
        s.host("rain 1")
        s.host("speed 1")
        s.do("villagepact keep 1", "The village keeps")
        s.host("leave " + FOUNDER)
        began, busy, fast, raining = time.monotonic(), list(crowd), False, None

        def look():
            nonlocal fast
            people = {p["Id"]: p["Now"] for p in s.host("people")}
            working = 0
            for one in list(busy):
                step = [people[one["id"]][k] or "" for k in ("activity", "job", "result")]
                if not one["steps"] or one["steps"][-1] != step:
                    kind = step[0].split("\u00b7")[0].strip()
                    if not one["steps"] or one["steps"][-1][0].split("\u00b7")[0].strip() != kind and one["trade"] in ("cook", "smith"):
                        print(f"  {time.monotonic() - began:5.0f} s  {one['trade']} {one['id']}: {step}", flush=True)
                    if step[1] == "blocked" and (not one["steps"] or one["steps"][-1][1] != "blocked"):
                        one["waits"] += 1
                        print(f"  {time.monotonic() - began:5.0f} s  {one['trade']} {one['id']} has to wait: {step}", flush=True)
                    one["steps"].append(step)
                if step[1:] == ["done", "deposit completed"]:
                    busy.remove(one)
                    print(f"  {time.monotonic() - began:5.0f} s  {one['trade']} {one['id']} is done. {len(busy)} still at work", flush=True)
                elif "h left" not in step[0] and step[0] != "Sleeping":
                    working += 1
            if (bool(busy) and not working) != fast:
                fast = not fast
                s.host(f"speed {8 if fast else 1}")

        def at_fires(word):
            look()
            return [one for one in crowd if one["steps"][-1][0].startswith(word)]

        def lit():
            return sum(count for code, count in s.host("tally 512050,1,512000 512084,8,512036").items() if code.startswith("firepit-lit"))

        # Long enough that they begin to wait a second time.
        wait(lambda: {one["trade"] for one in at_fires(WAITS)} == {"cook", "smith"}, 240, "the cook and a smith to wait for dry weather")
        still = time.monotonic()
        while time.monotonic() - still < 300:
            look()
            assert not lit(), "Somebody lit a fire in the rain."
            time.sleep(1)
        assert {one["trade"] for one in at_fires(WAITS)} == {"cook", "smith"}, [one["steps"][-3:] for one in crowd]
        print("PASS nobody lights a fire in the rain, also after five minutes of it", flush=True)
        s.host("rain 0")

        for trade, word in FIRES:
            found = wait(lambda: [one for one in at_fires(word) if one["trade"] == trade], 900, word)
            time.sleep(6)
            s.host("rain 1")
            wait(lambda: all(one in at_fires(WAITS) for one in found), 120, "the rain to stop the work")
            time.sleep(8)
            assert all(one in at_fires(WAITS) for one in found), [one["steps"][-3:] for one in found]
            s.host("rain 0")
            if word == FORGE:  # A forge burns on in most rain. But on the anvil the metal would get cold.
                wait(lambda: all(one in at_fires("Smithing copper") for one in found), 120, "the metal to go to the anvil")
                print("PASS the smith leaves the metal in the forge until the rain is over", flush=True)
                continue
            wait(lambda: all(one in at_fires(word) for one in found), 60, "the fire to burn again")
            assert all(any(step[0].startswith(AGAIN) for step in one["steps"]) for one in found), [one["steps"][-4:] for one in found]
            print(f"PASS the rain put out a fire of the {trade}, and after it they lit it again: {word}", flush=True)

        def done():
            look()
            return not busy
        try:
            wait(done, 1500, "everyone to finish", 1)
        except TimeoutError:
            print([(one["trade"], one["steps"][-3:]) for one in busy], flush=True)
            raise
        report["made"] = {line: s.host("chest " + spot(at["store chest"])) for line, at in home.items()}
        for line, made in report["made"].items():
            trade = next(t for t in CROWD if f"({(SMITH if t == 'smith' else TRADES[t])[2].lower()})" in line)
            wanted = (SMITH if trade == "smith" else TRADES[trade])[5]
            assert any(n.startswith("log-placed-") or n == "firewood" for n in made) if trade == "arborist" else all(made.get(n) == c for n, c in wanted.items()), (line, made)
        report["steps"], report["waits"] = {f"{one['trade']} {one['id']}": one["steps"] for one in crowd}, [one["waits"] for one in crowd]
        (s.home / "report.json").write_text(json.dumps(report, indent=2), "utf-8")
        assert not any(report["waits"]), "Somebody was stopped by an error. See " + str(s.home / "report.json")
        s.healthy()
        print("PASS seven villagers with six trades finished their work and delivered it without their founder", flush=True)
        s.stop()
        print("PASS the server ends and leaves no engine behind. Report in", s.home, flush=True)
    finally:
        if s.process and s.process.poll() is None:
            s.process.kill()


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)
    main(Path(sys.argv[1]))
