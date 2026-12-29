"""Live trial: the player asks a builder for a house by talking, and shows them the place (#195).

    $env:VS_EDITOR_HOME = 'the published stable editor'
    python -B tests/live/housetalk.py run/local-01/engine

The outline follows the look of the player. A place that is taken says why, and a click there does nothing. Escape gives
it up. On a good place the builder begins, says how far the house is, and stops when the player wants no house any more.
Then the player leaves everything to them: they think of a house for two, find a place, and begin (#197).
"""
from collections import Counter
import json
from pathlib import Path
import re
import sys
import time

from editor import ROOT, Refused, Session, wait
from house import DOOR, GIVEN, MADE_OF, THEA, YARD, count, follow, goods, plan
from people import client
from talk import heard, meet, offered, say
from timber import hire, resident

GROUND = (DOOR[0] + .5, DOOR[1], DOOR[2] + .5)


def shown(s):
    """The hints on the screen while a house is placed."""
    replies = s.api("command", {"text": ".testplace", "wait_ms": 400})["replies"]
    return next((r["text"].removeprefix("Shown: ") for r in replies if r["text"].startswith("Shown: ")), "")


def look(s, target, stand, words):
    s.aim(target, stand)
    wait(lambda: words in shown(s), 20, f"{words!r} on the screen")
    print("  " + shown(s), flush=True)


def ask(s, who):
    """Asks for the small house. Then the player shows the place."""
    meet(s, who)
    wait(lambda: any("build a house" in line for line in offered(s)), 15, "what a builder can be asked")
    say(s, "build a house", "Gladly. Which one?")
    s.photo("which")
    client(s, ".testsay small house", "Clicked.")
    wait(lambda: "Right click to build it here" in shown(s), 15, "the hint")
    assert "VillagerWindow" not in str(s.api("dialogs"))


def main(simulation):
    parts, began = plan(), time.monotonic()
    with Session(simulation, [ROOT / "Villagers", ROOT / "tests/live/Site"]) as s:
        who = hire(s, "yard", THEA, "builder stay", "Building")
        s.command("gamemode survival", "Game mode Survival set.")
        s.command("testsite door", "Added door")
        ask(s, who)
        look(s, (YARD[0] - 1.5, YARD[1], YARD[2] + .5), (YARD[0] - .5, 3, YARD[2] + 3.5), "is in the way")
        s.photo("in-the-way")
        client(s, ".testplace right", "Pressed.")
        time.sleep(2)
        assert "bad " in shown(s), shown(s)
        client(s, ".testplace escape", "Pressed.")
        wait(lambda: shown(s) == "nothing.", 10, "the hint to go")
        s.photo("given-up")
        assert goods(s) == Counter(GIVEN) and resident(s, who)[1].get("job") in (None, "", "done"), resident(s, who)
        print("PASS a place that is taken says why, a click there does nothing, and escape ends it", flush=True)

        ask(s, who)
        look(s, GROUND, (DOOR[0] + .5, 3, DOOR[2] + 6.5), "The small house can stand here.")
        s.photo("fits")
        client(s, ".testplace right", "Pressed.")
        wait(lambda: shown(s) == "nothing.", 15, "the order")
        follow(s, lambda now: count(s, parts) >= 20, 240, "the first walls")
        print("PASS one click on a good place, and the builder begins", flush=True)

        meet(s, who)
        wait(lambda: any("coming along" in line for line in offered(s)), 15, "what they can be asked now")
        assert not any("build a house" in line for line in offered(s)), offered(s)
        text = say(s, "coming along", "parts of the small house stand. I am working on it.")
        s.photo("progress")
        say(s, "stop building", "Are you sure?")
        say(s, "please go on", "All right.")
        assert resident(s, who)[1].get("job") == "builder", resident(s, who)
        say(s, "stop building", "Are you sure?")
        say(s, "leave it", "What stands already is yours.")
        wait(lambda: resident(s, who)[1].get("result") == "order returned", 120, "the builder to bring everything back")
        there = [p for p in parts if s.api("block?x={}&y={}&z={}".format(*p[:3]))["server"]["block"] != "game:air"]
        left = +(Counter(GIVEN) - Counter(MADE_OF[p[3]] for p in there))
        assert goods(s) == left, (goods(s), left)
        meet(s, who)
        wait(lambda: any("build a house" in line for line in offered(s)), 15, "the first question again")
        print(f"PASS they say how far it is, and stop after a second question. {len(there)} parts stand, and the rest is in the chest", flush=True)

        say(s, "build a house", "Gladly. Which one?")
        say(s, "Think of one yourself", "For how many people?")
        s.photo("how-many")
        say(s, "For two.", "I will tell you what I have in mind")
        s.command("testsite more", "Added ")
        own = wait(lambda: re.search(r"I will build a house for 2 people with (.*), at", (s.out / "data/Logs/client-chat.log").read_text("utf-8-sig", errors="replace")), 120, "an idea")
        wait(lambda: resident(s, who)[1].get("job") == "builder", 60, "the builder to begin with their own house")
        s.photo("own-idea")
        print(f"PASS asked in a talk, they think of a house for two with {own[1]}, and begin", flush=True)
        s.healthy()
        s.stop()
    (s.out / "report.json").write_text(json.dumps(dict(editor=s.facts, world=s.world, said=text[-200:],
        minutes=round((time.monotonic() - began) / 60, 1)), indent=2), "utf-8")
    print("PASS personal worlds and mods unchanged. Report in", s.out.relative_to(ROOT), flush=True)


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Give the folder that holds SocietySim.Cli.exe.")
    try:
        main(Path(sys.argv[1]))
    except Refused as reason:
        raise SystemExit(f"Not started. {reason}")
