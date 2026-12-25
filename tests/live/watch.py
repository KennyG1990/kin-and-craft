"""A camp in a survival world with hills and forests, to look at in the open editor (#316).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/watch.py run/local-01/engine
    python -B tests/live/watch.py run/local-01/engine 120

Nobody gives an order, and nothing is put there for them. The game makes the land, the mod chooses the place and the people.
The camera flies to whoever is at work. Whoever walks or flies there themselves has it for five minutes. The number says for how
many minutes. What they do is written down, with a picture whenever they do something for the first time.
"""
import json
from itertools import product
from math import cos, sin
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait

MIDDLE = 512000
QUIET = ("", "Sleeping", "Strolling", "Greeting", "Visiting", "Sitting", "Watching", "Resting", "Waiting", "Chatting", "Seeking")


def camps(s):
    """Where people live or will live, and how many they are."""
    text = s.command("villagepact camps", "")
    return [((int(x) + MIDDLE, int(y), int(z) + MIDDLE), who) for x, y, z, who in re.findall(r"(-?\d+), (-?\d+), (-?\d+) \(([^)]*)\)", text)]


def codes(source):
    """Every kind of villager and child, as the game knows them."""
    kinds = []
    for name in ("resident", "child", "baby"):
        kind = json.loads((source / f"Villagers/assets/villagersample/entities/{name}.json").read_text("utf-8"))
        kinds += ["-".join((kind["code"], *states)) for states in product(*(g["states"] for g in kind["variantgroups"]))]
    return kinds


def main(simulation, minutes=90, source=ROOT):
    with Session(simulation, [source / "tests/live/Country", source / "Villagers", source / "tests/live/Site"]) as s:
        s.command("gamemode spectator", "")
        s.api("command", {"text": ".testhud", "wait_ms": 750})
        found = wait(lambda: camps(s), 600, "the mod to choose a place for a camp")
        at, who = found[0]
        print("  camps:", found, flush=True)
        s.api("teleport", dict(x=at[0], y=at[1] + 25, z=at[2]))
        s.command("time set 8", "")
        # The editor lists fifty creatures, or all of one kind. In the woods there are more than fifty.
        kinds, known, asked = codes(source), set(), [0]

        def people():
            every = time.monotonic() - asked[0] > 30
            if every:
                asked[0] = time.monotonic()
            found = {k: s.api("entities?code=villagersample:" + k)["server"] for k in (kinds if every or not known else sorted(known))}
            known.update(k for k, e in found.items() if e)
            return [e for some in found.values() for e in some]
        crowd = wait(people, 240, "the people of the camp")
        print(f"PASS {len(crowd)} people live at {[n - m for n, m in zip(at, (MIDDLE, 0, MIDDLE))]}, where the mod put them", flush=True)
        began, did, last, seen, turn, chosen, until, free = time.monotonic(), {}, {}, set(), 0, None, 0, 0
        put = None
        while time.monotonic() - began < minutes * 60:
            s.healthy()
            crowd = people()
            clock = (time.monotonic() - began) / 60
            for e in [e for e in crowd if e.get("alive") is False]:
                crowd.remove(e)
                if last.get(e["id"]) != "dead":
                    last[e["id"]] = "dead"
                    print(f"  {clock:5.1f} min  {e['code'].split('-', 1)[1]}: DEAD", flush=True)
            for e in crowd:
                name, now = e["watched"].get("nametag", {}).get("name") if isinstance(e["watched"].get("nametag"), dict) else None, e["watched"].get("village:activity") or ""
                name = (name or e["code"].split("-", 1)[1]).lower()
                if last.get(e["id"]) != now:
                    last[e["id"]] = now
                    did.setdefault(re.sub(r"\d+", "#", now), []).append(round(clock, 1))
                    print(f"  {clock:5.1f} min  {name}: {now}", flush=True)
            busy = [e for e in crowd if not (e["watched"].get("village:activity") or "").startswith(QUIET[1:]) and e["watched"].get("village:activity")]
            new = [e for e in busy if re.sub(r"\d+", "#", e["watched"]["village:activity"]) not in seen]
            here = s.api("player")["pos"]
            if put and max(abs(here[k] - v) for k, v in zip("xyz", put)) > 2:
                put, free = None, time.monotonic() + 300
                print(f"  {clock:5.1f} min  somebody else has the camera", flush=True)
            if time.monotonic() > free:
                if new or time.monotonic() > until or chosen not in [e["id"] for e in crowd]:
                    pick = (new or busy or crowd)
                    if pick:
                        turn += 1
                        chosen, until = pick[turn % len(pick)]["id"], time.monotonic() + 25
                target = next((e for e in crowd if e["id"] == chosen), None)
                if target:
                    x, y, z = target["x"], target["y"], target["z"]
                    put = (x + 7 * cos(turn * 1.3), y + 4.5, z + 7 * sin(turn * 1.3))
                    s.aim((x, y + 1, z), put)
                    kind = re.sub(r"\d+", "#", target["watched"].get("village:activity") or "")
                    if kind and kind not in seen and target in busy:
                        seen.add(kind)
                        s.photo("watch-" + re.sub(r"\W+", "-", kind.lower())[:50])
            (s.out / "watch.json").write_text(json.dumps(did, indent=2), "utf-8")
            time.sleep(4)
        s.stop()
    print("PASS nobody was told anything. What they did:", ", ".join(did), flush=True)


if __name__ == "__main__":
    if len(sys.argv) not in (2, 3):
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe, and for how many minutes.")
    try:
        main(Path(sys.argv[1]), *map(int, sys.argv[2:]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")
